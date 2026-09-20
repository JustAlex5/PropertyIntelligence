using PropertyIntelligence.Domain;

namespace PropertyIntelligence.Infrastructure.Persistence.Entities;

public sealed class PropertyCaseEntity
{
    public Guid Id { get; set; }
    public string Status { get; set; } = CaseStatus.Open.ToString();
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? PropertyId { get; set; }
    public Guid? ResolvedParcelSpatialEntityId { get; set; }
    public string AccessState { get; set; } = CaseAccessState.LegacyUnauthenticated.ToString();
    public Guid? OwnerAccountId { get; set; }
    public Guid? OwnerOrganizationId { get; set; }
    public Guid? CreatedByAccountId { get; set; }
    public PropertyAddressEntity Address { get; set; } = null!;
    public ParcelEntity? Parcel { get; set; }
    public List<PartyEntity> Parties { get; set; } = [];
    public List<SourceEntity> Sources { get; set; } = [];
    public List<EvidenceEntity> Evidence { get; set; } = [];
    public List<FactEntity> Facts { get; set; } = [];
    public List<FindingEntity> Findings { get; set; } = [];
    public List<ReportEntity> Reports { get; set; } = [];
    public List<ClaimEntity> Claims { get; set; } = [];
    public List<ClaimAssessmentEntity> ClaimAssessments { get; set; } = [];
    public List<CollectionRunEntity> CollectionRuns { get; set; } = [];
}

public sealed class PropertyAddressEntity
{
    public Guid PropertyCaseId { get; set; }
    public string City { get; set; } = "";
    public string Street { get; set; } = "";
    public string HouseNumber { get; set; } = "";
    public string Country { get; set; } = "IL";
    public string? Raw { get; set; }
}

public sealed class ParcelEntity
{
    public Guid PropertyCaseId { get; set; }
    public string Block { get; set; } = "";
    public string Parcel { get; set; } = "";
    public string SubParcel { get; set; } = "";
}

public sealed class PartyEntity
{
    public Guid Id { get; set; }
    public Guid PropertyCaseId { get; set; }
    public string Role { get; set; } = "";
    public string Kind { get; set; } = "";
    public string DisplayName { get; set; } = "";
}

public sealed class SourceEntity
{
    public Guid Id { get; set; }
    public Guid? PropertyCaseId { get; set; }
    public Guid? SpatialEntityId { get; set; }
    public string Kind { get; set; } = "";
    public string Channel { get; set; } = "";
    public string AuthorityClass { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Locator { get; set; }
    public DateTimeOffset RetrievedAt { get; set; }
    public List<EvidenceEntity> Evidence { get; set; } = [];
}

public sealed class EvidenceEntity
{
    public Guid Id { get; set; }
    public Guid? PropertyCaseId { get; set; }
    public Guid? SpatialEntityId { get; set; }
    public Guid SourceId { get; set; }
    public string ContentType { get; set; } = "";
    public string ContentHash { get; set; } = "";
    public string RawPayload { get; set; } = "{}";
    public string? ParserId { get; set; }
    public string? ParserVersion { get; set; }
    public DateTimeOffset RetrievedAt { get; set; }
    public SourceEntity Source { get; set; } = null!;
}

public sealed class FactEntity
{
    public Guid Id { get; set; }
    public Guid? PropertyCaseId { get; set; }
    public Guid? SpatialEntityId { get; set; }
    public string FactType { get; set; } = "";
    public string Origin { get; set; } = "";
    public string VerificationStatus { get; set; } = "";
    public string Payload { get; set; } = "{}";
    public Guid? SupersededByFactId { get; set; }
    public DateTimeOffset AssertedAt { get; set; }
    public List<FactEvidenceEntity> EvidenceLinks { get; set; } = [];
}

public sealed class FactEvidenceEntity
{
    public Guid FactId { get; set; }
    public Guid EvidenceId { get; set; }
    public string Role { get; set; } = "";
}

public sealed class FindingEntity
{
    public Guid Id { get; set; }
    public Guid PropertyCaseId { get; set; }
    public string Code { get; set; } = "";
    public string Severity { get; set; } = "";
    public string RuleId { get; set; } = "";
    public string RuleVersion { get; set; } = "";
    public string ExplanationCode { get; set; } = "";
    public string ExplanationParams { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
    public List<FindingFactEntity> Facts { get; set; } = [];
    public List<FindingEvidenceEntity> Evidence { get; set; } = [];
    public List<FindingClaimEntity> Claims { get; set; } = [];
}

public sealed class FindingFactEntity
{
    public Guid FindingId { get; set; }
    public Guid FactId { get; set; }
}

public sealed class FindingEvidenceEntity
{
    public Guid FindingId { get; set; }
    public Guid EvidenceId { get; set; }
}

public sealed class ReportEntity
{
    public Guid Id { get; set; }
    public Guid PropertyCaseId { get; set; }
    public string SchemaVersion { get; set; } = "";
    public string RuleSetVersion { get; set; } = "";
    public string Snapshot { get; set; } = "{}";
    public DateTimeOffset GeneratedAt { get; set; }
}

public sealed class SpatialEntityRow
{
    public Guid Id { get; set; }
    public string Kind { get; set; } = "";
    public string NaturalKey { get; set; } = "";
    public string? DisplayName { get; set; }
    public NetTopologySuite.Geometries.Geometry? Geom { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class SpatialEntityRelationRow
{
    public Guid Id { get; set; }
    public Guid FromEntityId { get; set; }
    public Guid ToEntityId { get; set; }
    public string RelationType { get; set; } = "";
    public string Method { get; set; } = "";
    public string? SpatialPredicate { get; set; }
    public Guid EvidenceId { get; set; }
    public DateTimeOffset AssertedAt { get; set; }
    public Guid? SupersededById { get; set; }
    public SpatialEntityRow FromEntity { get; set; } = null!;
    public SpatialEntityRow ToEntity { get; set; } = null!;
}

public sealed class SharedPropertyRow
{
    public Guid Id { get; set; }
    public Guid SpatialEntityId { get; set; }
    public string Block { get; set; } = "";
    public string Parcel { get; set; } = "";
    public string SubParcel { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ClaimEntity
{
    public Guid Id { get; set; }
    public Guid PropertyCaseId { get; set; }
    public string ClaimType { get; set; } = "";
    public string Statement { get; set; } = "";
    public string? SubjectHint { get; set; }
    public string AssertedBy { get; set; } = "";
    public DateTimeOffset RecordedAt { get; set; }
    public Guid? SourceEvidenceId { get; set; }
    public string StructuredParameters { get; set; } = "{}";
}

public sealed class ClaimAssessmentEntity
{
    public Guid Id { get; set; }
    public Guid PropertyCaseId { get; set; }
    public Guid ClaimId { get; set; }
    public string Status { get; set; } = "";
    public string RuleId { get; set; } = "";
    public string RuleVersion { get; set; } = "";
    public string ExplanationCode { get; set; } = "";
    public string ExplanationParams { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
    public List<ClaimAssessmentFactEntity> Facts { get; set; } = [];
    public List<ClaimAssessmentEvidenceEntity> Evidence { get; set; } = [];
}

public sealed class ClaimAssessmentFactEntity
{
    public Guid AssessmentId { get; set; }
    public Guid FactId { get; set; }
}

public sealed class ClaimAssessmentEvidenceEntity
{
    public Guid AssessmentId { get; set; }
    public Guid EvidenceId { get; set; }
}

public sealed class FindingClaimEntity
{
    public Guid FindingId { get; set; }
    public Guid ClaimId { get; set; }
}

public sealed class CollectionRunEntity
{
    public Guid Id { get; set; }
    public Guid PropertyCaseId { get; set; }
    public string Kind { get; set; } = "";
    public string State { get; set; } = "";
    public DateTimeOffset RetrievedAt { get; set; }
    public string SourceName { get; set; } = "";
    public string? Note { get; set; }
    public int MatchCount { get; set; }
    public string? ErrorCode { get; set; }
    public string? Acquisition { get; set; }
    public Guid? SharedCollectionObservationId { get; set; }
    public string? CollectorId { get; set; }
    public string? CollectorVersion { get; set; }
    public string? ParserId { get; set; }
    public string? ParserVersion { get; set; }
}

public sealed class SharedCollectionObservationRow
{
    public Guid Id { get; set; }
    public string SourceKey { get; set; } = "";
    public Guid SpatialEntityId { get; set; }
    public string Result { get; set; } = "";
    public DateTimeOffset CollectedAt { get; set; }
    public string CollectorId { get; set; } = "";
    public string CollectorVersion { get; set; } = "";
    public string ParserId { get; set; } = "";
    public string ParserVersion { get; set; } = "";
    public string PolicyId { get; set; } = "";
    public string PolicyVersion { get; set; } = "";
    public string? ResultFingerprint { get; set; }
    public string? ErrorCode { get; set; }
    public Guid? SupersededById { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<SharedCollectionObservationEvidenceRow> Evidence { get; set; } = [];
}

public sealed class SharedCollectionObservationEvidenceRow
{
    public Guid ObservationId { get; set; }
    public Guid EvidenceId { get; set; }
}

public sealed class CollectionFlightResultRow
{
    public string CanonicalKey { get; set; } = "";
    public string Outcome { get; set; } = "";
    public Guid ObservationId { get; set; }
    public DateTimeOffset CompletedAt { get; set; }
}

public sealed class ObservedEventRow
{
    public Guid Id { get; set; }
    public Guid SpatialEntityId { get; set; }
    public Guid EvidenceId { get; set; }
    public DateTimeOffset ObservedAt { get; set; }
    public string Milestone { get; set; } = "";
    public string Label { get; set; } = "";
}

public sealed class AccountEntity
{
    public Guid Id { get; set; }
    public string ExternalIdentityProvider { get; set; } = "";
    public string ExternalIdentityId { get; set; } = "";
    public string Status { get; set; } = AccountStatus.Active.ToString();
    public string PreferredUsageType { get; set; } = UsageType.Individual.ToString();
    public string? ProfessionalType { get; set; }
    public DateTimeOffset? OnboardingCompletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class OrganizationEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public Guid CreatedByAccountId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class OrganizationMemberEntity
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid AccountId { get; set; }
    public string Role { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class OrganizationInvitationEntity
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public string EmailNormalized { get; set; } = "";
    public string Role { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public Guid InvitedByAccountId { get; set; }
    public Guid? AcceptedByAccountId { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class CaseAccessEntity
{
    public Guid Id { get; set; }
    public Guid PropertyCaseId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? OrganizationId { get; set; }
    public string Role { get; set; } = "";
    public Guid GrantedByAccountId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class SecurityAuditEventEntity
{
    public Guid Id { get; set; }
    public DateTimeOffset At { get; set; }
    public Guid? ActorAccountId { get; set; }
    public string Action { get; set; } = "";
    public Guid? PropertyCaseId { get; set; }
    public Guid? OrganizationId { get; set; }
    public Guid? TargetAccountId { get; set; }
    public string? CorrelationId { get; set; }
}

public sealed class OrganizationBrandingEntity
{
    public Guid OrganizationId { get; set; }
    public string DisplayName { get; set; } = "";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? FooterText { get; set; }
    public string? ProfessionalRegistrationText { get; set; }
    public Guid? LogoAssetId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class OrganizationBrandingRevisionEntity
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public string DisplayName { get; set; } = "";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? FooterText { get; set; }
    public string? ProfessionalRegistrationText { get; set; }
    public Guid? LogoAssetId { get; set; }
    public string ContentHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AssetEntity
{
    public Guid Id { get; set; }
    public string StorageKey { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long ByteSize { get; set; }
    public string ContentHash { get; set; } = "";
    public string OriginalFileName { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByAccountId { get; set; }
    public string CustodyKind { get; set; } = "";
    public Guid? OrganizationId { get; set; }
    public Guid? PropertyCaseId { get; set; }
    public string Purpose { get; set; } = "";
}

public sealed class ReportPdfEntity
{
    public Guid Id { get; set; }
    public Guid ReportId { get; set; }
    public Guid PropertyCaseId { get; set; }
    public Guid? BrandingRevisionId { get; set; }
    public Guid AssetId { get; set; }
    public string RendererId { get; set; } = "";
    public string RendererVersion { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByAccountId { get; set; }
}
