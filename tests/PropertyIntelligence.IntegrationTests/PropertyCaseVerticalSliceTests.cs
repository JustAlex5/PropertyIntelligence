using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class PropertyCaseVerticalSliceTests : IAsyncLifetime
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
    public async Task Vertical_slice_produces_expected_findings_and_report()
    {
        var create = await _client.PostAsJsonAsync("/api/v1/property-cases", new
        {
            address = new { city = "תל אביב-יפו", street = "שדרות בן גוריון", houseNumber = "10" },
            seller = new { name = "ישראל ישראלי" }
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var created = await create.Content.ReadFromJsonAsync<JsonDocument>();
        var caseId = created!.RootElement.GetProperty("id").GetGuid();

        var evidence = await _client.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" });
        Assert.Equal(HttpStatusCode.Created, evidence.StatusCode);

        var analysis = await _client.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null);
        Assert.Equal(HttpStatusCode.OK, analysis.StatusCode);
        using var analysisBody = await analysis.Content.ReadFromJsonAsync<JsonDocument>();
        var codes = analysisBody!.RootElement.GetProperty("findings").EnumerateArray()
            .Select(x => x.GetProperty("code").GetString())
            .ToArray();
        Assert.Contains("SellerMatchesRegisteredOwner", codes);
        Assert.Contains("RegisteredMortgageFound", codes);
        Assert.Contains("CautionNoteFound", codes);
        Assert.DoesNotContain(codes, c => c is not null && c.Contains("Valid", StringComparison.OrdinalIgnoreCase));

        var reportResponse = await _client.PostAsync($"/api/v1/property-cases/{caseId}/reports", null);
        Assert.Equal(HttpStatusCode.Created, reportResponse.StatusCode);
        using var report = await reportResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("1.4", report!.RootElement.GetProperty("schemaVersion").GetString());
        Assert.Equal("NotALegalOpinion", report.RootElement.GetProperty("disclaimer").GetProperty("code").GetString());
        var hashes = report.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "sourcesAndEvidence")
            .GetProperty("items")[0];
        Assert.Equal("UserProvided", hashes.GetProperty("channel").GetString());
        Assert.Equal("OfficialRegistry", hashes.GetProperty("authorityClass").GetString());
        Assert.False(string.IsNullOrWhiteSpace(hashes.GetProperty("contentHash").GetString()));

        var getReport = await _client.GetAsync($"/api/v1/property-cases/{caseId}/report");
        Assert.Equal(HttpStatusCode.OK, getReport.StatusCode);
    }
}
