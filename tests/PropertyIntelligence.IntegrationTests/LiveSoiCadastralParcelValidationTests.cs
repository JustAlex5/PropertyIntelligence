using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Spatial;
using PropertyIntelligence.Infrastructure.Collectors.Cadastre;
using PropertyIntelligence.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class LiveSoiCadastralParcelValidationTests
{
    public const string LiveFlag = "RUN_LIVE_SOI";

    [Fact]
    [Trait("Category", "LiveExternal")]
    public async Task Golden_identity_is_exactly_one_parcels_itm_record_with_itm_geometry()
    {
        if (!LiveEnabled())
        {
            return;
        }

        var identity = CadastralParcelIdentity.Create("38103", "0", "20");
        var options = new CollectorRuntimeOptions
        {
            CadastreSource = CadastreSourceGuard.LiveSoiWfs,
            PersistLiveGovernmentPayloads = true
        };
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        var provider = new LiveSoiWfsCadastralParcelProvider(http, options, new PropertyIntelligence.Infrastructure.SystemClock());
        var locator = provider.BuildLocator(identity);
        var result = await provider.ValidateAndGetParcelAsync(identity, CancellationToken.None);

        Assert.Contains("CQL_FILTER=", locator, StringComparison.Ordinal);
        Assert.Contains("GUSH_NUM%3D38103", locator, StringComparison.Ordinal);
        Assert.Equal(CadastralValidationStatus.Validated, result.Status);
        Assert.Equal("באר שבע", result.LocalityName);
        Assert.Equal("9000", result.LocalityCode);
        Assert.Equal("מוסדר", result.CadastralStatus);
        Assert.Equal(2039, result.Geometry!.Srid);
        Assert.False(result.IsFixture);
        Assert.Equal(927d, result.RegisteredAreaInformational);
        Assert.NotNull(result.ShapeAreaDiagnostic);
        Assert.InRange(Math.Abs(result.ShapeAreaDiagnostic!.Value - 927d), 0, 50);
    }

    [Fact(Timeout = 300000)]
    [Trait("Category", "LiveExternal")]
    public async Task Validated_golden_parcel_binds_spatial_entity_and_runs_national_collectors()
    {
        if (!LiveEnabled())
        {
            return;
        }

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
                seller = new { name = "ישראל ישראלי" }
            });
            create.EnsureSuccessStatusCode();
            var caseId = (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();

            using var validation = await (await client.PostAsJsonAsync(
                $"/api/v1/property-cases/{caseId}/cadastral-validation",
                new { gush = "38103", gushSuffix = "0", parcel = "20" })).Content.ReadFromJsonAsync<JsonDocument>();
            Assert.Equal("Validated", validation!.RootElement.GetProperty("status").GetString());
            Assert.False(validation.RootElement.GetProperty("isFixture").GetBoolean());
            var parcelId = validation.RootElement.GetProperty("parcelSpatialEntityId").GetGuid();
            Assert.NotEqual(Guid.Empty, parcelId);
            Assert.Equal("באר שבע", validation.RootElement.GetProperty("localityName").GetString());
            Assert.Equal(2039, validation.RootElement.GetProperty("geometrySrid").GetInt32());

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
                var entity = await db.SpatialEntities.AsNoTracking().SingleAsync(x => x.Id == parcelId);
                Assert.Equal("Parcel", entity.Kind);
                Assert.Equal("38103/20", entity.NaturalKey);
                Assert.NotNull(entity.Geom);
                Assert.Equal(2039, entity.Geom!.SRID);
                Assert.True(entity.Geom.IsValid);
            }

            var planning = await client.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null);
            planning.EnsureSuccessStatusCode();
            using var planningBody = await planning.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.Equal(parcelId, planningBody!.RootElement.GetProperty("parcelSpatialEntityId").GetGuid());
            Assert.True(planningBody.RootElement.GetProperty("externalCall").GetBoolean());

            var get = await client.GetAsync($"/api/v1/property-cases/{caseId}");
            get.EnsureSuccessStatusCode();
            using var caseBody = await get.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.Equal(parcelId, caseBody!.RootElement.GetProperty("resolvedParcelSpatialEntityId").GetGuid());
            Assert.Equal(JsonValueKind.Null, caseBody.RootElement.GetProperty("propertyId").ValueKind);

            WriteLiveResult(new
            {
                retrievedAt = DateTimeOffset.UtcNow,
                addressManualMapping = "רחבת רד\"ק 16, באר שבע",
                addressAssociation = "NotValidatedInThisSlice",
                identity = new { gush = "38103", gushSuffix = "0", parcel = "20", naturalKey = "38103/20" },
                validation = JsonSerializer.Deserialize<JsonElement>(validation.RootElement.GetRawText()),
                spatialEntity = new { id = parcelId, kind = "Parcel", naturalKey = "38103/20", srid = 2039 },
                collectors = new
                {
                    xplan = JsonSerializer.Deserialize<JsonElement>(planningBody.RootElement.GetRawText()),
                    moch = new { coverage = "NotCollected", reason = "LiveMoch is not implemented / legally gated." },
                    municipalPermits = new { coverage = "NotCollected", reason = "No supported Be'er Sheva permit collector. Tel Aviv IView2 was not used." }
                },
                propertyId = (Guid?)null
            });
        }
        finally
        {
            await postgres.DisposeAsync();
        }
    }

    private static bool LiveEnabled() =>
        string.Equals(Environment.GetEnvironmentVariable(LiveFlag), "1", StringComparison.Ordinal);

    private static void WriteLiveResult(object payload)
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

        var path = Path.Combine(dir.FullName, "testdata", "live-validation", "radak-16-cadastral-result.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
    }
}
