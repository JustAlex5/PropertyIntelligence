using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Authorization;

namespace PropertyIntelligence.UnitTests.Authorization;

public sealed class CaseAccessPolicyTests
{
    [Theory]
    [InlineData(CaseAction.Read)]
    [InlineData(CaseAction.Modify)]
    [InlineData(CaseAction.Collect)]
    [InlineData(CaseAction.Analyze)]
    [InlineData(CaseAction.GenerateReport)]
    [InlineData(CaseAction.ManageAccess)]
    public void Account_owner_has_every_action(CaseAction action) =>
        Assert.True(CaseAccessPolicy.Allows(action, null, null, true));

    [Theory]
    [InlineData(OrganizationRole.Owner)]
    [InlineData(OrganizationRole.Admin)]
    public void Org_owner_and_admin_have_every_action(OrganizationRole role)
    {
        foreach (var action in Enum.GetValues<CaseAction>())
        {
            Assert.True(CaseAccessPolicy.Allows(action, null, role, false));
        }
    }

    [Fact]
    public void Org_member_cannot_manage_access()
    {
        Assert.True(CaseAccessPolicy.Allows(CaseAction.Read, null, OrganizationRole.Member, false));
        Assert.True(CaseAccessPolicy.Allows(CaseAction.Collect, null, OrganizationRole.Member, false));
        Assert.False(CaseAccessPolicy.Allows(CaseAction.ManageAccess, null, OrganizationRole.Member, false));
    }

    [Fact]
    public void Collaborator_matches_org_member()
    {
        Assert.True(CaseAccessPolicy.Allows(CaseAction.GenerateReport, CaseAccessGrantRole.Collaborator, null, false));
        Assert.False(CaseAccessPolicy.Allows(CaseAction.ManageAccess, CaseAccessGrantRole.Collaborator, null, false));
    }

    [Fact]
    public void Viewer_is_read_only()
    {
        Assert.True(CaseAccessPolicy.Allows(CaseAction.Read, CaseAccessGrantRole.Viewer, null, false));
        Assert.False(CaseAccessPolicy.Allows(CaseAction.Modify, CaseAccessGrantRole.Viewer, null, false));
        Assert.False(CaseAccessPolicy.Allows(CaseAction.Collect, CaseAccessGrantRole.Viewer, null, false));
        Assert.False(CaseAccessPolicy.Allows(CaseAction.Analyze, CaseAccessGrantRole.Viewer, null, false));
        Assert.False(CaseAccessPolicy.Allows(CaseAction.GenerateReport, CaseAccessGrantRole.Viewer, null, false));
        Assert.False(CaseAccessPolicy.Allows(CaseAction.ManageAccess, CaseAccessGrantRole.Viewer, null, false));
    }

    [Fact]
    public void Professional_metadata_is_not_an_authorization_input() =>
        Assert.False(CaseAccessPolicy.Allows(CaseAction.Read, null, null, false));
}
