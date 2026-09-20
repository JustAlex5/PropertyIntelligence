using Microsoft.EntityFrameworkCore;
using PropertyIntelligence.Application;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Infrastructure.Persistence.Entities;

namespace PropertyIntelligence.Infrastructure.Persistence;

public sealed class CaseAccessRepository(PropertyIntelligenceDbContext db) : ICaseAccessRepository
{
    public async Task<IReadOnlyList<CaseAccessGrant>> ListCurrentForCaseAsync(Guid propertyCaseId, CancellationToken cancellationToken)
    {
        var rows = await db.CaseAccess.AsNoTracking()
            .Where(x => x.PropertyCaseId == propertyCaseId && x.RevokedAt == null)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        return rows.Select(ToDomain).ToArray();
    }

    public async Task<CaseAccessGrant?> GetCurrentAsync(Guid grantId, CancellationToken cancellationToken)
    {
        var row = await db.CaseAccess.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == grantId && x.RevokedAt == null, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task AddGrantAsync(CaseAccessGrant grant, CancellationToken cancellationToken)
    {
        db.CaseAccess.Add(new CaseAccessEntity
        {
            Id = grant.Id,
            PropertyCaseId = grant.PropertyCaseId,
            AccountId = grant.AccountId,
            OrganizationId = grant.OrganizationId,
            Role = grant.Role.ToString(),
            GrantedByAccountId = grant.GrantedByAccountId,
            CreatedAt = grant.CreatedAt,
            RevokedAt = grant.RevokedAt
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UniqueConstraint.IsViolation(ex))
        {
            db.ChangeTracker.Clear();
            throw new ConflictException("DuplicateCaseAccess", "An active grant already exists for this grantee.");
        }
    }

    public async Task RevokeGrantAsync(Guid grantId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
    {
        var row = await db.CaseAccess.FirstAsync(x => x.Id == grantId, cancellationToken);
        row.RevokedAt = revokedAt;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListAccessibleCaseIdsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var memberOrgIds = db.OrganizationMembers
            .Where(m => m.AccountId == accountId && m.RevokedAt == null)
            .Select(m => m.OrganizationId);

        var ids = await db.PropertyCases.AsNoTracking()
            .Where(c => c.AccessState == CaseAccessState.Active.ToString() && (
                c.OwnerAccountId == accountId
                || (c.OwnerOrganizationId != null && memberOrgIds.Contains(c.OwnerOrganizationId.Value))
                || db.CaseAccess.Any(g =>
                    g.PropertyCaseId == c.Id
                    && g.RevokedAt == null
                    && g.AccountId == accountId)
                || db.CaseAccess.Any(g =>
                    g.PropertyCaseId == c.Id
                    && g.RevokedAt == null
                    && g.OrganizationId != null
                    && memberOrgIds.Contains(g.OrganizationId.Value))))
            .Select(c => c.Id)
            .Distinct()
            .ToListAsync(cancellationToken);
        return ids;
    }

    private static CaseAccessGrant ToDomain(CaseAccessEntity row) => new()
    {
        Id = row.Id,
        PropertyCaseId = row.PropertyCaseId,
        AccountId = row.AccountId,
        OrganizationId = row.OrganizationId,
        Role = Enum.Parse<CaseAccessGrantRole>(row.Role),
        GrantedByAccountId = row.GrantedByAccountId,
        CreatedAt = row.CreatedAt,
        RevokedAt = row.RevokedAt
    };
}
