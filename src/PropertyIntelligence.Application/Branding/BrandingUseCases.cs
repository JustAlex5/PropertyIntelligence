using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Assets;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Assets;
using PropertyIntelligence.Domain.Authorization;
using PropertyIntelligence.Domain.Branding;
using PropertyIntelligence.Domain.Identity;
using static PropertyIntelligence.Application.Identity.OrganizationAuthorization;
using static PropertyIntelligence.Application.Branding.BrandingResolution;

namespace PropertyIntelligence.Application.Branding;

public sealed record OrganizationBrandingDto(
    Guid OrganizationId,
    string DisplayName,
    string? Address,
    string? Phone,
    string? Email,
    string? Website,
    string? FooterText,
    string? ProfessionalRegistrationText,
    Guid? LogoAssetId,
    DateTimeOffset UpdatedAt);

public sealed record UpdateOrganizationBrandingCommand(
    string? DisplayName,
    string? Address,
    string? Phone,
    string? Email,
    string? Website,
    string? FooterText,
    string? ProfessionalRegistrationText);

public sealed record LogoStream(Stream Content, string ContentType, string FileName);

public sealed class GetOrganizationBranding(
    ICurrentActorAccessor actor,
    IOrganizationRepository organizations,
    IBrandingRepository branding)
{
    public async Task<OrganizationBrandingDto> ExecuteAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await RequireCurrentMemberAsync(actor, organizations, organizationId, cancellationToken);
        return await ResolveCurrentAsync(organizations, branding, organizationId, cancellationToken);
    }
}

public sealed class UpdateOrganizationBranding(
    ICurrentActorAccessor actor,
    IOrganizationRepository organizations,
    IBrandingRepository branding,
    ISecurityAudit audit,
    IClock clock)
{
    public async Task<OrganizationBrandingDto> ExecuteAsync(
        Guid organizationId,
        UpdateOrganizationBrandingCommand command,
        CancellationToken cancellationToken)
    {
        var membership = await RequireCurrentMemberAsync(actor, organizations, organizationId, cancellationToken);
        RequireOwnerOrAdmin(membership);

        var current = await LoadOrDefaultAsync(organizations, branding, organizationId, cancellationToken);
        var updated = new OrganizationBranding
        {
            OrganizationId = organizationId,
            DisplayName = FirstNonEmpty(command.DisplayName, current.DisplayName),
            Address = CoalesceOptional(command.Address, current.Address),
            Phone = CoalesceOptional(command.Phone, current.Phone),
            Email = CoalesceOptional(command.Email, current.Email),
            Website = CoalesceOptional(command.Website, current.Website),
            FooterText = CoalesceOptional(command.FooterText, current.FooterText),
            ProfessionalRegistrationText = CoalesceOptional(command.ProfessionalRegistrationText, current.ProfessionalRegistrationText),
            LogoAssetId = current.LogoAssetId,
            UpdatedAt = clock.UtcNow
        };
        await branding.UpsertCurrentAsync(updated, cancellationToken);
        await audit.WriteAsync(new SecurityAuditEvent
        {
            Id = Guid.NewGuid(),
            At = updated.UpdatedAt,
            ActorAccountId = actor.AccountId,
            Action = SecurityAuditAction.OrganizationBrandingUpdated,
            OrganizationId = organizationId
        }, cancellationToken);
        return ToDto(updated);
    }
}

public sealed class UploadOrganizationLogo(
    ICurrentActorAccessor actor,
    IOrganizationRepository organizations,
    IBrandingRepository branding,
    IAssetStore assets,
    ISecurityAudit audit,
    IClock clock)
{
    public async Task<OrganizationBrandingDto> ExecuteAsync(
        Guid organizationId,
        Stream content,
        string? declaredContentType,
        string? originalFileName,
        CancellationToken cancellationToken)
    {
        var membership = await RequireCurrentMemberAsync(actor, organizations, organizationId, cancellationToken);
        RequireOwnerOrAdmin(membership);

        await using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();
        var validation = LogoImageValidator.Validate(bytes, declaredContentType);
        var current = await LoadOrDefaultAsync(organizations, branding, organizationId, cancellationToken);
        var now = clock.UtcNow;
        var assetId = Guid.NewGuid();
        Asset? created = null;
        try
        {
            created = await assets.CreateAsync(
                new AssetWriteRequest(
                    assetId,
                    AssetCustodyKind.Organization,
                    organizationId,
                    null,
                    AssetPurpose.Logo,
                    validation.ContentType,
                    LogoImageValidator.SanitizeFileName(originalFileName),
                    actor.AccountId),
                new MemoryStream(bytes),
                cancellationToken);

            var updated = new OrganizationBranding
            {
                OrganizationId = organizationId,
                DisplayName = current.DisplayName,
                Address = current.Address,
                Phone = current.Phone,
                Email = current.Email,
                Website = current.Website,
                FooterText = current.FooterText,
                ProfessionalRegistrationText = current.ProfessionalRegistrationText,
                LogoAssetId = created.Id,
                UpdatedAt = now
            };
            await branding.UpsertCurrentAsync(updated, cancellationToken);
            await audit.WriteAsync(new SecurityAuditEvent
            {
                Id = Guid.NewGuid(),
                At = now,
                ActorAccountId = actor.AccountId,
                Action = SecurityAuditAction.OrganizationLogoUploaded,
                OrganizationId = organizationId
            }, cancellationToken);
            return ToDto(updated);
        }
        catch
        {
            if (created is not null)
            {
                await assets.DeleteAsync(created.Id, CancellationToken.None);
            }

            throw;
        }
    }
}

public sealed class GetOrganizationLogo(
    ICurrentActorAccessor actor,
    IOrganizationRepository organizations,
    IBrandingRepository branding,
    IAssetStore assets)
{
    public async Task<LogoStream> ExecuteAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await RequireCurrentMemberAsync(actor, organizations, organizationId, cancellationToken);
        var current = await branding.GetCurrentAsync(organizationId, cancellationToken);
        if (current?.LogoAssetId is null)
        {
            throw new NotFoundException("LogoNotFound", "Organization logo was not found.");
        }

        var asset = await assets.GetAsync(current.LogoAssetId.Value, cancellationToken)
            ?? throw new NotFoundException("LogoNotFound", "Organization logo was not found.");
        if (asset.OrganizationId != organizationId || asset.Purpose != AssetPurpose.Logo)
        {
            throw new NotFoundException("LogoNotFound", "Organization logo was not found.");
        }

        return new LogoStream(await assets.OpenReadAsync(asset.Id, cancellationToken), asset.ContentType, asset.OriginalFileName);
    }
}

internal static class BrandingResolution
{
    public static void RequireOwnerOrAdmin(OrganizationMember membership)
    {
        if (!CaseAccessPolicy.CanManageOrganization(membership.Role))
        {
            throw new ForbiddenException("Forbidden", "The current account is not permitted to perform this action.");
        }
    }

    public static async Task<OrganizationBrandingDto> ResolveCurrentAsync(
        IOrganizationRepository organizations,
        IBrandingRepository branding,
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        var current = await LoadOrDefaultAsync(organizations, branding, organizationId, cancellationToken);
        return ToDto(current);
    }

    public static async Task<OrganizationBranding> LoadOrDefaultAsync(
        IOrganizationRepository organizations,
        IBrandingRepository branding,
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        var existing = await branding.GetCurrentAsync(organizationId, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var organization = await organizations.GetAsync(organizationId, cancellationToken)
            ?? throw new NotFoundException("OrganizationNotFound", "Organization was not found.");
        return new OrganizationBranding
        {
            OrganizationId = organizationId,
            DisplayName = organization.Name,
            UpdatedAt = organization.UpdatedAt
        };
    }

    public static OrganizationBrandingDto ToDto(OrganizationBranding branding) =>
        new(
            branding.OrganizationId,
            branding.DisplayName,
            branding.Address,
            branding.Phone,
            branding.Email,
            branding.Website,
            branding.FooterText,
            branding.ProfessionalRegistrationText,
            branding.LogoAssetId,
            branding.UpdatedAt);

    public static string FirstNonEmpty(string? incoming, string current)
    {
        if (incoming is null)
        {
            return current;
        }

        var trimmed = incoming.Trim();
        return trimmed.Length == 0 ? current : trimmed;
    }

    public static string? CoalesceOptional(string? incoming, string? current)
    {
        if (incoming is null)
        {
            return current;
        }

        var trimmed = incoming.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}
