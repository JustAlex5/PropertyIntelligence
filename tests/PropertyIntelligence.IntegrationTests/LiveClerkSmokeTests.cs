using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropertyIntelligence.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class LiveClerkSmokeTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("ghcr.io/baosystems/postgis:16")
        .WithDatabase("propertyintelligence")
        .WithUsername("pi")
        .WithPassword("pi")
        .Build();

    private WebApplicationFactory<Program>? _factory;
    private bool _started;

    public async Task InitializeAsync()
    {
        if (!Enabled)
        {
            return;
        }

        await _postgres.StartAsync();
        _started = true;
        var authority = Required("Clerk__Authority");
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:PropertyIntelligence", _postgres.GetConnectionString());
            builder.UseSetting("Authentication:Mode", "Clerk");
            builder.UseSetting("Clerk:Authority", authority);
            var party = Environment.GetEnvironmentVariable("Clerk__AuthorizedParties__0");
            if (!string.IsNullOrWhiteSpace(party))
            {
                builder.UseSetting("Clerk:AuthorizedParties:0", party);
            }
        });
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        if (_started)
        {
            await _postgres.DisposeAsync();
        }
    }

    [Fact]
    [Trait("Category", "LiveExternal")]
    public async Task Clerk_jwt_jits_account_and_enforces_case_isolation()
    {
        if (!Enabled)
        {
            return;
        }

        var tokenA = Required("CLERK_SMOKE_TOKEN_A");
        var tokenB = Required("CLERK_SMOKE_TOKEN_B");
        var subA = ReadUnverifiedSub(tokenA);
        var factory = _factory ?? throw new InvalidOperationException("Factory was not created.");

        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/me")).StatusCode);
        using var malformed = factory.CreateClient();
        malformed.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-jwt");
        Assert.Equal(HttpStatusCode.Unauthorized, (await malformed.GetAsync("/api/v1/me")).StatusCode);
        using var invalid = factory.CreateClient();
        invalid.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", UnsignedJwt("https://other-instance.clerk.accounts.dev"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await invalid.GetAsync("/api/v1/me")).StatusCode);

        using var userA = BearerClient(factory, tokenA);
        using var firstMe = await userA.GetFromJsonAsync<JsonDocument>("/api/v1/me");
        var accountA = firstMe!.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(subA, firstMe.RootElement.GetProperty("externalIdentityId").GetString());
        using var secondMe = await userA.GetFromJsonAsync<JsonDocument>("/api/v1/me");
        Assert.Equal(accountA, secondMe!.RootElement.GetProperty("id").GetGuid());

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
            var count = await db.Accounts.CountAsync(a =>
                a.ExternalIdentityProvider == "Clerk" && a.ExternalIdentityId == subA);
            Assert.Equal(1, count);
        }

        var created = await userA.PostAsJsonAsync("/api/v1/property-cases", new
        {
            address = new { city = "תל אביב-יפו", street = "שדרות בן גוריון", houseNumber = "10" },
            seller = new { name = "ישראל ישראלי" }
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var caseA = (await created.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await userA.GetAsync($"/api/v1/property-cases/{caseA}")).StatusCode);

        using var userB = BearerClient(factory, tokenB);
        using var meB = await userB.GetFromJsonAsync<JsonDocument>("/api/v1/me");
        var accountB = meB!.RootElement.GetProperty("id").GetGuid();
        Assert.NotEqual(accountA, accountB);
        Assert.Equal(HttpStatusCode.NotFound, (await userB.GetAsync($"/api/v1/property-cases/{caseA}")).StatusCode);

        var grant = await userA.PostAsJsonAsync($"/api/v1/property-cases/{caseA}/access", new
        {
            accountId = accountB,
            role = "Viewer"
        });
        Assert.Equal(HttpStatusCode.Created, grant.StatusCode);
        var grantId = (await grant.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await userB.GetAsync($"/api/v1/property-cases/{caseA}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await userB.PostAsync($"/api/v1/property-cases/{caseA}/collections/planning", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await userA.DeleteAsync($"/api/v1/property-cases/{caseA}/access/{grantId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await userB.GetAsync($"/api/v1/property-cases/{caseA}")).StatusCode);

        if (TryReadUnverifiedClaim(tokenA, "azp", out var azp) && !string.IsNullOrWhiteSpace(azp))
        {
            await using var azpFactory = factory.WithWebHostBuilder(builder =>
                builder.UseSetting("Clerk:AuthorizedParties:0", "https://not-allowed.example"));
            using var rejected = BearerClient(azpFactory, tokenA);
            Assert.Equal(HttpStatusCode.Unauthorized, (await rejected.GetAsync("/api/v1/me")).StatusCode);
        }
    }

    private static bool Enabled =>
        string.Equals(Environment.GetEnvironmentVariable("RUN_LIVE_CLERK"), "1", StringComparison.Ordinal);

    private static string Required(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"{name} is required when RUN_LIVE_CLERK=1.");
        }

        return value;
    }

    private static HttpClient BearerClient(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static string ReadUnverifiedSub(string jwt)
    {
        if (!TryReadUnverifiedClaim(jwt, "sub", out var sub) || string.IsNullOrWhiteSpace(sub))
        {
            throw new InvalidOperationException("CLERK_SMOKE_TOKEN_A must be a compact JWT with a sub claim.");
        }

        return sub;
    }

    private static bool TryReadUnverifiedClaim(string jwt, string claim, out string? value)
    {
        value = null;
        var parts = jwt.Split('.');
        if (parts.Length < 2)
        {
            return false;
        }

        var payload = parts[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
        if (!doc.RootElement.TryGetProperty(claim, out var element))
        {
            return false;
        }

        value = element.GetString();
        return true;
    }

    private static string UnsignedJwt(string issuer)
    {
        static string Segment(string json)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        var header = Segment("""{"alg":"none","typ":"JWT"}""");
        var payload = Segment($"{{\"sub\":\"user_invalid\",\"iss\":\"{issuer}\",\"exp\":4102444800}}");
        return $"{header}.{payload}.";
    }
}
