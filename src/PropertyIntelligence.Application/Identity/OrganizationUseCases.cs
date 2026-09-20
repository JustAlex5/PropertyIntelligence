using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Authorization;
using PropertyIntelligence.Domain.Identity;
using static PropertyIntelligence.Application.Identity.OrganizationAuthorization;

namespace PropertyIntelligence.Application.Identity;

public sealed record OrganizationSummary(Guid Id, string Name, OrganizationRole Role, DateTimeOffset CreatedAt);

public sealed record OrganizationMemberListItem(Guid AccountId, OrganizationRole Role, DateTimeOffset CreatedAt);

public sealed record CreatedInvitation(Guid Id, Guid OrganizationId, string EmailNormalized, OrganizationRole Role, DateTimeOffset ExpiresAt, string Token);

public sealed class CreateOrganization(
    ICurrentActorAccessor actor,
    IOrganizationRepository organizations,
    ISecurityAudit audit,
    IClock clock)
{
    public async Task<OrganizationSummary> ExecuteAsync(string name, CancellationToken cancellationToken)
    {
        RequireActor(actor);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Organization name is required.");
        }

        var now = clock.UtcNow;
        var organization = new Organization
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            CreatedByAccountId = actor.AccountId,
            CreatedAt = now,
            UpdatedAt = now
        };
        var owner = new OrganizationMember
        {
            Id = Guid.NewGuid(),
            OrganizationId = organization.Id,
            AccountId = actor.AccountId,
            Role = OrganizationRole.Owner,
            CreatedAt = now
        };
        await organizations.AddAsync(organization, owner, cancellationToken);
        await audit.WriteAsync(new SecurityAuditEvent
        {
            Id = Guid.NewGuid(),
            At = now,
            ActorAccountId = actor.AccountId,
            Action = SecurityAuditAction.OrganizationCreated,
            OrganizationId = organization.Id
        }, cancellationToken);
        await audit.WriteAsync(new SecurityAuditEvent
        {
            Id = Guid.NewGuid(),
            At = now,
            ActorAccountId = actor.AccountId,
            Action = SecurityAuditAction.OrganizationMemberAdded,
            OrganizationId = organization.Id,
            TargetAccountId = actor.AccountId
        }, cancellationToken);
        return new OrganizationSummary(organization.Id, organization.Name, OrganizationRole.Owner, organization.CreatedAt);
    }
}

public sealed class ListMyOrganizations(ICurrentActorAccessor actor, IOrganizationRepository organizations)
{
    public async Task<IReadOnlyList<OrganizationSummary>> ExecuteAsync(CancellationToken cancellationToken)
    {
        RequireActor(actor);
        var orgs = await organizations.ListForAccountAsync(actor.AccountId, cancellationToken);
        var result = new List<OrganizationSummary>(orgs.Count);
        foreach (var org in orgs)
        {
            var membership = await organizations.GetCurrentMembershipAsync(org.Id, actor.AccountId, cancellationToken);
            if (membership is null)
            {
                continue;
            }

            result.Add(new OrganizationSummary(org.Id, org.Name, membership.Role, org.CreatedAt));
        }

        return result;
    }
}

public sealed class ListOrganizationMembers(ICurrentActorAccessor actor, IOrganizationRepository organizations)
{
    public async Task<IReadOnlyList<OrganizationMemberListItem>> ExecuteAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await RequireCurrentMemberAsync(actor, organizations, organizationId, cancellationToken);
        var members = await organizations.ListCurrentMembersAsync(organizationId, cancellationToken);
        return members.Select(m => new OrganizationMemberListItem(m.AccountId, m.Role, m.CreatedAt)).ToArray();
    }
}

public sealed class InviteOrganizationMember(
    ICurrentActorAccessor actor,
    IOrganizationRepository organizations,
    ISecurityAudit audit,
    IClock clock)
{
    public async Task<CreatedInvitation> ExecuteAsync(Guid organizationId, string email, OrganizationRole role, CancellationToken cancellationToken)
    {
        var membership = await RequireCurrentMemberAsync(actor, organizations, organizationId, cancellationToken);
        if (!CaseAccessPolicy.CanManageOrganization(membership.Role))
        {
            throw new ForbiddenException("Forbidden", "The current account is not permitted to perform this action.");
        }

        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@', StringComparison.Ordinal))
        {
            throw new ArgumentException("A valid email is required.");
        }

        if (role is not (OrganizationRole.Owner or OrganizationRole.Admin or OrganizationRole.Member))
        {
            throw new ArgumentException("Invitation role is not supported.");
        }

        var now = clock.UtcNow;
        var raw = InvitationToken.CreateRaw();
        var invitation = new OrganizationInvitation
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            EmailNormalized = email.Trim().ToLowerInvariant(),
            Role = role,
            TokenHash = InvitationToken.Hash(raw),
            ExpiresAt = now.AddDays(14),
            InvitedByAccountId = actor.AccountId,
            CreatedAt = now
        };
        await organizations.AddInvitationAsync(invitation, cancellationToken);
        await audit.WriteAsync(new SecurityAuditEvent
        {
            Id = Guid.NewGuid(),
            At = now,
            ActorAccountId = actor.AccountId,
            Action = SecurityAuditAction.OrganizationInvitationCreated,
            OrganizationId = organizationId
        }, cancellationToken);
        return new CreatedInvitation(invitation.Id, organizationId, invitation.EmailNormalized, role, invitation.ExpiresAt, raw);
    }
}

public sealed class AcceptOrganizationInvitation(
    ICurrentActorAccessor actor,
    IOrganizationRepository organizations,
    ISecurityAudit audit,
    IClock clock)
{
    public async Task<OrganizationSummary> ExecuteAsync(string token, CancellationToken cancellationToken)
    {
        RequireActor(actor);
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new ArgumentException("Invitation token is required.");
        }

        var invitation = await organizations.GetInvitationByTokenHashAsync(InvitationToken.Hash(token), cancellationToken)
            ?? throw new UnprocessableException("InvitationInvalid", "Invitation is not valid.");
        var now = clock.UtcNow;
        if (invitation.RevokedAt is not null || invitation.ExpiresAt <= now)
        {
            throw new UnprocessableException("InvitationInvalid", "Invitation is not valid.");
        }

        var organization = await organizations.GetAsync(invitation.OrganizationId, cancellationToken)
            ?? throw new UnprocessableException("InvitationInvalid", "Invitation is not valid.");

        var existing = await organizations.GetCurrentMembershipAsync(invitation.OrganizationId, actor.AccountId, cancellationToken);
        if (invitation.AcceptedByAccountId is { } acceptedBy)
        {
            if (acceptedBy == actor.AccountId && existing is not null)
            {
                return new OrganizationSummary(organization.Id, organization.Name, existing.Role, organization.CreatedAt);
            }

            throw new ConflictException("InvitationAlreadyUsed", "Invitation has already been accepted.");
        }

        if (existing is not null)
        {
            var acceptedExisting = new OrganizationInvitation
            {
                Id = invitation.Id,
                OrganizationId = invitation.OrganizationId,
                EmailNormalized = invitation.EmailNormalized,
                Role = invitation.Role,
                TokenHash = invitation.TokenHash,
                ExpiresAt = invitation.ExpiresAt,
                InvitedByAccountId = invitation.InvitedByAccountId,
                AcceptedByAccountId = actor.AccountId,
                RevokedAt = invitation.RevokedAt,
                CreatedAt = invitation.CreatedAt
            };
            await organizations.UpdateInvitationAsync(acceptedExisting, cancellationToken);
            return new OrganizationSummary(organization.Id, organization.Name, existing.Role, organization.CreatedAt);
        }

        try
        {
            await organizations.AddMemberAsync(new OrganizationMember
            {
                Id = Guid.NewGuid(),
                OrganizationId = invitation.OrganizationId,
                AccountId = actor.AccountId,
                Role = invitation.Role,
                CreatedAt = now
            }, cancellationToken);
        }
        catch (ConflictException)
        {
            existing = await organizations.GetCurrentMembershipAsync(invitation.OrganizationId, actor.AccountId, cancellationToken)
                ?? throw new ConflictException("DuplicateMembership", "An active membership already exists.");
            return new OrganizationSummary(organization.Id, organization.Name, existing.Role, organization.CreatedAt);
        }

        await organizations.UpdateInvitationAsync(new OrganizationInvitation
        {
            Id = invitation.Id,
            OrganizationId = invitation.OrganizationId,
            EmailNormalized = invitation.EmailNormalized,
            Role = invitation.Role,
            TokenHash = invitation.TokenHash,
            ExpiresAt = invitation.ExpiresAt,
            InvitedByAccountId = invitation.InvitedByAccountId,
            AcceptedByAccountId = actor.AccountId,
            CreatedAt = invitation.CreatedAt
        }, cancellationToken);
        await audit.WriteAsync(new SecurityAuditEvent
        {
            Id = Guid.NewGuid(),
            At = now,
            ActorAccountId = actor.AccountId,
            Action = SecurityAuditAction.OrganizationMemberAdded,
            OrganizationId = invitation.OrganizationId,
            TargetAccountId = actor.AccountId
        }, cancellationToken);
        return new OrganizationSummary(organization.Id, organization.Name, invitation.Role, organization.CreatedAt);
    }
}

public sealed class RevokeOrganizationInvitation(
    ICurrentActorAccessor actor,
    IOrganizationRepository organizations,
    ISecurityAudit audit,
    IClock clock)
{
    public async Task ExecuteAsync(Guid organizationId, Guid invitationId, CancellationToken cancellationToken)
    {
        var membership = await RequireCurrentMemberAsync(actor, organizations, organizationId, cancellationToken);
        if (!CaseAccessPolicy.CanManageOrganization(membership.Role))
        {
            throw new ForbiddenException("Forbidden", "The current account is not permitted to perform this action.");
        }

        var invitation = await organizations.GetInvitationByIdAsync(invitationId, cancellationToken);
        if (invitation is null || invitation.OrganizationId != organizationId)
        {
            throw new NotFoundException("InvitationNotFound", "Invitation was not found.");
        }

        if (invitation.RevokedAt is not null || invitation.AcceptedByAccountId is not null)
        {
            return;
        }

        var now = clock.UtcNow;
        await organizations.UpdateInvitationAsync(new OrganizationInvitation
        {
            Id = invitation.Id,
            OrganizationId = invitation.OrganizationId,
            EmailNormalized = invitation.EmailNormalized,
            Role = invitation.Role,
            TokenHash = invitation.TokenHash,
            ExpiresAt = invitation.ExpiresAt,
            InvitedByAccountId = invitation.InvitedByAccountId,
            AcceptedByAccountId = invitation.AcceptedByAccountId,
            RevokedAt = now,
            CreatedAt = invitation.CreatedAt
        }, cancellationToken);
        await audit.WriteAsync(new SecurityAuditEvent
        {
            Id = Guid.NewGuid(),
            At = now,
            ActorAccountId = actor.AccountId,
            Action = SecurityAuditAction.OrganizationInvitationRevoked,
            OrganizationId = organizationId
        }, cancellationToken);
    }
}

public sealed class RemoveOrganizationMember(
    ICurrentActorAccessor actor,
    IOrganizationRepository organizations,
    ISecurityAudit audit,
    IClock clock)
{
    public async Task ExecuteAsync(Guid organizationId, Guid accountId, CancellationToken cancellationToken)
    {
        var membership = await RequireCurrentMemberAsync(actor, organizations, organizationId, cancellationToken);
        if (!CaseAccessPolicy.CanManageOrganization(membership.Role))
        {
            throw new ForbiddenException("Forbidden", "The current account is not permitted to perform this action.");
        }

        var target = await organizations.GetCurrentMembershipAsync(organizationId, accountId, cancellationToken)
            ?? throw new NotFoundException("MemberNotFound", "Organization member was not found.");
        if (target.Role == OrganizationRole.Owner
            && await organizations.CountCurrentOwnersAsync(organizationId, cancellationToken) <= 1)
        {
            throw new ConflictException("LastOwner", "An organization must keep at least one Owner.");
        }

        var now = clock.UtcNow;
        await organizations.RevokeMemberAsync(organizationId, accountId, now, cancellationToken);
        await audit.WriteAsync(new SecurityAuditEvent
        {
            Id = Guid.NewGuid(),
            At = now,
            ActorAccountId = actor.AccountId,
            Action = SecurityAuditAction.OrganizationMemberRemoved,
            OrganizationId = organizationId,
            TargetAccountId = accountId
        }, cancellationToken);
    }
}

internal static class OrganizationAuthorization
{
    public static void RequireActor(ICurrentActorAccessor actor)
    {
        if (!actor.IsSet)
        {
            throw new NotFoundException("AccountNotFound", "Account was not found.");
        }
    }

    public static async Task<OrganizationMember> RequireCurrentMemberAsync(
        ICurrentActorAccessor actor,
        IOrganizationRepository organizations,
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        RequireActor(actor);
        var organization = await organizations.GetAsync(organizationId, cancellationToken);
        var membership = organization is null
            ? null
            : await organizations.GetCurrentMembershipAsync(organizationId, actor.AccountId, cancellationToken);
        if (organization is null || membership is null)
        {
            throw new NotFoundException("OrganizationNotFound", "Organization was not found.");
        }

        return membership;
    }
}
