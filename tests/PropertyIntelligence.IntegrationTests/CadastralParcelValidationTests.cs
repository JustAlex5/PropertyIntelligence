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
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Spatial;
using PropertyIntelligence.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class CadastralParcelValidationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("ghcr.io/baosystems/postgis:16")
        .WithDatabase("propertyintelligence")
        .WithUsername("pi")
        .WithPassword("pi")
        .Build();

    public async Task InitializeAsync() => await _postgres.StartAsync();

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    [Fact(Timeout = 180000)]
    public async Task Unique_address_resolution_is_only_a_candidate_until_cadastre_validates()
    {
        using var factory = CreateFactory(builder =>
        {
            builder.UseSetting("Collectors:CadastreSource", CadastreSourceGuard.Unavailable);
            builder.UseSetting("Collectors:AddressResolutionSource", CadastreSourceGuard.Fixture);
        });
        using var client = TestAuth.CreateClient(factory);
        var caseId = await CreateCaseAsync(client, "תל אביב-יפו", "שדרות בן גוריון", "10");
        using var resolution = await (await client.PostAsync($"/api/v1/property-cases/{caseId}/resolution", null))
            .Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("Unique", resolution!.RootElement.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, resolution.RootElement.GetProperty("parcelSpatialEntityId").ValueKind);
        Assert.Equal(JsonValueKind.Null, resolution.RootElement.GetProperty("propertyId").ValueKind);
        Assert.Equal("6962", resolution.RootElement.GetProperty("candidates")[0].GetProperty("block").GetString());

        var collect = await client.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null);
        Assert.Equal(HttpStatusCode.Conflict, collect.StatusCode);
        using var get = await (await client.GetAsync($"/api/v1/property-cases/{caseId}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(JsonValueKind.Null, get!.RootElement.GetProperty("resolvedParcelSpatialEntityId").ValueKind);
        Assert.False(await HasParcelNaturalKeyAsync(factory, "6962/123"));
    }

    [Fact(Timeout = 180000)]
    public async Task Fixture_cadastral_identity_can_bind_a_parcel_in_explicit_fixture_mode()
    {
        using var factory = CreateFactory();
        using var client = TestAuth.CreateClient(factory);
        var caseId = await CreateCaseAsync(client);
        using var body = await ValidateAsync(client, caseId, "6962", "0", "123");
        Assert.Equal("Validated", body.RootElement.GetProperty("status").GetString());
        Assert.True(body.RootElement.GetProperty("isFixture").GetBoolean());
        var parcelId = body.RootElement.GetProperty("parcelSpatialEntityId").GetGuid();
        Assert.NotEqual(Guid.Empty, parcelId);
        Assert.Equal("6962/123", body.RootElement.GetProperty("identity").GetProperty("naturalKey").GetString());
        Assert.Equal(2039, body.RootElement.GetProperty("geometrySrid").GetInt32());
        Assert.Equal("NotValidatedInThisSlice", body.RootElement.GetProperty("addressAssociation").GetString());

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        var entity = await db.SpatialEntities.AsNoTracking().SingleAsync(x => x.Id == parcelId);
        Assert.Equal("Parcel", entity.Kind);
        Assert.Equal("6962/123", entity.NaturalKey);
        Assert.NotNull(entity.Geom);
        Assert.Equal(2039, entity.Geom!.SRID);
    }

    [Fact(Timeout = 180000)]
    public async Task Nonexistent_cadastral_identity_is_not_found_and_creates_no_spatial_entity()
    {
        using var factory = CreateFactory();
        using var client = TestAuth.CreateClient(factory);
        var caseId = await CreateCaseAsync(client);
        using var body = await ValidateAsync(client, caseId, "38103", "0", "99999");
        Assert.Equal("NotFound", body.RootElement.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("parcelSpatialEntityId").ValueKind);
        Assert.False(await HasParcelNaturalKeyAsync(factory, "38103/99999"));
        using var get = await (await client.GetAsync($"/api/v1/property-cases/{caseId}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(JsonValueKind.Null, get!.RootElement.GetProperty("resolvedParcelSpatialEntityId").ValueKind);
    }

    [Fact(Timeout = 180000)]
    public async Task Invalid_geometry_does_not_create_a_spatial_entity()
    {
        await AssertStatusCreatesNoParcelAsync(
            CadastralValidationStatus.InvalidGeometry,
            CadastralParcelIdentity.Create("38103", "0", "20"));
    }

    [Fact(Timeout = 180000)]
    public async Task Ambiguous_records_are_not_arbitrarily_selected()
    {
        await AssertStatusCreatesNoParcelAsync(
            CadastralValidationStatus.Ambiguous,
            CadastralParcelIdentity.Create("38103", "0", "20"));
    }

    [Fact(Timeout = 180000)]
    public async Task Source_unavailable_does_not_corrupt_case_state()
    {
        using var factory = CreateFactory(builder =>
        {
            builder.UseSetting("Collectors:CadastreSource", CadastreSourceGuard.Unavailable);
            builder.UseSetting("Collectors:AddressResolutionSource", CadastreSourceGuard.Unavailable);
        });
        using var client = TestAuth.CreateClient(factory);
        var caseId = await CreateCaseAsync(client);
        using var body = await ValidateAsync(client, caseId, "38103", "0", "20");
        Assert.Equal("SourceUnavailable", body.RootElement.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("parcelSpatialEntityId").ValueKind);
        Assert.False(body.RootElement.GetProperty("isFixture").GetBoolean());
        Assert.False(await HasParcelNaturalKeyAsync(factory, "38103/20"));

        using var get = await (await client.GetAsync($"/api/v1/property-cases/{caseId}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("Open", get!.RootElement.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, get.RootElement.GetProperty("resolvedParcelSpatialEntityId").ValueKind);
        Assert.Equal("באר שבע", get.RootElement.GetProperty("address").GetProperty("city").GetString());
    }

    [Fact(Timeout = 180000)]
    public async Task Tabu_resolution_fails_closed_when_cadastre_is_unavailable()
    {
        using var factory = CreateFactory(builder =>
        {
            builder.UseSetting("Collectors:CadastreSource", CadastreSourceGuard.Unavailable);
            builder.UseSetting("Collectors:AddressResolutionSource", CadastreSourceGuard.Unavailable);
        });
        using var client = TestAuth.CreateClient(factory);
        var caseId = await CreateCaseAsync(client);
        (await client.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" }))
            .EnsureSuccessStatusCode();
        var resolution = await client.PostAsync($"/api/v1/property-cases/{caseId}/resolution", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, resolution.StatusCode);
        using var error = await resolution.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("CadastralParcelNotValidated", error!.RootElement.GetProperty("error").GetProperty("code").GetString());
        using var get = await (await client.GetAsync($"/api/v1/property-cases/{caseId}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(JsonValueKind.Null, get!.RootElement.GetProperty("resolvedParcelSpatialEntityId").ValueKind);
        Assert.Equal(JsonValueKind.Null, get.RootElement.GetProperty("propertyId").ValueKind);
    }

    private async Task AssertStatusCreatesNoParcelAsync(CadastralValidationStatus status, CadastralParcelIdentity identity)
    {
        using var factory = CreateFactory(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ICadastralParcelProvider>();
                services.AddSingleton<ICadastralParcelProvider>(new ScriptedCadastralParcelProvider(status, identity));
            });
        });
        using var client = TestAuth.CreateClient(factory);
        var caseId = await CreateCaseAsync(client);
        using var body = await ValidateAsync(client, caseId, identity.Gush, identity.GushSuffix, identity.Parcel);
        Assert.Equal(status.ToString(), body.RootElement.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("parcelSpatialEntityId").ValueKind);
        Assert.False(await HasParcelNaturalKeyAsync(factory, identity.ParcelNaturalKey));
        using var get = await (await client.GetAsync($"/api/v1/property-cases/{caseId}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(JsonValueKind.Null, get!.RootElement.GetProperty("resolvedParcelSpatialEntityId").ValueKind);
    }

    private WebApplicationFactory<Program> CreateFactory(Action<IWebHostBuilder>? extra = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:PropertyIntelligence", _postgres.GetConnectionString());
            TestAuth.Configure(builder);
            extra?.Invoke(builder);
        });

    private static async Task<Guid> CreateCaseAsync(
        HttpClient client,
        string city = "באר שבע",
        string street = "רחבת רד\"ק",
        string houseNumber = "16")
    {
        var create = await client.PostAsJsonAsync("/api/v1/property-cases", new
        {
            address = new { city, street, houseNumber },
            seller = new { name = "ישראל ישראלי" }
        });
        create.EnsureSuccessStatusCode();
        return (await create.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<JsonDocument> ValidateAsync(HttpClient client, Guid caseId, string gush, string suffix, string parcel)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/v1/property-cases/{caseId}/cadastral-validation",
            new { gush, gushSuffix = suffix, parcel });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonDocument>())!;
    }

    private static async Task<bool> HasParcelNaturalKeyAsync(WebApplicationFactory<Program> factory, string naturalKey)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        return await db.SpatialEntities.AsNoTracking().AnyAsync(x => x.Kind == "Parcel" && x.NaturalKey == naturalKey);
    }

    private sealed class ScriptedCadastralParcelProvider(
        CadastralValidationStatus status,
        CadastralParcelIdentity identity) : ICadastralParcelProvider
    {
        public Task<CadastralParcelValidationResult> ValidateAndGetParcelAsync(
            CadastralParcelIdentity requested,
            CancellationToken cancellationToken) =>
            Task.FromResult(CadastralParcelValidationResult.Failed(
                status,
                requested.Gush == identity.Gush ? identity : requested,
                "scripted",
                "scripted:cadastre",
                false,
                DateTimeOffset.UtcNow,
                "scripted failure"));
    }
}
