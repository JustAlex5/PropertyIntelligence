using System.Globalization;
using System.Text.Json;
using PropertyIntelligence.Application.Abstractions;

namespace PropertyIntelligence.Infrastructure.Collectors.UrbanRenewal;

public sealed class FixtureUrbanRenewalComplexProvider : IUrbanRenewalComplexProvider
{
    public const string ResourceName = "testdata.urban-renewal.mock-moch-complexes-6962.json";
    public const string OfficialDatastore =
        "https://data.gov.il/api/3/action/datastore_search?resource_id=f65a0daf-f737-49c5-9424-d378d52104f5";
    private int _calls;

    public int CallCount => _calls;

    public Task<IReadOnlyList<UrbanRenewalComplexDraft>> FindDeclaredComplexesIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        _ = parcelPolygonWkt;
        _ = srid;
        using var stream = typeof(FixtureUrbanRenewalComplexProvider).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("MOCH urban-renewal fixture is missing.");
        using var reader = new StreamReader(stream);
        var json = reader.ReadToEnd();
        return Task.FromResult(Parse(json));
    }

    public static IReadOnlyList<UrbanRenewalComplexDraft> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("complexes", out var complexes))
        {
            return [];
        }

        var results = new List<UrbanRenewalComplexDraft>();
        foreach (var item in complexes.EnumerateArray())
        {
            var mithamId = item.GetProperty("mithamId").GetString();
            if (string.IsNullOrWhiteSpace(mithamId))
            {
                continue;
            }

            results.Add(new UrbanRenewalComplexDraft(
                mithamId,
                GetString(item, "name"),
                GetString(item, "settlementCode"),
                GetString(item, "track"),
                GetString(item, "statusText"),
                item.TryGetProperty("inExecution", out var exec) && exec.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? exec.GetBoolean()
                    : null,
                ReadDate(item, "declarationDate"),
                GetString(item, "permitCountText"),
                GetString(item, "mavatLocator"),
                GetString(item, "govmapLocator"),
                item.TryGetProperty("srid", out var sridEl) && sridEl.TryGetInt32(out var srid) ? srid : 2039,
                item.GetProperty("wkt").GetString() ?? "",
                item.GetRawText(),
                $"{OfficialDatastore}#fixture&MisparMitham={mithamId}"));
        }

        return results;
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static DateTimeOffset? ReadDate(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return parsed;
        }

        return null;
    }
}

public sealed class EmptyUrbanRenewalComplexProvider : IUrbanRenewalComplexProvider
{
    private int _calls;
    public int CallCount => _calls;

    public Task<IReadOnlyList<UrbanRenewalComplexDraft>> FindDeclaredComplexesIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        _ = parcelPolygonWkt;
        _ = srid;
        return Task.FromResult<IReadOnlyList<UrbanRenewalComplexDraft>>([]);
    }
}
