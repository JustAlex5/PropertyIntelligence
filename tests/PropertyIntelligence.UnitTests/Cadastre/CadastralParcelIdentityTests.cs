using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.UnitTests.Cadastre;

public sealed class CadastralParcelIdentityTests
{
    [Fact]
    public void Create_defaults_missing_suffix_to_zero_and_keeps_existing_parcel_natural_key()
    {
        var identity = CadastralParcelIdentity.Create("38103", null, "20");
        Assert.Equal("0", identity.GushSuffix);
        Assert.Equal("38103/20", identity.ParcelNaturalKey);
        Assert.DoesNotContain("/0/", identity.ParcelNaturalKey, StringComparison.Ordinal);
    }
}
