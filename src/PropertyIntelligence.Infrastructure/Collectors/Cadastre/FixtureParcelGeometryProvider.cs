using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;

namespace PropertyIntelligence.Infrastructure.Collectors.Cadastre;

public sealed class FixtureParcelGeometryProvider(IClock clock) : IParcelGeometryProvider
{
    public const string ResourceName = "testdata.cadastre.mock-parcel-6962-123.json";
    private int _calls;

    public int CallCount => _calls;

    public Task<ParcelGeometryResult?> GetParcelPolygonAsync(string block, string parcel, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        if (block != "6962" || parcel != "123")
        {
            return Task.FromResult<ParcelGeometryResult?>(null);
        }

        using var stream = typeof(FixtureParcelGeometryProvider).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("Cadastre fixture is missing.");
        using var reader = new StreamReader(stream);
        var json = reader.ReadToEnd();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var wkt = root.GetProperty("wkt").GetString() ?? "";
        var srid = root.GetProperty("srid").GetInt32();
        var hash = ContentHash.Sha256(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(wkt))));
        return Task.FromResult<ParcelGeometryResult?>(new ParcelGeometryResult(
            block,
            parcel,
            srid,
            wkt,
            root.GetProperty("source").GetProperty("locator").GetString() ?? ResourceName,
            "Survey of Israel cadastral fixture",
            ParcelGeometryPayload.NotLegalCadastralReconstruction,
            clock.UtcNow,
            hash));
    }
}
