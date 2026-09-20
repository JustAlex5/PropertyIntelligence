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

public sealed class Phase3VerticalSliceTests : IAsyncLifetime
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
    public async Task Phase3_slice_keeps_claims_private_and_reuses_shared_moch_knowledge()
    {
        var caseA = await CreateAndResolveAsync(_client, "ישראל ישראלי");
        await IngestTabuAsync(_client, caseA);
        var urbanA = await AddClaimAsync(_client, caseA, "UrbanRenewalClaim", "The property is undergoing Pinui-Binui.");
        await AddClaimAsync(_client, caseA, "PermitExpectedSoon", "A building permit is expected soon.");
        await AddClaimAsync(_client, caseA, "AllOwnersSigned", "All owners have signed.");

        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await _client.GetAsync($"/api/v1/property-cases/{caseA}/collections/urban-renewal")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await _client.GetAsync($"/api/v1/property-cases/{caseA}/collections/permits")).StatusCode);

        var collectUr = await _client.PostAsync($"/api/v1/property-cases/{caseA}/collections/urban-renewal", null);
        Assert.Equal(HttpStatusCode.OK, collectUr.StatusCode);
        using var collectUrBody = await collectUr.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("MatchFound", collectUrBody!.RootElement.GetProperty("collectionState").GetString());

        var collectPermits = await _client.PostAsync($"/api/v1/property-cases/{caseA}/collections/permits", null);
        Assert.Equal(HttpStatusCode.OK, collectPermits.StatusCode);
        using var collectPermitsBody = await collectPermits.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("MatchFound", collectPermitsBody!.RootElement.GetProperty("collectionState").GetString());
        Assert.True(collectPermitsBody.RootElement.GetProperty("applicationCount").GetInt32() >= 1);
        Assert.True(collectPermitsBody.RootElement.GetProperty("issuedPermitCount").GetInt32() >= 1);

        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseA}/analysis", null)).StatusCode);
        using var findingsA = await (await _client.GetAsync($"/api/v1/property-cases/{caseA}/findings")).Content.ReadFromJsonAsync<JsonDocument>();
        var codesA = findingsA!.RootElement.GetProperty("findings").EnumerateArray().Select(x => x.GetProperty("code").GetString()).ToArray();
        Assert.Contains("OfficiallyDeclaredUrbanRenewalComplexSpatiallyOverlapsParcel", codesA);
        Assert.Contains("PermitApplicationSpatiallyOverlapsParcel", codesA);
        Assert.Contains("IssuedBuildingPermitSpatiallyOverlapsParcel", codesA);
        Assert.Contains("ConstructionStartDateObserved", codesA);
        Assert.Contains("SellerPinuiBinuiClaimPartiallySupported", codesA);
        Assert.Contains("SellerPermitTimingClaimUnableToVerify", codesA);
        Assert.Contains("SellerSigningClaimUnableToVerify", codesA);
        Assert.Contains("UrbanRenewalPermitCoverageLimitation", codesA);
        Assert.DoesNotContain(codesA, c => c is not null && c.Contains("Verified", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(codesA, c => c == "PropertyIsInUrbanRenewalProject");

        var overlap = findingsA.RootElement.GetProperty("findings").EnumerateArray()
            .First(x => x.GetProperty("code").GetString() == "OfficiallyDeclaredUrbanRenewalComplexSpatiallyOverlapsParcel");
        var overlapJson = overlap.GetProperty("explanation").GetProperty("parameters").GetRawText();
        Assert.Contains("notInferredFromGeometry", overlapJson, StringComparison.Ordinal);
        Assert.Contains("does not establish that the specific unit participates", overlapJson, StringComparison.OrdinalIgnoreCase);

        var reportAResponse = await _client.PostAsync($"/api/v1/property-cases/{caseA}/reports", null);
        Assert.Equal(HttpStatusCode.Created, reportAResponse.StatusCode);
        using var reportA = await reportAResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("1.4", reportA!.RootElement.GetProperty("schemaVersion").GetString());
        Assert.Equal("1.3", reportA.RootElement.GetProperty("ruleSetVersion").GetString());
        var urban = reportA.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "urbanRenewalAndPermits");
        Assert.Equal("SpatialIntersectionIsNotParticipationOrStatutoryApplicability", urban.GetProperty("applicabilityNote").GetProperty("code").GetString());
        Assert.Equal("intersects", urban.GetProperty("declaredComplexes")[0].GetProperty("spatialRelationship").GetString());
        Assert.Equal("notInferredFromGeometry", urban.GetProperty("declaredComplexes")[0].GetProperty("participation").GetString());
        Assert.Equal("MatchFound", urban.GetProperty("sourceCoverage").GetProperty("declaredComplexes").GetProperty("state").GetString());
        Assert.Equal("MatchFound", urban.GetProperty("sourceCoverage").GetProperty("permits").GetProperty("state").GetString());
        Assert.True(urban.GetProperty("permits").GetProperty("applications").GetArrayLength() >= 1);
        Assert.True(urban.GetProperty("permits").GetProperty("issued").GetArrayLength() >= 1);
        Assert.Equal("PermitApplication", urban.GetProperty("permits").GetProperty("applications")[0].GetProperty("kind").GetString());
        Assert.Equal("IssuedBuildingPermit", urban.GetProperty("permits").GetProperty("issued")[0].GetProperty("kind").GetString());
        Assert.True(urban.GetProperty("observedEvents").GetArrayLength() >= 1);
        var claimsChecked = urban.GetProperty("claimsChecked").EnumerateArray().ToArray();
        Assert.Contains(claimsChecked, c => c.GetProperty("claimType").GetString() == "UrbanRenewalClaim" && c.GetProperty("status").GetString() == "PartiallySupported");
        Assert.Contains(claimsChecked, c => c.GetProperty("claimType").GetString() == "PermitExpectedSoon" && c.GetProperty("status").GetString() == "UnableToVerify");
        Assert.Contains(claimsChecked, c => c.GetProperty("claimType").GetString() == "AllOwnersSigned" && c.GetProperty("status").GetString() == "UnableToVerify");
        var reportJson = reportA.RootElement.GetRawText();
        Assert.DoesNotContain("there is no building permit", reportJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("There is no building permit", reportJson, StringComparison.Ordinal);
        var reportAId = reportA.RootElement.GetProperty("id").GetGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
            Assert.Equal(0, await db.Facts.AsNoTracking()
                .Join(db.SpatialEntities, f => f.SpatialEntityId, s => s.Id, (f, s) => new { f.FactType, s.Kind })
                .CountAsync(x => x.FactType == "UrbanRenewalComplexIdentity" && x.Kind == "SubParcel"));
            Assert.True(await db.Facts.AsNoTracking().AnyAsync(f => f.FactType == "UrbanRenewalComplexIdentity" && f.PropertyCaseId == null));
            Assert.True(await db.ObservedEvents.AsNoTracking().AnyAsync());
            Assert.DoesNotContain(await db.Facts.AsNoTracking().Select(f => f.FactType).ToListAsync(),
                t => t.Contains("Participat", StringComparison.OrdinalIgnoreCase));
        }

        var caseB = await CreateAndResolveAsync(_client, "ישראל ישראלי");
        await IngestTabuAsync(_client, caseB);
        using var claimsBBefore = await (await _client.GetAsync($"/api/v1/property-cases/{caseB}/claims")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(0, claimsBBefore!.RootElement.GetProperty("claims").GetArrayLength());
        Assert.DoesNotContain(claimsBBefore.RootElement.GetProperty("claims").EnumerateArray(),
            c => c.GetProperty("id").GetGuid() == urbanA);

        var collectB = await _client.PostAsync($"/api/v1/property-cases/{caseB}/collections/urban-renewal", null);
        using var collectBBody = await collectB.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.True(collectBBody!.RootElement.GetProperty("reusedEvidenceCount").GetInt32() >= 1);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseB}/collections/permits", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseB}/analysis", null)).StatusCode);
        using var reportB = await (await _client.PostAsync($"/api/v1/property-cases/{caseB}/reports", null)).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotEqual(reportAId, reportB!.RootElement.GetProperty("id").GetGuid());
        var claimsCheckedB = reportB.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "urbanRenewalAndPermits")
            .GetProperty("claimsChecked");
        Assert.Equal(0, claimsCheckedB.GetArrayLength());
        using var claimsBAfter = await (await _client.GetAsync($"/api/v1/property-cases/{caseB}/claims")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(0, claimsBAfter!.RootElement.GetProperty("claims").GetArrayLength());
    }

    [Fact(Timeout = 180000)]
    public async Task Phase2_only_report_omits_urban_renewal_section()
    {
        var caseId = await CreateAndResolveAsync(_client, "ישראל ישראלי");
        await IngestTabuAsync(_client, caseId);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null)).StatusCode);
        using var report = await (await _client.PostAsync($"/api/v1/property-cases/{caseId}/reports", null)).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("1.4", report!.RootElement.GetProperty("schemaVersion").GetString());
        Assert.DoesNotContain(report.RootElement.GetProperty("sections").EnumerateArray(), s => s.GetProperty("id").GetString() == "urbanRenewalAndPermits");
        Assert.DoesNotContain("no urban renewal", report.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("no permit", report.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<Guid> CreateAndResolveAsync(HttpClient client, string seller)
    {
        var create = await client.PostAsJsonAsync("/api/v1/property-cases", new
        {
            address = new { city = "תל אביב-יפו", street = "שדרות בן גוריון", houseNumber = "10" },
            seller = new { name = seller }
        });
        create.EnsureSuccessStatusCode();
        var caseId = (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/property-cases/{caseId}/resolution", null)).StatusCode);
        return caseId;
    }

    private static async Task IngestTabuAsync(HttpClient client, Guid caseId)
    {
        (await client.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" }))
            .EnsureSuccessStatusCode();
    }

    private static async Task<Guid> AddClaimAsync(HttpClient client, Guid caseId, string claimType, string statement)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/claims", new
        {
            claimType,
            statement,
            assertedBy = "Seller"
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
    }
}
