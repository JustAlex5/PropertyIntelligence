using System.Security.Cryptography;
using System.Text;

namespace PropertyIntelligence.Domain.Branding;

public sealed class OrganizationBranding
{
    public required Guid OrganizationId { get; init; }
    public required string DisplayName { get; init; }
    public string? Address { get; init; }
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? Website { get; init; }
    public string? FooterText { get; init; }
    public string? ProfessionalRegistrationText { get; init; }
    public Guid? LogoAssetId { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }
}

public sealed class OrganizationBrandingRevision
{
    public required Guid Id { get; init; }
    public required Guid OrganizationId { get; init; }
    public required string DisplayName { get; init; }
    public string? Address { get; init; }
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? Website { get; init; }
    public string? FooterText { get; init; }
    public string? ProfessionalRegistrationText { get; init; }
    public Guid? LogoAssetId { get; init; }
    public required string ContentHash { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }

    public static OrganizationBrandingRevision Freeze(OrganizationBranding current, DateTimeOffset createdAt) =>
        new()
        {
            Id = Guid.NewGuid(),
            OrganizationId = current.OrganizationId,
            DisplayName = current.DisplayName,
            Address = current.Address,
            Phone = current.Phone,
            Email = current.Email,
            Website = current.Website,
            FooterText = current.FooterText,
            ProfessionalRegistrationText = current.ProfessionalRegistrationText,
            LogoAssetId = current.LogoAssetId,
            ContentHash = ComputeContentHash(current),
            CreatedAt = createdAt
        };

    public static string ComputeContentHash(OrganizationBranding branding)
    {
        var canonical = string.Join('\n',
            branding.OrganizationId.ToString("D"),
            branding.DisplayName.Trim(),
            branding.Address?.Trim() ?? "",
            branding.Phone?.Trim() ?? "",
            branding.Email?.Trim() ?? "",
            branding.Website?.Trim() ?? "",
            branding.FooterText?.Trim() ?? "",
            branding.ProfessionalRegistrationText?.Trim() ?? "",
            branding.LogoAssetId?.ToString("D") ?? "");
        var hex = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
        return $"sha256:{hex}";
    }
}

public sealed record SystemCoverPresentation(string DisplayName, string? PreparedByLabel);
