using PropertyIntelligence.Application.LandRegistry;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.UnitTests.LandRegistry;

public sealed class CadastralIdentityGateTests
{
    [Fact]
    public void Matching_gush_and_parcel_accepts_tabu_subparcel()
    {
        var result = CadastralIdentityGate.Evaluate(
            new ParsedCadastralIdentity("38103", "20", "8"),
            CadastralParcelIdentity.Create("38103", "0", "20"));
        Assert.True(result.IsMatch);
        Assert.Equal("8", result.ParsedSubParcel);
        Assert.Equal("CadastralIdentityMatch", result.Code);
    }

    [Fact]
    public void Gush_mismatch_is_rejected()
    {
        var result = CadastralIdentityGate.Evaluate(
            new ParsedCadastralIdentity("38104", "20", "8"),
            CadastralParcelIdentity.Create("38103", "0", "20"));
        Assert.False(result.IsMatch);
        Assert.Equal("CadastralIdentityMismatch", result.Code);
    }

    [Fact]
    public void Parcel_mismatch_is_rejected()
    {
        var result = CadastralIdentityGate.Evaluate(
            new ParsedCadastralIdentity("38103", "21", "8"),
            CadastralParcelIdentity.Create("38103", "0", "20"));
        Assert.False(result.IsMatch);
    }

    [Fact]
    public void Apartment_number_is_independent_of_subparcel()
    {
        const string apartmentNumber = "8";
        var parsed = new ParsedCadastralIdentity("38103", "20", "17");
        Assert.NotEqual(apartmentNumber, parsed.SubParcel);
        var gate = CadastralIdentityGate.Evaluate(
            parsed,
            CadastralParcelIdentity.Create("38103", "0", "20"));
        Assert.True(gate.IsMatch);
        Assert.Equal("17", gate.ParsedSubParcel);
    }
}
