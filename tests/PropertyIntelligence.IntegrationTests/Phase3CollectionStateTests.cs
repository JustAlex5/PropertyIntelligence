using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class Phase3CollectedNoMatchTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("ghcr.io/baosystems/postgis:16")
        .WithDatabase("propertyintelligence")
        .WithUsername("pi")
        .WithPassword("pi")
        .Build();

    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:PropertyIntelligence", _postgres.GetConnectionString());
            builder.UseSetting("Collectors:UrbanRenewalSource", "Empty");
            builder.UseSetting("Collectors:PermitSource", "Empty");
            TestAuth.Configure(builder);
        });
        _client = TestAuth.CreateClient(_factory);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact(Timeout = 180000)]
    public async Task Empty_collectors_record_collected_no_match_without_negative_permit_fact()
    {
        var create = await _client.PostAsJsonAsync("/api/v1/property-cases", new
        {
            address = new { city = "תל אביב-יפו", street = "שדרות בן גוריון", houseNumber = "10" },
            seller = new { name = "ישראל ישראלי" }
        });
        var caseId = (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseId}/resolution", null)).StatusCode);
        (await _client.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" }))
            .EnsureSuccessStatusCode();

        using var ur = await (await _client.PostAsync($"/api/v1/property-cases/{caseId}/collections/urban-renewal", null)).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("CollectedNoMatch", ur!.RootElement.GetProperty("collectionState").GetString());
        using var permits = await (await _client.PostAsync($"/api/v1/property-cases/{caseId}/collections/permits", null)).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("CollectedNoMatch", permits!.RootElement.GetProperty("collectionState").GetString());
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null)).StatusCode);
        using var report = await (await _client.PostAsync($"/api/v1/property-cases/{caseId}/reports", null)).Content.ReadFromJsonAsync<JsonDocument>();
        var urban = report!.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "urbanRenewalAndPermits");
        Assert.Equal("CollectedNoMatch", urban.GetProperty("sourceCoverage").GetProperty("declaredComplexes").GetProperty("state").GetString());
        Assert.Equal("CollectedNoMatch", urban.GetProperty("sourceCoverage").GetProperty("permits").GetProperty("state").GetString());
        var wording = urban.GetProperty("permits").GetProperty("noneFoundWording").GetString();
        Assert.Contains("No permit application or issued permit was found in Tel Aviv IView2 layer 772", wording, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not a determination that no permit exists", wording, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("There is no building permit", report.RootElement.GetRawText(), StringComparison.Ordinal);
    }
}

public sealed class Phase3CollectionFailedTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("ghcr.io/baosystems/postgis:16")
        .WithDatabase("propertyintelligence")
        .WithUsername("pi")
        .WithPassword("pi")
        .Build();

    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:PropertyIntelligence", _postgres.GetConnectionString());
            builder.UseSetting("Collectors:PermitSource", "Failing");
            TestAuth.Configure(builder);
        });
        _client = TestAuth.CreateClient(_factory);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact(Timeout = 180000)]
    public async Task Failed_permit_collection_is_recorded_without_absence_claim()
    {
        var create = await _client.PostAsJsonAsync("/api/v1/property-cases", new
        {
            address = new { city = "תל אביב-יפו", street = "שדרות בן גוריון", houseNumber = "10" },
            seller = new { name = "ישראל ישראלי" }
        });
        var caseId = (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseId}/resolution", null)).StatusCode);
        var response = await _client.PostAsync($"/api/v1/property-cases/{caseId}/collections/permits", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        (await _client.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" }))
            .EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null)).StatusCode);
        using var report = await (await _client.PostAsync($"/api/v1/property-cases/{caseId}/reports", null)).Content.ReadFromJsonAsync<JsonDocument>();
        var urban = report!.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "urbanRenewalAndPermits");
        Assert.Equal("Failed", urban.GetProperty("sourceCoverage").GetProperty("permits").GetProperty("state").GetString());
        Assert.Contains("failed", urban.GetProperty("permits").GetProperty("failedWording").GetString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("There is no building permit", report.RootElement.GetRawText(), StringComparison.Ordinal);
    }
}
