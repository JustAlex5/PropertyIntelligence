using System.Text;
using System.Text.Json;
using PropertyIntelligence.Application.Reports;
using PropertyIntelligence.Infrastructure.Rendering;

namespace PropertyIntelligence.UnitTests.Reports;

public sealed class ReportPdfSemanticsTests
{
    [Fact]
    public void CollectedNoMatch_keeps_stored_wording_and_never_says_there_is_no_permit()
    {
        var json = Snapshot("1.2", Urban(
            permitState: "CollectedNoMatch",
            noneFound: "No permit application or issued permit was found in Tel Aviv IView2 layer 772 intersecting this parcel as of 2026-01-01T00:00:00Z. This is not a determination that no permit exists."));
        var document = ReportPdfDocumentBuilder.Build(json, null, new("Property Intelligence", null), null, null);
        var permits = document.Sections.Single(s => s.Id == "permits");
        Assert.Contains(permits.Blocks, b => b.Kind == "wording" && b.Text.Contains("not a determination that no permit exists", StringComparison.OrdinalIgnoreCase));
        var text = Flatten(document);
        Assert.DoesNotContain(ReportPdfDocumentBuilder.ForbiddenUnqualifiedPermitAbsence, text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CollectedNoMatch", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Failed_keeps_stored_wording_and_does_not_determine_absence()
    {
        var json = Snapshot("1.2", Urban(
            permitState: "Failed",
            failed: "The Tel Aviv permit GIS query failed as of 2026-01-01T00:00:00Z. Absence of a permit is not determined."));
        var document = ReportPdfDocumentBuilder.Build(json, null, new("Property Intelligence", null), null, null);
        var text = Flatten(document);
        Assert.Contains("Absence of a permit is not determined", text, StringComparison.Ordinal);
        Assert.Contains("Failed", text, StringComparison.Ordinal);
        Assert.DoesNotContain(ReportPdfDocumentBuilder.ForbiddenUnqualifiedPermitAbsence, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnableToVerify_never_becomes_false()
    {
        var json = Snapshot("1.2", Urban(
            permitState: "MatchFound",
            claims: """
            [{"claimId":"00000000-0000-0000-0000-000000000099","claimType":"SellerSigningClaim","statement":"Seller says signing is complete.","status":"UnableToVerify","ruleId":"claim.signing.unable","why":"No collected evidence addresses signing."}]
            """));
        var document = ReportPdfDocumentBuilder.Build(json, null, new("Property Intelligence", null), null, null);
        var text = Flatten(document);
        Assert.Contains("UnableToVerify", text, StringComparison.Ordinal);
        Assert.DoesNotContain(ReportPdfDocumentBuilder.ForbiddenClaimFalse, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("claim is false", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Intersects_never_becomes_plan_applies_or_unit_participates()
    {
        var json = Snapshot("1.1", Planning());
        var document = ReportPdfDocumentBuilder.Build(json, null, new("Property Intelligence", null), null, null);
        var text = Flatten(document);
        Assert.Contains("Intersects", text, StringComparison.Ordinal);
        Assert.Contains("notInferredFromGeometry", text, StringComparison.Ordinal);
        Assert.DoesNotContain(ReportPdfDocumentBuilder.ForbiddenPlanApplies, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(ReportPdfDocumentBuilder.ForbiddenUnitParticipates, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Disclaimer_NotALegalOpinion_is_always_present()
    {
        var document = ReportPdfDocumentBuilder.Build(Snapshot("1.0"), null, new("Property Intelligence", null), null, null);
        Assert.Equal("NotALegalOpinion", document.Disclaimer.Code);
        Assert.Contains("not a substitute for legal advice", document.Disclaimer.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("safe to buy", Flatten(document), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Phase_1_omits_planning_and_urban_headings()
    {
        var document = ReportPdfDocumentBuilder.Build(Snapshot("1.0"), null, new("Property Intelligence", null), null, null);
        Assert.DoesNotContain(document.Sections, s => s.Id is "planning" or "urbanRenewal" or "permits" or "claims");
        Assert.Contains(document.Sections, s => s.Id == "propertyIdentification");
    }

    [Fact]
    public void Phase_2_includes_planning_from_existing_snapshot()
    {
        var document = ReportPdfDocumentBuilder.Build(Snapshot("1.1", Planning()), null, new("Property Intelligence", null), null, null);
        Assert.Contains(document.Sections, s => s.Id == "planning");
        var text = Flatten(document);
        Assert.Contains("XPLAN 507", text);
        Assert.Contains("ev_xplan_001", text);
    }

    [Fact]
    public async Task Rendered_pdf_contains_hebrew_rtl_and_mixed_identifiers()
    {
        var json = Snapshot("1.2", Planning(), Urban(permitState: "MatchFound"));
        var renderer = new QuestPdfReportRenderer();
        var result = await renderer.RenderAsync(
            new(json, null, new("ישראל ישראלי משרד", null), null, null, "he-IL"),
            CancellationToken.None);
        Assert.True(result.Bytes.Length > 1000);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(result.Bytes, 0, 4));
        Assert.True(PdfByteText.Contains(result.Bytes, "Noto Sans Hebrew") || PdfByteText.Contains(result.Bytes, "NotoSansHebrew"));
        var model = ReportPdfDocumentBuilder.Build(json, null, new("ישראל ישראלי משרד", null), null, null, "he-IL");
        var text = Flatten(model);
        Assert.Contains("שדרות בן גוריון 10, תל אביב-יפו", text);
        Assert.Contains("גוש", text);
        Assert.Contains("6962", text);
        Assert.Contains("חלקה", text);
        Assert.Contains("123", text);
        Assert.Contains("תת-חלקה", text);
        Assert.Contains("17", text);
        Assert.Contains("ישראל ישראלי", text);
        Assert.Contains("XPLAN 507", text);
        Assert.Contains("ev_xplan_001", text);
        Assert.Contains("NotALegalOpinion", model.Disclaimer.Code);
    }

    private static string Flatten(ReportPdfDocument document) =>
        string.Join('\n', document.Sections.SelectMany(s => s.Blocks.Select(b => $"{b.Title}\n{b.Text}\n{string.Join(' ', b.Table?.SelectMany(r => r) ?? [])}")));

    private static string Snapshot(string schema, params string[] extraSections)
    {
        var extras = extraSections.Length == 0 ? "" : "," + string.Join(',', extraSections);
        return $$"""
        {
          "id": "11111111-1111-1111-1111-111111111111",
          "propertyCaseId": "22222222-2222-2222-2222-222222222222",
          "generatedAt": "2026-09-19T07:00:00Z",
          "schemaVersion": "{{schema}}",
          "ruleSetVersion": "1.2",
          "disclaimer": {
            "code": "NotALegalOpinion",
            "text": "This report identifies matters for professional review. It does not state that a transaction is legally valid or invalid, and it is not a substitute for legal advice."
          },
          "sections": [
            {
              "id": "propertyIdentification",
              "intakeAddress": { "city": "תל אביב-יפו", "street": "שדרות בן גוריון", "houseNumber": "10", "country": "IL" },
              "parcel": { "block": "6962", "parcel": "123", "subParcel": "17", "evidenceId": "ev_tabu_001" },
              "description": { "text": "apartment", "evidenceId": "ev_tabu_001" }
            },
            {
              "id": "ownership",
              "registered": { "ownerDisplayName": "ישראל ישראלי", "share": { "numerator": 1, "denominator": 1 }, "evidenceId": "ev_tabu_001" },
              "seller": { "name": "ישראל ישראלי" },
              "findings": []
            },
            { "id": "encumbrances", "items": [], "absentInThisExtract": [] }
            {{extras}},
            { "id": "itemsRequiringReview", "items": [] },
            { "id": "sourcesAndEvidence", "items": [{ "evidenceId": "ev_xplan_001", "sourceName": "XPLAN", "kind": "PlanningAdministration", "channel": "OfficialApi", "authorityClass": "Government", "locator": "XPLAN 507", "contentHash": "sha256:abc" }] }
          ]
        }
        """;
    }

    private static string Planning() => """
        {
          "id": "planning",
          "coverageNote": { "code": "XplanOnlinePlansFromAbout2011", "text": "Planning GIS coverage is limited to plans submitted online from about 2011." },
          "applicabilityNote": { "code": "SpatialIntersectionIsNotStatutoryApplicability", "text": "A recorded Intersects relationship means the planning record spatially overlaps the parcel. Statutory applicability is not inferred from geometry." },
          "plans": [{ "mpId": "507", "planNumber": "XPLAN 507", "planName": "Test plan", "spatialRelationship": "intersects", "statutoryApplicability": "notInferredFromGeometry", "evidenceId": "ev_xplan_001" }]
        }
        """;

    private static string Urban(string permitState, string? noneFound = null, string? failed = null, string claims = "[]") =>
        $$"""
        {
          "id": "urbanRenewalAndPermits",
          "applicabilityNote": { "code": "SpatialIntersectionIsNotParticipationOrStatutoryApplicability", "text": "A recorded Intersects relationship means geometries overlap. It does not mean the unit participates in a project, that a plan legally applies, or that a permit authorizes works in this apartment." },
          "sourceCoverage": {
            "declaredComplexes": { "state": "CollectedNoMatch" },
            "permits": { "state": "{{permitState}}" }
          },
          "declaredComplexes": [],
          "permits": {
            "collectionState": "{{permitState}}",
            "applications": [],
            "issued": [],
            "noneFoundWording": {{(noneFound is null ? "null" : JsonSerializer.Serialize(noneFound))}},
            "failedWording": {{(failed is null ? "null" : JsonSerializer.Serialize(failed))}}
          },
          "claimsChecked": {{claims}},
          "reviewItems": []
        }
        """;
}
