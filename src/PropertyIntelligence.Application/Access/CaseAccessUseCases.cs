using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Identity;

namespace PropertyIntelligence.Application.Access;

public sealed record CaseAccessListItem(
    Guid Id,
    Guid? AccountId,
    Guid? OrganizationId,
    CaseAccessGrantRole Role,
    DateTimeOffset CreatedAt);

public sealed record GrantCaseAccessCommand(Guid PropertyCaseId, Guid? AccountId, Guid? OrganizationId, CaseAccessGrantRole Role);

public sealed class ListCaseAccess(
    ICaseAccessEvaluator access,
    ICaseAccessRepository grants)
{
    public async Task<IReadOnlyList<CaseAccessListItem>> ExecuteAsync(Guid propertyCaseId, CancellationToken cancellationToken)
    {
        await access.RequireAsync(propertyCaseId, CaseAction.ManageAccess, cancellationToken);
        return (await grants.ListCurrentForCaseAsync(propertyCaseId, cancellationToken))
            .Select(g => new CaseAccessListItem(g.Id, g.AccountId, g.OrganizationId, g.Role, g.CreatedAt))
            .ToArray();
    }
}

public sealed class GrantCaseAccess(
    ICurrentActorAccessor actor,
    ICaseAccessEvaluator access,
    ICaseAccessRepository grants,
    IAccountRepository accounts,
    IOrganizationRepository organizations,
    ISecurityAudit audit,
    IClock clock)
{
    public async Task<CaseAccessListItem> ExecuteAsync(GrantCaseAccessCommand command, CancellationToken cancellationToken)
    {
        await access.RequireAsync(command.PropertyCaseId, CaseAction.ManageAccess, cancellationToken);
        if (command.Role is not (CaseAccessGrantRole.Collaborator or CaseAccessGrantRole.Viewer))
        {
            throw new ArgumentException("Case access role is not supported.");
        }

        var hasAccount = command.AccountId is not null;
        var hasOrganization = command.OrganizationId is not null;
        if (hasAccount == hasOrganization)
        {
            throw new ArgumentException("Exactly one of accountId or organizationId is required.");
        }

        if (command.AccountId is { } accountId)
        {
            _ = await accounts.GetByIdAsync(accountId, cancellationToken)
                ?? throw new NotFoundException("AccountNotFound", "Account was not found.");
        }

        if (command.OrganizationId is { } organizationId)
        {
            _ = await organizations.GetAsync(organizationId, cancellationToken)
                ?? throw new NotFoundException("OrganizationNotFound", "Organization was not found.");
        }

        var now = clock.UtcNow;
        var grant = new CaseAccessGrant
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = command.PropertyCaseId,
            AccountId = command.AccountId,
            OrganizationId = command.OrganizationId,
            Role = command.Role,
            GrantedByAccountId = actor.AccountId,
            CreatedAt = now
        };

        try
        {
            await grants.AddGrantAsync(grant, cancellationToken);
        }
        catch (ConflictException)
        {
            throw new ConflictException("DuplicateCaseAccess", "An active grant already exists for this grantee.");
        }

        await audit.WriteAsync(new SecurityAuditEvent
        {
            Id = Guid.NewGuid(),
            At = now,
            ActorAccountId = actor.AccountId,
            Action = SecurityAuditAction.CaseAccessGranted,
            PropertyCaseId = command.PropertyCaseId,
            OrganizationId = command.OrganizationId,
            TargetAccountId = command.AccountId
        }, cancellationToken);
        return new CaseAccessListItem(grant.Id, grant.AccountId, grant.OrganizationId, grant.Role, grant.CreatedAt);
    }
}

public sealed class RevokeCaseAccess(
    ICurrentActorAccessor actor,
    ICaseAccessEvaluator access,
    ICaseAccessRepository grants,
    ISecurityAudit audit,
    IClock clock)
{
    public async Task ExecuteAsync(Guid propertyCaseId, Guid grantId, CancellationToken cancellationToken)
    {
        await access.RequireAsync(propertyCaseId, CaseAction.ManageAccess, cancellationToken);
        var grant = await grants.GetCurrentAsync(grantId, cancellationToken);
        if (grant is null || grant.PropertyCaseId != propertyCaseId)
        {
            throw new NotFoundException("CaseAccessNotFound", "Case access grant was not found.");
        }

        var now = clock.UtcNow;
        await grants.RevokeGrantAsync(grantId, now, cancellationToken);
        await audit.WriteAsync(new SecurityAuditEvent
        {
            Id = Guid.NewGuid(),
            At = now,
            ActorAccountId = actor.AccountId,
            Action = SecurityAuditAction.CaseAccessRevoked,
            PropertyCaseId = propertyCaseId,
            OrganizationId = grant.OrganizationId,
            TargetAccountId = grant.AccountId
        }, cancellationToken);
    }
}
