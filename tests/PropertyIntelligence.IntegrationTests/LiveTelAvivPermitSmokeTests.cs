using System.Net.Http.Headers;
using PropertyIntelligence.Infrastructure.Collectors.Permits;
using PropertyIntelligence.Infrastructure.Collectors.Planning;

namespace PropertyIntelligence.IntegrationTests;

public sealed class LiveTelAvivPermitSmokeTests
{
    [Fact]
    [Trait("Category", "LiveExternal")]
    public async Task Tlv_layer772_query_returns_features_without_persistence()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("RUN_LIVE_TLV_PERMITS"), "1", StringComparison.Ordinal))
        {
            return;
        }

        var wkt = "MULTIPOLYGON(((178400 665400, 178500 665400, 178500 665500, 178400 665500, 178400 665400)))";
        var geometry = XplanFeatureSetMapper.ToEsriPolygonJson(wkt);
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["geometry"] = geometry,
            ["geometryType"] = "esriGeometryPolygon",
            ["inSR"] = "2039",
            ["spatialRel"] = "esriSpatialRelIntersects",
            ["outFields"] = "request_num,permission_num",
            ["returnGeometry"] = "false",
            ["outSR"] = "2039",
            ["f"] = "json",
            ["resultRecordCount"] = "5"
        });
        content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded");
        using var response = await client.PostAsync(LiveTelAvivPermitCollector.OfficialEndpoint, content);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("features", json, StringComparison.OrdinalIgnoreCase);
    }
}
