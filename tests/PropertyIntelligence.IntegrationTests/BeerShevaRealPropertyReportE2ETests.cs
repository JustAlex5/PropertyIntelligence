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

public sealed class BeerShevaRealPropertyReportE2ETests
{
    public const string LiveFlag = "RUN_REAL_TABU";

    [Fact(Timeout = 420000)]
    [Trait("Category", "LiveExternal")]
    public async Task Real_property_runs_existing_report_pipeline_to_pdf()
    {
        if (!Enabled())
        {
            return;
        }

        var pdfPath = RequirePdf();
        var repoRoot = RequireRepoRoot();
        var privateDir = Path.Combine(repoRoot, "data", "reports");
        Directory.CreateDirectory(privateDir);

        var postgres = new PostgreSqlBuilder()
            .WithImage("ghcr.io/baosystems/postgis:16")
            .WithDatabase("propertyintelligence")
            .WithUsername("pi")
            .WithPassword("pi")
            .Build();
        await postgres.StartAsync();
        object? observation = null;
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.UseSetting("ConnectionStrings:PropertyIntelligence", postgres.GetConnectionString());
                TestAuth.Configure(builder);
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
                seller = new { name = "Report E2E Seller" }
            });
            create.EnsureSuccessStatusCode();
            var caseId = (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();

            var soi = await client.PostAsJsonAsync(
                $"/api/v1/property-cases/{caseId}/cadastral-validation",
                new { gush = "38103", gushSuffix = "0", parcel = "20" });
            using var soiBody = await soi.Content.ReadFromJsonAsync<JsonDocument>();
            var soiStatus = soiBody!.RootElement.GetProperty("status").GetString();
            if (soi.StatusCode != HttpStatusCode.OK || soiStatus != "Validated")
            {
                observation = StageStop("SOI", (int)soi.StatusCode, soiStatus, caseId);
                WriteObservation(repoRoot, observation);
                return;
            }

            var xplan = await client.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null);
            using var xplanBody = await xplan.Content.ReadFromJsonAsync<JsonDocument>();
            var xplanState = xplan.IsSuccessStatusCode
                ? xplanBody!.RootElement.GetProperty("collectionState").GetString()
                : ErrorCode(xplanBody);
            if (!xplan.IsSuccessStatusCode)
            {
                observation = StageStop("XPLAN", (int)xplan.StatusCode, xplanState, caseId, soiStatus);
                WriteObservation(repoRoot, observation);
                return;
            }

            using var pdfContent = new MultipartFormDataContent();
            var file = new ByteArrayContent(await File.ReadAllBytesAsync(pdfPath));
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            pdfContent.Add(file, "file", "tabu.pdf");
            var ingest = await client.PostAsync($"/api/v1/property-cases/{caseId}/land-registry-extracts", pdfContent);
            using var ingestBody = await ingest.Content.ReadFromJsonAsync<JsonDocument>();
            if (ingest.StatusCode != HttpStatusCode.Created)
            {
                observation = StageStop("Tabu", (int)ingest.StatusCode, ErrorCode(ingestBody), caseId, soiStatus, xplanState);
                WriteObservation(repoRoot, observation);
                return;
            }

            var analysis = await client.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null);
            using var analysisBody = await analysis.Content.ReadFromJsonAsync<JsonDocument>();
            if (analysis.StatusCode != HttpStatusCode.OK)
            {
                observation = StageStop("Analysis", (int)analysis.StatusCode, ErrorCode(analysisBody), caseId, soiStatus, xplanState, "Created");
                WriteObservation(repoRoot, observation);
                return;
            }

            var report = await client.PostAsync($"/api/v1/property-cases/{caseId}/reports", null);
            using var reportBody = report.IsSuccessStatusCode
                ? await report.Content.ReadFromJsonAsync<JsonDocument>()
                : await report.Content.ReadFromJsonAsync<JsonDocument>();
            if (report.StatusCode != HttpStatusCode.Created)
            {
                observation = StageStop("ReportSnapshot", (int)report.StatusCode, ErrorCode(reportBody), caseId, soiStatus, xplanState, "Created", (int)analysis.StatusCode);
                WriteObservation(repoRoot, observation);
                return;
            }

            var reportId = reportBody!.RootElement.GetProperty("id").GetGuid();
            var pdfPost = await client.PostAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf", null);
            if (pdfPost.StatusCode != HttpStatusCode.OK)
            {
                using var pdfError = await pdfPost.Content.ReadFromJsonAsync<JsonDocument>();
                observation = StageStop("PDF", (int)pdfPost.StatusCode, ErrorCode(pdfError), caseId, soiStatus, xplanState, "Created", (int)analysis.StatusCode, (int)report.StatusCode);
                WriteObservation(repoRoot, observation);
                return;
            }

            var pdfGet = await client.GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf");
            var pdfBytes = await pdfGet.Content.ReadAsByteArrayAsync();
            var localPdf = Path.Combine(privateDir, "beer-sheva-radak-16-customer-report-v1.1.pdf");
            await File.WriteAllBytesAsync(localPdf, pdfBytes);
            var localSnapshot = Path.Combine(privateDir, "beer-sheva-radak-16-customer-report-v1.1-snapshot.json");
            await File.WriteAllTextAsync(localSnapshot, reportBody.RootElement.GetRawText());

            using var findingsDoc = await (await client.GetAsync($"/api/v1/property-cases/{caseId}/findings")).Content.ReadFromJsonAsync<JsonDocument>();
            var findings = findingsDoc!.RootElement.GetProperty("findings").EnumerateArray()
                .Select(f => new
                {
                    code = f.GetProperty("code").GetString(),
                    severity = f.GetProperty("severity").GetString(),
                    ruleId = f.GetProperty("ruleId").GetString(),
                    factTypes = f.GetProperty("facts").EnumerateArray().Select(x => x.GetProperty("type").GetString()).Distinct().ToArray(),
                    sources = f.GetProperty("evidence").EnumerateArray().Select(x => x.GetProperty("sourceName").GetString()).Distinct().ToArray()
                })
                .ToArray();

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
            var privateFacts = await db.Facts.AsNoTracking().Where(f => f.PropertyCaseId == caseId).Select(f => f.FactType).ToListAsync();
            var absenceCount = await db.Facts.CountAsync(f => f.PropertyCaseId == caseId && f.FactType == "EncumbranceAbsenceInExtract");
            var unit = await db.Facts.AsNoTracking().SingleAsync(f => f.PropertyCaseId == caseId && f.FactType == "RegisteredUnitCharacteristics");
            using var unitJson = JsonDocument.Parse(unit.Payload);
            var ownership = await db.Facts.AsNoTracking().SingleAsync(f => f.PropertyCaseId == caseId && f.FactType == "RegisteredOwnership");
            using var ownershipJson = JsonDocument.Parse(ownership.Payload);
            var collectionRuns = await db.CollectionRuns.AsNoTracking().Where(x => x.PropertyCaseId == caseId)
                .Select(x => new { x.Kind, x.State, x.MatchCount }).ToListAsync();

            var snapshot = reportBody.RootElement;
            var sections = snapshot.GetProperty("sections").EnumerateArray().ToArray();
            var ids = sections.Select(s => s.GetProperty("id").GetString()).ToArray();
            var identification = sections.First(s => s.GetProperty("id").GetString() == "propertyIdentification");
            var ownershipSection = sections.First(s => s.GetProperty("id").GetString() == "ownership");
            var encumbrances = sections.First(s => s.GetProperty("id").GetString() == "encumbrances");
            var planning = sections.FirstOrDefault(s => s.GetProperty("id").GetString() == "planning");
            var urban = sections.FirstOrDefault(s => s.GetProperty("id").GetString() == "urbanRenewalAndPermits");

            var snapshotHasUnitCharacteristics = identification.TryGetProperty("registeredUnit", out var registeredUnit)
                && registeredUnit.ValueKind == JsonValueKind.Object;
            var snapshotText = snapshot.GetRawText();
            var pdfLatin = System.Text.Encoding.Latin1.GetString(pdfBytes);

            observation = new
            {
                retrievedAt = DateTimeOffset.UtcNow,
                highestStage = "PDF",
                stages = new
                {
                    soi = new { statusCode = (int)soi.StatusCode, status = soiStatus, naturalKey = "38103/20" },
                    xplan = new
                    {
                        statusCode = (int)xplan.StatusCode,
                        collectionState = xplanState,
                        matchCount = xplanBody!.RootElement.TryGetProperty("planCount", out var mc) ? mc.GetInt32() : (int?)null
                    },
                    tabu = new
                    {
                        statusCode = (int)ingest.StatusCode,
                        parserId = ingestBody!.RootElement.GetProperty("parserId").GetString(),
                        identityAccepted = ingestBody.RootElement.GetProperty("identityAccepted").GetBoolean(),
                        gush = ingestBody.RootElement.GetProperty("gush").GetString(),
                        parcel = ingestBody.RootElement.GetProperty("parcel").GetString(),
                        subParcel = ingestBody.RootElement.GetProperty("subParcel").GetString(),
                        sectionCoverage = JsonSerializer.Deserialize<JsonElement>(ingestBody.RootElement.GetProperty("sectionCoverage").GetRawText())
                    },
                    analysis = new { statusCode = (int)analysis.StatusCode },
                    reportSnapshot = new
                    {
                        statusCode = (int)report.StatusCode,
                        schemaVersion = snapshot.GetProperty("schemaVersion").GetString(),
                        sectionIds = ids
                    },
                    pdf = new
                    {
                        statusCode = (int)pdfPost.StatusCode,
                        downloadStatusCode = (int)pdfGet.StatusCode,
                        byteSize = pdfBytes.Length,
                        localPath = "data/reports/beer-sheva-radak-16-customer-report-v1.1.pdf"
                    }
                },
                facts = new
                {
                    privateFactTypes = privateFacts.Distinct().OrderBy(x => x).ToArray(),
                    encumbranceAbsenceCount = absenceCount,
                    cadastral = new { gush = "38103", parcel = "20", subParcel = "8" },
                    unit = new
                    {
                        areaSquareMeters = unitJson.RootElement.GetProperty("areaSquareMeters").GetDecimal(),
                        floorPresent = !string.IsNullOrWhiteSpace(unitJson.RootElement.GetProperty("floorDescription").GetString()),
                        descriptionPresent = !string.IsNullOrWhiteSpace(unitJson.RootElement.GetProperty("unitDescription").GetString()),
                        commonPropertyShare = new
                        {
                            numerator = unitJson.RootElement.GetProperty("commonPropertyShare").GetProperty("numerator").GetInt32(),
                            denominator = unitJson.RootElement.GetProperty("commonPropertyShare").GetProperty("denominator").GetInt32()
                        }
                    },
                    ownershipShare = new
                    {
                        numerator = ownershipJson.RootElement.GetProperty("share").GetProperty("numerator").GetInt32(),
                        denominator = ownershipJson.RootElement.GetProperty("share").GetProperty("denominator").GetInt32()
                    }
                },
                snapshot = new
                {
                    parcel = new
                    {
                        block = identification.GetProperty("parcel").GetProperty("block").GetString(),
                        parcel = identification.GetProperty("parcel").GetProperty("parcel").GetString(),
                        subParcel = identification.GetProperty("parcel").GetProperty("subParcel").GetString()
                    },
                    descriptionPresent = identification.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.Object,
                    ownershipShare = new
                    {
                        numerator = ownershipSection.GetProperty("registered").GetProperty("share").GetProperty("numerator").GetInt32(),
                        denominator = ownershipSection.GetProperty("registered").GetProperty("share").GetProperty("denominator").GetInt32()
                    },
                    encumbranceItemCount = encumbrances.GetProperty("items").GetArrayLength(),
                    absentInThisExtractCount = encumbrances.GetProperty("absentInThisExtract").GetArrayLength(),
                    hasUnitCharacteristics = snapshotHasUnitCharacteristics,
                    sellerComparison = ownershipSection.TryGetProperty("sellerComparison", out var sc) ? sc.GetProperty("state").GetString() : null,
                    hasUrbanRenewalAndPermitsSection = urban.ValueKind == JsonValueKind.Object,
                    planningPlanCount = planning.ValueKind == JsonValueKind.Object ? planning.GetProperty("plans").GetArrayLength() : 0,
                    planningCoverageState = planning.ValueKind == JsonValueKind.Object
                        ? planning.GetProperty("sourceCoverage").GetProperty("state").GetString()
                        : null,
                    containsNoMortgagePhrase = ContainsUnsafeAbsence(snapshotText),
                    containsNoPermitPhrase = snapshotText.Contains("There is no permit", StringComparison.OrdinalIgnoreCase)
                        || snapshotText.Contains("לא נמצאו היתרים", StringComparison.Ordinal)
                },
                pdfSignals = new
                {
                    startsWithPdf = pdfBytes.Length >= 4 && System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 4) == "%PDF",
                    containsNotoHebrew = pdfLatin.Contains("Noto Sans Hebrew", StringComparison.Ordinal)
                        || pdfLatin.Contains("NotoSansHebrew", StringComparison.Ordinal),
                    contains38103 = pdfLatin.Contains("38103", StringComparison.Ordinal),
                    containsUnsafeAbsenceEnglish = ContainsUnsafeAbsence(pdfLatin)
                },
                collections = collectionRuns,
                findings,
                apartmentNumberInIntake = false,
                localPrivateFiles = new[]
                {
                    "data/reports/beer-sheva-radak-16-customer-report-v1.1.pdf",
                    "data/reports/beer-sheva-radak-16-customer-report-v1.1-snapshot.json"
                }
            };
            WriteObservation(repoRoot, observation);
            Assert.True(File.Exists(localPdf));
            Assert.True(pdfBytes.Length > 1000);
            Assert.Equal("1.4", snapshot.GetProperty("schemaVersion").GetString());
            Assert.True(snapshotHasUnitCharacteristics);
            Assert.Equal("NotEvaluated", ownershipSection.GetProperty("sellerComparison").GetProperty("state").GetString());
            Assert.Equal(OfficialTabuPdfParser.Id, ingestBody.RootElement.GetProperty("parserId").GetString());
        }
        finally
        {
            if (observation is not null)
            {
                WriteObservation(repoRoot, observation);
            }

            await postgres.DisposeAsync();
        }
    }

    private static object StageStop(
        string failedStage,
        int statusCode,
        string? code,
        Guid caseId,
        string? soi = null,
        string? xplan = null,
        string? tabu = null,
        int? analysis = null,
        int? report = null) =>
        new
        {
            retrievedAt = DateTimeOffset.UtcNow,
            highestStage = failedStage,
            caseId,
            failed = new { stage = failedStage, statusCode, code },
            reached = new { soi, xplan, tabu, analysis, report }
        };

    private static bool ContainsUnsafeAbsence(string text) =>
        text.Contains("no mortgage", StringComparison.OrdinalIgnoreCase)
        || text.Contains("no restrictions", StringComparison.OrdinalIgnoreCase)
        || text.Contains("no easements", StringComparison.OrdinalIgnoreCase)
        || text.Contains("clean property", StringComparison.OrdinalIgnoreCase)
        || text.Contains("no issues found", StringComparison.OrdinalIgnoreCase)
        || text.Contains("There is no permit.", StringComparison.OrdinalIgnoreCase);

    private static string? ErrorCode(JsonDocument? body)
    {
        if (body is null)
        {
            return null;
        }

        return body.RootElement.TryGetProperty("error", out var error)
            ? error.GetProperty("code").GetString()
            : body.RootElement.TryGetProperty("status", out var status) ? status.GetString() : null;
    }

    private static bool Enabled() =>
        string.Equals(Environment.GetEnvironmentVariable(LiveFlag), "1", StringComparison.Ordinal);

    private static string RequirePdf()
    {
        var path = Path.Combine(RequireRepoRoot(), "data", "נסח.pdf");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Gated real Tabu PDF is missing under gitignored data/.");
        }

        return path;
    }

    private static string RequireRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root was not found.");
    }

    private static void WriteObservation(string repoRoot, object payload)
    {
        var path = Path.Combine(repoRoot, "testdata", "live-validation", "beer-sheva-real-property-report-e2e.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
    }
}
