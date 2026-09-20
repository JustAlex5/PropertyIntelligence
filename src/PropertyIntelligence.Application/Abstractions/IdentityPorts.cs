using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Authorization;
using PropertyIntelligence.Domain.Identity;

namespace PropertyIntelligence.Application.Abstractions;

public interface ICurrentActor
{
    Guid AccountId { get; }
    string ExternalIdentityId { get; }
}

public interface ICurrentActorAccessor : ICurrentActor
{
    bool IsSet { get; }
    void Set(Guid accountId, string externalIdentityId);
}

public interface IAccountRepository
{
    Task<Account?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<Account?> GetByExternalIdentityAsync(string provider, string externalIdentityId, CancellationToken cancellationToken);
    Task<Account> GetOrCreateForExternalIdentityAsync(string provider, string externalIdentityId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<Account> AddAsync(Account account, CancellationToken cancellationToken);
    Task UpdateAsync(Account account, CancellationToken cancellationToken);
}

public interface IOrganizationRepository
{
    Task<Organization> AddAsync(Organization organization, OrganizationMember owner, CancellationToken cancellationToken);
    Task<Organization?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Organization>> ListForAccountAsync(Guid accountId, CancellationToken cancellationToken);
    Task<OrganizationMember?> GetCurrentMembershipAsync(Guid organizationId, Guid accountId, CancellationToken cancellationToken);
    Task<IReadOnlyList<OrganizationMember>> ListCurrentMembersAsync(Guid organizationId, CancellationToken cancellationToken);
    Task<int> CountCurrentOwnersAsync(Guid organizationId, CancellationToken cancellationToken);
    Task AddMemberAsync(OrganizationMember member, CancellationToken cancellationToken);
    Task RevokeMemberAsync(Guid organizationId, Guid accountId, DateTimeOffset revokedAt, CancellationToken cancellationToken);
    Task<OrganizationInvitation> AddInvitationAsync(OrganizationInvitation invitation, CancellationToken cancellationToken);
    Task<OrganizationInvitation?> GetInvitationByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<OrganizationInvitation?> GetInvitationByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);
    Task UpdateInvitationAsync(OrganizationInvitation invitation, CancellationToken cancellationToken);
}

public interface ICaseAccessRepository
{
    Task<IReadOnlyList<CaseAccessGrant>> ListCurrentForCaseAsync(Guid propertyCaseId, CancellationToken cancellationToken);
    Task<CaseAccessGrant?> GetCurrentAsync(Guid grantId, CancellationToken cancellationToken);
    Task AddGrantAsync(CaseAccessGrant grant, CancellationToken cancellationToken);
    Task RevokeGrantAsync(Guid grantId, DateTimeOffset revokedAt, CancellationToken cancellationToken);
    Task<IReadOnlyList<Guid>> ListAccessibleCaseIdsAsync(Guid accountId, CancellationToken cancellationToken);
}

public interface ISecurityAudit
{
    Task WriteAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken);
}

public interface ICaseAccessEvaluator
{
    Task RequireAsync(Guid propertyCaseId, CaseAction action, CancellationToken cancellationToken);
}

public sealed record EffectiveCaseAccess(
    bool CanSee,
    bool IsAccountOwner,
    OrganizationRole? OrganizationRoleOnOwnedCase,
    CaseAccessGrantRole? GrantRole)
{
    public bool Allows(CaseAction action) =>
        CanSee && CaseAccessPolicy.Allows(action, GrantRole, OrganizationRoleOnOwnedCase, IsAccountOwner);
}
