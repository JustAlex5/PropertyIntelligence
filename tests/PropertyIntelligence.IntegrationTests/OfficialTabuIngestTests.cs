using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Infrastructure.Fixtures;
using PropertyIntelligence.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class OfficialTabuIngestTests : IAsyncLifetime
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
            TestAuth.Configure(builder);
        });
        _ = _factory.Services;
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact(Timeout = 180000)]
    public async Task Matching_synthetic_pdf_creates_private_evidence_and_supported_facts()
    {
        var client = TestAuth.CreateClient(_factory, "user_tabu_match");
        var caseId = await CreateValidatedCaseAsync(client);
        using var response = await UploadAsync(client, caseId, SyntheticTabuPdfSpec.MatchingFixtureParcel());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.True(body!.RootElement.GetProperty("identityAccepted").GetBoolean());
        Assert.Equal("6962", body.RootElement.GetProperty("gush").GetString());
        Assert.Equal("123", body.RootElement.GetProperty("parcel").GetString());
        Assert.Equal("8", body.RootElement.GetProperty("subParcel").GetString());
        Assert.Equal("OfficialTabuPdfParser", body.RootElement.GetProperty("parserId").GetString());
        Assert.DoesNotContain("storageKey", body.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("assetId", body.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        var evidenceId = body.RootElement.GetProperty("id").GetGuid();
        Assert.Contains("RegisteredOwnership", body.RootElement.GetProperty("factTypes").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("NotParsed", body.RootElement.GetProperty("sectionCoverage").GetProperty("mortgages").GetString());
        Assert.Equal("NotParsed", body.RootElement.GetProperty("sectionCoverage").GetProperty("easements").GetString());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        var facts = await db.Facts.AsNoTracking().Where(f => f.PropertyCaseId == caseId).ToListAsync();
        Assert.Contains(facts, f => f.FactType == "ParcelIdentity");
        Assert.Contains(facts, f => f.FactType == "RegisteredOwnership");
        Assert.Contains(facts, f => f.FactType == "RegisteredUnitCharacteristics");
        Assert.DoesNotContain(facts, f => f.FactType == "EncumbranceAbsenceInExtract");
        Assert.DoesNotContain(facts, f => f.FactType == "RegisteredEncumbrance");
        Assert.All(facts, f => Assert.Null(f.SpatialEntityId));
        var evidence = await db.Evidence.AsNoTracking().SingleAsync(e => e.Id == evidenceId);
        Assert.Equal("Pdf", evidence.ContentType);
        Assert.Equal(caseId, evidence.PropertyCaseId);
        Assert.Null(evidence.SpatialEntityId);
        var asset = await db.Assets.AsNoTracking().SingleAsync(a => a.PropertyCaseId == caseId && a.Purpose == "LandRegistryExtract");
        Assert.Equal("PropertyCase", asset.CustodyKind);
        Assert.Null(asset.OrganizationId);

        var payload = facts.Single(f => f.FactType == "RegisteredUnitCharacteristics").Payload;
        Assert.Contains("\"commonPropertyShare\"", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(payload, "Synthetic Owner A");

        using var download = await client.GetAsync($"/api/v1/property-cases/{caseId}/land-registry-extracts/{evidenceId}/content");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        var downloaded = await download.Content.ReadAsByteArrayAsync();
        Assert.True(downloaded.Length > 4);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(downloaded, 0, 4));
    }

    [Fact(Timeout = 180000)]
    public async Task Gush_mismatch_stores_evidence_and_creates_zero_authoritative_facts()
    {
        await AssertMismatchAsync(SyntheticTabuPdfSpec.GushMismatch());
    }

    [Fact(Timeout = 180000)]
    public async Task Parcel_mismatch_stores_evidence_and_creates_zero_authoritative_facts()
    {
        await AssertMismatchAsync(SyntheticTabuPdfSpec.ParcelMismatch());
    }

    [Fact(Timeout = 180000)]
    public async Task Apartment_number_is_not_inferred_as_subparcel()
    {
        var client = TestAuth.CreateClient(_factory, "user_tabu_apt");
        var caseId = await CreateValidatedCaseAsync(client);
        using var response = await UploadAsync(client, caseId, SyntheticTabuPdfSpec.ApartmentNotSubParcel());
        response.EnsureSuccessStatusCode();
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("17", body!.RootElement.GetProperty("subParcel").GetString());
        Assert.NotEqual("8", body.RootElement.GetProperty("subParcel").GetString());
    }

    [Fact(Timeout = 180000)]
    public async Task Unauthorized_and_viewer_cannot_access_or_mutate_private_extract()
    {
        var owner = TestAuth.CreateClient(_factory, "user_tabu_owner");
        var viewer = TestAuth.CreateClient(_factory, "user_tabu_viewer");
        var outsider = TestAuth.CreateClient(_factory, "user_tabu_outsider");
        var caseId = await CreateValidatedCaseAsync(owner);
        using var uploaded = await UploadAsync(owner, caseId, SyntheticTabuPdfSpec.MatchingFixtureParcel());
        uploaded.EnsureSuccessStatusCode();
        var evidenceId = (await uploaded.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/property-cases/{caseId}/land-registry-extracts/{evidenceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/property-cases/{caseId}/land-registry-extracts/{evidenceId}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await UploadAsync(outsider, caseId, SyntheticTabuPdfSpec.MatchingFixtureParcel())).StatusCode);

        var viewerId = (await viewer.GetFromJsonAsync<JsonDocument>("/api/v1/me"))!.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/access", new
        {
            accountId = viewerId,
            role = "Viewer"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/v1/property-cases/{caseId}/land-registry-extracts/{evidenceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(viewer, caseId, SyntheticTabuPdfSpec.MatchingFixtureParcel() with { SubParcel = "9" })).StatusCode);
    }

    [Fact(Timeout = 180000)]
    public async Task Identical_pdf_on_two_cases_stays_case_private()
    {
        var alice = TestAuth.CreateClient(_factory, "user_tabu_alice");
        var bob = TestAuth.CreateClient(_factory, "user_tabu_bob");
        var caseA = await CreateValidatedCaseAsync(alice);
        var caseB = await CreateValidatedCaseAsync(bob);
        var spec = SyntheticTabuPdfSpec.MatchingFixtureParcel();
        using var a = await UploadAsync(alice, caseA, spec);
        using var b = await UploadAsync(bob, caseB, spec);
        a.EnsureSuccessStatusCode();
        b.EnsureSuccessStatusCode();
        var idA = (await a.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
        var idB = (await b.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
        Assert.NotEqual(idA, idB);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        var rows = await db.Evidence.AsNoTracking().Where(e => e.Id == idA || e.Id == idB).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, e => Assert.NotNull(e.PropertyCaseId));
        Assert.All(rows, e => Assert.Null(e.SpatialEntityId));
        var writer = scope.ServiceProvider.GetRequiredService<ISharedKnowledgeWriter>();
        var shared = await writer.FindEvidenceByHashAsync(rows[0].ContentHash, CancellationToken.None);
        Assert.Null(shared);
        Assert.Equal(2, await db.Assets.AsNoTracking().CountAsync(x => x.Purpose == "LandRegistryExtract"));
    }

    [Fact(Timeout = 180000)]
    public async Task Analysis_consumes_official_pdf_facts_without_mock_json()
    {
        var client = TestAuth.CreateClient(_factory, "user_tabu_analyze");
        var caseId = await CreateValidatedCaseAsync(client);
        (await UploadAsync(client, caseId, SyntheticTabuPdfSpec.MatchingFixtureParcel())).EnsureSuccessStatusCode();
        using var analysis = await client.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null);
        Assert.Equal(HttpStatusCode.OK, analysis.StatusCode);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        Assert.Equal(0, await db.Facts.CountAsync(f => f.PropertyCaseId == caseId && f.FactType == "EncumbranceAbsenceInExtract"));
        Assert.True(await db.Facts.AnyAsync(f => f.PropertyCaseId == caseId && f.FactType == "RegisteredOwnership"));
    }

    [Fact(Timeout = 180000)]
    public async Task Empty_mortgage_table_creates_absence_fact_only_for_that_extract()
    {
        var client = TestAuth.CreateClient(_factory, "user_tabu_mortgage_empty");
        var caseId = await CreateValidatedCaseAsync(client);
        using var response = await UploadAsync(client, caseId, SyntheticTabuPdfSpec.WithMortgages(SyntheticMortgageLayout.EmptyTable));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("ParsedEmpty", body!.RootElement.GetProperty("sectionCoverage").GetProperty("mortgages").GetString());
        Assert.Contains("EncumbranceAbsenceInExtract", body.RootElement.GetProperty("factTypes").EnumerateArray().Select(x => x.GetString()));
        Assert.DoesNotContain("RegisteredEncumbrance", body.RootElement.GetProperty("factTypes").EnumerateArray().Select(x => x.GetString()));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        var facts = await db.Facts.AsNoTracking().Where(f => f.PropertyCaseId == caseId).ToListAsync();
        var absence = Assert.Single(facts, f => f.FactType == "EncumbranceAbsenceInExtract");
        Assert.Contains("Mortgage", absence.Payload, StringComparison.Ordinal);
        Assert.Null(absence.SpatialEntityId);
        Assert.DoesNotContain(facts, f => f.FactType == "RegisteredEncumbrance");
    }

    [Fact(Timeout = 180000)]
    public async Task Positive_mortgages_stay_case_private_and_do_not_create_absence()
    {
        var alice = TestAuth.CreateClient(_factory, "user_tabu_mortgage_alice");
        var bob = TestAuth.CreateClient(_factory, "user_tabu_mortgage_bob");
        var caseA = await CreateValidatedCaseAsync(alice);
        var caseB = await CreateValidatedCaseAsync(bob);
        var spec = SyntheticTabuPdfSpec.WithMortgages(SyntheticMortgageLayout.MultipleRecords);
        using var a = await UploadAsync(alice, caseA, spec);
        using var b = await UploadAsync(bob, caseB, spec);
        a.EnsureSuccessStatusCode();
        b.EnsureSuccessStatusCode();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        var factsA = await db.Facts.AsNoTracking().Where(f => f.PropertyCaseId == caseA).ToListAsync();
        var factsB = await db.Facts.AsNoTracking().Where(f => f.PropertyCaseId == caseB).ToListAsync();
        Assert.Equal(2, factsA.Count(f => f.FactType == "RegisteredEncumbrance"));
        Assert.Equal(2, factsB.Count(f => f.FactType == "RegisteredEncumbrance"));
        Assert.DoesNotContain(factsA, f => f.FactType == "EncumbranceAbsenceInExtract");
        Assert.All(factsA.Concat(factsB), f => Assert.Null(f.SpatialEntityId));
        Assert.All(factsA.Concat(factsB), f => Assert.NotNull(f.PropertyCaseId));
        var writer = scope.ServiceProvider.GetRequiredService<ISharedKnowledgeWriter>();
        var hash = (await db.Evidence.AsNoTracking().FirstAsync(e => e.PropertyCaseId == caseA)).ContentHash;
        Assert.Null(await writer.FindEvidenceByHashAsync(hash, CancellationToken.None));
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/property-cases/{caseA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync($"/api/v1/property-cases/{caseB}")).StatusCode);
    }

    [Fact(Timeout = 180000)]
    public async Task Positive_easements_and_remarks_stay_case_private()
    {
        var client = TestAuth.CreateClient(_factory, "user_tabu_rights");
        var caseId = await CreateValidatedCaseAsync(client);
        using var response = await UploadAsync(
            client,
            caseId,
            SyntheticTabuPdfSpec.WithRights(SyntheticRightLayout.SingleRecord, SyntheticRightLayout.SingleRecord));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("Parsed", body!.RootElement.GetProperty("sectionCoverage").GetProperty("easements").GetString());
        Assert.Equal("Parsed", body.RootElement.GetProperty("sectionCoverage").GetProperty("remarks").GetString());
        Assert.Equal("NotParsed", body.RootElement.GetProperty("sectionCoverage").GetProperty("mortgages").GetString());
        Assert.Contains("RegisteredEasement", body.RootElement.GetProperty("factTypes").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains("RegisteredRemark", body.RootElement.GetProperty("factTypes").EnumerateArray().Select(x => x.GetString()));
        Assert.DoesNotContain("EncumbranceAbsenceInExtract", body.RootElement.GetProperty("factTypes").EnumerateArray().Select(x => x.GetString()));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        var facts = await db.Facts.AsNoTracking().Where(f => f.PropertyCaseId == caseId).ToListAsync();
        Assert.Contains(facts, f => f.FactType == "RegisteredEasement");
        Assert.Contains(facts, f => f.FactType == "RegisteredRemark");
        Assert.DoesNotContain(facts, f => f.FactType == "EncumbranceAbsenceInExtract");
        Assert.All(facts, f => Assert.Null(f.SpatialEntityId));
    }

    private async Task AssertMismatchAsync(SyntheticTabuPdfSpec spec)
    {
        var client = TestAuth.CreateClient(_factory, "user_tabu_mismatch_" + Guid.NewGuid().ToString("N")[..8]);
        var caseId = await CreateValidatedCaseAsync(client);
        using var response = await UploadAsync(client, caseId, spec);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var error = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("CadastralIdentityMismatch", error!.RootElement.GetProperty("error").GetProperty("code").GetString());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        Assert.Equal(1, await db.Evidence.CountAsync(e => e.PropertyCaseId == caseId));
        Assert.Equal(0, await db.Facts.CountAsync(f => f.PropertyCaseId == caseId));
        Assert.Equal(0, await db.Facts.CountAsync(f => f.PropertyCaseId == caseId && f.SpatialEntityId == null && f.FactType.StartsWith("Registered")));
    }

    private static async Task<Guid> CreateValidatedCaseAsync(HttpClient client)
    {
        var create = await client.PostAsJsonAsync("/api/v1/property-cases", new
        {
            address = new { city = "תל אביב-יפו", street = "שדרות בן גוריון", houseNumber = "10" },
            seller = new { name = "Synthetic Seller" }
        });
        create.EnsureSuccessStatusCode();
        var caseId = (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
        var validation = await client.PostAsJsonAsync(
            $"/api/v1/property-cases/{caseId}/cadastral-validation",
            new { gush = "6962", gushSuffix = "0", parcel = "123" });
        validation.EnsureSuccessStatusCode();
        return caseId;
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, Guid caseId, SyntheticTabuPdfSpec spec)
    {
        var bytes = SyntheticTabuPdfFactory.Create(spec);
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "file", "synthetic-tabu.pdf");
        return await client.PostAsync($"/api/v1/property-cases/{caseId}/land-registry-extracts", content);
    }
}
