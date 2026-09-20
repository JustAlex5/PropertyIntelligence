using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using PropertyIntelligence.Api.Authentication;
using PropertyIntelligence.Application.Collections;

namespace PropertyIntelligence.IntegrationTests;

internal static class TestAuth
{
    public const string DefaultUser = "user_test_default";

    public static void Configure(IWebHostBuilder builder)
    {
        builder.UseSetting("Authentication:Mode", "Test");
        builder.UseSetting(
            "ObjectStorage:LocalRoot",
            Path.Combine(Path.GetTempPath(), "pi-object-storage", Guid.NewGuid().ToString("N")));
        builder.UseSetting("Collectors:CadastreSource", CadastreSourceGuard.Fixture);
        builder.UseSetting("Collectors:AddressResolutionSource", CadastreSourceGuard.Fixture);
    }

    public static HttpClient CreateClient(WebApplicationFactory<Program> factory, string user = DefaultUser)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.HeaderName, user);
        return client;
    }
}
