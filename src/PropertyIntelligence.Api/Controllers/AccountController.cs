using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PropertyIntelligence.Api.Contracts;
using PropertyIntelligence.Application.Identity;
using PropertyIntelligence.Domain;

namespace PropertyIntelligence.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/me")]
public sealed class AccountController(GetCurrentAccount getCurrentAccount, UpdateCurrentAccount updateCurrentAccount) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Ok(await getCurrentAccount.ExecuteAsync(cancellationToken));

    [HttpPatch]
    public async Task<IActionResult> Update([FromBody] UpdateAccountRequest request, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<UsageType>(request.PreferredUsageType, ignoreCase: true, out var usage))
        {
            throw new ArgumentException("preferredUsageType is not supported.");
        }

        ProfessionalType? professionalType = null;
        if (!string.IsNullOrWhiteSpace(request.ProfessionalType))
        {
            if (!Enum.TryParse(request.ProfessionalType, ignoreCase: true, out ProfessionalType parsed))
            {
                throw new ArgumentException("professionalType is not supported.");
            }

            professionalType = parsed;
        }

        return Ok(await updateCurrentAccount.ExecuteAsync(new UpdateAccountProfileCommand(usage, professionalType), cancellationToken));
    }
}
