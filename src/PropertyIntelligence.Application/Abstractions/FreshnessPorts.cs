using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Knowledge;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Application.Abstractions;

public sealed record KnowledgeFreshnessDecision(
    KnowledgeFreshness State,
    KnowledgeFreshnessReason Reason,
    DateTimeOffset? LastSuccessfulCollectedAt,
    DateTimeOffset? ExpiresAt,
    string PolicyId,
    string PolicyVersion,
    Guid? ObservationId);

public sealed record FreshnessEvaluationInput(
    KnowledgeSourceKey SourceKey,
    Guid ParcelSpatialEntityId,
    SharedCollectionObservation? CurrentSuccessfulObservation,
    string CollectorId,
    string CollectorVersion,
    string ParserId,
    string ParserVersion);

public interface IPropertyKnowledgeFreshnessPolicy
{
    string PolicyId { get; }
    string PolicyVersion { get; }
    KnowledgeFreshnessDecision Evaluate(FreshnessEvaluationInput input, DateTimeOffset now);
}

public sealed record EligibleSharedKnowledge(
    IReadOnlyList<Fact> Facts,
    IReadOnlyList<EvidenceRecord> Evidence,
    IReadOnlyList<SpatialEntity> Entities,
    IReadOnlyList<SpatialEntityRelation> Relations,
    IReadOnlyList<ObservedEvent> ObservedEvents,
    IReadOnlyList<CollectionRun> CollectionRuns);

public interface ICurrentEligibleSharedKnowledge
{
    Task<EligibleSharedKnowledge> GetAsync(Guid propertyCaseId, DateTimeOffset now, CancellationToken cancellationToken);
}

public enum CollectionFlightOutcome
{
    Success,
    Failed
}

public sealed record CollectionFlightResult(
    string CanonicalKey,
    CollectionFlightOutcome Outcome,
    Guid ObservationId,
    DateTimeOffset CompletedAt);

public interface ICollectionFlightLock : IAsyncDisposable
{
    CollectionKey Key { get; }
    bool AcquiredWithoutWaiting { get; }
}

public interface ICollectionSingleFlight
{
    Task<ICollectionFlightLock> AcquireAsync(CollectionKey key, CancellationToken waitCancellationToken);
}
