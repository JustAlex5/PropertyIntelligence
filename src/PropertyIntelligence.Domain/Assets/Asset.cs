using PropertyIntelligence.Domain.Evidence;

namespace PropertyIntelligence.Domain.Assets;

public sealed class Asset
{
    public required Guid Id { get; init; }
    public required string StorageKey { get; init; }
    public required string ContentType { get; init; }
    public required long ByteSize { get; init; }
    public required ContentHash ContentHash { get; init; }
    public required string OriginalFileName { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required Guid CreatedByAccountId { get; init; }
    public required AssetCustodyKind CustodyKind { get; init; }
    public Guid? OrganizationId { get; init; }
    public Guid? PropertyCaseId { get; init; }
    public required AssetPurpose Purpose { get; init; }

    public void EnsureValidCustody()
    {
        var org = OrganizationId is not null;
        var propertyCase = PropertyCaseId is not null;
        if (org == propertyCase)
        {
            throw new InvalidOperationException("Asset custody must be Organization XOR PropertyCase.");
        }

        if (CustodyKind == AssetCustodyKind.Organization && !org)
        {
            throw new InvalidOperationException("Organization custody requires OrganizationId.");
        }

        if (CustodyKind == AssetCustodyKind.PropertyCase && !propertyCase)
        {
            throw new InvalidOperationException("PropertyCase custody requires PropertyCaseId.");
        }
    }
}
