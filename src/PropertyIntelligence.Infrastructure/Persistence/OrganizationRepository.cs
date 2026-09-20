using Microsoft.EntityFrameworkCore;
using PropertyIntelligence.Application;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Infrastructure.Persistence.Entities;

namespace PropertyIntelligence.Infrastructure.Persistence;

public sealed class OrganizationRepository(PropertyIntelligenceDbContext db) : IOrganizationRepository
{
    public async Task<Organization> AddAsync(Organization organization, OrganizationMember owner, CancellationToken cancellationToken)
    {
        db.Organizations.Add(new OrganizationEntity
        {
            Id = organization.Id,
            Name = organization.Name,
            CreatedByAccountId = organization.CreatedByAccountId,
            CreatedAt = organization.CreatedAt,
            UpdatedAt = organization.UpdatedAt
        });
        db.OrganizationMembers.Add(ToEntity(owner));
        await db.SaveChangesAsync(cancellationToken);
        return organization;
    }

    public async Task<Organization?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.Organizations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<IReadOnlyList<Organization>> ListForAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var orgIds = db.OrganizationMembers
            .Where(m => m.AccountId == accountId && m.RevokedAt == null)
            .Select(m => m.OrganizationId);
        var rows = await db.Organizations.AsNoTracking()
            .Where(o => orgIds.Contains(o.Id))
            .OrderBy(o => o.CreatedAt)
            .ToListAsync(cancellationToken);
        return rows.Select(ToDomain).ToArray();
    }

    public async Task<OrganizationMember?> GetCurrentMembershipAsync(Guid organizationId, Guid accountId, CancellationToken cancellationToken)
    {
        var row = await db.OrganizationMembers.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.OrganizationId == organizationId && x.AccountId == accountId && x.RevokedAt == null,
                cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<IReadOnlyList<OrganizationMember>> ListCurrentMembersAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var rows = await db.OrganizationMembers.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.RevokedAt == null)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        return rows.Select(ToDomain).ToArray();
    }

    public Task<int> CountCurrentOwnersAsync(Guid organizationId, CancellationToken cancellationToken) =>
        db.OrganizationMembers.CountAsync(
            x => x.OrganizationId == organizationId
                && x.RevokedAt == null
                && x.Role == OrganizationRole.Owner.ToString(),
            cancellationToken);

    public async Task AddMemberAsync(OrganizationMember member, CancellationToken cancellationToken)
    {
        db.OrganizationMembers.Add(ToEntity(member));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UniqueConstraint.IsViolation(ex))
        {
            db.ChangeTracker.Clear();
            throw new ConflictException("DuplicateMembership", "An active membership already exists.");
        }
    }

    public async Task RevokeMemberAsync(Guid organizationId, Guid accountId, DateTimeOffset revokedAt, CancellationToken cancellationToken)
    {
        var row = await db.OrganizationMembers
            .FirstOrDefaultAsync(
                x => x.OrganizationId == organizationId && x.AccountId == accountId && x.RevokedAt == null,
                cancellationToken)
            ?? throw new NotFoundException("MemberNotFound", "Organization member was not found.");
        row.RevokedAt = revokedAt;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<OrganizationInvitation> AddInvitationAsync(OrganizationInvitation invitation, CancellationToken cancellationToken)
    {
        db.OrganizationInvitations.Add(ToEntity(invitation));
        await db.SaveChangesAsync(cancellationToken);
        return invitation;
    }

    public async Task<OrganizationInvitation?> GetInvitationByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.OrganizationInvitations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<OrganizationInvitation?> GetInvitationByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        var row = await db.OrganizationInvitations.AsNoTracking()
            .FirstOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task UpdateInvitationAsync(OrganizationInvitation invitation, CancellationToken cancellationToken)
    {
        var row = await db.OrganizationInvitations.FirstAsync(x => x.Id == invitation.Id, cancellationToken);
        row.AcceptedByAccountId = invitation.AcceptedByAccountId;
        row.RevokedAt = invitation.RevokedAt;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static Organization ToDomain(OrganizationEntity row) => new()
    {
        Id = row.Id,
        Name = row.Name,
        CreatedByAccountId = row.CreatedByAccountId,
        CreatedAt = row.CreatedAt,
        UpdatedAt = row.UpdatedAt
    };

    private static OrganizationMember ToDomain(OrganizationMemberEntity row) => new()
    {
        Id = row.Id,
        OrganizationId = row.OrganizationId,
        AccountId = row.AccountId,
        Role = Enum.Parse<OrganizationRole>(row.Role),
        CreatedAt = row.CreatedAt,
        RevokedAt = row.RevokedAt
    };

    private static OrganizationInvitation ToDomain(OrganizationInvitationEntity row) => new()
    {
        Id = row.Id,
        OrganizationId = row.OrganizationId,
        EmailNormalized = row.EmailNormalized,
        Role = Enum.Parse<OrganizationRole>(row.Role),
        TokenHash = row.TokenHash,
        ExpiresAt = row.ExpiresAt,
        InvitedByAccountId = row.InvitedByAccountId,
        AcceptedByAccountId = row.AcceptedByAccountId,
        RevokedAt = row.RevokedAt,
        CreatedAt = row.CreatedAt
    };

    private static OrganizationMemberEntity ToEntity(OrganizationMember member) => new()
    {
        Id = member.Id,
        OrganizationId = member.OrganizationId,
        AccountId = member.AccountId,
        Role = member.Role.ToString(),
        CreatedAt = member.CreatedAt,
        RevokedAt = member.RevokedAt
    };

    private static OrganizationInvitationEntity ToEntity(OrganizationInvitation invitation) => new()
    {
        Id = invitation.Id,
        OrganizationId = invitation.OrganizationId,
        EmailNormalized = invitation.EmailNormalized,
        Role = invitation.Role.ToString(),
        TokenHash = invitation.TokenHash,
        ExpiresAt = invitation.ExpiresAt,
        InvitedByAccountId = invitation.InvitedByAccountId,
        AcceptedByAccountId = invitation.AcceptedByAccountId,
        RevokedAt = invitation.RevokedAt,
        CreatedAt = invitation.CreatedAt
    };
}
