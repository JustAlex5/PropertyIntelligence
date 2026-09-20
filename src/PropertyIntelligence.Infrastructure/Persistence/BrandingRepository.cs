using Microsoft.EntityFrameworkCore;
using PropertyIntelligence.Application;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain.Branding;
using PropertyIntelligence.Infrastructure.Persistence.Entities;

namespace PropertyIntelligence.Infrastructure.Persistence;

public sealed class BrandingRepository(PropertyIntelligenceDbContext db) : IBrandingRepository
{
    public async Task<OrganizationBranding?> GetCurrentAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var row = await db.OrganizationBranding.AsNoTracking()
            .FirstOrDefaultAsync(x => x.OrganizationId == organizationId, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task UpsertCurrentAsync(OrganizationBranding branding, CancellationToken cancellationToken)
    {
        var row = await db.OrganizationBranding.FirstOrDefaultAsync(x => x.OrganizationId == branding.OrganizationId, cancellationToken);
        if (row is null)
        {
            db.OrganizationBranding.Add(ToEntity(branding));
        }
        else
        {
            row.DisplayName = branding.DisplayName;
            row.Address = branding.Address;
            row.Phone = branding.Phone;
            row.Email = branding.Email;
            row.Website = branding.Website;
            row.FooterText = branding.FooterText;
            row.ProfessionalRegistrationText = branding.ProfessionalRegistrationText;
            row.LogoAssetId = branding.LogoAssetId;
            row.UpdatedAt = branding.UpdatedAt;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<OrganizationBrandingRevision?> GetRevisionAsync(Guid revisionId, CancellationToken cancellationToken)
    {
        var row = await db.OrganizationBrandingRevisions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == revisionId, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<OrganizationBrandingRevision?> FindRevisionByHashAsync(
        Guid organizationId,
        string contentHash,
        CancellationToken cancellationToken)
    {
        var row = await db.OrganizationBrandingRevisions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.ContentHash == contentHash, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<OrganizationBrandingRevision> AddRevisionAsync(
        OrganizationBrandingRevision revision,
        CancellationToken cancellationToken)
    {
        db.OrganizationBrandingRevisions.Add(new OrganizationBrandingRevisionEntity
        {
            Id = revision.Id,
            OrganizationId = revision.OrganizationId,
            DisplayName = revision.DisplayName,
            Address = revision.Address,
            Phone = revision.Phone,
            Email = revision.Email,
            Website = revision.Website,
            FooterText = revision.FooterText,
            ProfessionalRegistrationText = revision.ProfessionalRegistrationText,
            LogoAssetId = revision.LogoAssetId,
            ContentHash = revision.ContentHash,
            CreatedAt = revision.CreatedAt
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return revision;
        }
        catch (DbUpdateException ex) when (UniqueConstraint.IsViolation(ex))
        {
            db.ChangeTracker.Clear();
            return await FindRevisionByHashAsync(revision.OrganizationId, revision.ContentHash, cancellationToken)
                ?? throw new ConflictException("BrandingRevisionExists", "A branding revision with this content already exists.");
        }
    }

    private static OrganizationBranding ToDomain(OrganizationBrandingEntity row) =>
        new()
        {
            OrganizationId = row.OrganizationId,
            DisplayName = row.DisplayName,
            Address = row.Address,
            Phone = row.Phone,
            Email = row.Email,
            Website = row.Website,
            FooterText = row.FooterText,
            ProfessionalRegistrationText = row.ProfessionalRegistrationText,
            LogoAssetId = row.LogoAssetId,
            UpdatedAt = row.UpdatedAt
        };

    private static OrganizationBrandingRevision ToDomain(OrganizationBrandingRevisionEntity row) =>
        new()
        {
            Id = row.Id,
            OrganizationId = row.OrganizationId,
            DisplayName = row.DisplayName,
            Address = row.Address,
            Phone = row.Phone,
            Email = row.Email,
            Website = row.Website,
            FooterText = row.FooterText,
            ProfessionalRegistrationText = row.ProfessionalRegistrationText,
            LogoAssetId = row.LogoAssetId,
            ContentHash = row.ContentHash,
            CreatedAt = row.CreatedAt
        };

    private static OrganizationBrandingEntity ToEntity(OrganizationBranding branding) =>
        new()
        {
            OrganizationId = branding.OrganizationId,
            DisplayName = branding.DisplayName,
            Address = branding.Address,
            Phone = branding.Phone,
            Email = branding.Email,
            Website = branding.Website,
            FooterText = branding.FooterText,
            ProfessionalRegistrationText = branding.ProfessionalRegistrationText,
            LogoAssetId = branding.LogoAssetId,
            UpdatedAt = branding.UpdatedAt
        };
}
