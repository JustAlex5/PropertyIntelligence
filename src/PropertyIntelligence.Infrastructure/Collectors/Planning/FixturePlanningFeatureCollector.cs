using System.Globalization;
using System.Text;
using System.Text.Json;
using PropertyIntelligence.Application.Abstractions;

namespace PropertyIntelligence.Infrastructure.Collectors.Planning;

public sealed class FixturePlanningFeatureCollector : IPlanningFeatureCollector
{
    public const string ResourceName = "testdata.planning.mock-xplan-intersects-6962-123.json";
    public const string GoldenResourceName = "testdata.planning.mock-xplan-intersects-38103-20.json";
    public const string OfficialEndpoint =
        "https://ags.iplan.gov.il/arcgisiplan/rest/services/PlanningPublic/Xplan/MapServer/1/query";
    private int _calls;

    public int CallCount => _calls;

    public Task<IReadOnlyList<PlanningFeatureDraft>> FindPlansIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        _ = parcelPolygonWkt;
        _ = srid;
        var results = new List<PlanningFeatureDraft>();
        results.AddRange(ParseResource(ResourceName));
        results.AddRange(ParseResource(GoldenResourceName));
        return Task.FromResult<IReadOnlyList<PlanningFeatureDraft>>(results);
    }

    private static IReadOnlyList<PlanningFeatureDraft> ParseResource(string resourceName)
    {
        using var stream = typeof(FixturePlanningFeatureCollector).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"XPLAN fixture {resourceName} is missing.");
        using var reader = new StreamReader(stream);
        return XplanFeatureSetMapper.Parse(reader.ReadToEnd(), $"{OfficialEndpoint}#fixture");
    }
}

public static class XplanFeatureSetMapper
{
    public static IReadOnlyList<PlanningFeatureDraft> Parse(string featureSetJson, string locatorPrefix)
    {
        using var doc = JsonDocument.Parse(featureSetJson);
        if (!doc.RootElement.TryGetProperty("features", out var features))
        {
            return [];
        }

        var results = new List<PlanningFeatureDraft>();
        foreach (var feature in features.EnumerateArray())
        {
            var attributes = feature.GetProperty("attributes");
            var mpId = FormatMpId(attributes.GetProperty("mp_id"));
            if (string.IsNullOrWhiteSpace(mpId))
            {
                continue;
            }

            var wkt = RingsToWkt(feature.GetProperty("geometry").GetProperty("rings"));
            results.Add(new PlanningFeatureDraft(
                mpId,
                GetString(attributes, "pl_number"),
                GetString(attributes, "pl_name"),
                GetString(attributes, "station_desc"),
                GetString(attributes, "pl_url"),
                ReadEpoch(attributes, "last_update_date"),
                ReadEpoch(attributes, "pl_date_8"),
                2039,
                wkt,
                feature.GetRawText(),
                $"{locatorPrefix}?mp_id={mpId}"));
        }

        return results;
    }

    public static string ToEsriPolygonJson(string wkt)
    {
        // Fixture/live query helper: envelope of WKT is enough for Intersects against XPLAN.
        var numbers = ExtractNumbers(wkt);
        if (numbers.Count < 2)
        {
            throw new InvalidOperationException("Cannot build Esri geometry from WKT.");
        }

        var xs = numbers.Where((_, i) => i % 2 == 0).ToArray();
        var ys = numbers.Where((_, i) => i % 2 == 1).ToArray();
        return JsonSerializer.Serialize(new
        {
            rings = new[]
            {
                new[]
                {
                    new[] { xs.Min(), ys.Min() },
                    new[] { xs.Max(), ys.Min() },
                    new[] { xs.Max(), ys.Max() },
                    new[] { xs.Min(), ys.Max() },
                    new[] { xs.Min(), ys.Min() }
                }
            },
            spatialReference = new { wkid = 2039 }
        });
    }

    public static string RingsToWkt(JsonElement rings)
    {
        var polygons = new List<string>();
        foreach (var ring in rings.EnumerateArray())
        {
            var coords = new List<string>();
            foreach (var point in ring.EnumerateArray())
            {
                var x = point[0].GetDouble().ToString(CultureInfo.InvariantCulture);
                var y = point[1].GetDouble().ToString(CultureInfo.InvariantCulture);
                coords.Add($"{x} {y}");
            }

            polygons.Add($"(({string.Join(", ", coords)}))");
        }

        return $"MULTIPOLYGON({string.Join(", ", polygons)})";
    }

    private static string FormatMpId(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetInt64(out var n) ? n.ToString(CultureInfo.InvariantCulture) : element.GetRawText(),
            JsonValueKind.String => element.GetString() ?? "",
            _ => element.GetRawText()
        };

    private static string? GetString(JsonElement attributes, string name) =>
        attributes.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : value.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False
                ? value.GetRawText()
                : null;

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

        return null;
    }

    private static List<double> ExtractNumbers(string wkt)
    {
        var numbers = new List<double>();
        var current = new StringBuilder();
        foreach (var ch in wkt)
        {
            if (char.IsDigit(ch) || ch is '.' or '-' or '+')
            {
                current.Append(ch);
            }
            else if (current.Length > 0)
            {
                if (double.TryParse(current.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
                {
                    numbers.Add(n);
                }

                current.Clear();
            }
        }

        return numbers;
    }
}
