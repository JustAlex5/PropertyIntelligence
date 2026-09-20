using System.Security.Cryptography;
using System.Text;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Knowledge;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Application.Collections;

public sealed record CollectPlanningResult(
    Guid ParcelSpatialEntityId,
    int PlanCount,
    int ReusedEvidenceCount,
    int NewEvidenceCount,
    string CollectionState,
    string Freshness,
    string ReasonCode,
    string Acquisition,
    bool ExternalCall,
    Guid? ObservationId,
    DateTimeOffset? CollectedAt);

public sealed class CollectPlanningKnowledge
{
    public const string XplanParserId = "XplanLayer1Parser";
    public const string XplanParserVersion = "1.0";
    public const string ParcelGeometryParserId = "ParcelGeometryParser";

    private readonly ICaseAccessEvaluator _access;
    private readonly IPropertyCaseRepository _cases;
    private readonly ISpatialKnowledgeRepository _spatial;
    private readonly ISharedKnowledgeWriter _writer;
    private readonly IPlanningFeatureCollector _plans;
    private readonly ISpatialPredicate _predicate;
    private readonly IClock _clock;
    private readonly CollectorRuntimeOptions _options;
    private readonly PropertyKnowledgeCollectionGateway _gateway;
    private readonly ISharedCollectionObservationStore _observations;

    public CollectPlanningKnowledge(
        ICaseAccessEvaluator access,
        IPropertyCaseRepository cases,
        ISpatialKnowledgeRepository spatial,
        ISharedKnowledgeWriter writer,
        IPlanningFeatureCollector plans,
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
        _plans = plans;
        _predicate = predicate;
        _clock = clock;
        _options = options;
        _gateway = gateway;
        _observations = observations;
    }

    public async Task<CollectPlanningResult> ExecuteAsync(Guid propertyCaseId, CancellationToken cancellationToken)
    {
        await _access.RequireAsync(propertyCaseId, CaseAction.Collect, cancellationToken);
        if (_options.PlanningSource.Equals("LiveXplan", StringComparison.OrdinalIgnoreCase)
            && !_options.PersistLiveGovernmentPayloads)
        {
            throw new ConflictException(
                "LivePayloadPersistenceDisabled",
                "Live government payload persistence is disabled pending legal review.");
        }

        var parcelEntity = await CollectionPreconditions.RequireResolvedParcelAsync(
            _cases, _spatial, propertyCaseId, cancellationToken);
        var identities = PlanningIdentities();
        var outcome = await _gateway.EvaluateAsync(identities, parcelEntity.Id, cancellationToken);
        if (outcome.Decision.State == KnowledgeFreshness.Fresh && outcome.CurrentSuccessful is not null)
        {
            var run = await _gateway.ReuseFreshAsync(propertyCaseId, outcome, MatchCount(outcome.CurrentSuccessful), cancellationToken);
            var evidenceIds = await _observations.GetAttributedEvidenceIdsAsync(outcome.CurrentSuccessful.Id, cancellationToken);
            return ToResult(
                parcelEntity.Id,
                run.MatchCount,
                evidenceIds.Count,
                0,
                outcome,
                run.Acquisition!.Value,
                externalCall: false,
                outcome.CurrentSuccessful);
        }

        await using var flight = await _gateway.BeginExternalFlightAsync(outcome.Identities, parcelEntity.Id, cancellationToken);
        outcome = flight.Outcome;
        if (flight.Disposition == CollectionFlightDisposition.ReuseSuccess && flight.Observation is not null)
        {
            var run = await _gateway.ReuseFreshAsync(propertyCaseId, outcome, MatchCount(flight.Observation), cancellationToken);
            var evidenceIds = await _observations.GetAttributedEvidenceIdsAsync(flight.Observation.Id, cancellationToken);
            return ToResult(
                parcelEntity.Id,
                run.MatchCount,
                evidenceIds.Count,
                0,
                outcome,
                run.Acquisition!.Value,
                externalCall: false,
                flight.Observation);
        }

        if (flight.Disposition == CollectionFlightDisposition.CoalescedFailure && flight.Observation is not null)
        {
            await _gateway.ApplyCoalescedFailureAsync(propertyCaseId, outcome, flight.Observation, cancellationToken);
            throw new UnprocessableException("CollectionFailed", "Planning collection failed.");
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
            var attributed = new List<EvidenceRecord>();
            var geomEvidence = await PersistParcelGeometryAsync(parcel, geometry, now, CancellationToken.None);
            attributed.Add(geomEvidence);

            var features = await _plans.FindPlansIntersectingAsync(geometry.Wkt, geometry.Srid, workToken);
            var reused = 0;
            var created = 0;
            var matches = 0;
            var planEvidence = new List<EvidenceRecord>();
            foreach (var feature in features)
            {
                if (feature.Srid != 2039 || !_predicate.Intersects(geometry.Wkt, feature.GeometryWkt, 2039))
                {
                    continue;
                }

                matches++;
                var persisted = await PersistPlanEvidenceAsync(parcel, feature, now, CancellationToken.None);
                planEvidence.Add(persisted.Evidence);
                if (persisted.Created)
                {
                    created++;
                }
                else
                {
                    reused++;
                }
            }

            attributed.AddRange(planEvidence);
            await _gateway.SupersedeDroppedKnowledgeAsync(previousIds, attributed.Select(e => e.Id).ToArray(), CancellationToken.None);
            foreach (var item in planEvidence)
            {
                await EnsureIntersectAsync(parcel.Id, item, now, CancellationToken.None);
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
            throw new UnprocessableException("CollectionFailed", "Planning collection failed.");
        }
    }

    private static SharedSourceIdentities PlanningIdentities() =>
        new(
            KnowledgeSourceKey.XplanLayer1,
            CollectionKind.Planning,
            KnowledgeSourceCatalog.XplanCollectorId,
            KnowledgeSourceCatalog.DefaultSemanticVersion,
            XplanParserId,
            XplanParserVersion,
            "Planning Administration XPLAN layer 1",
            "Planning GIS overlay. Spatial overlap is not statutory applicability.",
            "Planning GIS query failed. Absence of a plan is not determined.");

    private static int MatchCount(SharedCollectionObservation observation) =>
        observation.Result == CollectionState.MatchFound ? 1 : 0;

    private static CollectPlanningResult ToResult(
        Guid parcelId,
        int planCount,
        int reused,
        int created,
        FreshnessEvaluationOutcome outcome,
        CollectionAcquisition acquisition,
        bool externalCall,
        SharedCollectionObservation observation) =>
        new(
            parcelId,
            planCount,
            reused,
            created,
            observation.Result.ToString(),
            outcome.Decision.State.ToString(),
            outcome.Decision.Reason.ToString(),
            acquisition.ToString(),
            externalCall,
            observation.Id,
            observation.CollectedAt);

    private async Task<EvidenceRecord> PersistParcelGeometryAsync(
        SpatialEntity parcel,
        ParcelGeometryResult geometry,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existing = await _writer.FindEvidenceByHashAsync(geometry.ContentHash.ToString(), cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var sourceId = Guid.NewGuid();
        var evidenceId = Guid.NewGuid();
        var source = new SourceRecord
        {
            Id = sourceId,
            SpatialEntityId = parcel.Id,
            Kind = SourceKind.Other,
            Channel = SourceChannel.OfficialApi,
            AuthorityClass = AuthorityClass.Government,
            Name = geometry.ProviderName,
            Locator = new SourceLocator(geometry.Locator),
            RetrievedAt = geometry.RetrievedAt
        };
        var evidence = new EvidenceRecord
        {
            Id = evidenceId,
            SpatialEntityId = parcel.Id,
            SourceId = sourceId,
            ContentType = EvidenceContentType.Json,
            ContentHash = geometry.ContentHash,
            RawPayloadJson = FactPayloadSerializer.Serialize(new
            {
                block = geometry.Block,
                parcel = geometry.Parcel,
                srid = geometry.Srid,
                wkt = geometry.Wkt,
                disclaimerCode = geometry.DisclaimerCode
            }),
            ParserId = ParcelGeometryParserId,
            ParserVersion = "1.0",
            RetrievedAt = now,
            Source = source
        };
        var createdId = evidence.Id;
        evidence = await _writer.AddSharedEvidenceAsync(source, evidence, cancellationToken);
        if (evidence.Id != createdId)
        {
            return evidence;
        }
        await _writer.AddSharedFactsAsync(
            [
                Fact.Shared(
                    parcel.Id,
                    FactType.ParcelGeometry,
                    FactOrigin.CollectorNormalized,
                    VerificationStatus.AssertedFromOfficialRecord,
                    FactPayloadSerializer.Serialize(new ParcelGeometryPayload(
                        geometry.Srid,
                        geometry.ContentHash.Hex,
                        geometry.DisclaimerCode)),
                    evidence.Id,
                    now)
            ],
            cancellationToken);
        return evidence;
    }

    private async Task<(EvidenceRecord Evidence, bool Created)> PersistPlanEvidenceAsync(
        SpatialEntity parcel,
        PlanningFeatureDraft feature,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var hash = ContentHash.Sha256(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(feature.RawFeatureJson))));
        var existingEvidence = await _writer.FindEvidenceByHashAsync(hash.ToString(), cancellationToken);
        var plan = await _writer.GetOrCreateEntityAsync(
            SpatialEntityKind.Plan,
            SpatialEntity.PlanKey(feature.MpId),
            feature.PlanNumber ?? feature.PlanName,
            now,
            cancellationToken);
        await _writer.UpdateGeometryAsync(plan.Id, feature.GeometryWkt, feature.Srid, cancellationToken);

        if (existingEvidence is not null)
        {
            _ = parcel;
            return (existingEvidence, false);
        }

        var sourceId = Guid.NewGuid();
        var evidenceId = Guid.NewGuid();
        var source = new SourceRecord
        {
            Id = sourceId,
            SpatialEntityId = plan.Id,
            Kind = SourceKind.PlanningAdministration,
            Channel = SourceChannel.OfficialApi,
            AuthorityClass = AuthorityClass.Government,
            Name = "Planning Administration XPLAN layer 1",
            Locator = new SourceLocator(feature.Locator),
            RetrievedAt = now
        };
        var evidence = new EvidenceRecord
        {
            Id = evidenceId,
            SpatialEntityId = plan.Id,
            SourceId = sourceId,
            ContentType = EvidenceContentType.Json,
            ContentHash = hash,
            RawPayloadJson = feature.RawFeatureJson,
            ParserId = XplanParserId,
            ParserVersion = XplanParserVersion,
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
                    plan.Id,
                    FactType.PlanIdentity,
                    FactOrigin.OfficialRecord,
                    VerificationStatus.AssertedFromOfficialRecord,
                    FactPayloadSerializer.Serialize(new PlanIdentityPayload(
                        feature.MpId,
                        feature.PlanNumber,
                        feature.PlanName,
                        feature.MavatLocator)),
                    evidence.Id,
                    now),
                Fact.Shared(
                    plan.Id,
                    FactType.PlanStatus,
                    FactOrigin.OfficialRecord,
                    VerificationStatus.AssertedFromOfficialRecord,
                    FactPayloadSerializer.Serialize(new PlanStatusPayload(
                        feature.StationDesc,
                        MapStation(feature.StationDesc),
                        feature.LastUpdateDate,
                        feature.PublicationDate)),
                    evidence.Id,
                    now)
            ],
            cancellationToken);
        return (evidence, true);
    }

    private async Task EnsureIntersectAsync(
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
        if (relations.Any(r => r.RelationType == SpatialRelationType.Intersects && r.ToEntityId == evidence.SpatialEntityId))
        {
            return;
        }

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

    private static string MapStation(string? stationDesc) =>
        stationDesc switch
        {
            "אישור" => "Approved",
            "הפקדה להתנגדויות/השגות" => "DepositedForObjections",
            "דיון בהתנגדויות ותיקונים" => "ObjectionsHearing",
            "בהליך אישור" => "InApprovalProcess",
            "בבדיקה תכנונית" => "PlanningReview",
            _ => "Unknown"
        };
}

public sealed class CollectorRuntimeOptions
{
    public string PlanningSource { get; set; } = "Fixture";
    public string UrbanRenewalSource { get; set; } = "Fixture";
    public string PermitSource { get; set; } = "Fixture";
    public string CadastreSource { get; set; } = CadastreSourceGuard.Unavailable;
    public string AddressResolutionSource { get; set; } = CadastreSourceGuard.Unavailable;
    public bool PersistLiveGovernmentPayloads { get; set; }
    public string XplanQueryUrl { get; set; } =
        "https://ags.iplan.gov.il/arcgisiplan/rest/services/PlanningPublic/Xplan/MapServer/1/query";
    public string TelAvivIView2QueryUrl { get; set; } =
        "https://gisn.tel-aviv.gov.il/arcgis/rest/services/IView2/MapServer/772/query";
    public string SoiWfsUrl { get; set; } =
        "https://open.govmap.gov.il/geoserver/opendata/wfs";
    public string SoiWfsTypeName { get; set; } = "opendata:Parcels_ITM";
    public int SoiWfsMaxFeatures { get; set; } = 5;
    public int MaxPages { get; set; } = 5;
}
