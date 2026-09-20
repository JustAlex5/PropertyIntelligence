using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Identity;

namespace PropertyIntelligence.Application.LandRegistry;

public enum ParsedSectionStatus
{
    Parsed,
    ParsedEmpty,
    Unsupported,
    NotParsed
}

public sealed record ParsedSection<T>(ParsedSectionStatus Status, T? Value, string? Reason)
{
    public static ParsedSection<T> Parsed(T value) => new(ParsedSectionStatus.Parsed, value, null);

    public static ParsedSection<T> Empty(string reason) => new(ParsedSectionStatus.ParsedEmpty, default, reason);

    public static ParsedSection<T> Unsupported(string reason) => new(ParsedSectionStatus.Unsupported, default, reason);

    public static ParsedSection<T> NotParsed(string reason) => new(ParsedSectionStatus.NotParsed, default, reason);

    public bool HasValue => Status == ParsedSectionStatus.Parsed && Value is not null;
}

public sealed record ParsedCadastralIdentity(string Gush, string Parcel, string SubParcel)
{
    public ParcelRef ToParcelRef() => ParcelRef.Create(Gush, Parcel, SubParcel);
}

public sealed record ParsedUnitCharacteristics(
    decimal? AreaSquareMeters,
    string? FloorDescription,
    string? UnitDescription,
    OwnershipShare? CommonPropertyShare);

public sealed record ParsedOwnerEntry(string? DisplayName, bool HasIdentityNumber, OwnershipShare? PropertyShare)
{
    public bool HasDisplayName => !string.IsNullOrWhiteSpace(DisplayName);
}

public sealed record ParsedOwnership(IReadOnlyList<ParsedOwnerEntry> Entries, OwnershipShare? Share, bool ShareIsEntirety);

public sealed record ParsedMortgageRecord(
    int? Rank,
    string? Beneficiary,
    string? RegistrationDateText,
    string? DeedReference,
    string? AmountText,
    string? Currency,
    string? Nature);

public sealed record ParsedEasementRecord(
    string? DeedReference,
    string? RegistrationDateText,
    string? Nature,
    string? EasementNature,
    string? Description,
    string? ReferencedLocationText);

public sealed record ParsedRemarkRecord(
    string? DeedReference,
    string? RegistrationDateText,
    string? Nature,
    string? Beneficiary,
    string? Description);

public sealed record ParsedLandRegistryDocumentMetadata(
    string? RegistryOffice,
    string? ExtractType,
    DateTimeOffset ExtractedAt,
    string ParserId,
    string ParserVersion);

public sealed record ParsedLandRegistryExtract(
    ParsedCadastralIdentity CadastralIdentity,
    ParsedSection<ParsedUnitCharacteristics> Unit,
    ParsedSection<ParsedOwnership> Ownership,
    ParsedSection<IReadOnlyList<ParsedMortgageRecord>> Mortgages,
    ParsedSection<object> Restrictions,
    ParsedSection<object> Orders,
    ParsedSection<IReadOnlyList<ParsedEasementRecord>> Easements,
    ParsedSection<IReadOnlyList<ParsedRemarkRecord>> Remarks,
    ParsedLandRegistryDocumentMetadata Metadata)
{
    public IReadOnlyDictionary<string, string> SectionCoverage => new Dictionary<string, string>
    {
        ["cadastralIdentity"] = ParsedSectionStatus.Parsed.ToString(),
        ["unit"] = Unit.Status.ToString(),
        ["ownership"] = Ownership.Status.ToString(),
        ["mortgages"] = Mortgages.Status.ToString(),
        ["restrictions"] = Restrictions.Status.ToString(),
        ["orders"] = Orders.Status.ToString(),
        ["easements"] = Easements.Status.ToString(),
        ["remarks"] = Remarks.Status.ToString()
    };
}
