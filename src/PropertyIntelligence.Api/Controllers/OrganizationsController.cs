using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PropertyIntelligence.Api.Contracts;
using PropertyIntelligence.Application.Branding;
using PropertyIntelligence.Application.Identity;
using PropertyIntelligence.Domain;

namespace PropertyIntelligence.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/v1")]
public sealed class OrganizationsController(
    CreateOrganization createOrganization,
    ListMyOrganizations listMyOrganizations,
    ListOrganizationMembers listOrganizationMembers,
    InviteOrganizationMember inviteOrganizationMember,
    AcceptOrganizationInvitation acceptOrganizationInvitation,
    RevokeOrganizationInvitation revokeOrganizationInvitation,
    RemoveOrganizationMember removeOrganizationMember,
    GetOrganizationBranding getOrganizationBranding,
    UpdateOrganizationBranding updateOrganizationBranding,
    UploadOrganizationLogo uploadOrganizationLogo,
    GetOrganizationLogo getOrganizationLogo) : ControllerBase
{
    [HttpPost("organizations")]
    public async Task<IActionResult> Create([FromBody] CreateOrganizationRequest request, CancellationToken cancellationToken)
    {
        var organization = await createOrganization.ExecuteAsync(request.Name, cancellationToken);
        return Created($"/api/v1/organizations/{organization.Id}", organization);
    }

    [HttpGet("organizations")]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(new { items = await listMyOrganizations.ExecuteAsync(cancellationToken) });

    [HttpGet("organizations/{id:guid}/members")]
    public async Task<IActionResult> Members(Guid id, CancellationToken cancellationToken) =>
        Ok(new { organizationId = id, members = await listOrganizationMembers.ExecuteAsync(id, cancellationToken) });

    [HttpPost("organizations/{id:guid}/invitations")]
    public async Task<IActionResult> Invite(Guid id, [FromBody] InviteMemberRequest request, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<OrganizationRole>(request.Role, ignoreCase: true, out var role))
        {
            throw new ArgumentException("role is not supported.");
        }

        var invitation = await inviteOrganizationMember.ExecuteAsync(id, request.Email, role, cancellationToken);
        return Created($"/api/v1/organizations/{id}/invitations/{invitation.Id}", invitation);
    }

    [HttpPost("organizations/{id:guid}/invitations/{invitationId:guid}/revoke")]
    public async Task<IActionResult> Revoke(Guid id, Guid invitationId, CancellationToken cancellationToken)
    {
        await revokeOrganizationInvitation.ExecuteAsync(id, invitationId, cancellationToken);
        return NoContent();
    }

    [HttpDelete("organizations/{id:guid}/members/{accountId:guid}")]
    public async Task<IActionResult> RemoveMember(Guid id, Guid accountId, CancellationToken cancellationToken)
    {
        await removeOrganizationMember.ExecuteAsync(id, accountId, cancellationToken);
        return NoContent();
    }

    [HttpPost("organization-invitations/accept")]
    public async Task<IActionResult> Accept([FromBody] AcceptInvitationRequest request, CancellationToken cancellationToken) =>
        Ok(await acceptOrganizationInvitation.ExecuteAsync(request.Token, cancellationToken));

    [HttpGet("organizations/{id:guid}/branding")]
    public async Task<IActionResult> GetBranding(Guid id, CancellationToken cancellationToken) =>
        Ok(await getOrganizationBranding.ExecuteAsync(id, cancellationToken));

    [HttpPatch("organizations/{id:guid}/branding")]
    public async Task<IActionResult> PatchBranding(
        Guid id,
        [FromBody] UpdateOrganizationBrandingRequest request,
        CancellationToken cancellationToken) =>
        Ok(await updateOrganizationBranding.ExecuteAsync(
            id,
            new UpdateOrganizationBrandingCommand(
                request.DisplayName,
                request.Address,
                request.Phone,
                request.Email,
                request.Website,
                request.FooterText,
                request.ProfessionalRegistrationText),
            cancellationToken));

    [HttpPost("organizations/{id:guid}/logo")]
    [RequestSizeLimit(2 * 1024 * 1024 + 4096)]
    public async Task<IActionResult> UploadLogo(Guid id, IFormFile file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new ArgumentException("A logo file is required.");
        }

        await using var stream = file.OpenReadStream();
        return Ok(await uploadOrganizationLogo.ExecuteAsync(id, stream, file.ContentType, file.FileName, cancellationToken));
    }

    [HttpGet("organizations/{id:guid}/logo")]
    public async Task<IActionResult> GetLogo(Guid id, CancellationToken cancellationToken)
    {
        var logo = await getOrganizationLogo.ExecuteAsync(id, cancellationToken);
        return File(logo.Content, logo.ContentType, logo.FileName);
    }
}
