using System.Security.Claims;
using System.Text.Json;
using PropertyIntelligence.Api.Contracts;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Identity;

namespace PropertyIntelligence.Api.Authentication;

public sealed class AccountProvisioningMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        IAccountRepository accounts,
        ICurrentActorAccessor actor,
        IClock clock)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var externalId = context.User.FindFirstValue("sub")
                ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(externalId))
            {
                await WriteUnauthenticatedAsync(context);
                return;
            }

            var account = await accounts.GetOrCreateForExternalIdentityAsync(
                Account.ClerkProvider,
                externalId,
                clock.UtcNow,
                context.RequestAborted);
            if (account.Status == AccountStatus.Disabled)
            {
                await WriteUnauthenticatedAsync(context);
                return;
            }

            actor.Set(account.Id, account.ExternalIdentityId);
        }

        await next(context);
    }

    private static async Task WriteUnauthenticatedAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(JsonSerializer.Serialize(new ErrorResponse
        {
            Error = new ErrorBody { Code = "Unauthenticated", Message = "Authentication is required." }
        }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    }
}
