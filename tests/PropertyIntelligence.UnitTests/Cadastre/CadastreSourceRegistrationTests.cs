using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Infrastructure;
using PropertyIntelligence.Infrastructure.Collectors.Address;
using PropertyIntelligence.Infrastructure.Collectors.Cadastre;

namespace PropertyIntelligence.UnitTests.Cadastre;

public sealed class CadastreSourceRegistrationTests
{
    [Fact]
    public void Production_cannot_register_fixture_cadastre()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            Build(new Dictionary<string, string?>
            {
                ["Collectors:CadastreSource"] = CadastreSourceGuard.Fixture
            }, "Production"));
        Assert.Contains("Fixture cadastral", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Development_live_gis_cannot_register_fixture_cadastre()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            Build(new Dictionary<string, string?>
            {
                ["Collectors:CadastreSource"] = CadastreSourceGuard.Fixture,
                ["Collectors:AddressResolutionSource"] = CadastreSourceGuard.Unavailable,
                ["Collectors:PlanningSource"] = "LiveXplan",
                ["Collectors:PersistLiveGovernmentPayloads"] = "true"
            }, "Development"));
        Assert.Contains("Fixture cadastral", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Default_live_configuration_registers_unavailable_providers_not_fixtures()
    {
        using var provider = Build(new Dictionary<string, string?>(), "Development");
        Assert.IsType<UnavailableCadastralParcelProvider>(provider.GetRequiredService<ICadastralParcelProvider>());
        Assert.IsType<UnavailableAddressResolver>(provider.GetRequiredService<IAddressResolver>());
        Assert.Null(provider.GetService<IParcelGeometryProvider>());
        Assert.Null(provider.GetService<FixtureCadastralParcelProvider>());
        Assert.Null(provider.GetService<FixtureAddressResolver>());
    }

    [Fact]
    public void Live_soi_without_persist_does_not_register_the_fixture_provider()
    {
        using var provider = Build(new Dictionary<string, string?>
        {
            ["Collectors:CadastreSource"] = CadastreSourceGuard.LiveSoiWfs,
            ["Collectors:PersistLiveGovernmentPayloads"] = "false"
        }, "Development");
        Assert.IsType<UnavailableCadastralParcelProvider>(provider.GetRequiredService<ICadastralParcelProvider>());
        Assert.Null(provider.GetService<FixtureCadastralParcelProvider>());
    }

    [Fact]
    public void Explicit_test_fixture_mode_can_register_fixture_cadastre()
    {
        using var provider = Build(new Dictionary<string, string?>
        {
            ["Collectors:CadastreSource"] = CadastreSourceGuard.Fixture,
            ["Collectors:AddressResolutionSource"] = CadastreSourceGuard.Fixture
        }, "Test");
        Assert.IsType<FixtureCadastralParcelProvider>(provider.GetRequiredService<ICadastralParcelProvider>());
        Assert.IsType<FixtureAddressResolver>(provider.GetRequiredService<IAddressResolver>());
    }

    [Fact]
    public void Live_soi_with_persist_registers_the_wfs_provider()
    {
        using var provider = Build(new Dictionary<string, string?>
        {
            ["Collectors:CadastreSource"] = CadastreSourceGuard.LiveSoiWfs,
            ["Collectors:AddressResolutionSource"] = CadastreSourceGuard.Unavailable,
            ["Collectors:PersistLiveGovernmentPayloads"] = "true"
        }, "Development");
        Assert.IsType<LiveSoiWfsCadastralParcelProvider>(provider.GetRequiredService<ICadastralParcelProvider>());
        Assert.Null(provider.GetService<FixtureCadastralParcelProvider>());
    }

    private static ServiceProvider Build(Dictionary<string, string?> values, string environment)
    {
        var configuration = new DictionaryConfiguration(values);
        var services = new ServiceCollection();
        services.AddInfrastructure(configuration, environment);
        return services.BuildServiceProvider();
    }

    private sealed class DictionaryConfiguration(Dictionary<string, string?> values) : IConfiguration
    {
        public string? this[string key]
        {
            get => values.TryGetValue(key, out var value) ? value : null;
            set => values[key] = value;
        }

        public IEnumerable<IConfigurationSection> GetChildren() => [];

        public IChangeToken GetReloadToken() => new CancellationChangeToken(CancellationToken.None);

        public IConfigurationSection GetSection(string key) => new DictionarySection(this, key);
    }

    private sealed class DictionarySection(IConfiguration configuration, string path) : IConfigurationSection
    {
        public string? this[string key]
        {
            get => configuration[Combine(key)];
            set => configuration[Combine(key)] = value;
        }

        public string Key => path.Contains(':', StringComparison.Ordinal) ? path[(path.LastIndexOf(':') + 1)..] : path;

        public string Path => path;

        public string? Value
        {
            get => configuration[path];
            set => configuration[path] = value;
        }

        public IEnumerable<IConfigurationSection> GetChildren() => [];

        public IChangeToken GetReloadToken() => new CancellationChangeToken(CancellationToken.None);

        public IConfigurationSection GetSection(string key) => new DictionarySection(configuration, Combine(key));

        private string Combine(string key) => string.IsNullOrEmpty(path) ? key : $"{path}:{key}";
    }
}
