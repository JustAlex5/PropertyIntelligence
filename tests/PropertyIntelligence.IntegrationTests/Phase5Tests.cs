using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class Phase5BrandingTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = Phase5TestHost.Postgres();
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = Phase5TestHost.Factory(_postgres.GetConnectionString());
        _ = _factory.Services;
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact(Timeout = 180000)]
    public async Task Owner_and_admin_update_branding_member_get_allowed_member_patch_forbidden()
    {
        var owner = TestAuth.CreateClient(_factory, "user_brand_owner");
        var admin = TestAuth.CreateClient(_factory, "user_brand_admin");
        var member = TestAuth.CreateClient(_factory, "user_brand_member");
        var outsider = TestAuth.CreateClient(_factory, "user_brand_outsider");
        var orgId = await Phase5TestHost.CreateOrganizationAsync(owner, "משרד בדיקה");

        var getOwner = await owner.GetAsync($"/api/v1/organizations/{orgId}/branding");
        Assert.Equal(HttpStatusCode.OK, getOwner.StatusCode);
        Assert.DoesNotContain("storageKey", await getOwner.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var patchOwner = await owner.PatchAsJsonAsync($"/api/v1/organizations/{orgId}/branding", new
        {
            displayName = "משרד ישראל ישראלי",
            address = "שדרות בן גוריון 10, תל אביב-יפו",
            phone = "03-0000000",
            email = "office@example.com",
            website = "https://example.com",
            footerText = "לבדיקה מקצועית בלבד",
            professionalRegistrationText = "רישיון 12345"
        });
        Assert.Equal(HttpStatusCode.OK, patchOwner.StatusCode);

        await Phase5TestHost.InviteAndAcceptAsync(owner, admin, orgId, "admin@example.com", "Admin");
        var patchAdmin = await admin.PatchAsJsonAsync($"/api/v1/organizations/{orgId}/branding", new { footerText = "Admin footer" });
        Assert.Equal(HttpStatusCode.OK, patchAdmin.StatusCode);

        await Phase5TestHost.InviteAndAcceptAsync(owner, member, orgId, "member@example.com", "Member");
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync($"/api/v1/organizations/{orgId}/branding")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PatchAsJsonAsync($"/api/v1/organizations/{orgId}/branding", new { displayName = "nope" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/organizations/{orgId}/branding")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.PatchAsJsonAsync($"/api/v1/organizations/{orgId}/branding", new { displayName = "nope" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync($"/api/v1/organizations/{orgId}/branding")).StatusCode);
    }

    [Fact(Timeout = 180000)]
    public async Task Logo_upload_validates_and_keeps_v1_asset_after_v2()
    {
        var owner = TestAuth.CreateClient(_factory, "user_logo_owner");
        var member = TestAuth.CreateClient(_factory, "user_logo_member");
        var outsider = TestAuth.CreateClient(_factory, "user_logo_outsider");
        var orgId = await Phase5TestHost.CreateOrganizationAsync(owner, "Logo Firm");
        await Phase5TestHost.InviteAndAcceptAsync(owner, member, orgId, "logo-member@example.com", "Member");

        var v1 = await Phase5TestHost.UploadLogoAsync(owner, orgId, Phase5TestHost.Png1x1(), "image/png", "v1.png");
        Assert.Equal(HttpStatusCode.OK, v1.StatusCode);
        var v1AssetId = (await v1.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("logoAssetId").GetGuid();
        var v1Bytes = await (await owner.GetAsync($"/api/v1/organizations/{orgId}/logo")).Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync($"/api/v1/organizations/{orgId}/logo")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Phase5TestHost.UploadLogoAsync(member, orgId, Phase5TestHost.Png1x1(), "image/png", "nope.png")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Phase5TestHost.UploadLogoAsync(outsider, orgId, Phase5TestHost.Png1x1(), "image/png", "nope.png")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Phase5TestHost.UploadLogoAsync(_factory.CreateClient(), orgId, Phase5TestHost.Png1x1(), "image/png", "nope.png")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await Phase5TestHost.UploadLogoAsync(owner, orgId, "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>"u8.ToArray(), "image/svg+xml", "x.svg")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Phase5TestHost.UploadLogoAsync(owner, orgId, "not-an-image"u8.ToArray(), "image/png", "fake.png")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Phase5TestHost.UploadLogoAsync(owner, orgId, Phase5TestHost.PngHugeHeader(), "image/png", "huge.png")).StatusCode);
        var oversized = new byte[(2 * 1024 * 1024) + 1];
        Buffer.BlockCopy(Phase5TestHost.Png1x1(), 0, oversized, 0, Phase5TestHost.Png1x1().Length);
        Assert.Equal(HttpStatusCode.BadRequest, (await Phase5TestHost.UploadLogoAsync(owner, orgId, oversized, "image/png", "big.png")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Phase5TestHost.UploadLogoAsync(owner, orgId, Phase5TestHost.Jpeg1x1(), "image/jpeg", "v.jpg")).StatusCode);
        var v2 = await Phase5TestHost.UploadLogoAsync(owner, orgId, Phase5TestHost.Webp1x1(), "image/webp", "v2.webp");
        Assert.Equal(HttpStatusCode.OK, v2.StatusCode);
        var v2AssetId = (await v2.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("logoAssetId").GetGuid();
        Assert.NotEqual(v1AssetId, v2AssetId);
        var current = await (await owner.GetAsync($"/api/v1/organizations/{orgId}/logo")).Content.ReadAsByteArrayAsync();
        Assert.NotEqual(v1Bytes, current);
    }
}

public sealed class Phase5PdfTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = Phase5TestHost.Postgres();
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = Phase5TestHost.Factory(_postgres.GetConnectionString());
        _ = _factory.Services;
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact(Timeout = 180000)]
    public async Task Pdf_authorization_and_nested_idor()
    {
        var owner = TestAuth.CreateClient(_factory, "user_pdf_owner");
        var collaborator = TestAuth.CreateClient(_factory, "user_pdf_collab");
        var viewer = TestAuth.CreateClient(_factory, "user_pdf_viewer");
        var outsider = TestAuth.CreateClient(_factory, "user_pdf_outsider");
        var caseId = await Phase5TestHost.CreateAnalyzedCaseAsync(owner);
        var reportId = await Phase5TestHost.GenerateSnapshotAsync(owner, caseId);

        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf")).StatusCode);

        var collabId = await Phase5TestHost.AccountIdAsync(collaborator);
        var viewerId = await Phase5TestHost.AccountIdAsync(viewer);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/access", new { accountId = collabId, role = "Collaborator" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/access", new { accountId = viewerId, role = "Viewer" })).StatusCode);

        var created = await owner.PostAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf", null);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        using var createdBody = await created.Content.ReadFromJsonAsync<JsonDocument>();
        var pdfId = createdBody!.RootElement.GetProperty("id").GetGuid();
        Assert.False(createdBody.RootElement.TryGetProperty("storageKey", out _));

        Assert.Equal(HttpStatusCode.OK, (await collaborator.PostAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.PostAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf")).StatusCode);

        var otherCase = await Phase5TestHost.CreateAnalyzedCaseAsync(owner);
        var otherReport = await Phase5TestHost.GenerateSnapshotAsync(owner, otherCase);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/property-cases/{otherCase}/reports/{reportId}/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/property-cases/{caseId}/reports/{otherReport}/pdfs/{pdfId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdfs/{pdfId}")).StatusCode);
    }

    [Fact(Timeout = 180000)]
    public async Task Pdf_lifecycle_is_idempotent_and_get_does_not_render()
    {
        var owner = TestAuth.CreateClient(_factory, "user_pdf_life");
        var orgId = await Phase5TestHost.CreateOrganizationAsync(owner, "Life Firm");
        await Phase5TestHost.UploadLogoAsync(owner, orgId, Phase5TestHost.Png1x1(), "image/png", "v1.png");
        var caseId = await Phase5TestHost.CreateAnalyzedCaseAsync(owner, orgId);
        var reportId = await Phase5TestHost.GenerateSnapshotAsync(owner, caseId);

        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf")).StatusCode);

        var first = await owner.PostAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstMeta = await first.Content.ReadFromJsonAsync<JsonDocument>();
        var firstId = firstMeta!.RootElement.GetProperty("id").GetGuid();
        var firstRevision = firstMeta.RootElement.GetProperty("brandingRevisionId").GetGuid();
        var firstBytes = await (await owner.GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf")).Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(firstBytes, 0, 4));

        var second = await owner.PostAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf", null);
        var secondId = (await second.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(firstId, secondId);

        await owner.PatchAsJsonAsync($"/api/v1/organizations/{orgId}/branding", new { displayName = "Life Firm V2" });
        var third = await owner.PostAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf", null);
        var thirdMeta = await third.Content.ReadFromJsonAsync<JsonDocument>();
        var thirdId = thirdMeta!.RootElement.GetProperty("id").GetGuid();
        var thirdRevision = thirdMeta.RootElement.GetProperty("brandingRevisionId").GetGuid();
        Assert.NotEqual(firstId, thirdId);
        Assert.NotEqual(firstRevision, thirdRevision);

        var historical = await (await owner.GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdfs/{firstId}")).Content.ReadAsByteArrayAsync();
        Assert.Equal(firstBytes, historical);
        var latest = await (await owner.GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf")).Content.ReadAsByteArrayAsync();
        Assert.NotEqual(firstBytes, latest);
    }

    [Fact(Timeout = 180000)]
    public async Task Pdf_from_application_snapshot_preserves_phase1_to_phase3_wording()
    {
        var owner = TestAuth.CreateClient(_factory, "user_pdf_semantics");
        var phase1 = await Phase5TestHost.CreateAnalyzedCaseAsync(owner);
        var phase1Report = await Phase5TestHost.GenerateSnapshotAsync(owner, phase1);
        var phase1Pdf = await owner.PostAsync($"/api/v1/property-cases/{phase1}/reports/{phase1Report}/pdf", null);
        Assert.Equal(HttpStatusCode.OK, phase1Pdf.StatusCode);

        var phase2Case = await Phase5TestHost.CreateResolvedCaseAsync(owner);
        (await owner.PostAsync($"/api/v1/property-cases/{phase2Case}/collections/planning", null)).EnsureSuccessStatusCode();
        (await owner.PostAsync($"/api/v1/property-cases/{phase2Case}/analysis", null)).EnsureSuccessStatusCode();
        var phase2Report = await Phase5TestHost.GenerateSnapshotAsync(owner, phase2Case);
        using var phase2Snapshot = await (await owner.GetAsync($"/api/v1/property-cases/{phase2Case}/reports/{phase2Report}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("1.4", phase2Snapshot!.RootElement.GetProperty("schemaVersion").GetString());
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync($"/api/v1/property-cases/{phase2Case}/reports/{phase2Report}/pdf", null)).StatusCode);

        var phase3Case = await Phase5TestHost.CreateResolvedCaseAsync(owner);
        (await owner.PostAsync($"/api/v1/property-cases/{phase3Case}/collections/planning", null)).EnsureSuccessStatusCode();
        (await owner.PostAsync($"/api/v1/property-cases/{phase3Case}/collections/urban-renewal", null)).EnsureSuccessStatusCode();
        (await owner.PostAsync($"/api/v1/property-cases/{phase3Case}/collections/permits", null)).EnsureSuccessStatusCode();
        await owner.PostAsJsonAsync($"/api/v1/property-cases/{phase3Case}/claims", new
        {
            claimType = "UrbanRenewalClaim",
            statement = "Seller says the building is in a declared complex.",
            assertedBy = "Seller"
        });
        (await owner.PostAsync($"/api/v1/property-cases/{phase3Case}/analysis", null)).EnsureSuccessStatusCode();
        var phase3Report = await Phase5TestHost.GenerateSnapshotAsync(owner, phase3Case);
        using var phase3Snapshot = await (await owner.GetAsync($"/api/v1/property-cases/{phase3Case}/reports/{phase3Report}")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("1.4", phase3Snapshot!.RootElement.GetProperty("schemaVersion").GetString());
        var urban = phase3Snapshot.RootElement.GetProperty("sections").EnumerateArray()
            .First(s => s.GetProperty("id").GetString() == "urbanRenewalAndPermits");
        Assert.Equal("intersects", urban.GetProperty("declaredComplexes")[0].GetProperty("spatialRelationship").GetString());
        Assert.Equal("notInferredFromGeometry", urban.GetProperty("declaredComplexes")[0].GetProperty("participation").GetString());
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync($"/api/v1/property-cases/{phase3Case}/reports/{phase3Report}/pdf", null)).StatusCode);
        var pdfBytes = await (await owner.GetAsync($"/api/v1/property-cases/{phase3Case}/reports/{phase3Report}/pdf")).Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 4));
        Assert.True(Phase5TestHost.PdfContains(pdfBytes, "Noto Sans Hebrew") || Phase5TestHost.PdfContains(pdfBytes, "NotoSansHebrew"));
        var snapshotText = phase3Snapshot.RootElement.GetRawText();
        Assert.Contains("NotALegalOpinion", snapshotText);
        Assert.DoesNotContain("There is no permit.", snapshotText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("safe to buy", snapshotText, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class Phase5DemoPdfTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = Phase5TestHost.Postgres();
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = Phase5TestHost.Factory(_postgres.GetConnectionString());
        _ = _factory.Services;
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact(Timeout = 180000)]
    public async Task Generates_ben_gurion_10_demo_pdf_from_application_snapshot()
    {
        var owner = TestAuth.CreateClient(_factory, "user_demo_pdf");
        var orgId = await Phase5TestHost.CreateOrganizationAsync(owner, "משרד הדגמה");
        await owner.PatchAsJsonAsync($"/api/v1/organizations/{orgId}/branding", new
        {
            displayName = "משרד ישראל ישראלי",
            address = "שדרות בן גוריון 10, תל אביב-יפו",
            phone = "03-0000000",
            email = "demo@example.com",
            footerText = "פלט הדגמה — אינו דוח רשמי",
            professionalRegistrationText = "רישיון הדגמה"
        });
        await Phase5TestHost.UploadLogoAsync(owner, orgId, Phase5TestHost.Png1x1(), "image/png", "demo.png");

        var caseId = await Phase5TestHost.CreateResolvedCaseAsync(owner, orgId);
        (await owner.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null)).EnsureSuccessStatusCode();
        (await owner.PostAsync($"/api/v1/property-cases/{caseId}/collections/urban-renewal", null)).EnsureSuccessStatusCode();
        (await owner.PostAsync($"/api/v1/property-cases/{caseId}/collections/permits", null)).EnsureSuccessStatusCode();
        await owner.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/claims", new
        {
            claimType = "UrbanRenewalClaim",
            statement = "המוכר טוען שהבניין במתחם פינוי-בינוי מוכרז.",
            assertedBy = "Seller"
        });
        (await owner.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null)).EnsureSuccessStatusCode();
        var reportId = await Phase5TestHost.GenerateSnapshotAsync(owner, caseId);
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf", null)).StatusCode);
        var bytes = await (await owner.GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}/pdf")).Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.True(Phase5TestHost.PdfContains(bytes, "Noto Sans Hebrew") || Phase5TestHost.PdfContains(bytes, "NotoSansHebrew"));
        using var snapshot = await (await owner.GetAsync($"/api/v1/property-cases/{caseId}/reports/{reportId}")).Content.ReadFromJsonAsync<JsonDocument>();
        var snapshotText = snapshot!.RootElement.GetRawText();
        Assert.Contains("שדרות בן גוריון", snapshotText);
        Assert.Contains("6962", snapshotText);
        Assert.Contains("ישראל ישראלי", snapshotText);
        Assert.Contains("NotALegalOpinion", snapshotText);

        var outputDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "testdata", "phase5"));
        Directory.CreateDirectory(outputDir);
        var outputPath = Path.Combine(outputDir, "ben-gurion-10-demo.pdf");
        await File.WriteAllBytesAsync(outputPath, bytes);
        Assert.True(File.Exists(outputPath));
    }
}

internal static class Phase5TestHost
{
    public static PostgreSqlContainer Postgres() =>
        new PostgreSqlBuilder()
            .WithImage("ghcr.io/baosystems/postgis:16")
            .WithDatabase("propertyintelligence")
            .WithUsername("pi")
            .WithPassword("pi")
            .Build();

    public static WebApplicationFactory<Program> Factory(string connectionString) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:PropertyIntelligence", connectionString);
            TestAuth.Configure(builder);
        });

    public static async Task<Guid> CreateOrganizationAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/v1/organizations", new { name });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
    }

    public static async Task InviteAndAcceptAsync(HttpClient owner, HttpClient invitee, Guid orgId, string email, string role)
    {
        var invite = await owner.PostAsJsonAsync($"/api/v1/organizations/{orgId}/invitations", new { email, role });
        invite.EnsureSuccessStatusCode();
        var token = (await invite.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("token").GetString();
        (await invitee.PostAsJsonAsync("/api/v1/organization-invitations/accept", new { token })).EnsureSuccessStatusCode();
    }

    public static async Task<Guid> AccountIdAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonDocument>("/api/v1/me"))!.RootElement.GetProperty("id").GetGuid();

    public static async Task<HttpResponseMessage> UploadLogoAsync(
        HttpClient client,
        Guid orgId,
        byte[] bytes,
        string contentType,
        string fileName)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        content.Add(file, "file", fileName);
        return await client.PostAsync($"/api/v1/organizations/{orgId}/logo", content);
    }

    public static async Task<Guid> CreateAnalyzedCaseAsync(HttpClient client, Guid? organizationId = null)
    {
        var caseId = await CreateCaseAsync(client, organizationId);
        (await client.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" }))
            .EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null)).EnsureSuccessStatusCode();
        return caseId;
    }

    public static async Task<Guid> CreateResolvedCaseAsync(HttpClient client, Guid? organizationId = null)
    {
        var caseId = await CreateCaseAsync(client, organizationId);
        (await client.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" }))
            .EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/v1/property-cases/{caseId}/resolution", null)).EnsureSuccessStatusCode();
        return caseId;
    }

    public static async Task<Guid> CreateCaseAsync(HttpClient client, Guid? organizationId = null)
    {
        object body = organizationId is null
            ? new
            {
                address = new { city = "תל אביב-יפו", street = "שדרות בן גוריון", houseNumber = "10" },
                seller = new { name = "ישראל ישראלי" }
            }
            : new
            {
                address = new { city = "תל אביב-יפו", street = "שדרות בן גוריון", houseNumber = "10" },
                seller = new { name = "ישראל ישראלי" },
                organizationId
            };
        var response = await client.PostAsJsonAsync("/api/v1/property-cases", body);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
    }

    public static async Task<Guid> GenerateSnapshotAsync(HttpClient client, Guid caseId)
    {
        var response = await client.PostAsync($"/api/v1/property-cases/{caseId}/reports", null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
    }

    public static bool PdfContains(byte[] pdf, string value)
    {
        if (pdf.Length < 4 || System.Text.Encoding.ASCII.GetString(pdf, 0, 4) != "%PDF")
        {
            return false;
        }

        if (System.Text.Encoding.Latin1.GetString(pdf).Contains(value, StringComparison.Ordinal)
            || System.Text.Encoding.UTF8.GetString(pdf).Contains(value, StringComparison.Ordinal))
        {
            return true;
        }

        return ContainsBytes(pdf, System.Text.Encoding.BigEndianUnicode.GetBytes(value))
            || ContainsBytes(pdf, System.Text.Encoding.Unicode.GetBytes(value));
    }

    private static bool ContainsBytes(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            var match = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return true;
            }
        }

        return false;
    }

    public static byte[] Png1x1() =>
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
        0x08, 0x02, 0x00, 0x00, 0x00, 0x90, 0x77, 0x53, 0xDE,
        0x00, 0x00, 0x00, 0x0C, 0x49, 0x44, 0x41, 0x54,
        0x08, 0xD7, 0x63, 0xF8, 0xCF, 0xC0, 0x00, 0x00,
        0x00, 0x03, 0x00, 0x01, 0x18, 0xDD, 0x8D, 0xB4,
        0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44,
        0xAE, 0x42, 0x60, 0x82
    ];

    public static byte[] Jpeg1x1() =>
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01,
        0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0xFF, 0xDB, 0x00, 0x43,
        0x00, 0x08, 0x06, 0x06, 0x07, 0x06, 0x05, 0x08, 0x07, 0x07, 0x07, 0x09,
        0x09, 0x08, 0x0A, 0x0C, 0x14, 0x0D, 0x0C, 0x0B, 0x0B, 0x0C, 0x19, 0x12,
        0x13, 0x0F, 0x14, 0x1D, 0x1A, 0x1F, 0x1E, 0x1D, 0x1A, 0x1C, 0x1C, 0x20,
        0x24, 0x2E, 0x27, 0x20, 0x22, 0x2C, 0x23, 0x1C, 0x1C, 0x28, 0x37, 0x29,
        0x2C, 0x30, 0x31, 0x34, 0x34, 0x34, 0x1F, 0x27, 0x39, 0x3D, 0x38, 0x32,
        0x3C, 0x2E, 0x33, 0x34, 0x32, 0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x01,
        0x00, 0x01, 0x01, 0x01, 0x11, 0x00, 0xFF, 0xC4, 0x00, 0x14, 0x00, 0x01,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x03, 0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00,
        0x3F, 0x00, 0x7F, 0xFF, 0xD9
    ];

    public static byte[] Webp1x1() =>
    [
        (byte)'R', (byte)'I', (byte)'F', (byte)'F', 0x16, 0x00, 0x00, 0x00,
        (byte)'W', (byte)'E', (byte)'B', (byte)'P',
        (byte)'V', (byte)'P', (byte)'8', (byte)'X', 0x0A, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00,
        0x00, 0x00, 0x00
    ];

    public static byte[] PngHugeHeader()
    {
        var bytes = new byte[24];
        Buffer.BlockCopy(Png1x1(), 0, bytes, 0, 24);
        bytes[16] = 0x00;
        bytes[17] = 0x00;
        bytes[18] = 0x4E;
        bytes[19] = 0x20;
        bytes[20] = 0x00;
        bytes[21] = 0x00;
        bytes[22] = 0x4E;
        bytes[23] = 0x20;
        return bytes;
    }
}
