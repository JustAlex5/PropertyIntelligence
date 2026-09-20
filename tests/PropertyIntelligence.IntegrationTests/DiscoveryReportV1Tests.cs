using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropertyIntelligence.Infrastructure.Fixtures;
using PropertyIntelligence.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class DiscoveryReportV1Tests : IAsyncLifetime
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
    public async Task Golden_discovery_flow_uses_parcel_38103_20_without_tabu()
    {
        var caseId = await CreateDiscoveryCaseAsync();
        using var created = await (await _client.GetAsync($"/api/v1/property-cases/{caseId}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(JsonValueKind.Null, created!.RootElement.GetProperty("seller").ValueKind);
        Assert.Equal(JsonValueKind.Null, created.RootElement.GetProperty("propertyId").ValueKind);
        Assert.Equal(JsonValueKind.Null, created.RootElement.GetProperty("parcel").ValueKind);

        using var bound = await ValidateParcelAsync(caseId);
        Assert.Equal("Validated", bound.RootElement.GetProperty("status").GetString());
        Assert.Equal("38103/20", bound.RootElement.GetProperty("identity").GetProperty("naturalKey").GetString());
        Assert.Equal("NotValidatedInThisSlice", bound.RootElement.GetProperty("addressAssociation").GetString());

        using var afterBind = await (await _client.GetAsync($"/api/v1/property-cases/{caseId}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotEqual(Guid.Empty, afterBind!.RootElement.GetProperty("resolvedParcelSpatialEntityId").GetGuid());
        Assert.Equal(JsonValueKind.Null, afterBind.RootElement.GetProperty("propertyId").ValueKind);
        Assert.Equal(JsonValueKind.Null, afterBind.RootElement.GetProperty("parcel").ValueKind);

        var collect = await _client.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null);
        Assert.Equal(HttpStatusCode.OK, collect.StatusCode);
        using var collectBody = await collect.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("MatchFound", collectBody!.RootElement.GetProperty("collectionState").GetString());
        Assert.Equal(9, collectBody.RootElement.GetProperty("planCount").GetInt32());

        var suAnalyze = await _client.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null);
        Assert.Equal(HttpStatusCode.Conflict, suAnalyze.StatusCode);

        var analyze = await _client.PostAsync($"/api/v1/property-cases/{caseId}/analysis?reportType=Discovery", null);
        Assert.Equal(HttpStatusCode.OK, analyze.StatusCode);
        using var analysisBody = await analyze.Content.ReadFromJsonAsync<JsonDocument>();
        var codes = analysisBody!.RootElement.GetProperty("findings").EnumerateArray()
            .Select(x => x.GetProperty("code").GetString())
            .ToArray();
        Assert.Contains("IntersectingPlanFound", codes);
        Assert.Contains("XplanCoverageLimitedToOnlinePlans", codes);
        Assert.DoesNotContain("SellerMatchesRegisteredOwner", codes);
        Assert.DoesNotContain("RegisteredMortgageFound", codes);

        var reportResponse = await _client.PostAsync($"/api/v1/property-cases/{caseId}/reports?reportType=Discovery", null);
        Assert.Equal(HttpStatusCode.Created, reportResponse.StatusCode);
        using var report = await reportResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(report);
        AssertDiscoverySnapshot(report);

        var reportId = report.RootElement.GetProperty("id").GetGuid();
        var pdfCreate = await _client.PostAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf", null);
        Assert.Equal(HttpStatusCode.OK, pdfCreate.StatusCode);
        var pdfBytes = await (await _client.GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf")).Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdfBytes, 0, 4));
        Assert.True(pdfBytes.Length > 1000);
        Assert.DoesNotContain("Private Owner Secret", Encoding.UTF8.GetString(pdfBytes), StringComparison.Ordinal);
    }

    [Fact(Timeout = 180000)]
    public async Task Later_tabu_on_same_case_does_not_enrich_a_second_discovery_report()
    {
        var caseId = await CreateDiscoveryCaseAsync();
        (await ValidateParcelAsync(caseId)).Dispose();
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseId}/analysis?reportType=Discovery", null)).StatusCode);

        var first = await _client.PostAsync($"/api/v1/property-cases/{caseId}/reports?reportType=Discovery", null);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        using var discovery1 = await first.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(discovery1);
        AssertDiscoverySnapshot(discovery1);
        var discovery1Id = discovery1.RootElement.GetProperty("id").GetGuid();

        using var ingest = await UploadTabuAsync(caseId, SyntheticTabuPdfSpec.MatchingGoldenParcel());
        Assert.Equal(HttpStatusCode.Created, ingest.StatusCode);
        using var ingestBody = await ingest.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains("RegisteredOwnership", ingestBody!.RootElement.GetProperty("factTypes").EnumerateArray().Select(x => x.GetString()));

        var suAnalyze = await _client.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null);
        Assert.Equal(HttpStatusCode.OK, suAnalyze.StatusCode);
        using var suFindings = await suAnalyze.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Contains(
            suFindings!.RootElement.GetProperty("findings").EnumerateArray().Select(x => x.GetProperty("code").GetString()),
            code => code == "IntersectingPlanFound");

        var suReportResponse = await _client.PostAsync($"/api/v1/property-cases/{caseId}/reports", null);
        Assert.Equal(HttpStatusCode.Created, suReportResponse.StatusCode);
        using var suReport = await suReportResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("1.4", suReport!.RootElement.GetProperty("schemaVersion").GetString());
        Assert.False(suReport.RootElement.TryGetProperty("reportType", out _));
        var suRaw = suReport.RootElement.GetRawText();
        Assert.Contains("Private Owner Secret", suRaw, StringComparison.Ordinal);
        Assert.Contains("\"id\":\"ownership\"", suRaw, StringComparison.Ordinal);

        var second = await _client.PostAsync($"/api/v1/property-cases/{caseId}/reports?reportType=Discovery", null);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        using var discovery2 = await second.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(discovery2);
        AssertDiscoverySnapshot(discovery2);
        Assert.NotEqual(discovery1Id, discovery2.RootElement.GetProperty("id").GetGuid());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        Assert.True(await db.Facts.AsNoTracking().AnyAsync(f => f.PropertyCaseId == caseId && f.FactType == "RegisteredOwnership"));
        Assert.True(await db.Evidence.AsNoTracking().AnyAsync(e => e.PropertyCaseId == caseId && e.ParserId == "OfficialTabuPdfParser"));
    }

    private async Task<Guid> CreateDiscoveryCaseAsync()
    {
        var create = await _client.PostAsJsonAsync("/api/v1/property-cases", new
        {
            address = new { city = "באר שבע", street = "רחבת רד\"ק", houseNumber = "16" }
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        return (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<JsonDocument> ValidateParcelAsync(Guid caseId)
    {
        var response = await _client.PostAsJsonAsync(
            $"/api/v1/property-cases/{caseId}/cadastral-validation",
            new { gush = "38103", gushSuffix = "0", parcel = "20" });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonDocument>())!;
    }

    private async Task<HttpResponseMessage> UploadTabuAsync(Guid caseId, SyntheticTabuPdfSpec spec)
    {
        var bytes = SyntheticTabuPdfFactory.Create(spec);
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "file", "synthetic-tabu.pdf");
        return await _client.PostAsync($"/api/v1/property-cases/{caseId}/land-registry-extracts", content);
    }

    private static void AssertDiscoverySnapshot(JsonDocument report)
    {
        Assert.Equal("1.5", report.RootElement.GetProperty("schemaVersion").GetString());
        Assert.Equal("Discovery", report.RootElement.GetProperty("reportType").GetString());
        var raw = report.RootElement.GetRawText();
        Assert.DoesNotContain("Private Owner Secret", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("\"id\":\"ownership\"", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("\"id\":\"encumbrances\"", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("RegisteredOwnership", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("\"subParcel\":\"8\"", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("\"id\":\"sourcesAndEvidence\"", raw, StringComparison.Ordinal);

        var identification = report.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "propertyIdentification");
        Assert.Equal("38103", identification.GetProperty("cadastralParcel").GetProperty("gush").GetString());
        Assert.Equal("0", identification.GetProperty("cadastralParcel").GetProperty("gushSuffix").GetString());
        Assert.Equal("20", identification.GetProperty("cadastralParcel").GetProperty("parcel").GetString());
        Assert.False(identification.TryGetProperty("parcel", out _));

        var planning = report.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "planning");
        Assert.True(planning.GetProperty("customerSummary").GetProperty("intersectingPlanCount").GetInt32() >= 9);
        Assert.Contains(
            planning.GetProperty("plans").EnumerateArray().Select(p => p.GetProperty("planNumber").GetString()),
            number => number == "605-1059401");
        Assert.True(planning.GetProperty("groups").GetArrayLength() < planning.GetProperty("plans").GetArrayLength());

        var coverage = report.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "coverage")
            .GetProperty("items")
            .EnumerateArray()
            .ToDictionary(x => x.GetProperty("id").GetString()!);
        Assert.Equal("Collected", coverage["soi"].GetProperty("state").GetString());
        Assert.Equal("Collected", coverage["xplan"].GetProperty("state").GetString());
        Assert.Equal("NotCollected", coverage["moch"].GetProperty("state").GetString());
        Assert.Equal("NotCollected", coverage["permits"].GetProperty("state").GetString());
        Assert.Equal("NotCollected", coverage["transactions"].GetProperty("state").GetString());
        Assert.Equal("NotCollected", coverage["tabu"].GetProperty("state").GetString());
        Assert.Equal("OutOfScope", coverage["tabu"].GetProperty("qualifier").GetString());
        Assert.Contains("טרם נבדק", coverage["moch"].GetProperty("customerWording").GetString());
        Assert.Contains("אינו חלק", coverage["tabu"].GetProperty("customerWording").GetString());
        Assert.Contains("אומתה מול מקור רשמי", coverage["soi"].GetProperty("customerWording").GetString());

        var review = report.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "itemsRequiringReview")
            .GetProperty("customerItems");
        Assert.Contains(
            review.EnumerateArray().Select(item => item.GetProperty("customerLabel").GetString()),
            label => label is not null && label.Contains("605-0999991", StringComparison.Ordinal));
    }
}
