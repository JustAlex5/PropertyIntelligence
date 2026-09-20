using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Infrastructure.Parsing;
using PropertyIntelligence.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class BeerShevaRealTabuIngestionTests
{
    public const string LiveFlag = "RUN_REAL_TABU";

    [Fact(Timeout = 300000)]
    [Trait("Category", "LiveExternal")]
    public async Task Real_official_pdf_ingests_against_validated_soi_parcel()
    {
        if (!Enabled())
        {
            return;
        }

        var pdfPath = RequirePdf();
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
                builder.UseSetting("Collectors:PlanningSource", "Empty");
                builder.UseSetting("Collectors:UrbanRenewalSource", "Empty");
                builder.UseSetting("Collectors:PermitSource", "Empty");
                builder.UseSetting("Collectors:PersistLiveGovernmentPayloads", "true");
            });
            using var client = TestAuth.CreateClient(factory);
            var create = await client.PostAsJsonAsync("/api/v1/property-cases", new
            {
                address = new { city = "באר שבע", street = "רחבת רד\"ק", houseNumber = "16" },
                seller = new { name = "Ingestion Seller" }
            });
            create.EnsureSuccessStatusCode();
            var caseId = (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();

            using var validation = await (await client.PostAsJsonAsync(
                $"/api/v1/property-cases/{caseId}/cadastral-validation",
                new { gush = "38103", gushSuffix = "0", parcel = "20" })).Content.ReadFromJsonAsync<JsonDocument>();
            Assert.Equal("Validated", validation!.RootElement.GetProperty("status").GetString());

            using var pdfContent = new MultipartFormDataContent();
            var fileBytes = await File.ReadAllBytesAsync(pdfPath);
            var file = new ByteArrayContent(fileBytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            pdfContent.Add(file, "file", "tabu.pdf");
            using var ingest = await client.PostAsync($"/api/v1/property-cases/{caseId}/land-registry-extracts", pdfContent);
            Assert.Equal(HttpStatusCode.Created, ingest.StatusCode);
            using var ingestBody = await ingest.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.True(ingestBody!.RootElement.GetProperty("identityAccepted").GetBoolean());
            Assert.Equal("38103", ingestBody.RootElement.GetProperty("gush").GetString());
            Assert.Equal("20", ingestBody.RootElement.GetProperty("parcel").GetString());
            Assert.Equal("8", ingestBody.RootElement.GetProperty("subParcel").GetString());
            Assert.Equal(OfficialTabuPdfParser.Id, ingestBody.RootElement.GetProperty("parserId").GetString());
            Assert.Equal("NotParsed", ingestBody.RootElement.GetProperty("sectionCoverage").GetProperty("mortgages").GetString());
            Assert.Equal("Parsed", ingestBody.RootElement.GetProperty("sectionCoverage").GetProperty("easements").GetString());
            Assert.Equal("Parsed", ingestBody.RootElement.GetProperty("sectionCoverage").GetProperty("remarks").GetString());
            Assert.DoesNotContain("storageKey", ingestBody.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
                var privateFacts = await db.Facts.AsNoTracking().Where(f => f.PropertyCaseId == caseId).ToListAsync();
                Assert.Contains(privateFacts, f => f.FactType == "ParcelIdentity");
                Assert.Contains(privateFacts, f => f.FactType == "RegisteredOwnership");
                Assert.Contains(privateFacts, f => f.FactType == "RegisteredUnitCharacteristics");
                Assert.Contains(privateFacts, f => f.FactType == "RegisteredEasement");
                Assert.Contains(privateFacts, f => f.FactType == "RegisteredRemark");
                Assert.DoesNotContain(privateFacts, f => f.FactType == "EncumbranceAbsenceInExtract");
                Assert.All(privateFacts, f => Assert.Null(f.SpatialEntityId));
                var unit = privateFacts.Single(f => f.FactType == "RegisteredUnitCharacteristics").Payload;
                using var unitJson = JsonDocument.Parse(unit);
                Assert.True(unitJson.RootElement.TryGetProperty("areaSquareMeters", out var area));
                Assert.True(area.GetDecimal() > 0);
                Assert.True(unitJson.RootElement.TryGetProperty("commonPropertyShare", out var share));
                Assert.Equal(8, share.GetProperty("numerator").GetInt32());
                Assert.Equal(224, share.GetProperty("denominator").GetInt32());
                Assert.True(unitJson.RootElement.TryGetProperty("unitDescription", out var description));
                Assert.False(string.IsNullOrWhiteSpace(description.GetString()));
                Assert.True(unitJson.RootElement.TryGetProperty("floorDescription", out var floor));
                Assert.False(string.IsNullOrWhiteSpace(floor.GetString()));
                var ownership = privateFacts.Single(f => f.FactType == "RegisteredOwnership").Payload;
                using var ownershipJson = JsonDocument.Parse(ownership);
                Assert.Equal(1, ownershipJson.RootElement.GetProperty("share").GetProperty("numerator").GetInt32());
                Assert.Equal(1, ownershipJson.RootElement.GetProperty("share").GetProperty("denominator").GetInt32());
                Assert.True(ownershipJson.RootElement.TryGetProperty("ownerDisplayName", out var ownerName));
                Assert.False(string.IsNullOrWhiteSpace(ownerName.GetString()));
                Assert.Equal(1, await db.Evidence.CountAsync(e => e.PropertyCaseId == caseId && e.ContentType == "Pdf"));
                Assert.Equal(0, await db.Evidence.CountAsync(e => e.ContentType == "Pdf" && e.SpatialEntityId != null));
            }

            using var analysis = await client.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null);
            WriteResult(new
            {
                retrievedAt = DateTimeOffset.UtcNow,
                ingest = "Created",
                identity = new { gush = "38103", parcel = "20", subParcel = "8", accepted = true },
                analysisStatus = (int)analysis.StatusCode,
                analysisCode = analysis.IsSuccessStatusCode
                    ? "OK"
                    : (await analysis.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("error").GetProperty("code").GetString()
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

    private static void WriteResult(object payload)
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

        var path = Path.Combine(dir.FullName, "testdata", "live-validation", "beer-sheva-real-tabu-ingestion.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
    }
}
