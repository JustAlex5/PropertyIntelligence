using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Infrastructure.Persistence;
using PropertyIntelligence.Infrastructure.Persistence.Entities;
using Testcontainers.PostgreSql;

namespace PropertyIntelligence.IntegrationTests;

public sealed class Phase4AuthorizationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("ghcr.io/baosystems/postgis:16")
        .WithDatabase("propertyintelligence")
        .WithUsername("pi")
        .WithPassword("pi")
        .Build();

    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:PropertyIntelligence", _postgres.GetConnectionString());
            TestAuth.Configure(builder);
        });
        _ = _factory.Services;
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact(Timeout = 180000)]
    public async Task Unauthenticated_private_endpoints_return_401()
    {
        var anonymous = _factory.CreateClient();
        var caseId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/property-cases")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/v1/property-cases/{caseId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/v1/property-cases", NewCaseBody())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/v1/property-cases/{caseId}/claims")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/v1/property-cases/{caseId}/findings")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/v1/property-cases/{caseId}/report")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact(Timeout = 180000)]
    public async Task Individual_ownership_and_nested_idor_return_404()
    {
        var alice = TestAuth.CreateClient(_factory, "user_alice");
        var bob = TestAuth.CreateClient(_factory, "user_bob");
        var caseA = await CreateCaseAsync(alice);
        await IngestAsync(alice, caseA);
        var claimId = await CreateClaimAsync(alice, caseA);
        Assert.Equal(HttpStatusCode.OK, (await alice.PostAsync($"/api/v1/property-cases/{caseA}/analysis", null)).StatusCode);
        var reportId = await GenerateReportAsync(alice, caseA);

        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync($"/api/v1/property-cases/{caseA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/property-cases/{caseA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/property-cases/{caseA}/claims")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/property-cases/{caseA}/reports/{reportId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync($"/api/v1/property-cases/{caseA}/claims", new
        {
            claimType = "UrbanRenewalClaim",
            statement = "x",
            assertedBy = "Seller"
        })).StatusCode);

        var listed = await bob.GetFromJsonAsync<JsonDocument>("/api/v1/property-cases");
        Assert.Empty(listed!.RootElement.GetProperty("items").EnumerateArray());
        Assert.NotEqual(Guid.Empty, claimId);
    }

    [Fact(Timeout = 180000)]
    public async Task Viewer_can_read_but_cannot_mutate()
    {
        var owner = TestAuth.CreateClient(_factory, "user_owner_viewer");
        var viewer = TestAuth.CreateClient(_factory, "user_viewer");
        var caseId = await CreateCaseAsync(owner);
        var viewerId = await AccountIdAsync(viewer);
        var grant = await owner.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/access", new
        {
            accountId = viewerId,
            role = "Viewer"
        });
        Assert.Equal(HttpStatusCode.Created, grant.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/v1/property-cases/{caseId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/v1/property-cases/{caseId}/resolution", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/v1/property-cases/{caseId}/reports", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/access", new
        {
            accountId = Guid.NewGuid(),
            role = "Collaborator"
        })).StatusCode);

        await owner.DeleteAsync($"/api/v1/property-cases/{caseId}/access/{(await grant.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.GetAsync($"/api/v1/property-cases/{caseId}")).StatusCode);
    }

    [Fact(Timeout = 180000)]
    public async Task Collaborator_grant_and_org_membership_follow_the_matrix()
    {
        var owner = TestAuth.CreateClient(_factory, "user_collab_owner");
        var collaborator = TestAuth.CreateClient(_factory, "user_collaborator");
        var caseId = await CreateCaseAsync(owner);
        var collaboratorId = await AccountIdAsync(collaborator);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/access", new
        {
            accountId = collaboratorId,
            role = "Collaborator"
        })).StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await collaborator.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await collaborator.GetAsync($"/api/v1/property-cases/{caseId}/access")).StatusCode);
    }

    [Fact(Timeout = 180000)]
    public async Task Organization_ownership_and_revocation_are_immediate()
    {
        var owner = TestAuth.CreateClient(_factory, "user_firm_owner");
        var member = TestAuth.CreateClient(_factory, "user_firm_member");
        var outsider = TestAuth.CreateClient(_factory, "user_other_firm");
        var orgId = await CreateOrganizationAsync(owner, "Firm A");
        var invite = await InviteAsync(owner, orgId, "member@example.com", "Member");
        Assert.Equal(HttpStatusCode.OK, (await member.PostAsJsonAsync("/api/v1/organization-invitations/accept", new { token = invite.Token })).StatusCode);

        var caseId = await CreateCaseAsync(owner, orgId);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync($"/api/v1/property-cases/{caseId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync($"/api/v1/property-cases/{caseId}/access")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/property-cases/{caseId}")).StatusCode);

        var memberId = await AccountIdAsync(member);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/v1/organizations/{orgId}/members/{memberId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync($"/api/v1/property-cases/{caseId}")).StatusCode);

        var ownerId = await AccountIdAsync(owner);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync($"/api/v1/organizations/{orgId}/members/{ownerId}")).StatusCode);
    }

    [Fact(Timeout = 180000)]
    public async Task Organization_case_access_follows_current_membership()
    {
        var alice = TestAuth.CreateClient(_factory, "user_grant_owner");
        var firmOwner = TestAuth.CreateClient(_factory, "user_granted_firm_owner");
        var firmMember = TestAuth.CreateClient(_factory, "user_granted_firm_member");
        var caseId = await CreateCaseAsync(alice);
        var orgId = await CreateOrganizationAsync(firmOwner, "Granted Firm");
        var invite = await InviteAsync(firmOwner, orgId, "granted@example.com", "Member");
        Assert.Equal(HttpStatusCode.OK, (await firmMember.PostAsJsonAsync("/api/v1/organization-invitations/accept", new { token = invite.Token })).StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await alice.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/access", new
        {
            organizationId = orgId,
            role = "Viewer"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await firmMember.GetAsync($"/api/v1/property-cases/{caseId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await firmMember.PostAsync($"/api/v1/property-cases/{caseId}/analysis", null)).StatusCode);

        var memberId = await AccountIdAsync(firmMember);
        Assert.Equal(HttpStatusCode.NoContent, (await firmOwner.DeleteAsync($"/api/v1/organizations/{orgId}/members/{memberId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await firmMember.GetAsync($"/api/v1/property-cases/{caseId}")).StatusCode);
    }

    [Fact(Timeout = 180000)]
    public async Task Shared_knowledge_reuses_without_leaking_private_case_data()
    {
        var firmA = TestAuth.CreateClient(_factory, "user_firm_a");
        var firmB = TestAuth.CreateClient(_factory, "user_firm_b");
        var caseA = await CreateCaseAsync(firmA);
        await ResolveAndCollectPlanningAsync(firmA, caseA);
        var caseB = await CreateCaseAsync(firmB);
        var collectB = await firmB.PostAsync($"/api/v1/property-cases/{caseB}/resolution", null);
        Assert.Equal(HttpStatusCode.OK, collectB.StatusCode);
        using var planning = await (await firmB.PostAsync($"/api/v1/property-cases/{caseB}/collections/planning", null)).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.True(planning!.RootElement.GetProperty("reusedEvidenceCount").GetInt32() > 0);

        Assert.Equal(HttpStatusCode.NotFound, (await firmB.GetAsync($"/api/v1/property-cases/{caseA}")).StatusCode);
        await IngestAsync(firmA, caseA);
        var claimA = await CreateClaimAsync(firmA, caseA);
        Assert.Equal(HttpStatusCode.OK, (await firmA.PostAsync($"/api/v1/property-cases/{caseA}/analysis", null)).StatusCode);
        var reportA = await GenerateReportAsync(firmA, caseA);
        using var reportBAttempt = await firmB.GetAsync($"/api/v1/property-cases/{caseA}/reports/{reportA}");
        Assert.Equal(HttpStatusCode.NotFound, reportBAttempt.StatusCode);
        using var listed = await (await firmB.GetAsync("/api/v1/property-cases")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.DoesNotContain(caseA.ToString(), listed!.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(claimA.ToString(), listed.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 180000)]
    public async Task Private_evidence_hash_is_isolated_across_cases()
    {
        var alice = TestAuth.CreateClient(_factory, "user_hash_a");
        var bob = TestAuth.CreateClient(_factory, "user_hash_b");
        var caseA = await CreateCaseAsync(alice);
        var caseB = await CreateCaseAsync(bob);
        using var evidenceA = await (await alice.PostAsJsonAsync($"/api/v1/property-cases/{caseA}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" })).Content.ReadFromJsonAsync<JsonDocument>();
        using var evidenceB = await (await bob.PostAsJsonAsync($"/api/v1/property-cases/{caseB}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" })).Content.ReadFromJsonAsync<JsonDocument>();
        var idA = evidenceA!.RootElement.GetProperty("id").GetGuid();
        var idB = evidenceB!.RootElement.GetProperty("id").GetGuid();
        var hash = evidenceA.RootElement.GetProperty("contentHash").GetString();
        Assert.NotEqual(idA, idB);
        Assert.Equal(hash, evidenceB.RootElement.GetProperty("contentHash").GetString());

        using var scope = _factory.Services.CreateScope();
        var writer = scope.ServiceProvider.GetRequiredService<ISharedKnowledgeWriter>();
        Assert.Null(await writer.FindEvidenceByHashAsync(hash!, CancellationToken.None));
        var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
        var rows = await db.Evidence.AsNoTracking().Where(e => e.ContentHash == hash).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Null(row.SpatialEntityId));
        Assert.Contains(rows, row => row.Id == idA && row.PropertyCaseId == caseA);
        Assert.Contains(rows, row => row.Id == idB && row.PropertyCaseId == caseB);
    }

    [Fact(Timeout = 180000)]
    public async Task Legacy_unauthenticated_case_is_invisible()
    {
        var account = TestAuth.CreateClient(_factory, "user_legacy");
        _ = await AccountIdAsync(account);
        Guid legacyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
            legacyId = Guid.NewGuid();
            db.PropertyCases.Add(new PropertyCaseEntity
            {
                Id = legacyId,
                Status = CaseStatus.Open.ToString(),
                AccessState = CaseAccessState.LegacyUnauthenticated.ToString(),
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
                Address = new PropertyAddressEntity
                {
                    PropertyCaseId = legacyId,
                    City = "תל אביב-יפו",
                    Street = "לגסי",
                    HouseNumber = "1"
                },
                Parties =
                [
                    new PartyEntity
                    {
                        Id = Guid.NewGuid(),
                        PropertyCaseId = legacyId,
                        Role = "Seller",
                        Kind = "Person",
                        DisplayName = "Legacy"
                    }
                ]
            });
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await account.GetAsync($"/api/v1/property-cases/{legacyId}")).StatusCode);
        using var listed = await (await account.GetAsync("/api/v1/property-cases")).Content.ReadFromJsonAsync<JsonDocument>();
        Assert.DoesNotContain(legacyId.ToString(), listed!.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 180000)]
    public async Task Invitation_is_single_use_expiring_and_revocable()
    {
        var owner = TestAuth.CreateClient(_factory, "user_invite_owner");
        var invitee = TestAuth.CreateClient(_factory, "user_invitee");
        var other = TestAuth.CreateClient(_factory, "user_invite_other");
        var orgId = await CreateOrganizationAsync(owner, "Invite Firm");
        var first = await InviteAsync(owner, orgId, "one@example.com", "Member");
        Assert.Equal(HttpStatusCode.OK, (await invitee.PostAsJsonAsync("/api/v1/organization-invitations/accept", new { token = first.Token })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await other.PostAsJsonAsync("/api/v1/organization-invitations/accept", new { token = first.Token })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await invitee.PostAsJsonAsync("/api/v1/organization-invitations/accept", new { token = first.Token })).StatusCode);

        var second = await InviteAsync(owner, orgId, "two@example.com", "Member");
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/v1/organizations/{orgId}/invitations/{second.Id}/revoke", null)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await other.PostAsJsonAsync("/api/v1/organization-invitations/accept", new { token = second.Token })).StatusCode);

        var expired = await InviteAsync(owner, orgId, "expired@example.com", "Member");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PropertyIntelligenceDbContext>();
            var row = await db.OrganizationInvitations.FirstAsync(x => x.Id == expired.Id);
            row.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await other.PostAsJsonAsync("/api/v1/organization-invitations/accept", new { token = expired.Token })).StatusCode);
        var membersBody = await (await owner.GetAsync($"/api/v1/organizations/{orgId}/members")).Content.ReadAsStringAsync();
        Assert.DoesNotContain(expired.Token, membersBody);
    }

    [Fact(Timeout = 180000)]
    public async Task Concurrent_first_login_creates_one_account()
    {
        var user = "user_jit_" + Guid.NewGuid().ToString("N");
        var clients = Enumerable.Range(0, 8).Select(_ => TestAuth.CreateClient(_factory, user)).ToArray();
        var results = await Task.WhenAll(clients.Select(c => c.GetAsync("/api/v1/me")));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var ids = await Task.WhenAll(results.Select(async r =>
            (await r.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid()));
        Assert.Single(ids.Distinct());
    }

    [Fact(Timeout = 180000)]
    public async Task Duplicate_membership_and_case_access_are_rejected()
    {
        var owner = TestAuth.CreateClient(_factory, "user_dup_owner");
        var member = TestAuth.CreateClient(_factory, "user_dup_member");
        var orgId = await CreateOrganizationAsync(owner, "Dup Firm");
        var invite = await InviteAsync(owner, orgId, "dup@example.com", "Member");
        Assert.Equal(HttpStatusCode.OK, (await member.PostAsJsonAsync("/api/v1/organization-invitations/accept", new { token = invite.Token })).StatusCode);
        var secondInvite = await InviteAsync(owner, orgId, "dup2@example.com", "Member");
        Assert.Equal(HttpStatusCode.OK, (await member.PostAsJsonAsync("/api/v1/organization-invitations/accept", new { token = secondInvite.Token })).StatusCode);

        var caseId = await CreateCaseAsync(owner);
        var memberId = await AccountIdAsync(member);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/access", new
        {
            accountId = memberId,
            role = "Viewer"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/access", new
        {
            accountId = memberId,
            role = "Collaborator"
        })).StatusCode);
    }

    private static object NewCaseBody() => new
    {
        address = new { city = "תל אביב-יפו", street = "שדרות בן גוריון", houseNumber = "10" },
        seller = new { name = "ישראל ישראלי" }
    };

    private static async Task<Guid> CreateCaseAsync(HttpClient client, Guid? organizationId = null)
    {
        object body = organizationId is null
            ? NewCaseBody()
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

    private static async Task IngestAsync(HttpClient client, Guid caseId) =>
        (await client.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/evidence", new { fixtureId = "mock-tabu-ben-gurion-10" }))
            .EnsureSuccessStatusCode();

    private static async Task<Guid> CreateClaimAsync(HttpClient client, Guid caseId)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/property-cases/{caseId}/claims", new
        {
            claimType = "UrbanRenewalClaim",
            statement = "Seller says the building is in a declared complex.",
            assertedBy = "Seller"
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<Guid> GenerateReportAsync(HttpClient client, Guid caseId)
    {
        var response = await client.PostAsync($"/api/v1/property-cases/{caseId}/reports", null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<Guid> AccountIdAsync(HttpClient client)
    {
        var me = await client.GetFromJsonAsync<JsonDocument>("/api/v1/me");
        return me!.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CreateOrganizationAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/v1/organizations", new { name });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<(Guid Id, string Token)> InviteAsync(HttpClient client, Guid orgId, string email, string role)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/organizations/{orgId}/invitations", new { email, role });
        response.EnsureSuccessStatusCode();
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return (body!.RootElement.GetProperty("id").GetGuid(), body.RootElement.GetProperty("token").GetString()!);
    }

    private static async Task ResolveAndCollectPlanningAsync(HttpClient client, Guid caseId)
    {
        (await client.PostAsync($"/api/v1/property-cases/{caseId}/resolution", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/v1/property-cases/{caseId}/collections/planning", null)).EnsureSuccessStatusCode();
    }
}
