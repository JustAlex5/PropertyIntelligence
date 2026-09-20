using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropertyIntelligence.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class Phase2VerticalSliceTests : IAsyncLifetime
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
    public async Task Planning_slice_unions_shared_plans_without_flattening_or_reusing_private_tabu()
    {
        var caseA = await CreateCaseAsync("ישראל ישראלי");
        await IngestTabuAsync(caseA);
        var resolution = await _client.PostAsync($"/api/v1/property-cases/{caseA}/resolution", null);
        Assert.Equal(HttpStatusCode.OK, resolution.StatusCode);
        using var resolutionBody = await resolution.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotEqual(Guid.Empty, resolutionBody!.RootElement.GetProperty("propertyId").GetGuid());

        var collect = await _client.PostAsync($"/api/v1/property-cases/{caseA}/collections/planning", null);
        Assert.Equal(HttpStatusCode.OK, collect.StatusCode);

        var getCollect = await _client.GetAsync($"/api/v1/property-cases/{caseA}/collections/planning");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, getCollect.StatusCode);

        var analysis = await _client.PostAsync($"/api/v1/property-cases/{caseA}/analysis", null);
        Assert.Equal(HttpStatusCode.OK, analysis.StatusCode);
        using var analysisBody = await analysis.Content.ReadFromJsonAsync<JsonDocument>();
        var codes = analysisBody!.RootElement.GetProperty("findings").EnumerateArray()
            .Select(x => x.GetProperty("code").GetString())
            .ToArray();
        Assert.Contains("SellerMatchesRegisteredOwner", codes);
        Assert.Contains("RegisteredMortgageFound", codes);
        Assert.Contains("CautionNoteFound", codes);
        Assert.Contains("IntersectingPlanFound", codes);
        Assert.Contains("ActivePlanningProcedureFound", codes);
        Assert.Contains("XplanCoverageLimitedToOnlinePlans", codes);
        Assert.DoesNotContain(codes, c => c is not null && c.Contains("Applies", StringComparison.OrdinalIgnoreCase));

        var intersecting = analysisBody.RootElement.GetProperty("findings").EnumerateArray()
            .First(x => x.GetProperty("code").GetString() == "IntersectingPlanFound");
        var explanation = intersecting.GetProperty("explanation").GetProperty("parameters").GetRawText();
        Assert.Contains("notInferredFromGeometry", explanation, StringComparison.Ordinal);
        Assert.Contains("ST_Intersects", explanation, StringComparison.Ordinal);
        Assert.DoesNotContain("applies to the property", explanation, StringComparison.OrdinalIgnoreCase);

        var reportResponse = await _client.PostAsync($"/api/v1/property-cases/{caseA}/reports", null);
        Assert.Equal(HttpStatusCode.Created, reportResponse.StatusCode);
        using var reportA = await reportResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("1.4", reportA!.RootElement.GetProperty("schemaVersion").GetString());
        var planning = reportA.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "planning");
        Assert.Equal("SpatialIntersectionIsNotStatutoryApplicability", planning.GetProperty("applicabilityNote").GetProperty("code").GetString());
        Assert.True(planning.GetProperty("plans").GetArrayLength() >= 2);
        Assert.Equal("intersects", planning.GetProperty("plans")[0].GetProperty("spatialRelationship").GetString());
        var reportAId = reportA.RootElement.GetProperty("id").GetGuid();
        var tabuEvidenceA = reportA.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "sourcesAndEvidence")
            .GetProperty("items")
            .EnumerateArray()
            .First(i => i.GetProperty("channel").GetString() == "UserProvided")
            .GetProperty("evidenceId").GetGuid();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        var flattened = await db.Facts.AsNoTracking()
            .Join(db.SpatialEntities, f => f.SpatialEntityId, s => s.Id, (f, s) => new { f.FactType, s.Kind })
            .CountAsync(x => x.FactType == "PlanIdentity" && x.Kind == "SubParcel");
        Assert.Equal(0, flattened);
        var planEvidenceKind = await db.Evidence.AsNoTracking()
            .Join(db.SpatialEntities, e => e.SpatialEntityId, s => s.Id, (e, s) => s.Kind)
            .Where(kind => kind == "Plan")
            .CountAsync();
        Assert.True(planEvidenceKind >= 1);
        Assert.True(await db.Facts.AsNoTracking().AnyAsync(f => f.FactType == "PlanIdentity" && f.PropertyCaseId == null));

        var caseB = await CreateCaseAsync("ישראל ישראלי");
        await IngestTabuAsync(caseB);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseB}/resolution", null)).StatusCode);
        var collectB = await _client.PostAsync($"/api/v1/property-cases/{caseB}/collections/planning", null);
        Assert.Equal(HttpStatusCode.OK, collectB.StatusCode);
        using var collectBBody = await collectB.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.True(collectBBody!.RootElement.GetProperty("reusedEvidenceCount").GetInt32() >= 1);

        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseB}/analysis", null)).StatusCode);
        var reportBResponse = await _client.PostAsync($"/api/v1/property-cases/{caseB}/reports", null);
        using var reportB = await reportBResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var reportBId = reportB!.RootElement.GetProperty("id").GetGuid();
        Assert.NotEqual(reportAId, reportBId);
        var tabuEvidenceB = reportB.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "sourcesAndEvidence")
            .GetProperty("items")
            .EnumerateArray()
            .First(i => i.GetProperty("channel").GetString() == "UserProvided")
            .GetProperty("evidenceId").GetGuid();
        Assert.NotEqual(tabuEvidenceA, tabuEvidenceB);
        using var findingsB = await (await _client.GetAsync($"/api/v1/property-cases/{caseB}/findings")).Content.ReadFromJsonAsync<JsonDocument>();
        var bTabuEvidence = findingsB!.RootElement.GetProperty("findings").EnumerateArray()
            .First(f => f.GetProperty("code").GetString() == "RegisteredMortgageFound")
            .GetProperty("evidence")[0].GetProperty("id").GetGuid();
        Assert.NotEqual(tabuEvidenceA, bTabuEvidence);
    }

    [Fact(Timeout = 180000)]
    public async Task Ambiguous_address_without_tabu_does_not_collect()
    {
        var create = await _client.PostAsJsonAsync("/api/v1/property-cases", new
        {
            address = new { city = "תל אביב-יפו", street = "רחוב רב חלקות", houseNumber = "1" },
            seller = new { name = "ישראל ישראלי" }
        });
        var caseId = (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
        var resolution = await _client.PostAsync($"/api/v1/property-cases/{caseId}/resolution", null);
        using var body = await resolution.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("Ambiguous", body!.RootElement.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("propertyId").ValueKind);
        var collect = await _client.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null);
        Assert.Equal(HttpStatusCode.Conflict, collect.StatusCode);
    }

    [Fact(Timeout = 180000)]
    public async Task Phase1_report_omits_planning_section()
    {
        var caseId = await CreateCaseAsync("ישראל ישראלי");
        await IngestTabuAsync(caseId);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null)).StatusCode);
        using var report = await (await _client.PostAsync($"/api/v1/property-cases/{caseId}/reports", null)).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("1.4", report!.RootElement.GetProperty("schemaVersion").GetString());
        Assert.DoesNotContain(report.RootElement.GetProperty("sections").EnumerateArray(), s => s.GetProperty("id").GetString() == "planning");
    }

    private async Task<Guid> CreateCaseAsync(string seller)
    {
        var create = await _client.PostAsJsonAsync("/api/v1/property-cases", new
        {
            address = new { city = "תל אביב-יפו", street = "שדרות בן גוריון", houseNumber = "10" },
            seller = new { name = seller }
        });
        create.EnsureSuccessStatusCode();
        return (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
    }

    private async Task IngestTabuAsync(Guid caseId)
    {
        var evidence = await _client.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" });
        evidence.EnsureSuccessStatusCode();
    }
}
