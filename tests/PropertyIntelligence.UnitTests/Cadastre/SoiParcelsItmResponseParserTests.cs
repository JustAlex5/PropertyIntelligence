using System.Text.Json;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Spatial;
using PropertyIntelligence.Infrastructure.Collectors.Cadastre;

namespace PropertyIntelligence.UnitTests.Cadastre;

public sealed class SoiParcelsItmResponseParserTests
{
    private static readonly CadastralParcelIdentity Golden = CadastralParcelIdentity.Create("38103", "0", "20");

    [Fact]
    public void Golden_record_is_validated_with_itm_polygon_and_beer_sheva_locality()
    {
        var result = SoiParcelsItmResponseParser.Parse(
            CadastreTestData.GoldenFeatureCollection(),
            Golden,
            "wfs:golden",
            DateTimeOffset.Parse("2026-09-19T08:00:00Z"));

        Assert.True(result.IsValidated);
        Assert.Equal(CadastralValidationStatus.Validated, result.Status);
        Assert.Equal("38103", result.Identity.Gush);
        Assert.Equal("0", result.Identity.GushSuffix);
        Assert.Equal("20", result.Identity.Parcel);
        Assert.Equal("9000", result.LocalityCode);
        Assert.Equal("באר שבע", result.LocalityName);
        Assert.Equal("מוסדר", result.CadastralStatus);
        Assert.Equal("689116", result.SourceRecordId);
        Assert.Equal(2039, result.Geometry!.Srid);
        Assert.Equal("MultiPolygon", result.Geometry.GeometryType, ignoreCase: true);
        Assert.False(string.IsNullOrWhiteSpace(result.Geometry.Wkt));
        Assert.Equal(927d, result.RegisteredAreaInformational);
        Assert.NotNull(result.ShapeAreaDiagnostic);
        Assert.InRange(result.ShapeAreaDiagnostic!.Value, 900, 960);
        Assert.Contains(CadastralParcelValidationResult.ParcelGeometryDisclaimer, result.Limitations);
        Assert.Contains(result.Limitations, x => x.Contains("אינו מהווה אסמכתה", StringComparison.Ordinal));
        Assert.DoesNotContain("Address officially verified", string.Join(' ', result.Limitations), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Zero_records_are_not_found()
    {
        var result = ParseFeatures("[]", numberMatched: 0);
        Assert.Equal(CadastralValidationStatus.NotFound, result.Status);
        Assert.False(result.IsValidated);
        Assert.Null(result.Geometry);
    }

    [Fact]
    public void Multiple_records_are_ambiguous_and_are_not_silently_selected()
    {
        var one = FeatureJson(38103, 0, 20);
        var result = ParseRaw($$"""{"type":"FeatureCollection","numberMatched":2,"features":[{{one}},{{one}}]}""");
        Assert.Equal(CadastralValidationStatus.Ambiguous, result.Status);
        Assert.Null(result.Geometry);
    }

    [Fact]
    public void Missing_geometry_is_invalid_geometry()
    {
        var result = ParseRaw("""
            {"type":"FeatureCollection","numberMatched":1,"features":[{
              "type":"Feature","properties":{"GUSH_NUM":38103,"GUSH_SUFFI":0,"PARCEL":20},"geometry":null
            }]}
            """);
        Assert.Equal(CadastralValidationStatus.InvalidGeometry, result.Status);
        Assert.Null(result.Geometry);
    }

    [Fact]
    public void Point_geometry_is_invalid_geometry()
    {
        var result = ParseRaw("""
            {"type":"FeatureCollection","numberMatched":1,"features":[{
              "type":"Feature",
              "properties":{"GUSH_NUM":38103,"GUSH_SUFFI":0,"PARCEL":20},
              "geometry":{"type":"Point","coordinates":[178250,574010]}
            }]}
            """);
        Assert.Equal(CadastralValidationStatus.InvalidGeometry, result.Status);
        Assert.Null(result.Geometry);
    }

    [Fact]
    public void Non_json_is_source_unavailable()
    {
        var result = SoiParcelsItmResponseParser.Parse(
            "<ServiceExceptionReport/>",
            Golden,
            "wfs",
            DateTimeOffset.UtcNow);
        Assert.Equal(CadastralValidationStatus.SourceUnavailable, result.Status);
    }

    [Fact]
    public void Identity_mismatch_is_not_found()
    {
        var result = ParseRaw($$"""{"type":"FeatureCollection","numberMatched":1,"features":[{{FeatureJson(1, 0, 1)}}]}""");
        Assert.Equal(CadastralValidationStatus.NotFound, result.Status);
    }

    private static CadastralParcelValidationResult ParseFeatures(string featuresJson, int numberMatched) =>
        ParseRaw($$"""{"type":"FeatureCollection","numberMatched":{{numberMatched}},"features":{{featuresJson}}}""");

    private static CadastralParcelValidationResult ParseRaw(string json) =>
        SoiParcelsItmResponseParser.Parse(json, Golden, "wfs:test", DateTimeOffset.UtcNow);

    private static string FeatureJson(int gush, int suffix, int parcel) =>
        JsonSerializer.Serialize(new
        {
            type = "Feature",
            properties = new { GUSH_NUM = gush, GUSH_SUFFI = suffix, PARCEL = parcel, LOCALITY_N = "באר שבע" },
            geometry = new
            {
                type = "Polygon",
                coordinates = new[]
                {
                    new[]
                    {
                        new[] { 178234.0, 573996.0 },
                        new[] { 178277.0, 573996.0 },
                        new[] { 178277.0, 574039.0 },
                        new[] { 178234.0, 574039.0 },
                        new[] { 178234.0, 573996.0 }
                    }
                }
            }
        });
}
