using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Spatial;
using PropertyIntelligence.Infrastructure;
using PropertyIntelligence.Infrastructure.Collectors.Cadastre;

namespace PropertyIntelligence.UnitTests.Cadastre;

public sealed class FixtureCadastralParcelProviderTests
{
    [Fact]
    public async Task Fixture_provider_validates_synthetic_6962_and_recorded_38103()
    {
        var clock = new SystemClock();
        var provider = new FixtureCadastralParcelProvider(new FixtureParcelGeometryProvider(clock), clock);
        var found = await provider.ValidateAndGetParcelAsync(
            CadastralParcelIdentity.Create("6962", "0", "123"),
            CancellationToken.None);
        Assert.True(found.IsValidated);
        Assert.True(found.IsFixture);
        Assert.Equal(2039, found.Geometry!.Srid);

        var golden = await provider.ValidateAndGetParcelAsync(
            CadastralParcelIdentity.Create("38103", "0", "20"),
            CancellationToken.None);
        Assert.True(golden.IsValidated);
        Assert.Equal("38103", golden.Identity.Gush);
        Assert.Equal("20", golden.Identity.Parcel);
        Assert.Equal(2039, golden.Geometry!.Srid);

        var missing = await provider.ValidateAndGetParcelAsync(
            CadastralParcelIdentity.Create("38103", "0", "99999"),
            CancellationToken.None);
        Assert.Equal(CadastralValidationStatus.NotFound, missing.Status);
    }
}
