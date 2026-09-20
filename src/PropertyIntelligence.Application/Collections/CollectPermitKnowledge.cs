using System.Security.Cryptography;
using System.Text;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Knowledge;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Application.Collections;

public sealed record CollectPermitsResult(
    Guid ParcelSpatialEntityId,
    string CollectionState,
    int ApplicationCount,
    int IssuedPermitCount,
    int ReusedEvidenceCount,
    int NewEvidenceCount,
    string Freshness,
    string ReasonCode,
    string Acquisition,
    bool ExternalCall,
    Guid? ObservationId,
    DateTimeOffset? CollectedAt);

public sealed class CollectPermitKnowledge
{
    public const string ParserId = "TelAvivIView2Layer772Parser";
    public const string ParserVersion = "1.0";

    private readonly ICaseAccessEvaluator _access;
    private readonly IPropertyCaseRepository _cases;
    private readonly ISpatialKnowledgeRepository _spatial;
    private readonly ISharedKnowledgeWriter _writer;
    private readonly IMunicipalPermitCollector _collector;
    private readonly ISpatialPredicate _predicate;
    private readonly IClock _clock;
    private readonly CollectorRuntimeOptions _options;
    private readonly PropertyKnowledgeCollectionGateway _gateway;
    private readonly ISharedCollectionObservationStore _observations;

    public CollectPermitKnowledge(
        ICaseAccessEvaluator access,
        IPropertyCaseRepository cases,
        ISpatialKnowledgeRepository spatial,
        ISharedKnowledgeWriter writer,
        IMunicipalPermitCollector collector,
        ISpatialPredicate predicate,
        IClock clock,
        CollectorRuntimeOptions options,
        PropertyKnowledgeCollectionGateway gateway,
        ISharedCollectionObservationStore observations)
    {
        _access = access;
        _cases = cases;
        _spatial = spatial;
        _writer = writer;
        _collector = collector;
        _predicate = predicate;
        _clock = clock;
        _options = options;
        _gateway = gateway;
        _observations = observations;
    }

    public async Task<CollectPermitsResult> ExecuteAsync(Guid propertyCaseId, CancellationToken cancellationToken)
    {
        await _access.RequireAsync(propertyCaseId, CaseAction.Collect, cancellationToken);
        if (_options.PermitSource.Equals("LiveTelAvivIView2", StringComparison.OrdinalIgnoreCase)
            && !_options.PersistLiveGovernmentPayloads)
        {
            throw new ConflictException(
                "LivePayloadPersistenceDisabled",
                "Live municipal permit persistence is disabled pending legal review.");
        }

        var parcelEntity = await CollectionPreconditions.RequireResolvedParcelAsync(
            _cases, _spatial, propertyCaseId, cancellationToken);
        var identities = Identities();
        var outcome = await _gateway.EvaluateAsync(identities, parcelEntity.Id, cancellationToken);
        if (outcome.Decision.State == KnowledgeFreshness.Fresh && outcome.CurrentSuccessful is not null)
        {
            var evidenceIds = await _observations.GetAttributedEvidenceIdsAsync(outcome.CurrentSuccessful.Id, cancellationToken);
            await _gateway.ReuseFreshAsync(propertyCaseId, outcome, evidenceIds.Count, cancellationToken);
            return ToResult(parcelEntity.Id, 0, 0, evidenceIds.Count, 0, outcome, CollectionAcquisition.ReusedSharedObservation, false, outcome.CurrentSuccessful);
        }

        await using var flight = await _gateway.BeginExternalFlightAsync(outcome.Identities, parcelEntity.Id, cancellationToken);
        outcome = flight.Outcome;
        if (flight.Disposition == CollectionFlightDisposition.ReuseSuccess && flight.Observation is not null)
        {
            var evidenceIds = await _observations.GetAttributedEvidenceIdsAsync(flight.Observation.Id, cancellationToken);
            await _gateway.ReuseFreshAsync(propertyCaseId, outcome, evidenceIds.Count, cancellationToken);
            return ToResult(parcelEntity.Id, 0, 0, evidenceIds.Count, 0, outcome, CollectionAcquisition.ReusedSharedObservation, false, flight.Observation);
        }

        if (flight.Disposition == CollectionFlightDisposition.CoalescedFailure && flight.Observation is not null)
        {
            await _gateway.ApplyCoalescedFailureAsync(propertyCaseId, outcome, flight.Observation, cancellationToken);
            throw new UnprocessableException("CollectionFailed", "Permit collection failed.");
        }

        using var leadCts = _gateway.CreateLeaderWorkCts();
        var workToken = leadCts.Token;
        try
        {
            var previousIds = outcome.CurrentSuccessful is null
                ? Array.Empty<Guid>()
                : await _observations.GetAttributedEvidenceIdsAsync(outcome.CurrentSuccessful.Id, CancellationToken.None);
            var (parcel, geometry) = await CollectionPreconditions.RequireResolvedParcelGeometryAsync(
                _cases, _spatial, propertyCaseId, workToken);
            var now = _clock.UtcNow;
            await _writer.UpdateGeometryAsync(parcel.Id, geometry.Wkt, geometry.Srid, CancellationToken.None);

            var drafts = await _collector.FindPermitsIntersectingAsync(geometry.Wkt, geometry.Srid, workToken);
            var reused = 0;
            var created = 0;
            var applications = 0;
            var issued = 0;
            var matches = 0;
            var attributed = new List<EvidenceRecord>();
            foreach (var draft in drafts)
            {
                if (draft.Srid != 2039 || !_predicate.Intersects(geometry.Wkt, draft.GeometryWkt, 2039))
                {
                    continue;
                }

                matches++;
                if (draft.HasIssuedPermit)
                {
                    issued++;
                }
                else
                {
                    applications++;
                }

                var persisted = await PersistPermitEvidenceAsync(parcel, draft, now, CancellationToken.None);
                attributed.Add(persisted.Evidence);
                await AddPermitEventsAsync(parcel.Id, persisted.Evidence, draft, CancellationToken.None);
                if (persisted.Created)
                {
                    created++;
                }
                else
                {
                    reused++;
                }
            }

            await _gateway.SupersedeDroppedKnowledgeAsync(previousIds, attributed.Select(e => e.Id).ToArray(), CancellationToken.None);

            var state = matches > 0 ? CollectionState.MatchFound : CollectionState.CollectedNoMatch;
            var observation = await _gateway.CommitSuccessAsync(
                propertyCaseId, outcome, parcel.Id, state, attributed, matches, CancellationToken.None);
            await flight.CompleteAsync(observation, CancellationToken.None);
            return ToResult(parcel.Id, applications, issued, reused, created, outcome, CollectionAcquisition.ExternalQuery, true, observation);
        }
        catch (Exception ex) when (ex is not ConflictException and not NotFoundException and not UnprocessableException)
        {
            var failed = await _gateway.RecordFailedAsync(propertyCaseId, outcome, parcelEntity.Id, CancellationToken.None);
            await flight.CompleteAsync(failed, CancellationToken.None);
            throw new UnprocessableException("CollectionFailed", "Permit collection failed.");
        }
    }

    private static SharedSourceIdentities Identities() =>
        new(
            KnowledgeSourceKey.TelAvivIView2Layer772,
            CollectionKind.Permits,
            KnowledgeSourceCatalog.TelAvivPermitCollectorId,
            KnowledgeSourceCatalog.DefaultSemanticVersion,
            ParserId,
            ParserVersion,
            "Tel Aviv IView2 layer 772",
            "Municipal GIS is for notice only. Spatial overlap is not an apartment-level permit.",
            "Permit GIS query failed. Absence of a permit is not determined.");

    private static CollectPermitsResult ToResult(
        Guid parcelId,
        int applications,
        int issued,
        int reused,
        int created,
        FreshnessEvaluationOutcome outcome,
        CollectionAcquisition acquisition,
        bool externalCall,
        SharedCollectionObservation observation) =>
        new(
            parcelId,
            observation.Result.ToString(),
            applications,
            issued,
            reused,
            created,
            outcome.Decision.State.ToString(),
            outcome.Decision.Reason.ToString(),
            acquisition.ToString(),
            externalCall,
            observation.Id,
            observation.CollectedAt);

    private async Task<(EvidenceRecord Evidence, bool Created)> PersistPermitEvidenceAsync(
        SpatialEntity parcel,
        MunicipalPermitDraft draft,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var hash = ContentHash.Sha256(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(draft.RawFeatureJson))));
        var existingEvidence = await _writer.FindEvidenceByHashAsync(hash.ToString(), cancellationToken);
        if (existingEvidence is not null)
        {
            return (existingEvidence, false);
        }

        var sourceId = Guid.NewGuid();
        var evidenceId = Guid.NewGuid();
        var source = new SourceRecord
        {
            Id = sourceId,
            SpatialEntityId = parcel.Id,
            Kind = SourceKind.Municipality,
            Channel = SourceChannel.OfficialApi,
            AuthorityClass = AuthorityClass.Municipality,
            Name = "Tel Aviv IView2 layer 772 building permits",
            Locator = new SourceLocator(draft.Locator),
            RetrievedAt = now
        };
        var evidence = new EvidenceRecord
        {
            Id = evidenceId,
            SpatialEntityId = parcel.Id,
            SourceId = sourceId,
            ContentType = EvidenceContentType.Json,
            ContentHash = hash,
            RawPayloadJson = draft.RawFeatureJson,
            ParserId = ParserId,
            ParserVersion = ParserVersion,
            RetrievedAt = now,
            Source = source
        };
        evidence = await _writer.AddSharedEvidenceAsync(source, evidence, cancellationToken);
        if (evidence.Id != evidenceId)
        {
            return (evidence, false);
        }

        var facts = new List<Fact>
        {
            Fact.Shared(
                parcel.Id,
                FactType.PermitApplicationIdentity,
                FactOrigin.OfficialRecord,
                VerificationStatus.AssertedFromOfficialRecord,
                FactPayloadSerializer.Serialize(new PermitApplicationIdentityPayload(
                    draft.RequestNum,
                    draft.MunicipalBuildingCode,
                    draft.AddressesText,
                    draft.ApplicationTypeText,
                    draft.Tama38Flag)),
                evidence.Id,
                now),
            Fact.Shared(
                parcel.Id,
                FactType.PermitApplicationStatus,
                FactOrigin.OfficialRecord,
                VerificationStatus.AssertedFromOfficialRecord,
                FactPayloadSerializer.Serialize(new PermitApplicationStatusPayload(
                    draft.RequestStage,
                    draft.BuildingStage,
                    draft.OpenRequestAt)),
                evidence.Id,
                now)
        };

        if (draft.HasIssuedPermit)
        {
            facts.Add(Fact.Shared(
                parcel.Id,
                FactType.BuildingPermitIdentity,
                FactOrigin.OfficialRecord,
                VerificationStatus.AssertedFromOfficialRecord,
                FactPayloadSerializer.Serialize(new BuildingPermitIdentityPayload(
                    draft.RequestNum,
                    draft.PermissionNum!,
                    draft.PermissionIssuedAt,
                    draft.PermissionExpiresAt,
                    draft.AddressesText)),
                evidence.Id,
                now));
        }

        if (draft.ConstructionStartedAt is not null)
        {
            facts.Add(Fact.Shared(
                parcel.Id,
                FactType.ConstructionStartObserved,
                FactOrigin.OfficialRecord,
                VerificationStatus.AssertedFromOfficialRecord,
                FactPayloadSerializer.Serialize(new ConstructionStartObservedPayload(
                    draft.RequestNum,
                    draft.ConstructionStartedAt.Value)),
                evidence.Id,
                now));
        }

        await _writer.AddSharedFactsAsync(facts, cancellationToken);
        return (evidence, true);
    }

    private async Task AddPermitEventsAsync(
        Guid parcelId,
        EvidenceRecord evidence,
        MunicipalPermitDraft draft,
        CancellationToken cancellationToken)
    {
        await AddEventIfMissing(parcelId, evidence.Id, ObservedMilestone.PermitApplicationRecorded,
            draft.OpenRequestAt ?? evidence.RetrievedAt, "Municipal permit application record observed", cancellationToken);
        if (draft.HasIssuedPermit)
        {
            await AddEventIfMissing(parcelId, evidence.Id, ObservedMilestone.BuildingPermitIssuedRecorded,
                draft.PermissionIssuedAt ?? evidence.RetrievedAt, "Issued building permit record observed", cancellationToken);
        }

        if (draft.ConstructionStartedAt is not null)
        {
            await AddEventIfMissing(parcelId, evidence.Id, ObservedMilestone.ConstructionStartDateRecorded,
                draft.ConstructionStartedAt.Value, "Construction start date observed on municipal permit record", cancellationToken);
        }
    }

    private async Task AddEventIfMissing(
        Guid entityId,
        Guid evidenceId,
        ObservedMilestone milestone,
        DateTimeOffset observedAt,
        string label,
        CancellationToken cancellationToken)
    {
        if (await _writer.FindObservedEventAsync(entityId, evidenceId, milestone, cancellationToken) is not null)
        {
            return;
        }

        await _writer.AddObservedEventAsync(
            new ObservedEvent
            {
                Id = Guid.NewGuid(),
                SpatialEntityId = entityId,
                EvidenceId = evidenceId,
                ObservedAt = observedAt,
                Milestone = milestone,
                Label = label
            },
            cancellationToken);
    }
}
