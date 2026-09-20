using System.Net;
using System.Text;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Spatial;
using PropertyIntelligence.Infrastructure;
using PropertyIntelligence.Infrastructure.Collectors.Cadastre;

namespace PropertyIntelligence.UnitTests.Cadastre;

public sealed class LiveSoiWfsCadastralParcelProviderTests
{
    [Fact]
    public void Locator_is_a_filtered_parcels_itm_query_not_a_national_download()
    {
        var provider = new LiveSoiWfsCadastralParcelProvider(
            new HttpClient(),
            new CollectorRuntimeOptions(),
            new SystemClock());
        var locator = provider.BuildLocator(CadastralParcelIdentity.Create("38103", "0", "20"));
        Assert.StartsWith("https://open.govmap.gov.il/geoserver/opendata/wfs?", locator, StringComparison.Ordinal);
        Assert.Contains("typeName=opendata%3AParcels_ITM", locator, StringComparison.Ordinal);
        Assert.Contains("CQL_FILTER=", locator, StringComparison.Ordinal);
        Assert.Contains("GUSH_NUM%3D38103", locator, StringComparison.Ordinal);
        Assert.Contains("GUSH_SUFFI%3D0", locator, StringComparison.Ordinal);
        Assert.Contains("PARCEL%3D20", locator, StringComparison.Ordinal);
        Assert.Contains("srsName=EPSG%3A2039", locator, StringComparison.Ordinal);
        Assert.Contains("maxFeatures=5", locator, StringComparison.Ordinal);
        Assert.DoesNotContain("maxFeatures=100000", locator, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Http_failure_is_source_unavailable()
    {
        var provider = new LiveSoiWfsCadastralParcelProvider(
            new HttpClient(new StubHandler(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))),
            new CollectorRuntimeOptions(),
            new SystemClock());
        var result = await provider.ValidateAndGetParcelAsync(
            CadastralParcelIdentity.Create("38103", "0", "20"),
            CancellationToken.None);
        Assert.Equal(CadastralValidationStatus.SourceUnavailable, result.Status);
        Assert.False(result.IsValidated);
    }

    [Fact]
    public async Task Recorded_golden_payload_validates_without_selecting_an_arbitrary_feature()
    {
        var json = CadastreTestData.GoldenFeatureCollection();
        var provider = new LiveSoiWfsCadastralParcelProvider(
            new HttpClient(new StubHandler(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            })),
            new CollectorRuntimeOptions(),
            new SystemClock());
        var result = await provider.ValidateAndGetParcelAsync(
            CadastralParcelIdentity.Create("38103", "0", "20"),
            CancellationToken.None);
        Assert.Equal(CadastralValidationStatus.Validated, result.Status);
        Assert.Equal("באר שבע", result.LocalityName);
        Assert.Equal(2039, result.Geometry!.Srid);
    }

    [Fact]
    public async Task Non_numeric_identity_is_not_found_without_calling_wfs()
    {
        var handler = new CountingHandler();
        var provider = new LiveSoiWfsCadastralParcelProvider(
            new HttpClient(handler),
            new CollectorRuntimeOptions(),
            new SystemClock());
        var result = await provider.ValidateAndGetParcelAsync(
            CadastralParcelIdentity.Create("38103", "0'; DROP", "20"),
            CancellationToken.None);
        Assert.Equal(CadastralValidationStatus.NotFound, result.Status);
        Assert.Equal(0, handler.Calls);
    }

    private sealed class StubHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(response);
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
