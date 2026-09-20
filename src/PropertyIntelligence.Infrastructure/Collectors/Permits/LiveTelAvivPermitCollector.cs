using System.Net.Http.Headers;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Infrastructure.Collectors.Planning;

namespace PropertyIntelligence.Infrastructure.Collectors.Permits;

public sealed class LiveTelAvivPermitCollector(HttpClient http, CollectorRuntimeOptions options) : IMunicipalPermitCollector
{
    public const string OfficialEndpoint =
        "https://gisn.tel-aviv.gov.il/arcgis/rest/services/IView2/MapServer/772/query";

    public async Task<IReadOnlyList<MunicipalPermitDraft>> FindPermitsIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken)
    {
        _ = srid;
        var results = new List<MunicipalPermitDraft>();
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
                ["outFields"] = "request_num,open_request,request_stage,permission_num,permission_date,building_stage,sw_tama_38,building_num,addresses,tr_hathalat_bniya,occupation,finished,url_hadmaya",
                ["returnGeometry"] = "true",
                ["outSR"] = "2039",
                ["f"] = "json",
                ["resultRecordCount"] = "2000",
                ["resultOffset"] = offset.ToString()
            });
            content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded");
            using var response = await http.PostAsync(options.TelAvivIView2QueryUrl, content, cancellationToken);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var pageItems = TelAvivPermitFeatureSetMapper.Parse(json, options.TelAvivIView2QueryUrl);
            results.AddRange(pageItems);
            if (pageItems.Count < 2000)
            {
                break;
            }

            offset += 2000;
        }

        return results;
    }
}
