namespace PropertyIntelligence.Domain.Spatial;

public sealed record CadastralParcelIdentity(string Gush, string GushSuffix, string Parcel)
{
    public static CadastralParcelIdentity Create(string gush, string? gushSuffix, string parcel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gush);
        ArgumentException.ThrowIfNullOrWhiteSpace(parcel);
        var suffix = string.IsNullOrWhiteSpace(gushSuffix) ? "0" : gushSuffix.Trim();
        return new CadastralParcelIdentity(gush.Trim(), suffix, parcel.Trim());
    }

    public string ParcelNaturalKey => SpatialEntity.ParcelKey(Gush, Parcel);
}

public sealed record CadastralParcelGeometry(int Srid, string Wkt, string GeometryType);

public sealed record CadastralParcelValidationResult(
    CadastralValidationStatus Status,
    CadastralParcelIdentity Identity,
    CadastralParcelGeometry? Geometry,
    string? LocalityCode,
    string? LocalityName,
    string? CadastralStatus,
    string ProviderName,
    string Locator,
    bool IsFixture,
    DateTimeOffset RetrievedAt,
    string? SourceRecordId,
    DateTimeOffset? SourceLastUpdatedAt,
    double? RegisteredAreaInformational,
    double? ShapeAreaDiagnostic,
    string DisclaimerCode,
    IReadOnlyList<string> Limitations)
{
    public bool IsValidated => Status == CadastralValidationStatus.Validated && Geometry is not null;

    public static CadastralParcelValidationResult Failed(
        CadastralValidationStatus status,
        CadastralParcelIdentity identity,
        string providerName,
        string locator,
        bool isFixture,
        DateTimeOffset retrievedAt,
        params string[] limitations) =>
        new(
            status,
            identity,
            null,
            null,
            null,
            null,
            providerName,
            locator,
            isFixture,
            retrievedAt,
            null,
            null,
            null,
            null,
            ParcelGeometryDisclaimer,
            limitations);

    public const string ParcelGeometryDisclaimer = "NotLegalCadastralReconstruction";
}
