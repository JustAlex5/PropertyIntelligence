using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Infrastructure.Collectors.Permits;
using PropertyIntelligence.Infrastructure.Collectors.Planning;
using PropertyIntelligence.Infrastructure.Collectors.UrbanRenewal;
using PropertyIntelligence.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class PropertyKnowledgeFreshnessTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("ghcr.io/baosystems/postgis:16")
        .WithDatabase("propertyintelligence")
        .WithUsername("pi")
        .WithPassword("pi")
        .Build();

    private readonly MutableClock _clock = new();
    private readonly SwitchablePermitCollector _permits = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:PropertyIntelligence", _postgres.GetConnectionString());
            builder.UseSetting("KnowledgeFreshness:Sources:XplanLayer1:MaxAgeHours", "720");
            builder.UseSetting("KnowledgeFreshness:Sources:MochDeclaredComplexes:MaxAgeHours", "720");
            builder.UseSetting("KnowledgeFreshness:Sources:TelAvivIView2Layer772:MaxAgeHours", "96");
            TestAuth.Configure(builder);
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IClock>(_clock);
            });
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IClock>();
                services.AddSingleton<IClock>(_clock);
                services.RemoveAll<IMunicipalPermitCollector>();
                services.AddSingleton(_permits);
                services.AddSingleton<IMunicipalPermitCollector>(_permits);
            });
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
    public async Task Ben_gurion_day1_day3_day10_reuses_fresh_knowledge_and_refreshes_stale_permits()
    {
        Assert.IsType<MutableClock>(_factory.Services.GetRequiredService<IClock>());
        _clock.UtcNow = new DateTimeOffset(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
        _permits.Inner = new EmptyMunicipalPermitCollector();

        var caseA = await CreateResolveIngestAsync("ישראל ישראלי");
        using var planningA = await CollectAsync(caseA, "planning");
        using var mochA = await CollectAsync(caseA, "urban-renewal");
        using var permitsA = await CollectAsync(caseA, "permits");
        Assert.True(planningA.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.True(mochA.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.True(permitsA.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.Equal("MatchFound", planningA.RootElement.GetProperty("collectionState").GetString());
        Assert.Equal("MatchFound", mochA.RootElement.GetProperty("collectionState").GetString());
        Assert.Equal("CollectedNoMatch", permitsA.RootElement.GetProperty("collectionState").GetString());
        Assert.Equal(1, PlanningCalls());
        Assert.Equal(1, MochCalls());
        Assert.Equal(1, _permits.CallCount);

        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseA}/analysis", null)).StatusCode);
        using var reportAResponse = await _client.PostAsync($"/api/v1/property-cases/{caseA}/reports", null);
        var reportAJson = await reportAResponse.Content.ReadAsStringAsync();
        using var reportA = JsonDocument.Parse(reportAJson);
        var reportAId = reportA.RootElement.GetProperty("id").GetGuid();
        var permitsSectionA = UrbanSection(reportA);
        Assert.Equal("CollectedNoMatch", permitsSectionA.GetProperty("sourceCoverage").GetProperty("permits").GetProperty("state").GetString());
        Assert.Equal("queriedForThisInvestigation", permitsSectionA.GetProperty("sourceCoverage").GetProperty("permits").GetProperty("acquisition").GetString());
        Assert.DoesNotContain("There is no permit", reportAJson, StringComparison.Ordinal);

        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        var caseB = await CreateResolveIngestAsync("ישראל ישראלי");
        using var planningB = await CollectAsync(caseB, "planning");
        using var mochB = await CollectAsync(caseB, "urban-renewal");
        using var permitsB = await CollectAsync(caseB, "permits");
        Assert.False(planningB.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.False(mochB.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.False(permitsB.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.Equal("ReusedSharedObservation", planningB.RootElement.GetProperty("acquisition").GetString());
        Assert.Equal("CollectedNoMatch", permitsB.RootElement.GetProperty("collectionState").GetString());
        Assert.Equal(permitsA.RootElement.GetProperty("collectedAt").GetDateTimeOffset(),
            permitsB.RootElement.GetProperty("collectedAt").GetDateTimeOffset());
        Assert.Equal(1, PlanningCalls());
        Assert.Equal(1, MochCalls());
        Assert.Equal(1, _permits.CallCount);

        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseB}/analysis", null)).StatusCode);
        using var reportBResponse = await _client.PostAsync($"/api/v1/property-cases/{caseB}/reports", null);
        var reportBJson = await reportBResponse.Content.ReadAsStringAsync();
        using var reportB = JsonDocument.Parse(reportBJson);
        Assert.NotEqual(reportAId, reportB.RootElement.GetProperty("id").GetGuid());
        var wordingB = UrbanSection(reportB).GetProperty("permits").GetProperty("noneFoundWording").GetString();
        Assert.Contains("successful collection performed on", wordingB, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("was not queried again", wordingB, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("There is no permit", reportBJson, StringComparison.Ordinal);
        Assert.DoesNotContain("cache", reportBJson, StringComparison.OrdinalIgnoreCase);

        _clock.UtcNow = new DateTimeOffset(2026, 9, 19, 0, 0, 0, TimeSpan.Zero).AddDays(9);
        _permits.Inner = new FixtureMunicipalPermitCollector();
        var caseC = await CreateResolveIngestAsync("ישראל ישראלי");
        using var planningC = await CollectAsync(caseC, "planning");
        using var mochC = await CollectAsync(caseC, "urban-renewal");
        using var permitsC = await CollectAsync(caseC, "permits");
        Assert.False(planningC.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.False(mochC.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.True(permitsC.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.Equal("MatchFound", permitsC.RootElement.GetProperty("collectionState").GetString());
        Assert.Equal(1, PlanningCalls());
        Assert.Equal(1, MochCalls());
        Assert.Equal(2, _permits.CallCount);

        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseC}/analysis", null)).StatusCode);
        using var reportC = await (await _client.PostAsync($"/api/v1/property-cases/{caseC}/reports", null)).Content.ReadFromJsonAsync<JsonDocument>();
        var urbanC = UrbanSection(reportC!);
        Assert.True(urbanC.GetProperty("permits").GetProperty("issued").GetArrayLength()
            + urbanC.GetProperty("permits").GetProperty("applications").GetArrayLength() >= 1);

        using var getADoc = JsonDocument.Parse(
            await (await _client.GetAsync($"/api/v1/property-cases/{caseA}/reports/{reportAId}")).Content.ReadAsStringAsync());
        Assert.Equal(reportAId, getADoc.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(
            reportA.RootElement.GetProperty("schemaVersion").GetString(),
            getADoc.RootElement.GetProperty("schemaVersion").GetString());
        Assert.Equal(
            UrbanSection(reportA).GetProperty("permits").GetProperty("noneFoundWording").GetString(),
            UrbanSection(getADoc).GetProperty("permits").GetProperty("noneFoundWording").GetString());
        Assert.Equal(0, UrbanSection(getADoc).GetProperty("permits").GetProperty("applications").GetArrayLength());
        var reportBId = reportB.RootElement.GetProperty("id").GetGuid();
        using var getBDoc = JsonDocument.Parse(
            await (await _client.GetAsync($"/api/v1/property-cases/{caseB}/reports/{reportBId}")).Content.ReadAsStringAsync());
        Assert.Equal(reportBId, getBDoc.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(
            UrbanSection(reportB).GetProperty("permits").GetProperty("noneFoundWording").GetString(),
            UrbanSection(getBDoc).GetProperty("permits").GetProperty("noneFoundWording").GetString());
    }

    [Fact(Timeout = 180000)]
    public async Task Failed_refresh_does_not_silently_use_stale_success()
    {
        _clock.UtcNow = new DateTimeOffset(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
        _permits.Inner = new EmptyMunicipalPermitCollector();
        var caseA = await CreateResolveIngestAsync("ישראל ישראלי");
        (await _client.PostAsync($"/api/v1/property-cases/{caseA}/collections/permits", null)).EnsureSuccessStatusCode();

        _clock.UtcNow = _clock.UtcNow.AddDays(9);
        _permits.Inner = new FailingMunicipalPermitCollector();
        var caseC = await CreateResolveIngestAsync("ישראל ישראלי");
        var failed = await _client.PostAsync($"/api/v1/property-cases/{caseC}/collections/permits", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, failed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseC}/analysis", null)).StatusCode);
        using var report = await (await _client.PostAsync($"/api/v1/property-cases/{caseC}/reports", null)).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(report);
        var urban = UrbanSection(report);
        Assert.Equal("Failed", urban.GetProperty("sourceCoverage").GetProperty("permits").GetProperty("state").GetString());
        Assert.Equal(0, urban.GetProperty("permits").GetProperty("applications").GetArrayLength());
        Assert.Equal(0, urban.GetProperty("permits").GetProperty("issued").GetArrayLength());
        Assert.DoesNotContain("There is no permit", report.RootElement.GetRawText(), StringComparison.Ordinal);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
            Assert.Equal(1, await db.SharedCollectionObservations.CountAsync(x =>
                x.Result == "CollectedNoMatch" && x.SupersededById == null));
        }
    }

    [Fact(Timeout = 180000)]
    public async Task Parser_version_change_invalidates_otherwise_fresh_observation()
    {
        _clock.UtcNow = new DateTimeOffset(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
        _permits.Inner = new EmptyMunicipalPermitCollector();
        var caseA = await CreateResolveIngestAsync("ישראל ישראלי");
        (await _client.PostAsync($"/api/v1/property-cases/{caseA}/collections/permits", null)).EnsureSuccessStatusCode();
        var callsAfterFirst = _permits.CallCount;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
            var row = await db.SharedCollectionObservations.SingleAsync(x => x.SupersededById == null && x.Result == "CollectedNoMatch");
            row.ParserVersion = "0.9";
            await db.SaveChangesAsync();
        }

        var caseB = await CreateResolveIngestAsync("ישראל ישראלי");
        using var collectB = await CollectAsync(caseB, "permits");
        Assert.True(collectB.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.Equal("ParserVersionChanged", collectB.RootElement.GetProperty("reasonCode").GetString());
        Assert.Equal(callsAfterFirst + 1, _permits.CallCount);
    }

    [Fact(Timeout = 180000)]
    public async Task Pre_slice_gis_without_observation_is_collected_again()
    {
        _clock.UtcNow = new DateTimeOffset(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
        var caseA = await CreateResolveIngestAsync("ישראל ישראלי");
        (await _client.PostAsync($"/api/v1/property-cases/{caseA}/collections/planning", null)).EnsureSuccessStatusCode();
        Assert.Equal(1, PlanningCalls());
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
            await db.CollectionRuns.ExecuteDeleteAsync();
            await db.CollectionFlightResults.ExecuteDeleteAsync();
            await db.SharedCollectionObservationEvidence.ExecuteDeleteAsync();
            await db.SharedCollectionObservations.ExecuteDeleteAsync();
        }

        var caseB = await CreateResolveIngestAsync("ישראל ישראלי");
        using var collectB = await CollectAsync(caseB, "planning");
        Assert.True(collectB.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.Equal("NoObservation", collectB.RootElement.GetProperty("reasonCode").GetString());
        Assert.Equal(2, PlanningCalls());
    }

    [Fact(Timeout = 180000)]
    public async Task Case_without_planning_run_does_not_inherit_planning_section()
    {
        _clock.UtcNow = new DateTimeOffset(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
        var caseA = await CreateResolveIngestAsync("ישראל ישראלי");
        (await _client.PostAsync($"/api/v1/property-cases/{caseA}/collections/planning", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseA}/analysis", null)).StatusCode);

        var caseB = await CreateResolveIngestAsync("ישראל ישראלי");
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseB}/analysis", null)).StatusCode);
        using var findings = await (await _client.GetAsync($"/api/v1/property-cases/{caseB}/findings")).Content.ReadFromJsonAsync<JsonDocument>();
        var codes = findings!.RootElement.GetProperty("findings").EnumerateArray().Select(x => x.GetProperty("code").GetString()).ToArray();
        Assert.DoesNotContain("IntersectingPlanFound", codes);
        using var report = await (await _client.PostAsync($"/api/v1/property-cases/{caseB}/reports", null)).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.DoesNotContain(report!.RootElement.GetProperty("sections").EnumerateArray(), s => s.GetProperty("id").GetString() == "planning");
    }

    [Fact(Timeout = 180000)]
    public async Task Superseded_permit_facts_are_excluded_and_evidence_is_retained()
    {
        _clock.UtcNow = new DateTimeOffset(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
        _permits.Inner = new FixtureMunicipalPermitCollector();
        var caseA = await CreateResolveIngestAsync("ישראל ישראלי");
        (await _client.PostAsync($"/api/v1/property-cases/{caseA}/collections/permits", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseA}/analysis", null)).StatusCode);
        using var reportA = await (await _client.PostAsync($"/api/v1/property-cases/{caseA}/reports", null)).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.True(UrbanSection(reportA!).GetProperty("permits").GetProperty("issued").GetArrayLength() >= 1);
        var evidenceBefore = 0;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
            evidenceBefore = await db.Evidence.CountAsync(e => e.SpatialEntityId != null);
        }

        _clock.UtcNow = _clock.UtcNow.AddDays(9);
        _permits.Inner = new EmptyMunicipalPermitCollector();
        var caseB = await CreateResolveIngestAsync("ישראל ישראלי");
        using var collectB = await CollectAsync(caseB, "permits");
        Assert.True(collectB.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.Equal("CollectedNoMatch", collectB.RootElement.GetProperty("collectionState").GetString());
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseB}/analysis", null)).StatusCode);
        using var findingsB = await (await _client.GetAsync($"/api/v1/property-cases/{caseB}/findings")).Content.ReadFromJsonAsync<JsonDocument>();
        var codes = findingsB!.RootElement.GetProperty("findings").EnumerateArray().Select(x => x.GetProperty("code").GetString()).ToArray();
        Assert.DoesNotContain("IssuedBuildingPermitSpatiallyOverlapsParcel", codes);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
            Assert.True(await db.Evidence.CountAsync(e => e.SpatialEntityId != null) >= evidenceBefore);
            Assert.True(await db.Facts.AnyAsync(f => f.FactType == "BuildingPermitIdentity" && f.SupersededByFactId != null));
        }
    }

    [Fact(Timeout = 180000)]
    public async Task Planning_stale_refresh_calls_provider_again()
    {
        _clock.UtcNow = new DateTimeOffset(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
        var caseA = await CreateResolveIngestAsync("ישראל ישראלי");
        using var first = await CollectAsync(caseA, "planning");
        Assert.True(first.RootElement.GetProperty("externalCall").GetBoolean());
        _clock.UtcNow = _clock.UtcNow.AddDays(31);
        var caseB = await CreateResolveIngestAsync("ישראל ישראלי");
        using var second = await CollectAsync(caseB, "planning");
        Assert.True(second.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.Equal("SuccessfulResultExpired", second.RootElement.GetProperty("reasonCode").GetString());
        Assert.Equal(2, PlanningCalls());
    }

    [Fact(Timeout = 180000)]
    public async Task Failed_collection_is_retried_and_never_treated_as_fresh()
    {
        _clock.UtcNow = new DateTimeOffset(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
        _permits.Inner = new FailingMunicipalPermitCollector();
        var caseA = await CreateResolveIngestAsync("ישראל ישראלי");
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await _client.PostAsync($"/api/v1/property-cases/{caseA}/collections/permits", null)).StatusCode);
        var failedCalls = _permits.CallCount;
        _permits.Inner = new EmptyMunicipalPermitCollector();
        using var retry = await CollectAsync(caseA, "permits");
        Assert.True(retry.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.Equal("CollectedNoMatch", retry.RootElement.GetProperty("collectionState").GetString());
        Assert.Equal(failedCalls + 1, _permits.CallCount);
    }

    [Fact(Timeout = 180000)]
    public async Task Concurrent_successful_collects_leave_one_current_observation()
    {
        _clock.UtcNow = new DateTimeOffset(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
        var caseA = await CreateResolveIngestAsync("ישראל ישראלי");
        var caseB = await CreateResolveIngestAsync("ישראל ישראלי");
        var first = _client.PostAsync($"/api/v1/property-cases/{caseA}/collections/planning", null);
        var second = _client.PostAsync($"/api/v1/property-cases/{caseB}/collections/planning", null);
        var results = await Task.WhenAll(first, second);
        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        Assert.Equal(1, await db.SharedCollectionObservations.CountAsync(x =>
            x.SourceKey == "XplanLayer1" && x.SupersededById == null && (x.Result == "MatchFound" || x.Result == "CollectedNoMatch")));
    }

    private int PlanningCalls() =>
        ((FixturePlanningFeatureCollector)_factory.Services.GetRequiredService<IPlanningFeatureCollector>()).CallCount;

    private int MochCalls() =>
        ((FixtureUrbanRenewalComplexProvider)_factory.Services.GetRequiredService<IUrbanRenewalComplexProvider>()).CallCount;

    private async Task<Guid> CreateResolveIngestAsync(string seller)
    {
        var create = await _client.PostAsJsonAsync("/api/v1/property-cases", new
        {
            address = new { city = "תל אביב-יפו", street = "שדרות בן גוריון", houseNumber = "10" },
            seller = new { name = seller }
        });
        create.EnsureSuccessStatusCode();
        var caseId = (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/v1/property-cases/{caseId}/resolution", null)).StatusCode);
        (await _client.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" }))
            .EnsureSuccessStatusCode();
        return caseId;
    }

    private async Task<JsonDocument> CollectAsync(Guid caseId, string kind)
    {
        var response = await _client.PostAsync($"/api/v1/property-cases/{caseId}/collections/{kind}", null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonDocument>())!;
    }

    private static JsonElement UrbanSection(JsonDocument report) =>
        report.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "urbanRenewalAndPermits");
}

public sealed class PropertyKnowledgeMissingPolicyTests : IAsyncLifetime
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
    public async Task Missing_max_age_performs_external_query_and_does_not_reuse()
    {
        var caseA = await CreateAsync();
        using var first = await CollectPlanning(caseA);
        Assert.True(first.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.Equal("NoObservation", first.RootElement.GetProperty("reasonCode").GetString());
        var caseB = await CreateAsync();
        using var second = await CollectPlanning(caseB);
        Assert.True(second.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.Equal("MissingPolicy", second.RootElement.GetProperty("reasonCode").GetString());
        Assert.Equal(2, ((FixturePlanningFeatureCollector)_factory.Services.GetRequiredService<IPlanningFeatureCollector>()).CallCount);
    }

    private async Task<Guid> CreateAsync()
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
        return caseId;
    }

    private async Task<JsonDocument> CollectPlanning(Guid caseId)
    {
        var response = await _client.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonDocument>())!;
    }
}
