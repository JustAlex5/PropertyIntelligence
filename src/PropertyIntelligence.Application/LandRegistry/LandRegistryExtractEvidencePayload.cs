namespace PropertyIntelligence.Application.LandRegistry;

public sealed record LandRegistryExtractEvidencePayload(
    Guid AssetId,
    string OriginalFileName,
    string ContentType,
    long ByteSize,
    bool IdentityAccepted,
    string? ParsedGush,
    string? ParsedParcel,
    string? ParsedSubParcel,
    Dictionary<string, string>? SectionCoverage = null)
{
    public string Schema => "LandRegistryExtractEvidence/v1";
}
