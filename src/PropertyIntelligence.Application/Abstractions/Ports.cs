using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Cases;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Parties;
using PropertyIntelligence.Domain.Reports;
using PropertyIntelligence.Domain.Knowledge;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Application.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public interface IFixtureCatalog
{
    bool TryGet(string fixtureId, out FixtureContent fixture);
}

public sealed record FixtureContent(string FixtureId, string Locator, string Json);

public interface ILandRegistryParser
{
    string ParserId { get; }
    string ParserVersion { get; }
    ParsedLandRegistry Parse(string json);
}

public sealed record ParsedLandRegistry(
    ParcelRef Parcel,
    string Description,
    string OwnerDisplayName,
    OwnershipShare Share,
    IReadOnlyList<RegisteredEncumbrancePayload> Encumbrances,
    IReadOnlyList<EncumbranceKind> AbsentInExtract);

public interface IAddressResolver
{
    Task<AddressResolution> ResolveAsync(PropertyAddress address, CancellationToken cancellationToken);
}

public interface ICadastralParcelProvider
{
    Task<CadastralParcelValidationResult> ValidateAndGetParcelAsync(
        CadastralParcelIdentity identity,
        CancellationToken cancellationToken);
}

public sealed record AddressResolution(
    AddressResolutionStatus Status,
    IReadOnlyList<AddressParcelCandidate> Candidates);

public sealed record AddressParcelCandidate(string Block, string Parcel, string? Locator, string? RawProviderRef);

public interface IParcelGeometryProvider
{
    Task<ParcelGeometryResult?> GetParcelPolygonAsync(string block, string parcel, CancellationToken cancellationToken);
}

public sealed record ParcelGeometryResult(
    string Block,
    string Parcel,
    int Srid,
    string Wkt,
    string Locator,
    string ProviderName,
    string DisclaimerCode,
    DateTimeOffset RetrievedAt,
    ContentHash ContentHash);

public interface IPlanningFeatureCollector
{
    Task<IReadOnlyList<PlanningFeatureDraft>> FindPlansIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken);
}

public sealed record PlanningFeatureDraft(
    string MpId,
    string? PlanNumber,
    string? PlanName,
    string? StationDesc,
    string? MavatLocator,
    DateTimeOffset? LastUpdateDate,
    DateTimeOffset? PublicationDate,
    int Srid,
    string GeometryWkt,
    string RawFeatureJson,
    string Locator);

public interface IUrbanRenewalComplexProvider
{
    Task<IReadOnlyList<UrbanRenewalComplexDraft>> FindDeclaredComplexesIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken);
}

public sealed record UrbanRenewalComplexDraft(
    string MithamId,
    string? Name,
    string? SettlementCode,
    string? Track,
    string? StatusText,
    bool? InExecution,
    DateTimeOffset? DeclarationDate,
    string? PermitCountText,
    string? MavatLocator,
    string? GovmapLocator,
    int Srid,
    string GeometryWkt,
    string RawFeatureJson,
    string Locator);

public interface IMunicipalPermitCollector
{
    Task<IReadOnlyList<MunicipalPermitDraft>> FindPermitsIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken);
}

public sealed record MunicipalPermitDraft(
    string RequestNum,
    string? PermissionNum,
    DateTimeOffset? OpenRequestAt,
    DateTimeOffset? PermissionIssuedAt,
    DateTimeOffset? PermissionExpiresAt,
    string? RequestStage,
    string? BuildingStage,
    string? ApplicationTypeText,
    string? AddressesText,
    string? MunicipalBuildingCode,
    string? Tama38Flag,
    DateTimeOffset? ConstructionStartedAt,
    string? OccupationText,
    string? FinishedText,
    int Srid,
    string GeometryWkt,
    string RawFeatureJson,
    string Locator)
{
    public bool HasIssuedPermit => !string.IsNullOrWhiteSpace(PermissionNum);
}

public interface ISpatialPredicate
{
    bool Intersects(string geometryWktA, string geometryWktB, int srid);
}

public interface ISharedKnowledgeWriter
{
    Task<SpatialEntity> GetOrCreateEntityAsync(SpatialEntityKind kind, string naturalKey, string? displayName, DateTimeOffset createdAt, CancellationToken cancellationToken);
    Task UpdateGeometryAsync(Guid spatialEntityId, string wkt, int srid, CancellationToken cancellationToken);
    Task<EvidenceRecord?> FindEvidenceByHashAsync(string contentHash, CancellationToken cancellationToken);
    Task<EvidenceRecord> AddSharedEvidenceAsync(SourceRecord source, EvidenceRecord evidence, CancellationToken cancellationToken);
    Task AddSharedFactsAsync(IReadOnlyList<Fact> facts, CancellationToken cancellationToken);
    Task<SpatialEntityRelation> AddCurrentRelationAsync(SpatialEntityRelation relation, CancellationToken cancellationToken);
    Task<ObservedEvent?> FindObservedEventAsync(Guid spatialEntityId, Guid evidenceId, ObservedMilestone milestone, CancellationToken cancellationToken);
    Task AddObservedEventAsync(ObservedEvent observedEvent, CancellationToken cancellationToken);
    Task<IReadOnlyList<Fact>> GetCurrentSharedFactsAsync(Guid spatialEntityId, FactType type, CancellationToken cancellationToken);
    Task SupersedeFactAsync(Guid factId, Guid supersededByFactId, CancellationToken cancellationToken);
    Task SupersedeRelationAsync(Guid relationId, Guid supersededById, CancellationToken cancellationToken);
    Task<IReadOnlyList<Fact>> GetCurrentSharedFactsByEvidenceIdsAsync(IReadOnlyList<Guid> evidenceIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<SpatialEntityRelation>> GetCurrentRelationsByEvidenceIdsAsync(IReadOnlyList<Guid> evidenceIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<ObservedEvent>> GetObservedEventsByEvidenceIdsAsync(IReadOnlyList<Guid> evidenceIds, CancellationToken cancellationToken);
}

public interface ISharedCollectionObservationStore
{
    Task<SharedCollectionObservation?> GetCurrentSuccessfulAsync(
        KnowledgeSourceKey sourceKey,
        Guid spatialEntityId,
        CancellationToken cancellationToken);
    Task<SharedCollectionObservation?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Guid>> GetAttributedEvidenceIdsAsync(Guid observationId, CancellationToken cancellationToken);
    Task<SharedCollectionObservation> InsertSuccessfulAsync(
        SharedCollectionObservation observation,
        IReadOnlyList<Guid> evidenceIds,
        CancellationToken cancellationToken);
    Task<SharedCollectionObservation> InsertFailedAttemptAsync(
        SharedCollectionObservation observation,
        CancellationToken cancellationToken);
    Task UpsertFlightResultAsync(CollectionFlightResult result, CancellationToken cancellationToken);
    Task<CollectionFlightResult?> GetFlightResultAsync(string canonicalKey, CancellationToken cancellationToken);
}

public interface ISpatialKnowledgeRepository
{
    Task<PropertyIdentity?> GetPropertyByParcelRefAsync(string block, string parcel, string subParcel, CancellationToken cancellationToken);
    Task<PropertyIdentity> AddPropertyAsync(PropertyIdentity property, CancellationToken cancellationToken);
    Task SetCasePropertyAsync(Guid caseId, Guid propertyId, Guid resolvedParcelSpatialEntityId, CancellationToken cancellationToken);
    Task SetCaseResolvedParcelAsync(Guid caseId, Guid resolvedParcelSpatialEntityId, CancellationToken cancellationToken);
    Task<SpatialEntity?> GetEntityAsync(Guid id, CancellationToken cancellationToken);
    Task<SpatialEntity?> GetEntityByKeyAsync(SpatialEntityKind kind, string naturalKey, CancellationToken cancellationToken);
    Task<IReadOnlyList<SpatialEntity>> GetEntitiesAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken);
    Task<IReadOnlyList<SpatialEntityRelation>> GetCurrentRelationsFromAsync(Guid fromEntityId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Fact>> GetFactsByIdsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken);
    Task<IReadOnlyList<EvidenceRecord>> GetEvidenceByIdsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken);
    Task<(IReadOnlyList<Fact> Facts, IReadOnlyList<EvidenceRecord> Evidence, IReadOnlyList<SpatialEntity> Entities, IReadOnlyList<SpatialEntityRelation> Relations, IReadOnlyList<ObservedEvent> ObservedEvents)>
        GetReachableSharedKnowledgeAsync(Guid? subParcelEntityId, Guid? parcelEntityId, CancellationToken cancellationToken);
}

public interface IPropertyCaseRepository
{
    Task AddAsync(PropertyCaseIntake intake, CancellationToken cancellationToken);
    Task<PropertyCaseIntake?> GetIntakeAsync(Guid id, CancellationToken cancellationToken);
    Task UpdateParcelAndStatusAsync(Guid id, ParcelRef parcel, CaseStatus status, CancellationToken cancellationToken);
    Task UpdateStatusAsync(Guid id, CaseStatus status, CancellationToken cancellationToken);
    Task<int> CountEvidenceAsync(Guid caseId, CancellationToken cancellationToken);
    Task<int> CountFindingsAsync(Guid caseId, CancellationToken cancellationToken);
    Task<Guid?> LatestReportIdAsync(Guid caseId, CancellationToken cancellationToken);
    Task<bool> HasFixtureAsync(Guid caseId, string fixtureId, CancellationToken cancellationToken);
    Task<bool> HasPrivateEvidenceHashAsync(Guid caseId, string contentHash, CancellationToken cancellationToken);
    Task AddEvidenceAsync(SourceRecord source, EvidenceRecord evidence, CancellationToken cancellationToken);
    Task<IReadOnlyList<EvidenceRecord>> GetEvidenceAsync(Guid caseId, CancellationToken cancellationToken);
    Task AddFactsAsync(Guid caseId, IReadOnlyList<Fact> facts, CancellationToken cancellationToken);
    Task ReplaceFactsAsync(Guid caseId, IReadOnlyList<Fact> facts, CancellationToken cancellationToken);
    Task ReplaceFindingsAsync(Guid caseId, IReadOnlyList<Finding> findings, CancellationToken cancellationToken);
    Task<IReadOnlyList<Fact>> GetFactsAsync(Guid caseId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Finding>> GetFindingsAsync(Guid caseId, CancellationToken cancellationToken);
    Task AddReportAsync(Guid reportId, Guid caseId, DateTimeOffset generatedAt, string schemaVersion, string ruleSetVersion, string snapshotJson, CancellationToken cancellationToken);
    Task<StoredReport?> GetLatestReportAsync(Guid caseId, CancellationToken cancellationToken);
    Task<StoredReport?> GetReportAsync(Guid caseId, Guid reportId, CancellationToken cancellationToken);
    Task AddClaimAsync(Claim claim, CancellationToken cancellationToken);
    Task<IReadOnlyList<Claim>> GetClaimsAsync(Guid caseId, CancellationToken cancellationToken);
    Task ReplaceClaimAssessmentsAsync(Guid caseId, IReadOnlyList<ClaimAssessment> assessments, CancellationToken cancellationToken);
    Task<IReadOnlyList<ClaimAssessment>> GetClaimAssessmentsAsync(Guid caseId, CancellationToken cancellationToken);
    Task UpsertCollectionRunAsync(CollectionRun run, CancellationToken cancellationToken);
    Task<IReadOnlyList<CollectionRun>> GetCollectionRunsAsync(Guid caseId, CancellationToken cancellationToken);
}

public sealed record StoredReport(Guid Id, Guid PropertyCaseId, DateTimeOffset GeneratedAt, string SnapshotJson);
