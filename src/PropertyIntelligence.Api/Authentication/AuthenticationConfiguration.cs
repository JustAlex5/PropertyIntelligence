using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace PropertyIntelligence.Api.Authentication;

public static class AuthenticationConfiguration
{
    public const string ModeTest = "Test";
    public const string ModeClerk = "Clerk";

    public static IServiceCollection AddPropertyIntelligenceAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var mode = configuration["Authentication:Mode"];
        if (string.IsNullOrWhiteSpace(mode))
        {
            mode = environment.IsEnvironment("Test") || environment.IsDevelopment() ? ModeTest : ModeClerk;
        }

        if (mode.Equals(ModeTest, StringComparison.OrdinalIgnoreCase))
        {
            if (environment.IsProduction())
            {
                throw new InvalidOperationException("Test authentication cannot be enabled in Production.");
            }

            services.AddAuthentication(TestAuthenticationHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(
                    TestAuthenticationHandler.SchemeName,
                    _ => { });
            return services;
        }

        if (!mode.Equals(ModeClerk, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Unknown Authentication:Mode '{mode}'.");
        }

        var authority = configuration["Clerk:Authority"]?.Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(authority))
        {
            throw new InvalidOperationException("Clerk:Authority is required when Authentication:Mode=Clerk.");
        }
        var authorizedParties = configuration.GetSection("Clerk:AuthorizedParties").Get<string[]>() ?? [];

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = authority;
                options.MetadataAddress = $"{authority}/.well-known/openid-configuration";
                options.RequireHttpsMetadata = !environment.IsDevelopment();
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = authority,
                    ValidateAudience = false,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    NameClaimType = "sub",
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        var sub = context.Principal?.FindFirstValue("sub");
                        if (string.IsNullOrWhiteSpace(sub))
                        {
                            context.Fail("A subject claim is required.");
                            return Task.CompletedTask;
                        }

                        var azp = context.Principal?.FindFirstValue("azp");
                        if (!string.IsNullOrWhiteSpace(azp)
                            && authorizedParties.Length > 0
                            && !authorizedParties.Contains(azp, StringComparer.Ordinal))
                        {
                            context.Fail("The authorized party is not allowed.");
                        }

                        return Task.CompletedTask;
                    }
                };
            });
        return services;
    }
}
