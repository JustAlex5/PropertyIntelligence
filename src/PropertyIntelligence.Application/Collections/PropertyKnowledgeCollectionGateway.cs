using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Knowledge;

namespace PropertyIntelligence.Application.Collections;

public sealed record SharedSourceIdentities(
    KnowledgeSourceKey SourceKey,
    CollectionKind Kind,
    string CollectorId,
    string CollectorVersion,
    string ParserId,
    string ParserVersion,
    string SourceName,
    string SuccessNote,
    string FailedNote);

public sealed record FreshnessEvaluationOutcome(
    KnowledgeFreshnessDecision Decision,
    SharedCollectionObservation? CurrentSuccessful,
    SharedSourceIdentities Identities);


public enum CollectionFlightDisposition
{
    Lead,
    ReuseSuccess,
    CoalescedFailure
}

public sealed class CollectionFlightSession : IAsyncDisposable
{
    private readonly ICollectionFlightLock _lock;
    private readonly ISharedCollectionObservationStore _store;
    private readonly CollectionKey _key;
    private readonly IClock _clock;
    private bool _completed;

    private CollectionFlightSession(
        ICollectionFlightLock @lock,
        ISharedCollectionObservationStore store,
        CollectionKey key,
        IClock clock,
        CollectionFlightDisposition disposition,
        FreshnessEvaluationOutcome outcome,
        SharedCollectionObservation? observation)
    {
        _lock = @lock;
        _store = store;
        _key = key;
        _clock = clock;
        Disposition = disposition;
        Outcome = outcome;
        Observation = observation;
    }

    public CollectionFlightDisposition Disposition { get; }
    public FreshnessEvaluationOutcome Outcome { get; }
    public SharedCollectionObservation? Observation { get; }

    public static CollectionFlightSession Lead(
        ICollectionFlightLock @lock,
        ISharedCollectionObservationStore store,
        CollectionKey key,
        IClock clock,
        FreshnessEvaluationOutcome outcome) =>
        new(@lock, store, key, clock, CollectionFlightDisposition.Lead, outcome, null);

    public static CollectionFlightSession Reuse(
        ICollectionFlightLock @lock,
        ISharedCollectionObservationStore store,
        CollectionKey key,
        IClock clock,
        FreshnessEvaluationOutcome outcome,
        SharedCollectionObservation observation) =>
        new(@lock, store, key, clock, CollectionFlightDisposition.ReuseSuccess, outcome, observation);

    public static CollectionFlightSession CoalescedFail(
        ICollectionFlightLock @lock,
        ISharedCollectionObservationStore store,
        CollectionKey key,
        IClock clock,
        FreshnessEvaluationOutcome outcome,
        SharedCollectionObservation failed) =>
        new(@lock, store, key, clock, CollectionFlightDisposition.CoalescedFailure, outcome, failed);

    public async Task CompleteAsync(SharedCollectionObservation observation, CancellationToken cancellationToken)
    {
        if (Disposition != CollectionFlightDisposition.Lead || _completed)
        {
            return;
        }

        await _store.UpsertFlightResultAsync(
            new CollectionFlightResult(
                _key.Canonical,
                observation.Result == CollectionState.Failed
                    ? CollectionFlightOutcome.Failed
                    : CollectionFlightOutcome.Success,
                observation.Id,
                _clock.UtcNow),
            cancellationToken);
        _completed = true;
    }

    public ValueTask DisposeAsync() => _lock.DisposeAsync();
}

public sealed class PropertyKnowledgeCollectionGateway
{
    private readonly ISharedCollectionObservationStore _observations;
    private readonly IPropertyCaseRepository _cases;
    private readonly SourceAgeAndVersionFreshnessPolicy _policy;
    private readonly IClock _clock;
    private readonly ISharedKnowledgeWriter _writer;
    private readonly ICollectionSingleFlight _singleFlight;
    private readonly KnowledgeFreshnessOptions _options;

    public PropertyKnowledgeCollectionGateway(
        ISharedCollectionObservationStore observations,
        IPropertyCaseRepository cases,
        SourceAgeAndVersionFreshnessPolicy policy,
        IClock clock,
        ISharedKnowledgeWriter writer,
        ICollectionSingleFlight singleFlight,
        KnowledgeFreshnessOptions options)
    {
        _observations = observations;
        _cases = cases;
        _policy = policy;
        _clock = clock;
        _writer = writer;
        _singleFlight = singleFlight;
        _options = options;
    }

    public CancellationTokenSource CreateLeaderWorkCts() =>
        new(TimeSpan.FromSeconds(Math.Max(1, _options.LeaderWorkTimeoutSeconds)));

    public async Task<FreshnessEvaluationOutcome> EvaluateAsync(
        SharedSourceIdentities identities,
        Guid parcelSpatialEntityId,
        CancellationToken cancellationToken)
    {
        var resolved = _policy.ResolveIdentities(
            identities.SourceKey,
            identities.CollectorId,
            identities.CollectorVersion,
            identities.ParserId,
            identities.ParserVersion);
        var current = await _observations.GetCurrentSuccessfulAsync(
            identities.SourceKey, parcelSpatialEntityId, cancellationToken);
        var decision = _policy.Evaluate(
            new FreshnessEvaluationInput(
                identities.SourceKey,
                parcelSpatialEntityId,
                current,
                resolved.CollectorId,
                resolved.CollectorVersion,
                resolved.ParserId,
                resolved.ParserVersion),
            _clock.UtcNow);
        return new FreshnessEvaluationOutcome(
            decision,
            current,
            identities with
            {
                CollectorId = resolved.CollectorId,
                CollectorVersion = resolved.CollectorVersion,
                ParserId = resolved.ParserId,
                ParserVersion = resolved.ParserVersion
            });
    }

    public async Task<CollectionFlightSession> BeginExternalFlightAsync(
        SharedSourceIdentities identities,
        Guid parcelSpatialEntityId,
        CancellationToken waitCancellationToken)
    {
        var key = CollectionKey.From(identities, parcelSpatialEntityId);
        var flightLock = await _singleFlight.AcquireAsync(key, waitCancellationToken);
        try
        {
            var outcome = await EvaluateAsync(identities, parcelSpatialEntityId, CancellationToken.None);
            if (outcome.Decision.State == KnowledgeFreshness.Fresh && outcome.CurrentSuccessful is not null)
            {
                return CollectionFlightSession.Reuse(
                    flightLock, _observations, key, _clock, outcome, outcome.CurrentSuccessful);
            }

            if (!flightLock.AcquiredWithoutWaiting)
            {
                var flight = await _observations.GetFlightResultAsync(key.Canonical, CancellationToken.None);
                if (flight is not null)
                {
                    var observation = await _observations.GetByIdAsync(flight.ObservationId, CancellationToken.None);
                    if (observation is not null && flight.Outcome == CollectionFlightOutcome.Success && observation.IsSuccessful)
                    {
                        var reuseOutcome = outcome with { CurrentSuccessful = observation };
                        return CollectionFlightSession.Reuse(
                            flightLock, _observations, key, _clock, reuseOutcome, observation);
                    }

                    if (observation is not null && flight.Outcome == CollectionFlightOutcome.Failed)
                    {
                        return CollectionFlightSession.CoalescedFail(
                            flightLock, _observations, key, _clock, outcome, observation);
                    }
                }
            }

            return CollectionFlightSession.Lead(flightLock, _observations, key, _clock, outcome);
        }
        catch
        {
            await flightLock.DisposeAsync();
            throw;
        }
    }

    public async Task<CollectionRun> ReuseFreshAsync(
        Guid propertyCaseId,
        FreshnessEvaluationOutcome outcome,
        int matchCount,
        CancellationToken cancellationToken)
    {
        var observation = outcome.CurrentSuccessful
            ?? throw new InvalidOperationException("Fresh reuse requires a current successful observation.");
        var run = BuildRun(
            propertyCaseId,
            outcome.Identities,
            observation.Result,
            CollectionAcquisition.ReusedSharedObservation,
            observation,
            matchCount,
            null,
            outcome.Identities.SuccessNote);
        await _cases.UpsertCollectionRunAsync(run, cancellationToken);
        return run;
    }

    public async Task ApplyCoalescedFailureAsync(
        Guid propertyCaseId,
        FreshnessEvaluationOutcome outcome,
        SharedCollectionObservation failed,
        CancellationToken cancellationToken)
    {
        await _cases.UpsertCollectionRunAsync(
            BuildRun(
                propertyCaseId,
                outcome.Identities,
                CollectionState.Failed,
                CollectionAcquisition.ReusedSharedObservation,
                failed,
                0,
                "CollectionFailed",
                outcome.Identities.FailedNote),
            cancellationToken);
    }

    public async Task<SharedCollectionObservation> CommitSuccessAsync(
        Guid propertyCaseId,
        FreshnessEvaluationOutcome outcome,
        Guid parcelSpatialEntityId,
        CollectionState result,
        IReadOnlyList<EvidenceRecord> attributedEvidence,
        int matchCount,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var fingerprint = attributedEvidence.Count == 0
            ? CollectionResultFingerprint.Empty(outcome.Identities.SourceKey)
            : CollectionResultFingerprint.FromEvidenceHashes(attributedEvidence.Select(e => e.ContentHash.ToString()));
        var observation = new SharedCollectionObservation
        {
            Id = Guid.NewGuid(),
            SourceKey = outcome.Identities.SourceKey,
            SpatialEntityId = parcelSpatialEntityId,
            Result = result,
            CollectedAt = now,
            CollectorId = outcome.Identities.CollectorId,
            CollectorVersion = outcome.Identities.CollectorVersion,
            ParserId = outcome.Identities.ParserId,
            ParserVersion = outcome.Identities.ParserVersion,
            PolicyId = outcome.Decision.PolicyId,
            PolicyVersion = outcome.Decision.PolicyVersion,
            ResultFingerprint = fingerprint,
            CreatedAt = now
        };
        var committed = await _observations.InsertSuccessfulAsync(
            observation,
            attributedEvidence.Select(e => e.Id).ToArray(),
            cancellationToken);
        var wonInsert = committed.Id == observation.Id;
        var acquisition = wonInsert
            ? CollectionAcquisition.ExternalQuery
            : CollectionAcquisition.ReusedSharedObservation;
        var run = BuildRun(
            propertyCaseId,
            outcome.Identities,
            wonInsert ? result : committed.Result,
            acquisition,
            committed,
            wonInsert ? matchCount : committed.Result == CollectionState.MatchFound ? matchCount : 0,
            null,
            outcome.Identities.SuccessNote);
        await _cases.UpsertCollectionRunAsync(run, cancellationToken);
        return committed;
    }

    public async Task<SharedCollectionObservation> RecordFailedAsync(
        Guid propertyCaseId,
        FreshnessEvaluationOutcome outcome,
        Guid parcelSpatialEntityId,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var failed = new SharedCollectionObservation
        {
            Id = Guid.NewGuid(),
            SourceKey = outcome.Identities.SourceKey,
            SpatialEntityId = parcelSpatialEntityId,
            Result = CollectionState.Failed,
            CollectedAt = now,
            CollectorId = outcome.Identities.CollectorId,
            CollectorVersion = outcome.Identities.CollectorVersion,
            ParserId = outcome.Identities.ParserId,
            ParserVersion = outcome.Identities.ParserVersion,
            PolicyId = outcome.Decision.PolicyId,
            PolicyVersion = outcome.Decision.PolicyVersion,
            ErrorCode = "CollectionFailed",
            CreatedAt = now
        };
        await _observations.InsertFailedAttemptAsync(failed, cancellationToken);
        await _cases.UpsertCollectionRunAsync(
            BuildRun(
                propertyCaseId,
                outcome.Identities,
                CollectionState.Failed,
                CollectionAcquisition.ExternalQuery,
                failed,
                0,
                "CollectionFailed",
                outcome.Identities.FailedNote),
            cancellationToken);
        return failed;
    }

    public async Task SupersedeDroppedKnowledgeAsync(
        IReadOnlyList<Guid> previousEvidenceIds,
        IReadOnlyList<Guid> currentEvidenceIds,
        CancellationToken cancellationToken)
    {
        var dropped = previousEvidenceIds.Except(currentEvidenceIds).ToArray();
        if (dropped.Length == 0)
        {
            return;
        }

        var facts = await _writer.GetCurrentSharedFactsByEvidenceIdsAsync(dropped, cancellationToken);
        foreach (var fact in facts)
        {
            await _writer.SupersedeFactAsync(fact.Id, fact.Id, cancellationToken);
        }

        var relations = await _writer.GetCurrentRelationsByEvidenceIdsAsync(dropped, cancellationToken);
        foreach (var relation in relations)
        {
            await _writer.SupersedeRelationAsync(relation.Id, relation.Id, cancellationToken);
        }
    }

    private static CollectionRun BuildRun(
        Guid propertyCaseId,
        SharedSourceIdentities identities,
        CollectionState state,
        CollectionAcquisition acquisition,
        SharedCollectionObservation observation,
        int matchCount,
        string? errorCode,
        string note) =>
        new()
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = propertyCaseId,
            Kind = identities.Kind,
            State = state,
            RetrievedAt = observation.CollectedAt,
            SourceName = identities.SourceName,
            Note = note,
            MatchCount = matchCount,
            ErrorCode = errorCode,
            Acquisition = acquisition,
            SharedCollectionObservationId = observation.Id,
            CollectorId = identities.CollectorId,
            CollectorVersion = identities.CollectorVersion,
            ParserId = identities.ParserId,
            ParserVersion = identities.ParserVersion
        };
}
