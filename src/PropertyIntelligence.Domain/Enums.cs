namespace PropertyIntelligence.Domain;

public enum CaseStatus
{
    Open,
    Analyzed
}

public enum PartyRole
{
    Seller
}

public enum PartyKind
{
    Person,
    Company
}

public enum SourceKind
{
    LandRegistry,
    PlanningAdministration,
    Municipality,
    UrbanRenewalAuthority,
    SurveyOfIsrael,
    TaxAuthority,
    Professional,
    CompanyOrDeveloper,
    News,
    OpenWeb,
    Other
}

public enum SourceChannel
{
    OfficialApi,
    UserProvided,
    OpenWebFetch,
    ManualEntry
}

public enum AuthorityClass
{
    OfficialRegistry,
    Government,
    Municipality,
    Professional,
    FirstParty,
    Informal,
    Unknown
}

public enum EvidenceContentType
{
    Json,
    Pdf,
    Html,
    Text,
    Other
}

public enum FactType
{
    ParcelIdentity,
    PropertyDescription,
    RegisteredOwnership,
    RegisteredUnitCharacteristics,
    RegisteredEncumbrance,
    RegisteredEasement,
    RegisteredRemark,
    EncumbranceAbsenceInExtract,
    PlanIdentity,
    PlanStatus,
    ParcelGeometry,
    UrbanRenewalComplexIdentity,
    UrbanRenewalComplexStatus,
    UrbanRenewalComplexGeometry,
    PermitApplicationIdentity,
    PermitApplicationStatus,
    BuildingPermitIdentity,
    ConstructionStartObserved
}

public enum FactOrigin
{
    OfficialRecord,
    UserSupplied,
    CollectorNormalized,
    ExtractedCandidate
}

public enum VerificationStatus
{
    AssertedFromOfficialRecord,
    Unverified,
    Corroborated,
    Contradicted,
    InsufficientEvidence,
    Superseded
}

public enum EncumbranceKind
{
    Mortgage,
    CautionNote,
    Attachment,
    CourtOrder,
    Restriction
}

public enum FactEvidenceRole
{
    Primary,
    Supporting
}

public enum FindingSeverity
{
    Info,
    ReviewRequired
}

public enum FindingCode
{
    SellerMatchesRegisteredOwner,
    SellerDoesNotMatchRegisteredOwner,
    RegisteredMortgageFound,
    CautionNoteFound,
    IntersectingPlanFound,
    ActivePlanningProcedureFound,
    AddressResolvedToMultipleParcels,
    XplanCoverageLimitedToOnlinePlans,
    OfficiallyDeclaredUrbanRenewalComplexSpatiallyOverlapsParcel,
    PermitApplicationSpatiallyOverlapsParcel,
    IssuedBuildingPermitSpatiallyOverlapsParcel,
    ConstructionStartDateObserved,
    Tama38FlagOnMunicipalPermit,
    SellerPinuiBinuiClaimPartiallySupported,
    SellerPinuiBinuiClaimNotSupportedByCollectedEvidence,
    SellerPermitTimingClaimUnableToVerify,
    SellerSigningClaimUnableToVerify,
    UrbanRenewalPermitCoverageLimitation
}

public enum SpatialEntityKind
{
    SubParcel,
    Building,
    Parcel,
    PlanningArea,
    UrbanRenewalProject,
    Plan
}

public enum SpatialRelationType
{
    Contains,
    Within,
    Intersects,
    IncludedIn,
    Covers
}

public enum SpatialRelationMethod
{
    CadastralHierarchy,
    SpatialPredicate,
    OfficialAttribute
}

public enum AddressResolutionStatus
{
    Unique,
    Ambiguous,
    NotFound,
    Unavailable
}

public enum CadastralValidationStatus
{
    Validated,
    NotFound,
    Ambiguous,
    InvalidGeometry,
    SourceUnavailable
}

public enum ClaimType
{
    UrbanRenewalClaim,
    PinuiBinuiUnderway,
    ProjectAlreadyApproved,
    DeveloperReceivedApproval,
    PermitExpectedSoon,
    ConstructionStartingSoon,
    AllOwnersSigned,
    Other
}

public enum ClaimAssertedBy
{
    Seller,
    Broker,
    Developer,
    MarketingSite,
    User,
    AiExtraction
}

public enum ClaimAssessmentStatus
{
    PartiallySupported,
    NotSupportedByCollectedEvidence,
    UnableToVerify
}

public enum CollectionKind
{
    Planning,
    UrbanRenewal,
    Permits
}

public enum CollectionAcquisition
{
    ExternalQuery,
    ReusedSharedObservation
}

public enum KnowledgeSourceKey
{
    XplanLayer1,
    MochDeclaredComplexes,
    TelAvivIView2Layer772
}

public enum KnowledgeFreshness
{
    Missing,
    Fresh,
    Stale
}

public enum KnowledgeFreshnessReason
{
    NoObservation,
    SuccessfulResultWithinMaxAge,
    SuccessfulResultExpired,
    CollectorVersionChanged,
    ParserVersionChanged,
    PreviousFailed,
    PersistDisabled,
    MissingPolicy
}

public enum CollectionState
{
    NotCollected,
    CollectedNoMatch,
    MatchFound,
    Failed
}

public enum ObservedMilestone
{
    DeclaredComplexRecorded,
    PermitApplicationRecorded,
    BuildingPermitIssuedRecorded,
    ConstructionStartDateRecorded
}

public enum UsageType
{
    Individual,
    Professional
}

public enum ReportType
{
    SpecificUnitDueDiligence = 0,
    Discovery = 1
}

public enum ProfessionalType
{
    Lawyer,
    Appraiser,
    Developer,
    RealEstateProfessional,
    Other
}

public enum AccountStatus
{
    Active,
    Disabled
}

public enum OrganizationRole
{
    Owner,
    Admin,
    Member
}

public enum CaseAccessState
{
    Active,
    Archived,
    LegacyUnauthenticated
}

public enum CaseOwnerKind
{
    None,
    Account,
    Organization
}

public enum CaseAccessGrantRole
{
    Collaborator,
    Viewer
}

public enum CaseAction
{
    Read,
    Modify,
    Collect,
    Analyze,
    GenerateReport,
    ManageAccess
}

public enum SecurityAuditAction
{
    OrganizationCreated,
    OrganizationMemberAdded,
    OrganizationMemberRemoved,
    OrganizationInvitationCreated,
    OrganizationInvitationRevoked,
    CaseCreated,
    CaseAccessGranted,
    CaseAccessRevoked,
    ReportGenerated,
    OrganizationBrandingUpdated,
    OrganizationLogoUploaded,
    ReportPdfGenerated,
    LandRegistryExtractUploaded
}

public enum AssetCustodyKind
{
    Organization,
    PropertyCase
}

public enum AssetPurpose
{
    Logo,
    ReportPdf,
    LandRegistryExtract
}
