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

public sealed record CollectUrbanRenewalResult(
    Guid ParcelSpatialEntityId,
    string CollectionState,
    int MatchCount,
    int ReusedEvidenceCount,
    int NewEvidenceCount,
    string Freshness,
    string ReasonCode,
    string Acquisition,
    bool ExternalCall,
    Guid? ObservationId,
    DateTimeOffset? CollectedAt);

public sealed class CollectUrbanRenewalKnowledge
{
    public const string ParserId = "MochDeclaredComplexParser";
    public const string ParserVersion = "1.0";

    private readonly ICaseAccessEvaluator _access;
    private readonly IPropertyCaseRepository _cases;
    private readonly ISpatialKnowledgeRepository _spatial;
    private readonly ISharedKnowledgeWriter _writer;
    private readonly IUrbanRenewalComplexProvider _provider;
    private readonly ISpatialPredicate _predicate;
    private readonly IClock _clock;
    private readonly CollectorRuntimeOptions _options;
    private readonly PropertyKnowledgeCollectionGateway _gateway;
    private readonly ISharedCollectionObservationStore _observations;

    public CollectUrbanRenewalKnowledge(
        ICaseAccessEvaluator access,
        IPropertyCaseRepository cases,
        ISpatialKnowledgeRepository spatial,
        ISharedKnowledgeWriter writer,
        IUrbanRenewalComplexProvider provider,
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
        _provider = provider;
        _predicate = predicate;
        _clock = clock;
        _options = options;
        _gateway = gateway;
        _observations = observations;
    }

    public async Task<CollectUrbanRenewalResult> ExecuteAsync(Guid propertyCaseId, CancellationToken cancellationToken)
    {
        await _access.RequireAsync(propertyCaseId, CaseAction.Collect, cancellationToken);
        if (_options.UrbanRenewalSource.Equals("LiveMoch", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConflictException(
                "LivePayloadPersistenceDisabled",
                "Live MOCH urban-renewal persistence is disabled pending legal review. Use fixtures.");
        }

        var parcelEntity = await CollectionPreconditions.RequireResolvedParcelAsync(
            _cases, _spatial, propertyCaseId, cancellationToken);
        var identities = Identities();
        var outcome = await _gateway.EvaluateAsync(identities, parcelEntity.Id, cancellationToken);
        if (outcome.Decision.State == KnowledgeFreshness.Fresh && outcome.CurrentSuccessful is not null)
        {
            var evidenceIds = await _observations.GetAttributedEvidenceIdsAsync(outcome.CurrentSuccessful.Id, cancellationToken);
            await _gateway.ReuseFreshAsync(
                propertyCaseId, outcome, evidenceIds.Count, cancellationToken);
            return ToResult(parcelEntity.Id, evidenceIds.Count, evidenceIds.Count, 0, outcome, CollectionAcquisition.ReusedSharedObservation, false, outcome.CurrentSuccessful);
        }

        await using var flight = await _gateway.BeginExternalFlightAsync(outcome.Identities, parcelEntity.Id, cancellationToken);
        outcome = flight.Outcome;
        if (flight.Disposition == CollectionFlightDisposition.ReuseSuccess && flight.Observation is not null)
        {
            var evidenceIds = await _observations.GetAttributedEvidenceIdsAsync(flight.Observation.Id, cancellationToken);
            await _gateway.ReuseFreshAsync(propertyCaseId, outcome, evidenceIds.Count, cancellationToken);
            return ToResult(parcelEntity.Id, evidenceIds.Count, evidenceIds.Count, 0, outcome, CollectionAcquisition.ReusedSharedObservation, false, flight.Observation);
        }

        if (flight.Disposition == CollectionFlightDisposition.CoalescedFailure && flight.Observation is not null)
        {
            await _gateway.ApplyCoalescedFailureAsync(propertyCaseId, outcome, flight.Observation, cancellationToken);
            throw new UnprocessableException("CollectionFailed", "Urban-renewal collection failed.");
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

            var drafts = await _provider.FindDeclaredComplexesIntersectingAsync(geometry.Wkt, geometry.Srid, workToken);
            var reused = 0;
            var created = 0;
            var matches = 0;
            var attributed = new List<EvidenceRecord>();
            foreach (var draft in drafts)
            {
                if (draft.Srid != 2039 || !_predicate.Intersects(geometry.Wkt, draft.GeometryWkt, 2039))
                {
                    continue;
                }

                matches++;
                var persisted = await PersistComplexEvidenceAsync(draft, now, CancellationToken.None);
                attributed.Add(persisted.Evidence);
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
            foreach (var item in attributed)
            {
                await EnsureIntersectAndEventAsync(parcel.Id, item, now, CancellationToken.None);
            }

            var state = matches > 0 ? CollectionState.MatchFound : CollectionState.CollectedNoMatch;
            var observation = await _gateway.CommitSuccessAsync(
                propertyCaseId, outcome, parcel.Id, state, attributed, matches, CancellationToken.None);
            await flight.CompleteAsync(observation, CancellationToken.None);
            return ToResult(parcel.Id, matches, reused, created, outcome, CollectionAcquisition.ExternalQuery, true, observation);
        }
        catch (Exception ex) when (ex is not ConflictException and not NotFoundException and not UnprocessableException)
        {
            var failed = await _gateway.RecordFailedAsync(propertyCaseId, outcome, parcelEntity.Id, CancellationToken.None);
            await flight.CompleteAsync(failed, CancellationToken.None);
            throw new UnprocessableException("CollectionFailed", "Urban-renewal collection failed.");
        }
    }

    private static SharedSourceIdentities Identities() =>
        new(
            KnowledgeSourceKey.MochDeclaredComplexes,
            CollectionKind.UrbanRenewal,
            KnowledgeSourceCatalog.MochCollectorId,
            KnowledgeSourceCatalog.DefaultSemanticVersion,
            ParserId,
            ParserVersion,
            "MOCH urban_renewal declared complexes",
            "Declared-complex GIS overlay. Spatial overlap is not unit participation.",
            "Declared-complex query failed. Absence of a complex is not determined.");

    private static CollectUrbanRenewalResult ToResult(
        Guid parcelId,
        int matches,
        int reused,
        int created,
        FreshnessEvaluationOutcome outcome,
        CollectionAcquisition acquisition,
        bool externalCall,
        SharedCollectionObservation observation) =>
        new(
            parcelId,
            observation.Result.ToString(),
            matches,
            reused,
            created,
            outcome.Decision.State.ToString(),
            outcome.Decision.Reason.ToString(),
            acquisition.ToString(),
            externalCall,
            observation.Id,
            observation.CollectedAt);

    private async Task<(EvidenceRecord Evidence, bool Created)> PersistComplexEvidenceAsync(
        UrbanRenewalComplexDraft draft,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var hash = ContentHash.Sha256(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(draft.RawFeatureJson))));
        var existingEvidence = await _writer.FindEvidenceByHashAsync(hash.ToString(), cancellationToken);
        var project = await _writer.GetOrCreateEntityAsync(
            SpatialEntityKind.UrbanRenewalProject,
            SpatialEntity.UrbanRenewalProjectKey(draft.MithamId),
            draft.Name,
            now,
            cancellationToken);
        await _writer.UpdateGeometryAsync(project.Id, draft.GeometryWkt, draft.Srid, cancellationToken);

        if (existingEvidence is not null)
        {
            return (existingEvidence, false);
        }

        var sourceId = Guid.NewGuid();
        var evidenceId = Guid.NewGuid();
        var source = new SourceRecord
        {
            Id = sourceId,
            SpatialEntityId = project.Id,
            Kind = SourceKind.UrbanRenewalAuthority,
            Channel = SourceChannel.OfficialApi,
            AuthorityClass = AuthorityClass.Government,
            Name = "MOCH declared Pinui-Binui complexes",
            Locator = new SourceLocator(draft.Locator),
            RetrievedAt = now
        };
        var evidence = new EvidenceRecord
        {
            Id = evidenceId,
            SpatialEntityId = project.Id,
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
        await _writer.AddSharedFactsAsync(
            [
                Fact.Shared(
                    project.Id,
                    FactType.UrbanRenewalComplexIdentity,
                    FactOrigin.OfficialRecord,
                    VerificationStatus.AssertedFromOfficialRecord,
                    FactPayloadSerializer.Serialize(new UrbanRenewalComplexIdentityPayload(
                        draft.MithamId,
                        draft.Name,
                        draft.SettlementCode,
                        draft.Track,
                        draft.MavatLocator,
                        draft.GovmapLocator)),
                    evidence.Id,
                    now),
                Fact.Shared(
                    project.Id,
                    FactType.UrbanRenewalComplexStatus,
                    FactOrigin.OfficialRecord,
                    VerificationStatus.AssertedFromOfficialRecord,
                    FactPayloadSerializer.Serialize(new UrbanRenewalComplexStatusPayload(
                        draft.StatusText,
                        draft.InExecution,
                        draft.DeclarationDate,
                        draft.PermitCountText)),
                    evidence.Id,
                    now),
                Fact.Shared(
                    project.Id,
                    FactType.UrbanRenewalComplexGeometry,
                    FactOrigin.CollectorNormalized,
                    VerificationStatus.AssertedFromOfficialRecord,
                    FactPayloadSerializer.Serialize(new UrbanRenewalComplexGeometryPayload(
                        draft.Srid,
                        hash.Hex,
                        UrbanRenewalComplexGeometryPayload.NotLegalProjectBoundary)),
                    evidence.Id,
                    now)
            ],
            cancellationToken);
        return (evidence, true);
    }

    private async Task EnsureIntersectAndEventAsync(
        Guid parcelId,
        EvidenceRecord evidence,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (evidence.SpatialEntityId is null)
        {
            return;
        }

        var relations = await _spatial.GetCurrentRelationsFromAsync(parcelId, cancellationToken);
        if (!relations.Any(r => r.RelationType == SpatialRelationType.Intersects && r.ToEntityId == evidence.SpatialEntityId))
        {
            await _writer.AddCurrentRelationAsync(
                new SpatialEntityRelation
                {
                    Id = Guid.NewGuid(),
                    FromEntityId = parcelId,
                    ToEntityId = evidence.SpatialEntityId.Value,
                    RelationType = SpatialRelationType.Intersects,
                    Method = SpatialRelationMethod.SpatialPredicate,
                    SpatialPredicate = SpatialPredicates.StIntersects,
                    EvidenceId = evidence.Id,
                    AssertedAt = now
                },
                cancellationToken);
        }

        if (await _writer.FindObservedEventAsync(
                evidence.SpatialEntityId.Value, evidence.Id, ObservedMilestone.DeclaredComplexRecorded, cancellationToken) is null)
        {
            await _writer.AddObservedEventAsync(
                new ObservedEvent
                {
                    Id = Guid.NewGuid(),
                    SpatialEntityId = evidence.SpatialEntityId.Value,
                    EvidenceId = evidence.Id,
                    ObservedAt = evidence.RetrievedAt,
                    Milestone = ObservedMilestone.DeclaredComplexRecorded,
                    Label = "MOCH declared-complex record observed"
                },
                cancellationToken);
        }
    }
}
