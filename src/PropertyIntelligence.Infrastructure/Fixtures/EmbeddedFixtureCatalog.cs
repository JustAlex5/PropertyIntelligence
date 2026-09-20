using System.Reflection;
using PropertyIntelligence.Application.Abstractions;

namespace PropertyIntelligence.Infrastructure.Fixtures;

public sealed class EmbeddedFixtureCatalog : IFixtureCatalog
{
    public const string BenGurion10 = "mock-tabu-ben-gurion-10";

    public bool TryGet(string fixtureId, out FixtureContent fixture)
    {
        if (!string.Equals(fixtureId, BenGurion10, StringComparison.Ordinal))
        {
            fixture = null!;
            return false;
        }

        var assembly = typeof(EmbeddedFixtureCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream("testdata.land-registry.mock-tabu-ben-gurion-10.json")
            ?? throw new InvalidOperationException("Mock Tabu fixture resource is missing.");
        using var reader = new StreamReader(stream);
        var json = reader.ReadToEnd();
        fixture = new FixtureContent(BenGurion10, "testdata/land-registry/mock-tabu-ben-gurion-10.json", json);
        return true;
    }
}
