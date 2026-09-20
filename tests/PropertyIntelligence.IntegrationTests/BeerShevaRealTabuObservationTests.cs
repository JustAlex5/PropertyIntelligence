using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropertyIntelligence.Application;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Infrastructure.Parsing;
using PropertyIntelligence.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class BeerShevaRealTabuObservationTests
{
    public const string LiveFlag = "RUN_REAL_TABU";

    [Fact]
    [Trait("Category", "LiveExternal")]
    public void Existing_mock_parser_rejects_the_real_official_pdf_as_is()
    {
        if (!Enabled())
        {
            return;
        }

        var pdf = RequirePdf();
        var parser = new MockTabuParser();
        var utf8 = Encoding.UTF8.GetString(File.ReadAllBytes(pdf));
        var failed = Assert.Throws<UnprocessableException>(() => parser.Parse(utf8));
        Assert.Equal("ParseFailed", failed.Code);

        var jsonAttempt = Assert.Throws<UnprocessableException>(() => parser.Parse("{not-a-tabu}"));
        Assert.Equal("ParseFailed", jsonAttempt.Code);
    }

    [Fact(Timeout = 300000)]
    [Trait("Category", "LiveExternal")]
    public async Task Existing_ingest_analyze_report_path_stops_before_private_tabu_facts()
    {
        if (!Enabled())
        {
            return;
        }

        _ = RequirePdf();
        var postgres = new PostgreSqlBuilder()
            .WithImage("ghcr.io/baosystems/postgis:16")
            .WithDatabase("propertyintelligence")
            .WithUsername("pi")
            .WithPassword("pi")
            .Build();
        await postgres.StartAsync();
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.UseSetting("ConnectionStrings:PropertyIntelligence", postgres.GetConnectionString());
                builder.UseSetting("Authentication:Mode", "Test");
                builder.UseSetting("Collectors:CadastreSource", CadastreSourceGuard.LiveSoiWfs);
                builder.UseSetting("Collectors:AddressResolutionSource", CadastreSourceGuard.Unavailable);
                builder.UseSetting("Collectors:PlanningSource", "LiveXplan");
                builder.UseSetting("Collectors:UrbanRenewalSource", "Empty");
                builder.UseSetting("Collectors:PermitSource", "Empty");
                builder.UseSetting("Collectors:PersistLiveGovernmentPayloads", "true");
            });
            using var client = TestAuth.CreateClient(factory);
            var create = await client.PostAsJsonAsync("/api/v1/property-cases", new
            {
                address = new { city = "באר שבע", street = "רחבת רד\"ק", houseNumber = "16" },
                seller = new { name = "Observation Seller" }
            });
            create.EnsureSuccessStatusCode();
            var caseId = (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();

            using var validation = await (await client.PostAsJsonAsync(
                $"/api/v1/property-cases/{caseId}/cadastral-validation",
                new { gush = "38103", gushSuffix = "0", parcel = "20" })).Content.ReadFromJsonAsync<JsonDocument>();
            Assert.Equal("Validated", validation!.RootElement.GetProperty("status").GetString());
            var parcelId = validation.RootElement.GetProperty("parcelSpatialEntityId").GetGuid();
            Assert.False(validation.RootElement.GetProperty("isFixture").GetBoolean());

            var planning = await client.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null);
            planning.EnsureSuccessStatusCode();
            using var planningBody = await planning.Content.ReadFromJsonAsync<JsonDocument>();

            var ingestUnknown = await client.PostAsJsonAsync(
                $"/api/v1/property-cases/{caseId}/evidence",
                new { fixtureId = "real-official-tabu-pdf" });
            Assert.Equal(HttpStatusCode.NotFound, ingestUnknown.StatusCode);
            using var ingestError = await ingestUnknown.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.Equal("FixtureNotFound", ingestError!.RootElement.GetProperty("error").GetProperty("code").GetString());

            var analyze = await client.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null);
            Assert.Equal(HttpStatusCode.Conflict, analyze.StatusCode);
            using var analyzeError = await analyze.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.Equal("NoEvidence", analyzeError!.RootElement.GetProperty("error").GetProperty("code").GetString());

            var report = await client.PostAsync($"/api/v1/property-cases/{caseId}/reports", null);
            Assert.Equal(HttpStatusCode.Conflict, report.StatusCode);
            using var reportError = await report.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.Equal("CaseNotAnalyzed", reportError!.RootElement.GetProperty("error").GetProperty("code").GetString());

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
                var parcel = await db.SpatialEntities.AsNoTracking().SingleAsync(x => x.Id == parcelId);
                Assert.Equal("Parcel", parcel.Kind);
                Assert.Equal("38103/20", parcel.NaturalKey);
                var privateLandRegistry = await db.Evidence.AsNoTracking()
                    .CountAsync(x => x.PropertyCaseId == caseId);
                Assert.Equal(0, privateLandRegistry);
                var sharedOnParcel = await db.Evidence.AsNoTracking()
                    .CountAsync(x => x.SpatialEntityId == parcelId && x.PropertyCaseId == null);
                Assert.True(sharedOnParcel >= 1);
                Assert.Equal(0, await db.Facts.AsNoTracking().CountAsync(x => x.PropertyCaseId == caseId));
                Assert.Equal(0, await db.Findings.AsNoTracking().CountAsync(x => x.PropertyCaseId == caseId));
                Assert.Equal(0, await db.Reports.AsNoTracking().CountAsync(x => x.PropertyCaseId == caseId));
                Assert.Equal(0, await db.ReportPdfs.AsNoTracking().CountAsync());
            }

            WriteObservation(new
            {
                retrievedAt = DateTimeOffset.UtcNow,
                highestStage = "CadastralValidatedPlusXplanCollected",
                ingestPath = "POST /api/v1/property-cases/{id}/evidence fixtureId only",
                ingestResult = "FixtureNotFound",
                parser = "MockTabuParser",
                parserResult = "ParseFailed on real PDF bytes",
                analysis = "NoEvidence",
                report = "CaseNotAnalyzed",
                pdf = "not generated",
                soi = new { status = "Validated", naturalKey = "38103/20", parcelSpatialEntityId = parcelId },
                xplan = JsonSerializer.Deserialize<JsonElement>(planningBody!.RootElement.GetRawText()),
                moch = "NotCollected",
                beerShevaPermits = "NotCollected",
                privateTabuEvidenceCount = 0,
                identityGate = "not reached; AnalyzePropertyCase does not compare Tabu Gush/Parcel to the validated SpatialEntity",
                apartmentNumberInference = "not implemented; must not be added. SubParcel 8 coinciding with apartment 8 is not a rule."
            });
        }
        finally
        {
            await postgres.DisposeAsync();
        }
    }

    private static bool Enabled() =>
        string.Equals(Environment.GetEnvironmentVariable(LiveFlag), "1", StringComparison.Ordinal);

    private static string RequirePdf()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
        {
            dir = dir.Parent;
        }

        var path = Path.Combine(dir?.FullName ?? "", "data", "נסח.pdf");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Gated real Tabu PDF is missing under gitignored data/.");
        }

        return path;
    }

    private static void WriteObservation(object payload)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            return;
        }

        var path = Path.Combine(dir.FullName, "testdata", "live-validation", "beer-sheva-real-tabu-observation.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
    }
}
