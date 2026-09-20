using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Authorization;
using PropertyIntelligence.Domain.Identity;

namespace PropertyIntelligence.Application.Authorization;

public sealed class CaseAccessEvaluator(
    ICurrentActorAccessor actor,
    IPropertyCaseRepository cases,
    IOrganizationRepository organizations,
    ICaseAccessRepository grants) : ICaseAccessEvaluator
{
    public async Task RequireAsync(Guid propertyCaseId, CaseAction action, CancellationToken cancellationToken)
    {
        if (!actor.IsSet)
        {
            throw new NotFoundException("CaseNotFound", "Property case was not found.");
        }

        var access = await EvaluateAsync(propertyCaseId, cancellationToken);
        if (!access.CanSee)
        {
            throw new NotFoundException("CaseNotFound", "Property case was not found.");
        }

        if (!access.Allows(action))
        {
            throw new ForbiddenException("Forbidden", "The current account is not permitted to perform this action.");
        }
    }

    public async Task<EffectiveCaseAccess> EvaluateAsync(Guid propertyCaseId, CancellationToken cancellationToken)
    {
        var intake = await cases.GetIntakeAsync(propertyCaseId, cancellationToken);
        if (intake is null
            || intake.AccessState is CaseAccessState.LegacyUnauthenticated
            || !actor.IsSet)
        {
            return new EffectiveCaseAccess(false, false, null, null);
        }

        var accountId = actor.AccountId;
        if (intake.OwnerAccountId == accountId)
        {
            return new EffectiveCaseAccess(true, true, null, null);
        }

        if (intake.OwnerOrganizationId is { } ownerOrgId)
        {
            var membership = await organizations.GetCurrentMembershipAsync(ownerOrgId, accountId, cancellationToken);
            if (membership is not null)
            {
                return new EffectiveCaseAccess(true, false, membership.Role, null);
            }
        }

        CaseAccessGrantRole? bestGrant = null;
        foreach (var grant in await grants.ListCurrentForCaseAsync(propertyCaseId, cancellationToken))
        {
            if (grant.AccountId == accountId)
            {
                bestGrant = Stronger(bestGrant, grant.Role);
                continue;
            }

            if (grant.OrganizationId is { } grantedOrgId)
            {
                var membership = await organizations.GetCurrentMembershipAsync(grantedOrgId, accountId, cancellationToken);
                if (membership is not null)
                {
                    bestGrant = Stronger(bestGrant, grant.Role);
                }
            }
        }

        return bestGrant is null
            ? new EffectiveCaseAccess(false, false, null, null)
            : new EffectiveCaseAccess(true, false, null, bestGrant);
    }

    private static CaseAccessGrantRole Stronger(CaseAccessGrantRole? current, CaseAccessGrantRole candidate) =>
        current is CaseAccessGrantRole.Collaborator || candidate is CaseAccessGrantRole.Collaborator
            ? CaseAccessGrantRole.Collaborator
            : candidate;
}
