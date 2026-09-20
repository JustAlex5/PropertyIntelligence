using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Knowledge;
using PropertyIntelligence.Infrastructure.Collectors.Permits;
using PropertyIntelligence.Infrastructure.Collectors.Planning;
using PropertyIntelligence.Infrastructure.Collectors.UrbanRenewal;
using PropertyIntelligence.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class CollectionSingleFlightPostgresFixture : IAsyncLifetime
{
    public PostgreSqlContainer Postgres { get; } = new PostgreSqlBuilder()
        .WithImage("ghcr.io/baosystems/postgis:16")
        .WithDatabase("propertyintelligence")
        .WithUsername("pi")
        .WithPassword("pi")
        .WithCommand("-c", "max_connections=400")
        .Build();

    public async Task InitializeAsync()
    {
        try
        {
            await Postgres.StartAsync();
        }
        catch (Exception ex)
        {
            var (stdout, stderr) = await Postgres.GetLogsAsync();
            throw new InvalidOperationException($"PostgreSQL container failed to start. stdout={stdout} stderr={stderr}", ex);
        }
    }

    public async Task DisposeAsync() => await Postgres.DisposeAsync();
}

[CollectionDefinition(nameof(CollectionSingleFlightCollection))]
public sealed class CollectionSingleFlightCollection : ICollectionFixture<CollectionSingleFlightPostgresFixture>;

[Collection(nameof(CollectionSingleFlightCollection))]
public sealed class CollectionSingleFlightConcurrencyTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres;

    public CollectionSingleFlightConcurrencyTests(CollectionSingleFlightPostgresFixture fixture)
    {
        _postgres = fixture.Postgres;
    }

    private readonly MutableClock _clock = new();
    private readonly SwitchablePermitCollector _permits = new();
    private readonly DelayedPlanningCollector _planning = new(new FixturePlanningFeatureCollector());
    private readonly DelayedUrbanRenewalProvider _moch = new(new FixtureUrbanRenewalComplexProvider());
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:PropertyIntelligence", _postgres.GetConnectionString());
            builder.UseSetting("KnowledgeFreshness:Sources:XplanLayer1:MaxAgeHours", "720");
            builder.UseSetting("KnowledgeFreshness:Sources:MochDeclaredComplexes:MaxAgeHours", "720");
            builder.UseSetting("KnowledgeFreshness:Sources:TelAvivIView2Layer772:MaxAgeHours", "96");
            builder.UseSetting("KnowledgeFreshness:SingleFlightLockTimeoutSeconds", "30");
            builder.UseSetting("KnowledgeFreshness:LeaderWorkTimeoutSeconds", "60");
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
                services.RemoveAll<IPlanningFeatureCollector>();
                services.AddSingleton<IPlanningFeatureCollector>(_planning);
                services.RemoveAll<IUrbanRenewalComplexProvider>();
                services.AddSingleton<IUrbanRenewalComplexProvider>(_moch);
            });
        });
        _client = TestAuth.CreateClient(_factory);
        _client.Timeout = TimeSpan.FromMinutes(2);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task ResetCollectorsAsync()
    {
        _permits.Reset();
        _planning.Reset();
        _moch.Reset();
        _clock.UtcNow = new DateTimeOffset(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        await db.CollectionFlightResults.ExecuteDeleteAsync();
        await db.CollectionRuns.ExecuteDeleteAsync();
        await db.SharedCollectionObservationEvidence.ExecuteDeleteAsync();
        await db.SharedCollectionObservations.ExecuteDeleteAsync();
    }

    [Fact(Timeout = 180000)]
    public async Task One_hundred_concurrent_missing_permit_collects_call_provider_once()
    {
        await ResetCollectorsAsync();
        _permits.Inner = new FixtureMunicipalPermitCollector();
        _permits.Delay = TimeSpan.FromMilliseconds(400);
        var cases = await CreateCasesAsync(100);
        var responses = await Task.WhenAll(cases.Select(id =>
            _client.PostAsync($"/api/v1/property-cases/{id}/collections/permits", null)));
        await AssertAllOk(responses);
        var payloads = new List<JsonDocument>();
        foreach (var response in responses)
        {
            payloads.Add((await response.Content.ReadFromJsonAsync<JsonDocument>())!);
        }

        Assert.All(payloads, doc => Assert.Equal("MatchFound", doc.RootElement.GetProperty("collectionState").GetString()));
        Assert.Equal(1, _permits.CallCount);
        Assert.Equal(1, _permits.PeakConcurrency);
        Assert.Equal(1, payloads.Count(d => d.RootElement.GetProperty("externalCall").GetBoolean()));
        payloads.ForEach(d => d.Dispose());
    }

    [Fact(Timeout = 180000)]
    public async Task One_hundred_concurrent_stale_permit_collects_call_provider_once()
    {
        await ResetCollectorsAsync();
        _permits.Inner = new EmptyMunicipalPermitCollector();
        _permits.Delay = TimeSpan.Zero;
        var seed = await CreateResolveIngestAsync();
        using var first = await CollectAsync(seed, "permits");
        Assert.True(first.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.Equal(1, _permits.CallCount);

        _clock.UtcNow = _clock.UtcNow.AddHours(97);
        _permits.Inner = new FixtureMunicipalPermitCollector();
        _permits.Delay = TimeSpan.FromMilliseconds(400);
        var cases = await CreateCasesAsync(100);
        var responses = await Task.WhenAll(cases.Select(id =>
            _client.PostAsync($"/api/v1/property-cases/{id}/collections/permits", null)));
        await AssertAllOk(responses);
        Assert.Equal(2, _permits.CallCount);
        Assert.Equal(1, _permits.PeakConcurrency);
        Assert.All(responses, r =>
        {
            using var doc = JsonDocument.Parse(r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            Assert.Equal("MatchFound", doc.RootElement.GetProperty("collectionState").GetString());
        });
    }

    [Fact(Timeout = 180000)]
    public async Task Concurrent_collected_no_match_is_reused_by_waiters()
    {
        await ResetCollectorsAsync();
        _permits.Inner = new EmptyMunicipalPermitCollector();
        _permits.Delay = TimeSpan.FromMilliseconds(400);
        var cases = await CreateCasesAsync(40);
        var responses = await Task.WhenAll(cases.Select(id =>
            _client.PostAsync($"/api/v1/property-cases/{id}/collections/permits", null)));
        await AssertAllOk(responses);
        Assert.Equal(1, _permits.CallCount);
        foreach (var response in responses)
        {
            using var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.Equal("CollectedNoMatch", doc!.RootElement.GetProperty("collectionState").GetString());
        }
    }

    [Fact(Timeout = 180000)]
    public async Task Independent_sources_on_the_same_parcel_collect_concurrently()
    {
        await ResetCollectorsAsync();
        _planning.Delay = TimeSpan.FromMilliseconds(600);
        _moch.Delay = TimeSpan.FromMilliseconds(600);
        _permits.Inner = new FixtureMunicipalPermitCollector();
        _permits.Delay = TimeSpan.FromMilliseconds(600);
        var caseId = await CreateResolveIngestAsync();
        var started = DateTime.UtcNow;
        var results = await Task.WhenAll(
            _client.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null),
            _client.PostAsync($"/api/v1/property-cases/{caseId}/collections/urban-renewal", null),
            _client.PostAsync($"/api/v1/property-cases/{caseId}/collections/permits", null));
        var elapsed = DateTime.UtcNow - started;
        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, _planning.CallCount);
        Assert.Equal(1, _moch.CallCount);
        Assert.Equal(1, _permits.CallCount);
        Assert.True(elapsed < TimeSpan.FromSeconds(1.5), $"Expected overlapping source collects, elapsed {elapsed}.");
    }

    [Fact(Timeout = 180000)]
    public async Task Leader_failure_coalesces_waiters_without_retry_storm_or_fresh_observation()
    {
        await ResetCollectorsAsync();
        _permits.Inner = new FailingMunicipalPermitCollector();
        _permits.Delay = TimeSpan.FromMilliseconds(400);
        var cases = await CreateCasesAsync(40);
        var responses = await Task.WhenAll(cases.Select(id =>
            _client.PostAsync($"/api/v1/property-cases/{id}/collections/permits", null)));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode));
        Assert.Equal(1, _permits.CallCount);

        using (var scope = _factory.Services.CreateScope())
        {
            var observations = scope.ServiceProvider.GetRequiredService<ISharedCollectionObservationStore>();
            var parcel = await ParcelIdAsync(cases[0]);
            var current = await observations.GetCurrentSuccessfulAsync(
                KnowledgeSourceKey.TelAvivIView2Layer772, parcel, CancellationToken.None);
            Assert.Null(current);
        }

        _permits.Inner = new EmptyMunicipalPermitCollector();
        _permits.Delay = TimeSpan.Zero;
        using var retry = await CollectAsync(cases[0], "permits");
        Assert.True(retry.RootElement.GetProperty("externalCall").GetBoolean());
        Assert.Equal("CollectedNoMatch", retry.RootElement.GetProperty("collectionState").GetString());
        Assert.Equal(2, _permits.CallCount);
    }

    [Fact(Timeout = 180000)]
    public async Task Cancelling_one_waiter_does_not_cancel_leader_or_other_waiters()
    {
        await ResetCollectorsAsync();
        _permits.Inner = new FixtureMunicipalPermitCollector();
        _permits.Delay = TimeSpan.FromMilliseconds(800);
        var cases = await CreateCasesAsync(3);
        using var cancel = new CancellationTokenSource();
        var cancelled = _client.PostAsync($"/api/v1/property-cases/{cases[0]}/collections/permits", null, cancel.Token);
        var keepA = _client.PostAsync($"/api/v1/property-cases/{cases[1]}/collections/permits", null);
        var keepB = _client.PostAsync($"/api/v1/property-cases/{cases[2]}/collections/permits", null);
        await Task.Delay(80);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await cancelled);
        var remaining = await Task.WhenAll(keepA, keepB);
        Assert.All(remaining, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, _permits.CallCount);
    }

    [Fact(Timeout = 180000)]
    public async Task Advisory_lock_is_postgresql_session_lock_across_separate_scopes_and_connections()
    {
        await ResetCollectorsAsync();
        await CreateResolveIngestAsync();
        var parcelA = Guid.NewGuid();
        var parcelB = Guid.NewGuid();
        var keyA = PermitKey(parcelA);
        var keyB = PermitKey(parcelB);
        var (k1, k2) = keyA.ToAdvisoryLockKeys();
        var (b1, b2) = keyB.ToAdvisoryLockKeys();

        using var scopeA = _factory.Services.CreateScope();
        using var scopeB = _factory.Services.CreateScope();
        var flightA = scopeA.ServiceProvider.GetRequiredService<ICollectionSingleFlight>();
        var flightB = scopeB.ServiceProvider.GetRequiredService<ICollectionSingleFlight>();

        await using var leaseA = await flightA.AcquireAsync(keyA, CancellationToken.None);

        await using (var probe = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await probe.OpenAsync();
            Assert.False(await TryAdvisoryLockAsync(probe, k1, k2), "Same CollectionKey must be locked in PostgreSQL, not only in-process.");
            Assert.True(await TryAdvisoryLockAsync(probe, b1, b2), "A different parcel must not share the lock.");
            Assert.True(await UnlockAdvisoryAsync(probe, b1, b2));
        }

        var secondSameKeyAcquired = false;
        var waiter = Task.Run(async () =>
        {
            await using var lease = await flightB.AcquireAsync(keyA, CancellationToken.None);
            secondSameKeyAcquired = true;
        });
        await Task.Delay(250);
        Assert.False(secondSameKeyAcquired);
        await leaseA.DisposeAsync();
        await waiter.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(secondSameKeyAcquired);

        await using var leaseB = await flightB.AcquireAsync(keyB, CancellationToken.None);
        await using var leaseA2 = await flightA.AcquireAsync(keyA, CancellationToken.None);
        Assert.True(leaseA2.AcquiredWithoutWaiting);
        Assert.True(leaseB.AcquiredWithoutWaiting);
    }

    private static CollectionKey PermitKey(Guid spatialEntityId) =>
        new(
            spatialEntityId,
            KnowledgeSourceKey.TelAvivIView2Layer772,
            KnowledgeSourceCatalog.TelAvivPermitCollectorId,
            KnowledgeSourceCatalog.DefaultSemanticVersion,
            CollectPermitKnowledge.ParserId,
            CollectPermitKnowledge.ParserVersion);

    private static async Task<bool> TryAdvisoryLockAsync(NpgsqlConnection connection, int key1, int key2)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT pg_try_advisory_lock(@k1, @k2)";
        cmd.Parameters.AddWithValue("k1", key1);
        cmd.Parameters.AddWithValue("k2", key2);
        return (bool)(await cmd.ExecuteScalarAsync() ?? false);
    }

    private static async Task<bool> UnlockAdvisoryAsync(NpgsqlConnection connection, int key1, int key2)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT pg_advisory_unlock(@k1, @k2)";
        cmd.Parameters.AddWithValue("k1", key1);
        cmd.Parameters.AddWithValue("k2", key2);
        return (bool)(await cmd.ExecuteScalarAsync() ?? false);
    }

    private async Task<Guid[]> CreateCasesAsync(int count)
    {
        var ids = new Guid[count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, count),
            new ParallelOptions { MaxDegreeOfParallelism = 8 },
            async (i, _) => { ids[i] = await CreateResolveIngestAsync(); });
        return ids;
    }

    private static async Task AssertAllOk(IReadOnlyList<HttpResponseMessage> responses)
    {
        var failed = responses.Where(r => r.StatusCode != HttpStatusCode.OK).ToArray();
        if (failed.Length == 0)
        {
            return;
        }

        var body = await failed[0].Content.ReadAsStringAsync();
        Assert.Fail($"{failed.Length}/{responses.Count} collects failed ({failed[0].StatusCode}): {body}");
    }

    private async Task<Guid> CreateResolveIngestAsync()
    {
        var create = await _client.PostAsJsonAsync("/api/v1/property-cases", new
        {
            address = new { city = "תל אביב-יפו", street = "שדרות בן גוריון", houseNumber = "10" },
            seller = new { name = "ישראל ישראלי" }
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

    private async Task<Guid> ParcelIdAsync(Guid caseId)
    {
        using var doc = JsonDocument.Parse(await (await _client.GetAsync($"/api/v1/property-cases/{caseId}")).Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("resolvedParcelSpatialEntityId").GetGuid();
    }
}