using System.Net.Http.Headers;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Collections;

namespace PropertyIntelligence.Infrastructure.Collectors.Planning;

public sealed class LiveXplanPlanningCollector(HttpClient http, CollectorRuntimeOptions options) : IPlanningFeatureCollector
{
    public const string OfficialEndpoint =
        "https://ags.iplan.gov.il/arcgisiplan/rest/services/PlanningPublic/Xplan/MapServer/1/query";

    public async Task<IReadOnlyList<PlanningFeatureDraft>> FindPlansIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken)
    {
        _ = srid;
        var results = new List<PlanningFeatureDraft>();
        var geometry = XplanFeatureSetMapper.ToEsriPolygonJson(parcelPolygonWkt);
        var offset = 0;
        for (var page = 0; page < options.MaxPages; page++)
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["geometry"] = geometry,
                ["geometryType"] = "esriGeometryPolygon",
                ["inSR"] = "2039",
                ["spatialRel"] = "esriSpatialRelIntersects",
                ["outFields"] = "mp_id,pl_number,pl_name,station_desc,pl_url,last_update_date,pl_date_8,objectid",
                ["returnGeometry"] = "true",
                ["outSR"] = "2039",
                ["f"] = "json",
                ["resultRecordCount"] = "1000",
                ["resultOffset"] = offset.ToString()
            });
            content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded");
            using var response = await http.PostAsync(options.XplanQueryUrl, content, cancellationToken);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var pageItems = XplanFeatureSetMapper.Parse(json, options.XplanQueryUrl);
            results.AddRange(pageItems);
            if (pageItems.Count < 1000)
            {
                break;
            }

            offset += 1000;
        }

        return results;
    }
}
