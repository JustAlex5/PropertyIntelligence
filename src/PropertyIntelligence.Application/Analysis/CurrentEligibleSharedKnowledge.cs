using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Knowledge;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Application.Analysis;

public sealed class CurrentEligibleSharedKnowledge : ICurrentEligibleSharedKnowledge
{
    private readonly IPropertyCaseRepository _cases;
    private readonly ISpatialKnowledgeRepository _spatial;
    private readonly ISharedCollectionObservationStore _observations;
    private readonly ISharedKnowledgeWriter _writer;
    private readonly SourceAgeAndVersionFreshnessPolicy _policy;

    public CurrentEligibleSharedKnowledge(
        IPropertyCaseRepository cases,
        ISpatialKnowledgeRepository spatial,
        ISharedCollectionObservationStore observations,
        ISharedKnowledgeWriter writer,
        SourceAgeAndVersionFreshnessPolicy policy)
    {
        _cases = cases;
        _spatial = spatial;
        _observations = observations;
        _writer = writer;
        _policy = policy;
    }

    public async Task<EligibleSharedKnowledge> GetAsync(
        Guid propertyCaseId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var intake = await _cases.GetIntakeAsync(propertyCaseId, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");
        var runs = await _cases.GetCollectionRunsAsync(propertyCaseId, cancellationToken);

        var facts = new List<Fact>();
        var evidence = new List<EvidenceRecord>();
        var relations = new List<SpatialEntityRelation>();
        var events = new List<ObservedEvent>();
        var entityIds = new HashSet<Guid>();

        if (intake.PropertyId is not null && intake.Parcel is not null)
        {
            var property = await _spatial.GetPropertyByParcelRefAsync(
                intake.Parcel.Block,
                intake.Parcel.Parcel,
                intake.Parcel.SubParcel,
                cancellationToken);
            if (property is not null)
            {
                entityIds.Add(property.SpatialEntityId);
                var fromSub = await _spatial.GetCurrentRelationsFromAsync(property.SpatialEntityId, cancellationToken);
                foreach (var relation in fromSub.Where(r => r.RelationType == SpatialRelationType.IncludedIn))
                {
                    relations.Add(relation);
                    entityIds.Add(relation.ToEntityId);
                }
            }
        }

        if (intake.ResolvedParcelSpatialEntityId is not null)
        {
            entityIds.Add(intake.ResolvedParcelSpatialEntityId.Value);
        }

        foreach (var run in runs)
        {
            if (run.State is not CollectionState.MatchFound and not CollectionState.CollectedNoMatch
                || run.SharedCollectionObservationId is null
                || intake.ResolvedParcelSpatialEntityId is null)
            {
                continue;
            }

            var current = await _observations.GetCurrentSuccessfulAsync(
                KnowledgeSourceCatalog.ForKind(run.Kind),
                intake.ResolvedParcelSpatialEntityId.Value,
                cancellationToken);
            if (current is null || current.Id != run.SharedCollectionObservationId)
            {
                continue;
            }

            var identities = _policy.ResolveIdentities(
                current.SourceKey,
                current.CollectorId,
                current.CollectorVersion,
                current.ParserId,
                current.ParserVersion);
            var decision = _policy.Evaluate(
                new FreshnessEvaluationInput(
                    current.SourceKey,
                    current.SpatialEntityId,
                    current,
                    identities.CollectorId,
                    identities.CollectorVersion,
                    identities.ParserId,
                    identities.ParserVersion),
                now);
            if (!IsEligibleForThisCase(run, decision))
            {
                continue;
            }

            var evidenceIds = await _observations.GetAttributedEvidenceIdsAsync(current.Id, cancellationToken);
            if (evidenceIds.Count == 0)
            {
                continue;
            }

            var sourceEvidence = await _spatial.GetEvidenceByIdsAsync(evidenceIds, cancellationToken);
            evidence.AddRange(sourceEvidence);
            var sourceFacts = await _writer.GetCurrentSharedFactsByEvidenceIdsAsync(evidenceIds, cancellationToken);
            facts.AddRange(sourceFacts);
            var sourceRelations = await _writer.GetCurrentRelationsByEvidenceIdsAsync(evidenceIds, cancellationToken);
            relations.AddRange(sourceRelations);
            events.AddRange(await _writer.GetObservedEventsByEvidenceIdsAsync(evidenceIds, cancellationToken));
            foreach (var item in sourceEvidence)
            {
                if (item.SpatialEntityId is not null)
                {
                    entityIds.Add(item.SpatialEntityId.Value);
                }
            }

            foreach (var fact in sourceFacts)
            {
                if (fact.SpatialEntityId is not null)
                {
                    entityIds.Add(fact.SpatialEntityId.Value);
                }
            }

            foreach (var relation in sourceRelations)
            {
                entityIds.Add(relation.FromEntityId);
                entityIds.Add(relation.ToEntityId);
            }
        }

        var entities = await _spatial.GetEntitiesAsync(entityIds.ToArray(), cancellationToken);
        return new EligibleSharedKnowledge(
            facts.GroupBy(f => f.Id).Select(g => g.First()).ToArray(),
            evidence.GroupBy(e => e.Id).Select(g => g.First()).ToArray(),
            entities,
            relations.GroupBy(r => r.Id).Select(g => g.First()).ToArray(),
            events.GroupBy(e => e.Id).Select(g => g.First()).ToArray(),
            runs);
    }

    private static bool IsEligibleForThisCase(CollectionRun run, KnowledgeFreshnessDecision decision)
    {
        if (decision.State == KnowledgeFreshness.Fresh)
        {
            return true;
        }

        if (decision.State == KnowledgeFreshness.Stale)
        {
            return false;
        }

        return decision.Reason == KnowledgeFreshnessReason.MissingPolicy
            && run.Acquisition == CollectionAcquisition.ExternalQuery;
    }
}
