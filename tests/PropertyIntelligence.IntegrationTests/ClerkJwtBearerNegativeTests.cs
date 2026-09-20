using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class ClerkJwtBearerNegativeTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("ghcr.io/baosystems/postgis:16")
        .WithDatabase("propertyintelligence")
        .WithUsername("pi")
        .WithPassword("pi")
        .Build();

    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:PropertyIntelligence", _postgres.GetConnectionString());
            builder.UseSetting("Authentication:Mode", "Clerk");
            builder.UseSetting("Clerk:Authority", "https://clerk.example.invalid");
            builder.UseSetting("Clerk:AuthorizedParties:0", "http://localhost:3000");
        });
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact(Timeout = 180000)]
    public async Task Clerk_mode_rejects_missing_and_malformed_bearer_tokens()
    {
        using var anonymous = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/me")).StatusCode);

        using var malformed = _factory.CreateClient();
        malformed.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-jwt");
        Assert.Equal(HttpStatusCode.Unauthorized, (await malformed.GetAsync("/api/v1/me")).StatusCode);

        using var testHeader = _factory.CreateClient();
        testHeader.DefaultRequestHeaders.Add("X-Test-User", "user_must_not_bypass_clerk");
        Assert.Equal(HttpStatusCode.Unauthorized, (await testHeader.GetAsync("/api/v1/me")).StatusCode);
    }
}
