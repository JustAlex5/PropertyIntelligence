using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Infrastructure.Collectors.Cadastre;

public sealed class LiveSoiWfsCadastralParcelProvider(
    HttpClient http,
    CollectorRuntimeOptions options,
    IClock clock) : ICadastralParcelProvider
{
    public const string OfficialEndpoint = "https://open.govmap.gov.il/geoserver/opendata/wfs";

    public async Task<CadastralParcelValidationResult> ValidateAndGetParcelAsync(
        CadastralParcelIdentity identity,
        CancellationToken cancellationToken)
    {
        var locator = BuildLocator(identity);
        if (!IsSafeCadastralNumber(identity.Gush)
            || !IsSafeCadastralNumber(identity.GushSuffix)
            || !IsSafeCadastralNumber(identity.Parcel))
        {
            return CadastralParcelValidationResult.Failed(
                CadastralValidationStatus.NotFound,
                identity,
                SoiParcelsItmResponseParser.ProviderName,
                locator,
                false,
                clock.UtcNow,
                "Cadastral identity must be numeric.");
        }

        try
        {
            using var response = await http.GetAsync(locator, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return CadastralParcelValidationResult.Failed(
                    CadastralValidationStatus.SourceUnavailable,
                    identity,
                    SoiParcelsItmResponseParser.ProviderName,
                    locator,
                    false,
                    clock.UtcNow,
                    $"SOI WFS returned HTTP {(int)response.StatusCode}.");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            return SoiParcelsItmResponseParser.Parse(json, identity, locator, clock.UtcNow);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return CadastralParcelValidationResult.Failed(
                CadastralValidationStatus.SourceUnavailable,
                identity,
                SoiParcelsItmResponseParser.ProviderName,
                locator,
                false,
                clock.UtcNow,
                "SOI WFS was unreachable.");
        }
    }

    public string BuildLocator(CadastralParcelIdentity identity)
    {
        var filter =
            $"GUSH_NUM={identity.Gush} AND GUSH_SUFFI={identity.GushSuffix} AND PARCEL={identity.Parcel}";
        var query = new Dictionary<string, string>
        {
            ["service"] = "WFS",
            ["version"] = "1.1.0",
            ["request"] = "GetFeature",
            ["typeName"] = options.SoiWfsTypeName,
            ["outputFormat"] = "application/json",
            ["srsName"] = "EPSG:2039",
            ["maxFeatures"] = Math.Clamp(options.SoiWfsMaxFeatures, 2, 5).ToString(),
            ["CQL_FILTER"] = filter
        };
        var encoded = string.Join("&", query.Select(pair =>
            $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
        var baseUrl = string.IsNullOrWhiteSpace(options.SoiWfsUrl) ? OfficialEndpoint : options.SoiWfsUrl.Trim();
        var separator = baseUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return baseUrl + separator + encoded;
    }

    private static bool IsSafeCadastralNumber(string value) =>
        long.TryParse(value, out _);
}
