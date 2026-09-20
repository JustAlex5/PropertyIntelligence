using System.Globalization;
using System.Text.Json;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Infrastructure.Collectors.Planning;

namespace PropertyIntelligence.Infrastructure.Collectors.Permits;

public sealed class FixtureMunicipalPermitCollector : IMunicipalPermitCollector
{
    public const string ResourceName = "testdata.permits.mock-tlv-772-intersects-6962-123.json";
    public const string OfficialEndpoint =
        "https://gisn.tel-aviv.gov.il/arcgis/rest/services/IView2/MapServer/772/query";
    private int _calls;

    public int CallCount => _calls;

    public Task<IReadOnlyList<MunicipalPermitDraft>> FindPermitsIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        _ = parcelPolygonWkt;
        _ = srid;
        using var stream = typeof(FixtureMunicipalPermitCollector).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("TLV permit fixture is missing.");
        using var reader = new StreamReader(stream);
        var json = reader.ReadToEnd();
        return Task.FromResult(TelAvivPermitFeatureSetMapper.Parse(json, $"{OfficialEndpoint}#fixture"));
    }
}

public sealed class EmptyMunicipalPermitCollector : IMunicipalPermitCollector
{
    private int _calls;
    public int CallCount => _calls;

    public Task<IReadOnlyList<MunicipalPermitDraft>> FindPermitsIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        _ = parcelPolygonWkt;
        _ = srid;
        return Task.FromResult<IReadOnlyList<MunicipalPermitDraft>>([]);
    }
}

public sealed class FailingMunicipalPermitCollector : IMunicipalPermitCollector
{
    private int _calls;
    public int CallCount => _calls;

    public Task<IReadOnlyList<MunicipalPermitDraft>> FindPermitsIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        throw new InvalidOperationException("Simulated Tel Aviv IView2 query failure.");
    }
}

public static class TelAvivPermitFeatureSetMapper
{
    public static IReadOnlyList<MunicipalPermitDraft> Parse(string featureSetJson, string locatorPrefix)
    {
        using var doc = JsonDocument.Parse(featureSetJson);
        if (!doc.RootElement.TryGetProperty("features", out var features))
        {
            return [];
        }

        var results = new List<MunicipalPermitDraft>();
        foreach (var feature in features.EnumerateArray())
        {
            var attributes = feature.GetProperty("attributes");
            var requestNum = GetString(attributes, "request_num");
            if (string.IsNullOrWhiteSpace(requestNum))
            {
                continue;
            }

            var wkt = XplanFeatureSetMapper.RingsToWkt(feature.GetProperty("geometry").GetProperty("rings"));
            results.Add(new MunicipalPermitDraft(
                requestNum,
                GetString(attributes, "permission_num"),
                ReadEpoch(attributes, "open_request"),
                ReadEpoch(attributes, "permission_date"),
                ReadEpoch(attributes, "permission_expiry"),
                GetString(attributes, "request_stage"),
                GetString(attributes, "building_stage"),
                GetString(attributes, "application_type"),
                GetString(attributes, "addresses"),
                GetString(attributes, "building_num"),
                GetString(attributes, "sw_tama_38"),
                ReadEpoch(attributes, "tr_hathalat_bniya"),
                GetString(attributes, "occupation"),
                GetString(attributes, "finished"),
                2039,
                wkt,
                feature.GetRawText(),
                $"{locatorPrefix}?request_num={requestNum}"));
        }

        return results;
    }

    private static string? GetString(JsonElement attributes, string name)
    {
        if (!attributes.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
    }

    private static DateTimeOffset? ReadEpoch(JsonElement attributes, string name)
    {
        if (!attributes.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var ms))
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(ms);
        }

        if (value.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return parsed;
        }

        return null;
    }
}
