using System.Globalization;
using System.Text.Json;
using NetTopologySuite.Geometries;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Spatial;
using PropertyIntelligence.Infrastructure.Spatial;

namespace PropertyIntelligence.Infrastructure.Collectors.Cadastre;

public static class SoiParcelsItmResponseParser
{
    public const int ExpectedSrid = GeometryWkt.IsraelTm;
    public const string ProviderName = "Survey of Israel Parcels_ITM";

    public static CadastralParcelValidationResult Parse(
        string json,
        CadastralParcelIdentity requested,
        string locator,
        DateTimeOffset retrievedAt)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return CadastralParcelValidationResult.Failed(
                CadastralValidationStatus.SourceUnavailable,
                requested,
                ProviderName,
                locator,
                false,
                retrievedAt,
                "SOI WFS response was not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (!root.TryGetProperty("features", out var features) || features.ValueKind != JsonValueKind.Array)
            {
                return CadastralParcelValidationResult.Failed(
                    CadastralValidationStatus.SourceUnavailable,
                    requested,
                    ProviderName,
                    locator,
                    false,
                    retrievedAt,
                    "SOI WFS response did not contain a FeatureCollection.");
            }

            var matched = ReadMatchedCount(root, features.GetArrayLength());
            if (matched == 0 || features.GetArrayLength() == 0)
            {
                return CadastralParcelValidationResult.Failed(
                    CadastralValidationStatus.NotFound,
                    requested,
                    ProviderName,
                    locator,
                    false,
                    retrievedAt,
                    "No cadastral parcel matched the requested identity.");
            }

            if (matched > 1 || features.GetArrayLength() > 1)
            {
                return CadastralParcelValidationResult.Failed(
                    CadastralValidationStatus.Ambiguous,
                    requested,
                    ProviderName,
                    locator,
                    false,
                    retrievedAt,
                    "Multiple cadastral records matched the requested identity.");
            }

            var feature = features[0];
            if (!feature.TryGetProperty("properties", out var properties)
                || !feature.TryGetProperty("geometry", out var geometryElement)
                || geometryElement.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                return CadastralParcelValidationResult.Failed(
                    CadastralValidationStatus.InvalidGeometry,
                    requested,
                    ProviderName,
                    locator,
                    false,
                    retrievedAt,
                    "The cadastral record did not include geometry.");
            }

            if (!IdentitiesMatch(properties, requested))
            {
                return CadastralParcelValidationResult.Failed(
                    CadastralValidationStatus.NotFound,
                    requested,
                    ProviderName,
                    locator,
                    false,
                    retrievedAt,
                    "The returned cadastral record did not match the requested identity.");
            }

            if (root.TryGetProperty("crs", out var crs) && !CrsIs2039(crs))
            {
                return CadastralParcelValidationResult.Failed(
                    CadastralValidationStatus.InvalidGeometry,
                    requested,
                    ProviderName,
                    locator,
                    false,
                    retrievedAt,
                    "SOI geometry CRS was not EPSG:2039.");
            }

            Geometry parsed;
            string wkt;
            string geometryType;
            try
            {
                wkt = GeoJsonToWkt(geometryElement);
                parsed = GeometryWkt.ParseMultiPolygon(wkt, ExpectedSrid);
                geometryType = parsed.GeometryType;
                if (parsed.IsEmpty || !parsed.IsValid || parsed.Area <= 0)
                {
                    return CadastralParcelValidationResult.Failed(
                        CadastralValidationStatus.InvalidGeometry,
                        requested,
                        ProviderName,
                        locator,
                        false,
                        retrievedAt,
                        "SOI geometry was empty or invalid.");
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
            {
                return CadastralParcelValidationResult.Failed(
                    CadastralValidationStatus.InvalidGeometry,
                    requested,
                    ProviderName,
                    locator,
                    false,
                    retrievedAt,
                    "SOI geometry could not be parsed as a polygon.");
            }

            var note = ReadString(properties, "NOTE");
            var limitations = new List<string>
            {
                CadastralParcelValidationResult.ParcelGeometryDisclaimer,
                "Registered GIS area is informational and is not a legal cadastral exhibit.",
                "This slice validates cadastral identity, not the intake address."
            };
            if (!string.IsNullOrWhiteSpace(note))
            {
                limitations.Add(note);
            }

            return new CadastralParcelValidationResult(
                CadastralValidationStatus.Validated,
                requested,
                new CadastralParcelGeometry(ExpectedSrid, GeometryWkt.ToWkt(parsed), geometryType),
                ReadNumberString(properties, "LOCALITY_I"),
                ReadString(properties, "LOCALITY_N"),
                ReadString(properties, "STATUS_TEX"),
                ProviderName,
                locator,
                false,
                retrievedAt,
                ReadNumberString(properties, "PARCEL_ID"),
                ReadDate(properties, "SYS_DATE"),
                ReadDouble(properties, "LEGAL_AREA"),
                parsed.Area,
                CadastralParcelValidationResult.ParcelGeometryDisclaimer,
                limitations);
        }
    }

    private static int ReadMatchedCount(JsonElement root, int featureCount)
    {
        foreach (var name in new[] { "numberMatched", "totalFeatures" })
        {
            if (root.TryGetProperty(name, out var value) && value.TryGetInt32(out var count))
            {
                return count;
            }
        }

        return featureCount;
    }

    private static bool IdentitiesMatch(JsonElement properties, CadastralParcelIdentity requested) =>
        string.Equals(ReadNumberString(properties, "GUSH_NUM"), requested.Gush, StringComparison.Ordinal)
        && string.Equals(ReadNumberString(properties, "GUSH_SUFFI"), requested.GushSuffix, StringComparison.Ordinal)
        && string.Equals(ReadNumberString(properties, "PARCEL"), requested.Parcel, StringComparison.Ordinal);

    private static bool CrsIs2039(JsonElement crs)
    {
        if (crs.TryGetProperty("properties", out var props) && props.TryGetProperty("name", out var name))
        {
            var text = name.GetString() ?? "";
            return text.Contains("2039", StringComparison.Ordinal);
        }

        return true;
    }

    private static string GeoJsonToWkt(JsonElement geometry)
    {
        var type = geometry.GetProperty("type").GetString();
        var coordinates = geometry.GetProperty("coordinates");
        return type switch
        {
            "Polygon" => "POLYGON" + PolygonText(coordinates),
            "MultiPolygon" => "MULTIPOLYGON(" + string.Join(",", coordinates.EnumerateArray().Select(PolygonText)) + ")",
            _ => throw new InvalidOperationException("Geometry must be a polygon or multipolygon.")
        };
    }

    private static string PolygonText(JsonElement rings) =>
        "(" + string.Join(",", rings.EnumerateArray().Select(RingText)) + ")";

    private static string RingText(JsonElement ring) =>
        "(" + string.Join(", ", ring.EnumerateArray().Select(PositionText)) + ")";

    private static string PositionText(JsonElement position)
    {
        var x = position[0].GetDouble().ToString("G17", CultureInfo.InvariantCulture);
        var y = position[1].GetDouble().ToString("G17", CultureInfo.InvariantCulture);
        return $"{x} {y}";
    }

    private static string ReadNumberString(JsonElement properties, string name)
    {
        if (!properties.TryGetProperty(name, out var value))
        {
            return "";
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt64(out var integer) => integer.ToString(CultureInfo.InvariantCulture),
            JsonValueKind.Number => value.GetDouble().ToString("0", CultureInfo.InvariantCulture),
            JsonValueKind.String => value.GetString() ?? "",
            _ => ""
        };
    }

    private static string? ReadString(JsonElement properties, string name) =>
        properties.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : value.ValueKind == JsonValueKind.Number
                ? ReadNumberString(properties, name)
                : null;

    private static double? ReadDouble(JsonElement properties, string name)
    {
        if (!properties.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String
            && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static DateTimeOffset? ReadDate(JsonElement properties, string name)
    {
        var text = ReadString(properties, name);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return parsed;
        }

        return null;
    }
}
