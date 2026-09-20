using PropertyIntelligence.Application.Collections;

namespace PropertyIntelligence.UnitTests.Cadastre;

public sealed class CadastreSourceGuardTests
{
    [Fact]
    public void Production_rejects_fixture_cadastre_and_address_sources()
    {
        var options = DemoOptions(CadastreSourceGuard.Fixture, CadastreSourceGuard.Fixture);
        var error = Assert.Throws<InvalidOperationException>(() => CadastreSourceGuard.EnsureSafe(options, "Production"));
        Assert.Contains("Fixture cadastral", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Live_gis_rejects_fixture_cadastre_even_in_development()
    {
        var options = DemoOptions(CadastreSourceGuard.Fixture, CadastreSourceGuard.Unavailable);
        options.PlanningSource = "LiveXplan";
        options.PersistLiveGovernmentPayloads = true;
        var error = Assert.Throws<InvalidOperationException>(() => CadastreSourceGuard.EnsureSafe(options, "Development"));
        Assert.Contains("Fixture cadastral", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Live_soi_without_persist_does_not_fall_back_to_fixture()
    {
        var options = DemoOptions(CadastreSourceGuard.LiveSoiWfs, CadastreSourceGuard.Unavailable);
        Assert.Equal(
            CadastreSourceGuard.Unavailable,
            CadastreSourceGuard.ResolveCadastreImplementation(options, "Development"));
    }

    [Fact]
    public void Blank_source_is_unavailable_not_fixture()
    {
        var options = DemoOptions(" ", null);
        Assert.Equal(CadastreSourceGuard.Unavailable, CadastreSourceGuard.Normalize(options.CadastreSource));
        Assert.Equal(
            CadastreSourceGuard.Unavailable,
            CadastreSourceGuard.ResolveCadastreImplementation(options, "Development"));
        Assert.Equal(
            CadastreSourceGuard.Unavailable,
            CadastreSourceGuard.ResolveAddressImplementation(options, "Development"));
    }

    [Fact]
    public void Explicit_fixture_is_allowed_only_in_non_live_non_production()
    {
        var options = DemoOptions(CadastreSourceGuard.Fixture, CadastreSourceGuard.Fixture);
        Assert.Equal(
            CadastreSourceGuard.Fixture,
            CadastreSourceGuard.ResolveCadastreImplementation(options, "Development"));
        Assert.Equal(
            CadastreSourceGuard.Fixture,
            CadastreSourceGuard.ResolveAddressImplementation(options, "Test"));
    }

    private static CollectorRuntimeOptions DemoOptions(string? cadastre, string? address) => new()
    {
        CadastreSource = cadastre ?? "",
        AddressResolutionSource = address ?? "",
        PlanningSource = "Fixture",
        PermitSource = "Fixture",
        PersistLiveGovernmentPayloads = false
    };
}
