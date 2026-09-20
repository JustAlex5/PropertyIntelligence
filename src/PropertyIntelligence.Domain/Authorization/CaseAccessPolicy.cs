namespace PropertyIntelligence.Domain.Authorization;

public static class CaseAccessPolicy
{
    public static bool Allows(CaseAction action, CaseAccessGrantRole? grantRole, OrganizationRole? orgRoleOnOwnedCase, bool isAccountOwner)
    {
        if (isAccountOwner)
        {
            return true;
        }

        if (orgRoleOnOwnedCase is OrganizationRole.Owner or OrganizationRole.Admin)
        {
            return true;
        }

        if (orgRoleOnOwnedCase is OrganizationRole.Member)
        {
            return action is not CaseAction.ManageAccess;
        }

        return grantRole switch
        {
            CaseAccessGrantRole.Collaborator => action is not CaseAction.ManageAccess,
            CaseAccessGrantRole.Viewer => action is CaseAction.Read,
            _ => false
        };
    }

    public static bool CanManageOrganization(OrganizationRole role) =>
        role is OrganizationRole.Owner or OrganizationRole.Admin;

    public static bool CanCreateOrgOwnedCase(OrganizationRole role) =>
        role is OrganizationRole.Owner or OrganizationRole.Admin;
}
