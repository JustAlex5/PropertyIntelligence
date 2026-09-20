namespace PropertyIntelligence.Domain.Facts;

public sealed record OwnershipShare(int Numerator, int Denominator)
{
    public static OwnershipShare Create(int numerator, int denominator)
    {
        if (denominator <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(denominator), "Share denominator must be positive.");
        }

        if (numerator < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(numerator), "Share numerator cannot be negative.");
        }

        return new OwnershipShare(numerator, denominator);
    }
}

public sealed record ParcelIdentityPayload(string Block, string Parcel, string SubParcel)
{
    public string Schema => "ParcelIdentityPayload/v1";
}

public sealed record PropertyDescriptionPayload(string Text)
{
    public string Schema => "PropertyDescriptionPayload/v1";
}

public sealed record RegisteredOwnershipPayload(string OwnerDisplayName, OwnershipShare Share, string? PropertyDescription)
{
    public string Schema => "RegisteredOwnershipPayload/v1";
}

public sealed record RegisteredUnitCharacteristicsPayload(
    decimal? AreaSquareMeters,
    string? FloorDescription,
    string? UnitDescription,
    OwnershipShare? CommonPropertyShare)
{
    public string Schema => "RegisteredUnitCharacteristicsPayload/v1";
}

public sealed record RegisteredEncumbrancePayload(
    EncumbranceKind Kind,
    int? Rank,
    string? LegalBasis,
    string? Notes,
    string? Beneficiary = null,
    string? DeedReference = null,
    string? AmountText = null,
    string? RegistrationDateText = null)
{
    public string Schema => "RegisteredEncumbrancePayload/v2";
}

public sealed record EncumbranceAbsencePayload(EncumbranceKind Kind)
{
    public string Schema => "EncumbranceAbsenceInExtractPayload/v1";
}

public sealed record RegisteredEasementPayload(
    string? DeedReference,
    string? RegistrationDateText,
    string? Nature,
    string? EasementNature,
    string? Description,
    string? ReferencedLocationText)
{
    public string Schema => "RegisteredEasementPayload/v1";
}

public sealed record RegisteredRemarkPayload(
    string? DeedReference,
    string? RegistrationDateText,
    string? Nature,
    string? Beneficiary,
    string? Description)
{
    public string Schema => "RegisteredRemarkPayload/v1";
}

public sealed record PlanIdentityPayload(string MpId, string? PlanNumber, string? PlanName, string? MavatLocator)
{
    public string Schema => "PlanIdentityPayload/v1";
}

public sealed record PlanStatusPayload(
    string? StationDesc,
    string MappedStatus,
    DateTimeOffset? LastUpdateDate,
    DateTimeOffset? PublicationDate)
{
    public string Schema => "PlanStatusPayload/v1";
}

public sealed record ParcelGeometryPayload(int Srid, string WktHash, string DisclaimerCode)
{
    public string Schema => "ParcelGeometryPayload/v1";
    public const string NotLegalCadastralReconstruction = "NotLegalCadastralReconstruction";
}

public sealed record UrbanRenewalComplexIdentityPayload(
    string MithamId,
    string? Name,
    string? SettlementCode,
    string? Track,
    string? MavatLocator,
    string? GovmapLocator)
{
    public string Schema => "UrbanRenewalComplexIdentityPayload/v1";
}

public sealed record UrbanRenewalComplexStatusPayload(
    string? StatusText,
    bool? InExecution,
    DateTimeOffset? DeclarationDate,
    string? PermitCountText)
{
    public string Schema => "UrbanRenewalComplexStatusPayload/v1";
}

public sealed record UrbanRenewalComplexGeometryPayload(int Srid, string WktHash, string DisclaimerCode)
{
    public string Schema => "UrbanRenewalComplexGeometryPayload/v1";
    public const string NotLegalProjectBoundary = "NotLegalProjectBoundary";
}

public sealed record PermitApplicationIdentityPayload(
    string RequestNum,
    string? MunicipalBuildingCode,
    string? AddressesText,
    string? ApplicationTypeText,
    string? Tama38Flag)
{
    public string Schema => "PermitApplicationIdentityPayload/v1";
}

public sealed record PermitApplicationStatusPayload(
    string? RequestStage,
    string? BuildingStage,
    DateTimeOffset? OpenRequestAt)
{
    public string Schema => "PermitApplicationStatusPayload/v1";
}

public sealed record BuildingPermitIdentityPayload(
    string RequestNum,
    string PermissionNum,
    DateTimeOffset? IssuedAt,
    DateTimeOffset? ExpiresAt,
    string? AddressesText)
{
    public string Schema => "BuildingPermitIdentityPayload/v1";
}

public sealed record ConstructionStartObservedPayload(string RequestNum, DateTimeOffset StartedAt)
{
    public string Schema => "ConstructionStartObservedPayload/v1";
}
