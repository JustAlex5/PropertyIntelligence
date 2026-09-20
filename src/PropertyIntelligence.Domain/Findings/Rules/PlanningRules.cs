using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Domain.Findings.Rules;

public sealed class IntersectingPlanRule : IFindingRule
{
    public string RuleId => "IntersectingPlanRule";
    public string Version => "1.0";

    public IReadOnlyList<Finding> Evaluate(AnalysisContext context)
    {
        var entities = context.Entities.ToDictionary(e => e.Id);
        var findings = new List<Finding>();

        foreach (var relation in context.RelevanceRelations.Where(r =>
                     r.RelationType == SpatialRelationType.Intersects
                     && r.Method == SpatialRelationMethod.SpatialPredicate
                     && r.SupersededById is null))
        {
            if (!entities.TryGetValue(relation.FromEntityId, out var from)
                || !entities.TryGetValue(relation.ToEntityId, out var to)
                || from.Kind != SpatialEntityKind.Parcel
                || to.Kind != SpatialEntityKind.Plan)
            {
                continue;
            }

            var identity = context.Facts.FirstOrDefault(f =>
                f.Type == FactType.PlanIdentity && f.SpatialEntityId == to.Id);
            if (identity is null)
            {
                continue;
            }

            var payload = identity.Payload<PlanIdentityPayload>();
            var status = context.Facts.FirstOrDefault(f =>
                f.Type == FactType.PlanStatus && f.SpatialEntityId == to.Id);
            var station = status?.Payload<PlanStatusPayload>().StationDesc;
            var chain = PlanningRelevance.BuildChain(context, from, to);

            findings.Add(Finding.Create(
                context.PropertyCaseId,
                FindingCode.IntersectingPlanFound,
                FindingSeverity.Info,
                RuleId,
                Version,
                FindingExplanation.Create(
                    "PlanSpatiallyIntersectsParcel",
                    new
                    {
                        planNumber = payload.PlanNumber,
                        mpId = payload.MpId,
                        stationDesc = station,
                        spatialRelationship = "intersects",
                        statutoryApplicability = "notInferredFromGeometry",
                        note = "Geometric intersection means the planning record spatially overlaps the parcel. Statutory applicability is not inferred from this spatial relationship.",
                        relevance = chain
                    }),
                PlanningRelevance.FactIds(identity, status),
                PlanningRelevance.EvidenceIds(identity, status, relation),
                context.EvaluatedAt));
        }

        return findings;
    }
}

public sealed class ActivePlanningProcedureRule : IFindingRule
{
    public string RuleId => "ActivePlanningProcedureRule";
    public string Version => "1.0";

    public IReadOnlyList<Finding> Evaluate(AnalysisContext context)
    {
        var entities = context.Entities.ToDictionary(e => e.Id);
        var findings = new List<Finding>();

        foreach (var relation in context.RelevanceRelations.Where(r =>
                     r.RelationType == SpatialRelationType.Intersects
                     && r.SupersededById is null))
        {
            if (!entities.TryGetValue(relation.FromEntityId, out var from)
                || !entities.TryGetValue(relation.ToEntityId, out var to)
                || from.Kind != SpatialEntityKind.Parcel
                || to.Kind != SpatialEntityKind.Plan)
            {
                continue;
            }

            var status = context.Facts.FirstOrDefault(f =>
                f.Type == FactType.PlanStatus && f.SpatialEntityId == to.Id);
            if (status is null)
            {
                continue;
            }

            var station = status.Payload<PlanStatusPayload>().StationDesc;
            if (!ActivePlanningStations.IsActiveProcedure(station))
            {
                continue;
            }

            var identity = context.Facts.FirstOrDefault(f =>
                f.Type == FactType.PlanIdentity && f.SpatialEntityId == to.Id);
            var payload = identity?.Payload<PlanIdentityPayload>();
            var chain = PlanningRelevance.BuildChain(context, from, to);

            findings.Add(Finding.Create(
                context.PropertyCaseId,
                FindingCode.ActivePlanningProcedureFound,
                FindingSeverity.ReviewRequired,
                RuleId,
                Version,
                FindingExplanation.Create(
                    "ActivePlanningStationSpatiallyOverlapsParcel",
                    new
                    {
                        planNumber = payload?.PlanNumber,
                        mpId = payload?.MpId,
                        stationDesc = station,
                        spatialRelationship = "intersects",
                        statutoryApplicability = "notInferredFromGeometry",
                        note = "A potentially relevant planning record is in an active procedure station and spatially overlaps the parcel. Statutory applicability is not inferred from this spatial relationship.",
                        relevance = chain
                    }),
                PlanningRelevance.FactIds(identity, status),
                PlanningRelevance.EvidenceIds(identity, status, relation),
                context.EvaluatedAt));
        }

        return findings;
    }
}

public sealed class XplanCoverageLimitationRule : IFindingRule
{
    public string RuleId => "XplanCoverageLimitationRule";
    public string Version => "1.0";

    public IReadOnlyList<Finding> Evaluate(AnalysisContext context)
    {
        var planFacts = context.Facts.Where(f => f.Type == FactType.PlanIdentity).ToArray();
        var hasPlanIntersect = context.RelevanceRelations.Any(r =>
            r.RelationType == SpatialRelationType.Intersects
            && r.SupersededById is null
            && context.Entities.FirstOrDefault(e => e.Id == r.ToEntityId)?.Kind == SpatialEntityKind.Plan);
        if (planFacts.Length == 0
            && !hasPlanIntersect
            && context.Facts.All(f => f.Type != FactType.ParcelGeometry))
        {
            return [];
        }

        var queried = planFacts.Length > 0
            || context.Facts.Any(f => f.Type == FactType.ParcelGeometry)
            || hasPlanIntersect;
        if (!queried)
        {
            return [];
        }

        var evidenceIds = planFacts.SelectMany(f => f.EvidenceIds)
            .Concat(context.RelevanceRelations
                .Where(r => r.RelationType == SpatialRelationType.Intersects
                    && context.Entities.FirstOrDefault(e => e.Id == r.ToEntityId)?.Kind == SpatialEntityKind.Plan)
                .Select(r => r.EvidenceId))
            .Distinct()
            .ToArray();

        return
        [
            Finding.Create(
                context.PropertyCaseId,
                FindingCode.XplanCoverageLimitedToOnlinePlans,
                FindingSeverity.Info,
                RuleId,
                Version,
                FindingExplanation.Create(
                    "XplanOnlinePlansFromAbout2011",
                    new
                    {
                        note = "Planning GIS coverage is limited to plans submitted online from about 2011. Older plans may exist and are not listed. Spatial overlap is not statutory applicability."
                    }),
                planFacts.Select(f => f.Id).ToArray(),
                evidenceIds,
                context.EvaluatedAt)
        ];
    }
}

internal static class PlanningRelevance
{
    public static object[] BuildChain(AnalysisContext context, SpatialEntity parcel, SpatialEntity plan)
    {
        var entities = context.Entities.ToDictionary(e => e.Id);
        var steps = new List<object>();

        var included = context.RelevanceRelations.FirstOrDefault(r =>
            r.RelationType == SpatialRelationType.IncludedIn
            && r.ToEntityId == parcel.Id
            && r.SupersededById is null
            && entities.TryGetValue(r.FromEntityId, out var from)
            && from.Kind == SpatialEntityKind.SubParcel);

        if (included is not null)
        {
            var sub = entities[included.FromEntityId];
            steps.Add(ToStep(sub, included.RelationType, parcel, included.Method, included.SpatialPredicate));
        }

        var intersects = context.RelevanceRelations.First(r =>
            r.FromEntityId == parcel.Id && r.ToEntityId == plan.Id && r.RelationType == SpatialRelationType.Intersects);
        steps.Add(ToStep(parcel, intersects.RelationType, plan, intersects.Method, intersects.SpatialPredicate));
        return steps.ToArray();
    }

    public static Guid[] FactIds(Fact? identity, Fact? status) =>
        new[] { identity?.Id, status?.Id }.Where(id => id.HasValue).Select(id => id!.Value).ToArray();

    public static Guid[] EvidenceIds(Fact? identity, Fact? status, SpatialEntityRelation relation) =>
        (identity?.EvidenceIds ?? [])
        .Concat(status?.EvidenceIds ?? [])
        .Concat([relation.EvidenceId])
        .Distinct()
        .ToArray();

    private static object ToStep(
        SpatialEntity from,
        SpatialRelationType relation,
        SpatialEntity to,
        SpatialRelationMethod method,
        string? predicate) =>
        new
        {
            from = new { kind = from.Kind.ToString(), key = from.NaturalKey },
            relation = relation.ToString(),
            to = new { kind = to.Kind.ToString(), key = to.NaturalKey },
            method = method.ToString(),
            predicate
        };
}
