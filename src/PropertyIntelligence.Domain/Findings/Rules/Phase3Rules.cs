using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Domain.Findings.Rules;

public sealed class OfficiallyDeclaredUrbanRenewalComplexRule : IFindingRule
{
    public string RuleId => "OfficiallyDeclaredUrbanRenewalComplexRule";
    public string Version => "1.0";

    public IReadOnlyList<Finding> Evaluate(AnalysisContext context)
    {
        var findings = new List<Finding>();
        foreach (var overlap in Phase3Relevance.OverlappingDeclaredComplexes(context))
        {
            var identity = overlap.Identity.Payload<UrbanRenewalComplexIdentityPayload>();
            var status = overlap.Status?.Payload<UrbanRenewalComplexStatusPayload>();
            findings.Add(Finding.Create(
                context.PropertyCaseId,
                FindingCode.OfficiallyDeclaredUrbanRenewalComplexSpatiallyOverlapsParcel,
                FindingSeverity.Info,
                RuleId,
                Version,
                FindingExplanation.Create(
                    "OfficiallyDeclaredComplexSpatiallyOverlapsParcel",
                    new
                    {
                        mithamId = identity.MithamId,
                        name = identity.Name,
                        statusText = status?.StatusText,
                        spatialRelationship = "intersects",
                        statutoryApplicability = "notInferredFromGeometry",
                        participation = "notInferredFromGeometry",
                        note = "An officially declared MOCH Pinui-Binui complex was found, and its geometry spatially intersects the parcel. This does not establish that the specific unit participates, that owners have signed, or construction timing.",
                        relevance = Phase3Relevance.BuildComplexChain(context, overlap.Parcel, overlap.Project)
                    }),
                Phase3Relevance.FactIds(overlap.Identity, overlap.Status),
                Phase3Relevance.EvidenceIds(overlap.Identity, overlap.Status, overlap.Relation),
                context.EvaluatedAt));
        }

        return findings;
    }
}

public sealed class PermitApplicationSpatiallyOverlapsParcelRule : IFindingRule
{
    public string RuleId => "PermitApplicationSpatiallyOverlapsParcelRule";
    public string Version => "1.0";

    public IReadOnlyList<Finding> Evaluate(AnalysisContext context) =>
        context.Facts.Where(f => f.Type == FactType.PermitApplicationIdentity)
            .Where(identity => !context.Facts.Any(f =>
                f.Type == FactType.BuildingPermitIdentity && f.EvidenceIds.Intersect(identity.EvidenceIds).Any()))
            .Select(identity =>
        {
            var payload = identity.Payload<PermitApplicationIdentityPayload>();
            var status = context.Facts.FirstOrDefault(f =>
                f.Type == FactType.PermitApplicationStatus && f.SpatialEntityId == identity.SpatialEntityId
                && f.EvidenceIds.Intersect(identity.EvidenceIds).Any());
            return Finding.Create(
                context.PropertyCaseId,
                FindingCode.PermitApplicationSpatiallyOverlapsParcel,
                FindingSeverity.Info,
                RuleId,
                Version,
                FindingExplanation.Create(
                    "PermitApplicationPolygonSpatiallyOverlapsParcel",
                    new
                    {
                        requestNum = payload.RequestNum,
                        addressesText = payload.AddressesText,
                        requestStage = status?.Payload<PermitApplicationStatusPayload>().RequestStage,
                        spatialRelationship = "intersects",
                        appliesToSubParcel = "notInferredFromGeometry",
                        note = "A Tel Aviv municipal permit-application polygon spatially intersects the parcel. This does not establish that the application is for this apartment."
                    }),
                Phase3Relevance.FactIds(identity, status),
                identity.EvidenceIds.Concat(status?.EvidenceIds ?? []).Distinct().ToArray(),
                context.EvaluatedAt);
        }).ToArray();
}

public sealed class IssuedBuildingPermitSpatiallyOverlapsParcelRule : IFindingRule
{
    public string RuleId => "IssuedBuildingPermitSpatiallyOverlapsParcelRule";
    public string Version => "1.0";

    public IReadOnlyList<Finding> Evaluate(AnalysisContext context) =>
        context.Facts.Where(f => f.Type == FactType.BuildingPermitIdentity).Select(identity =>
        {
            var payload = identity.Payload<BuildingPermitIdentityPayload>();
            return Finding.Create(
                context.PropertyCaseId,
                FindingCode.IssuedBuildingPermitSpatiallyOverlapsParcel,
                FindingSeverity.Info,
                RuleId,
                Version,
                FindingExplanation.Create(
                    "IssuedPermitPolygonSpatiallyOverlapsParcel",
                    new
                    {
                        requestNum = payload.RequestNum,
                        permissionNum = payload.PermissionNum,
                        issuedAt = payload.IssuedAt,
                        spatialRelationship = "intersects",
                        appliesToSubParcel = "notInferredFromGeometry",
                        note = "An issued building-permit record from Tel Aviv IView2 layer 772 spatially intersects the parcel. This does not establish that the permit authorizes works in this apartment."
                    }),
                [identity.Id],
                identity.EvidenceIds.ToArray(),
                context.EvaluatedAt);
        }).ToArray();
}

public sealed class ConstructionStartDateObservedRule : IFindingRule
{
    public string RuleId => "ConstructionStartDateObservedRule";
    public string Version => "1.0";

    public IReadOnlyList<Finding> Evaluate(AnalysisContext context) =>
        context.Facts.Where(f => f.Type == FactType.ConstructionStartObserved).Select(fact =>
        {
            var payload = fact.Payload<ConstructionStartObservedPayload>();
            return Finding.Create(
                context.PropertyCaseId,
                FindingCode.ConstructionStartDateObserved,
                FindingSeverity.Info,
                RuleId,
                Version,
                FindingExplanation.Create(
                    "ConstructionStartDatePresentOnMunicipalPermitRecord",
                    new
                    {
                        requestNum = payload.RequestNum,
                        startedAt = payload.StartedAt,
                        appliesToSubParcel = "notInferredFromGeometry",
                        note = "A construction-start date is present on a municipal permit GIS record whose polygon intersects the parcel. This does not establish that works started on this unit."
                    }),
                [fact.Id],
                fact.EvidenceIds.ToArray(),
                context.EvaluatedAt);
        }).ToArray();
}

public sealed class Tama38FlagOnMunicipalPermitRule : IFindingRule
{
    public string RuleId => "Tama38FlagOnMunicipalPermitRule";
    public string Version => "1.0";

    public IReadOnlyList<Finding> Evaluate(AnalysisContext context) =>
        context.Facts.Where(f => f.Type == FactType.PermitApplicationIdentity)
            .Select(f => (Fact: f, Payload: f.Payload<PermitApplicationIdentityPayload>()))
            .Where(x => !string.IsNullOrWhiteSpace(x.Payload.Tama38Flag))
            .Select(x => Finding.Create(
                context.PropertyCaseId,
                FindingCode.Tama38FlagOnMunicipalPermit,
                FindingSeverity.Info,
                RuleId,
                Version,
                FindingExplanation.Create(
                    "MunicipalPermitRecordHasTama38Flag",
                    new
                    {
                        requestNum = x.Payload.RequestNum,
                        tama38Flag = x.Payload.Tama38Flag,
                        note = "A TAMA 38 flag is present on a municipal permit GIS record. This does not establish that TAMA 38 is an available or governing track for this apartment."
                    }),
                [x.Fact.Id],
                x.Fact.EvidenceIds.ToArray(),
                context.EvaluatedAt))
            .ToArray();
}

public sealed class UrbanRenewalPermitCoverageLimitationRule : IFindingRule
{
    public string RuleId => "UrbanRenewalPermitCoverageLimitationRule";
    public string Version => "1.0";

    public IReadOnlyList<Finding> Evaluate(AnalysisContext context)
    {
        if (context.Runs.Count == 0
            && context.Facts.All(f => f.Type is not FactType.UrbanRenewalComplexIdentity
                and not FactType.PermitApplicationIdentity
                and not FactType.BuildingPermitIdentity)
            && !Phase3Relevance.OverlappingDeclaredComplexes(context).Any())
        {
            return [];
        }

        return
        [
            Finding.Create(
                context.PropertyCaseId,
                FindingCode.UrbanRenewalPermitCoverageLimitation,
                FindingSeverity.Info,
                RuleId,
                Version,
                FindingExplanation.Create(
                    "UrbanRenewalAndPermitSourceCoverage",
                    new
                    {
                        declaredComplexes = "MOCH declared Pinui-Binui complexes in the successfully queried open dataset. Building-scale TAMA-38 is not this table. Spatial overlap is not unit participation.",
                        permits = "Tel Aviv IView2 layer 772 polygons intersecting the parcel. Municipal GIS is for notice only. Other cities were not queried. A spatial match is not an apartment-level permit.",
                        urbanRenewalCollectionState = CollectionRun.StateFor(context.Runs, CollectionKind.UrbanRenewal).ToString(),
                        permitCollectionState = CollectionRun.StateFor(context.Runs, CollectionKind.Permits).ToString()
                    }),
                context.Facts.Where(f => f.Type is FactType.UrbanRenewalComplexIdentity or FactType.PermitApplicationIdentity or FactType.BuildingPermitIdentity)
                    .Select(f => f.Id)
                    .ToArray(),
                context.Facts.Where(f => f.Type is FactType.UrbanRenewalComplexIdentity or FactType.PermitApplicationIdentity or FactType.BuildingPermitIdentity)
                    .SelectMany(f => f.EvidenceIds)
                    .Distinct()
                    .ToArray(),
                context.EvaluatedAt)
        ];
    }
}

internal static class Phase3Relevance
{
    public sealed record ComplexOverlap(
        SpatialEntity Parcel,
        SpatialEntity Project,
        SpatialEntityRelation Relation,
        Fact Identity,
        Fact? Status);

    public static IEnumerable<ComplexOverlap> OverlappingDeclaredComplexes(AnalysisContext context)
    {
        var entities = context.Entities.ToDictionary(e => e.Id);
        foreach (var relation in context.RelevanceRelations.Where(r =>
                     r.RelationType == SpatialRelationType.Intersects
                     && r.Method == SpatialRelationMethod.SpatialPredicate
                     && r.SupersededById is null))
        {
            if (!entities.TryGetValue(relation.FromEntityId, out var from)
                || !entities.TryGetValue(relation.ToEntityId, out var to)
                || from.Kind != SpatialEntityKind.Parcel
                || to.Kind != SpatialEntityKind.UrbanRenewalProject)
            {
                continue;
            }

            var identity = context.Facts.FirstOrDefault(f =>
                f.Type == FactType.UrbanRenewalComplexIdentity && f.SpatialEntityId == to.Id);
            if (identity is null)
            {
                continue;
            }

            var status = context.Facts.FirstOrDefault(f =>
                f.Type == FactType.UrbanRenewalComplexStatus && f.SpatialEntityId == to.Id);
            yield return new ComplexOverlap(from, to, relation, identity, status);
        }
    }

    public static object[] BuildComplexChain(AnalysisContext context, SpatialEntity parcel, SpatialEntity project)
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
            r.FromEntityId == parcel.Id && r.ToEntityId == project.Id && r.RelationType == SpatialRelationType.Intersects);
        steps.Add(ToStep(parcel, intersects.RelationType, project, intersects.Method, intersects.SpatialPredicate));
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
