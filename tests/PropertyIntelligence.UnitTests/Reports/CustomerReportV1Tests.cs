using System.Text.Json;
using PropertyIntelligence.Application.Reports;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Branding;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Parties;
using PropertyIntelligence.Domain.Reports;
using PropertyIntelligence.Infrastructure.Rendering;

namespace PropertyIntelligence.UnitTests.Reports;

public sealed class CustomerReportV1Tests
{
    [Fact]
    public void Registered_unit_characteristics_reach_snapshot_and_pdf()
    {
        var snapshot = BuildSnapshot(sellerName: "ישראל ישראלי", ownerName: "ישראל ישראלי");
        using var json = Json(snapshot);
        var unit = Section(json, "propertyIdentification").GetProperty("registeredUnit");
        Assert.Equal(79, unit.GetProperty("areaSquareMeters").GetDecimal());
        Assert.Equal("שלישית", unit.GetProperty("floorDescription").GetString());
        Assert.Equal("דירה", unit.GetProperty("unitDescription").GetString());
        Assert.Equal(8, unit.GetProperty("commonPropertyShare").GetProperty("numerator").GetInt32());
        Assert.Equal(224, unit.GetProperty("commonPropertyShare").GetProperty("denominator").GetInt32());
        Assert.Equal("8", Section(json, "propertyIdentification").GetProperty("parcel").GetProperty("subParcel").GetString());
        Assert.False(Section(json, "propertyIdentification").GetProperty("apartmentNumberPresented").GetBoolean());

        var document = ReportPdfDocumentBuilder.Build(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null);
        var text = Flatten(document);
        Assert.Contains("79", text, StringComparison.Ordinal);
        Assert.Contains("שלישית", text, StringComparison.Ordinal);
        Assert.Contains("8/224", text, StringComparison.Ordinal);
        Assert.Contains("1/1", text, StringComparison.Ordinal);
        Assert.Contains("תת-חלקה", text, StringComparison.Ordinal);
        Assert.DoesNotContain("דירה 8", text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.ShareDistinction, text, StringComparison.Ordinal);
    }

    [Fact]
    public void Ownership_share_stays_independent_of_common_property_share()
    {
        using var json = Json(BuildSnapshot("יוסף כהן", "ישראל ישראלי"));
        var ownership = Section(json, "ownership");
        Assert.Equal(1, ownership.GetProperty("registered").GetProperty("share").GetProperty("numerator").GetInt32());
        Assert.Equal(1, ownership.GetProperty("registered").GetProperty("share").GetProperty("denominator").GetInt32());
        Assert.Equal(8, ownership.GetProperty("commonPropertyShare").GetProperty("numerator").GetInt32());
        Assert.Equal(224, ownership.GetProperty("commonPropertyShare").GetProperty("denominator").GetInt32());
    }

    [Fact]
    public void Not_parsed_and_unsupported_tabu_sections_are_explicit_and_not_absence()
    {
        using var json = Json(BuildSnapshot("ישראל ישראלי", "ישראל ישראלי"));
        var coverage = Section(json, "coverage").GetProperty("items").EnumerateArray().ToDictionary(x => x.GetProperty("id").GetString()!);
        Assert.Equal("NotParsed", coverage["tabu.mortgages"].GetProperty("state").GetString());
        Assert.Equal("Unsupported", coverage["tabu.easements"].GetProperty("state").GetString());
        Assert.Equal("NotCollected", coverage["moch"].GetProperty("state").GetString());
        Assert.Equal("NotCollected", coverage["permits"].GetProperty("state").GetString());
        Assert.Equal("NotCollected", coverage["xplan"].GetProperty("state").GetString());
        Assert.Contains("לא ניתן היה לקבוע", coverage["tabu.mortgages"].GetProperty("customerWording").GetString());
        Assert.Contains("אינו מפוענח", coverage["tabu.easements"].GetProperty("customerWording").GetString());
        Assert.Contains("טרם נבדק", coverage["moch"].GetProperty("customerWording").GetString());

        var encumbrances = Section(json, "encumbrances");
        Assert.Equal(0, encumbrances.GetProperty("items").GetArrayLength());
        Assert.Equal(0, encumbrances.GetProperty("absentInThisExtract").GetArrayLength());
        Assert.False(encumbrances.GetProperty("emptyImpliesAbsence").GetBoolean());
        Assert.True(encumbrances.GetProperty("coverage").GetArrayLength() > 0);

        var document = ReportPdfDocumentBuilder.Build(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null);
        var text = Flatten(document);
        Assert.Contains("לא ניתן היה לקבוע מהמסמך שנקלט", text, StringComparison.Ordinal);
        Assert.Contains("המידע קיים במקור אך אינו מפוענח בשלב זה", text, StringComparison.Ordinal);
        Assert.Contains("מקור זה טרם נבדק", text, StringComparison.Ordinal);
        Assert.DoesNotContain("אין משכנת", text, StringComparison.Ordinal);
        Assert.Contains("אינו קובע שהנכס נקי", text, StringComparison.Ordinal);
        Assert.DoesNotContain("לא נמצאו היתרים", text, StringComparison.Ordinal);
        Assert.DoesNotContain("There is no permit", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("no mortgage", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parsed_empty_mortgage_uses_extract_scoped_absence_wording()
    {
        var snapshot = BuildSnapshot(
            "ישראל ישראלי",
            "ישראל ישראלי",
            mortgages: "ParsedEmpty",
            extraFacts: [Absence(EncumbranceKind.Mortgage)]);
        using var json = Json(snapshot);
        var coverage = Section(json, "coverage").GetProperty("items").EnumerateArray().ToDictionary(x => x.GetProperty("id").GetString()!);
        Assert.Equal("ParsedEmpty", coverage["tabu.mortgages"].GetProperty("state").GetString());
        Assert.Equal(CustomerReportCopy.MortgageAbsentInExtract, coverage["tabu.mortgages"].GetProperty("customerWording").GetString());
        Assert.Equal(1, Section(json, "encumbrances").GetProperty("absentInThisExtract").GetArrayLength());
        Assert.Equal(0, Section(json, "encumbrances").GetProperty("items").GetArrayLength());

        var pdf = Flatten(ReportPdfDocumentBuilder.Build(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null));
        Assert.Contains(CustomerReportCopy.MortgageAbsentInExtract, pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("שולמה", pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("אין חוב", pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("paid off", pdf, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Registered_mortgage_is_presented_as_a_fact_not_a_legal_conclusion()
    {
        var snapshot = BuildSnapshot(
            "ישראל ישראלי",
            "ישראל ישראלי",
            mortgages: "Parsed",
            extraFacts:
            [
                Fact.Official(
                    Guid.NewGuid(),
                    FactType.RegisteredEncumbrance,
                    FactPayloadSerializer.Serialize(new RegisteredEncumbrancePayload(
                        EncumbranceKind.Mortgage,
                        1,
                        "משכנתא",
                        null,
                        "Synthetic Mortgage Bank",
                        "12/345",
                        "100000 NIS",
                        "01/02/2020")),
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow)
            ]);
        using var json = Json(snapshot);
        var coverage = Section(json, "coverage").GetProperty("items").EnumerateArray().ToDictionary(x => x.GetProperty("id").GetString()!);
        Assert.Equal("Parsed", coverage["tabu.mortgages"].GetProperty("state").GetString());
        Assert.Equal(CustomerReportCopy.MortgageFound, coverage["tabu.mortgages"].GetProperty("customerWording").GetString());
        var item = Assert.Single(Section(json, "encumbrances").GetProperty("items").EnumerateArray());
        Assert.Equal("Mortgage", item.GetProperty("kind").GetString());
        Assert.Equal("Synthetic Mortgage Bank", item.GetProperty("beneficiary").GetString());
        Assert.Equal(0, Section(json, "encumbrances").GetProperty("absentInThisExtract").GetArrayLength());

        var pdf = Flatten(ReportPdfDocumentBuilder.Build(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null));
        Assert.Contains(CustomerReportCopy.MortgageFound, pdf, StringComparison.Ordinal);
        Assert.Contains("Synthetic Mortgage Bank", pdf, StringComparison.Ordinal);
        Assert.Contains("דרגה 1", pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("High risk", pdf, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("safe to buy", pdf, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Registered_easement_and_remark_are_presented_as_facts()
    {
        var snapshot = BuildSnapshot(
            "ישראל ישראלי",
            "ישראל ישראלי",
            mortgages: "NotParsed",
            easements: "Parsed",
            remarks: "Parsed",
            extraFacts:
            [
                Fact.Official(
                    Guid.NewGuid(),
                    FactType.RegisteredEasement,
                    FactPayloadSerializer.Serialize(new RegisteredEasementPayload(
                        "21/111",
                        "05/06/2018",
                        "זיקת הנאה",
                        "חלקה",
                        "לפי שטר",
                        "על פני גוש בדיקה")),
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow),
                Fact.Official(
                    Guid.NewGuid(),
                    FactType.RegisteredRemark,
                    FactPayloadSerializer.Serialize(new RegisteredRemarkPayload(
                        "31/221",
                        "09/10/2015",
                        "הערה בדבר בדיקה",
                        "RashutA",
                        "סעיף בדיקה")),
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow)
            ]);
        using var json = Json(snapshot);
        var coverage = Section(json, "coverage").GetProperty("items").EnumerateArray().ToDictionary(x => x.GetProperty("id").GetString()!);
        Assert.Equal("Parsed", coverage["tabu.easements"].GetProperty("state").GetString());
        Assert.Equal(CustomerReportCopy.EasementFound, coverage["tabu.easements"].GetProperty("customerWording").GetString());
        Assert.Equal("Parsed", coverage["tabu.remarks"].GetProperty("state").GetString());
        Assert.Equal(CustomerReportCopy.RemarkFound, coverage["tabu.remarks"].GetProperty("customerWording").GetString());
        Assert.Equal("NotParsed", coverage["tabu.mortgages"].GetProperty("state").GetString());
        var easement = Assert.Single(Section(json, "encumbrances").GetProperty("easements").EnumerateArray());
        Assert.Equal("זיקת הנאה", easement.GetProperty("nature").GetString());
        var remark = Assert.Single(Section(json, "encumbrances").GetProperty("remarks").EnumerateArray());
        Assert.Equal("הערה בדבר בדיקה", remark.GetProperty("nature").GetString());
        Assert.Equal(0, Section(json, "encumbrances").GetProperty("items").GetArrayLength());
        Assert.Equal(0, Section(json, "itemsRequiringReview").GetProperty("customerItems").GetArrayLength());

        var pdf = Flatten(ReportPdfDocumentBuilder.Build(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null));
        Assert.Contains(CustomerReportCopy.EasementFound, pdf, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.RemarkFound, pdf, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.RemarkNeedsProfessionalReview, pdf, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.NatureLabel, pdf, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.DeedLabel, pdf, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.DateLabel, pdf, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.DescriptionLabel, pdf, StringComparison.Ordinal);
        Assert.Contains("לפי שטר", pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("High risk", pdf, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("מונע מכירה", pdf, StringComparison.Ordinal);
    }

    [Fact]
    public void Placeholder_seller_is_not_evaluated_while_genuine_mismatch_remains()
    {
        using var placeholder = Json(BuildSnapshot("Report E2E Seller", "ישראל ישראלי"));
        Assert.Equal("NotEvaluated", Section(placeholder, "ownership").GetProperty("sellerComparison").GetProperty("state").GetString());
        Assert.Equal(0, Section(placeholder, "itemsRequiringReview").GetProperty("customerItems").GetArrayLength());

        using var mismatch = Json(BuildSnapshot("יוסף כהן", "ישראל ישראלי"));
        Assert.Equal("Mismatch", Section(mismatch, "ownership").GetProperty("sellerComparison").GetProperty("state").GetString());
        var review = Section(mismatch, "itemsRequiringReview").GetProperty("customerItems");
        Assert.Equal("כדאי לבדוק התאמה מול הבעלות הרשומה", review[0].GetProperty("customerLabel").GetString());
        Assert.Equal("SellerDoesNotMatchRegisteredOwner", review[0].GetProperty("code").GetString());

        var pdf = Flatten(ReportPdfDocumentBuilder.Build(mismatch.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null));
        Assert.Contains("כדאי לבדוק התאמה מול הבעלות הרשומה", pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("SellerDoesNotMatchRegisteredOwner", pdf, StringComparison.Ordinal);
    }

    [Fact]
    public void Planning_is_grouped_with_spatial_disclaimer_and_all_plans_kept()
    {
        using var json = Json(BuildSnapshot("ישראל ישראלי", "ישראל ישראלי", withPlans: true));
        var planning = Section(json, "planning");
        Assert.Equal(3, planning.GetProperty("customerSummary").GetProperty("intersectingPlanCount").GetInt32());
        Assert.Contains("חפיפה גיאוגרפית אינה מעידה", planning.GetProperty("customerSummary").GetProperty("spatialDisclaimer").GetString());
        Assert.Equal(3, planning.GetProperty("plans").GetArrayLength());
        var groupIds = planning.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("id").GetString()).ToArray();
        Assert.Contains("local", groupIds);
        Assert.Contains("national", groupIds);
        Assert.Contains("diagnostic", groupIds);

        var pdf = Flatten(ReportPdfDocumentBuilder.Build(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null));
        Assert.Contains(CustomerReportCopy.SpatialDisclaimer, pdf, StringComparison.Ordinal);
        Assert.Contains("נמצאו 3 רשומות תכנון", pdf, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.PlanningDetailHeading, pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("IntersectingPlanFound", pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("the plan applies", pdf, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Primary_customer_pdf_omits_guids_hashes_and_query_urls()
    {
        using var json = Json(BuildSnapshot("ישראל ישראלי", "ישראל ישראלי"));
        var document = ReportPdfDocumentBuilder.Build(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null);
        Assert.True(document.Cover.CustomerFacing);
        var text = Flatten(document) + document.Cover.Title + document.Cover.CadastralLine + document.Disclaimer.Text;
        Assert.DoesNotContain("sha256:", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("https://", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("EvidenceId", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("IntersectingPlanFound", text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.Title, document.Cover.Title, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rendered_v1_pdf_keeps_hebrew_font_and_unit_area()
    {
        using var json = Json(BuildSnapshot("ישראל ישראלי", "ישראל ישראלי"));
        var renderer = new QuestPdfReportRenderer();
        var result = await renderer.RenderAsync(
            new(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null, "he-IL"),
            CancellationToken.None);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(result.Bytes, 0, 4));
        Assert.True(result.Bytes.Length > 1000);
        Assert.True(PdfByteText.Contains(result.Bytes, "Noto Sans Hebrew") || PdfByteText.Contains(result.Bytes, "NotoSansHebrew"));
        Assert.False(PdfByteText.Contains(result.Bytes, "SellerDoesNotMatchRegisteredOwner"));
        var model = ReportPdfDocumentBuilder.Build(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null);
        var text = Flatten(model);
        Assert.Contains("79", text, StringComparison.Ordinal);
        Assert.Contains("8/224", text, StringComparison.Ordinal);
        Assert.Contains("1/1", text, StringComparison.Ordinal);
        Assert.False(PdfByteText.Contains(result.Bytes, "UTC"));
        Assert.False(PdfByteText.Contains(result.Bytes, "Property Intelligence"));
    }

    [Fact]
    public void Snapshot_owner_display_strips_registry_tokens()
    {
        var snapshot = BuildSnapshot("יוסף כהן", "שם בדיקה תמורה ללא מכר 3139/2010/44");
        using var json = Json(snapshot);
        Assert.Equal("שם בדיקה", Section(json, "ownership").GetProperty("registered").GetProperty("ownerDisplayName").GetString());
        Assert.Contains("תמורה ללא מכר", Section(json, "ownership").GetProperty("registered").GetProperty("ownerDisplayNameAsParsed").GetString());
    }

    [Fact]
    public void Legacy_schema_1_1_still_renders()
    {
        var json = """
        {
          "id": "11111111-1111-1111-1111-111111111111",
          "propertyCaseId": "22222222-2222-2222-2222-222222222222",
          "generatedAt": "2026-09-19T07:00:00Z",
          "schemaVersion": "1.1",
          "ruleSetVersion": "1.2",
          "disclaimer": { "code": "NotALegalOpinion", "text": "This report identifies matters for professional review. It does not state that a transaction is legally valid or invalid, and it is not a substitute for legal advice." },
          "sections": [
            { "id": "propertyIdentification", "intakeAddress": { "city": "תל אביב-יפו", "street": "שדרות בן גוריון", "houseNumber": "10", "country": "IL" }, "parcel": { "block": "6962", "parcel": "123", "subParcel": "17" } },
            { "id": "ownership", "registered": { "ownerDisplayName": "ישראל ישראלי", "share": { "numerator": 1, "denominator": 1 } }, "seller": { "name": "ישראל ישראלי" }, "findings": [] },
            { "id": "encumbrances", "items": [], "absentInThisExtract": [] },
            { "id": "planning", "applicabilityNote": { "code": "SpatialIntersectionIsNotStatutoryApplicability", "text": "overlap" }, "plans": [{ "planNumber": "XPLAN 507", "planName": "Test", "spatialRelationship": "intersects", "statutoryApplicability": "notInferredFromGeometry", "evidenceId": "ev_xplan_001" }] },
            { "id": "itemsRequiringReview", "items": [] },
            { "id": "sourcesAndEvidence", "items": [] }
          ]
        }
        """;
        var document = ReportPdfDocumentBuilder.Build(json, null, new("Property Intelligence", null), null, null);
        Assert.False(document.Cover.CustomerFacing);
        Assert.Contains(document.Sections, s => s.Id == "planning");
        Assert.Contains("ev_xplan_001", Flatten(document), StringComparison.Ordinal);
    }

    [Fact]
    public void Customer_v11_separates_findings_from_incomplete_coverage()
    {
        using var json = Json(BuildSnapshot("ישראל ישראלי", "ישראל ישראלי"));
        Assert.Equal("1.4", json.RootElement.GetProperty("schemaVersion").GetString());
        Assert.Contains(
            "לא נוצרו ממצאים נוספים על בסיס המידע שפוענח",
            Section(json, "itemsRequiringReview").GetProperty("emptyWording").GetString(),
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "לא סומנו פריטים לבדיקה נוספת",
            Section(json, "itemsRequiringReview").GetProperty("emptyWording").GetString(),
            StringComparison.Ordinal);

        var document = ReportPdfDocumentBuilder.Build(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null);
        Assert.Contains(document.Sections, s => s.Id == "incompleteCoverage");
        Assert.DoesNotContain(document.Sections, s => s.Id == "coverage");
        var review = document.Sections.Single(s => s.Id == "itemsRequiringReview");
        Assert.Equal(CustomerReportCopy.ReviewHeading, review.Heading);
        var incomplete = document.Sections.Single(s => s.Id == "incompleteCoverage");
        Assert.Equal(CustomerReportCopy.IncompleteHeading, incomplete.Heading);

        var text = Flatten(document);
        Assert.Contains(CustomerReportCopy.FindingsSummary(0, true), text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.MortgageHeading, text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.RestrictionHeading, text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.OrderHeading, text, StringComparison.Ordinal);
        Assert.Contains("לא ניתן היה לקבוע מהמסמך שנקלט", text, StringComparison.Ordinal);
        Assert.Contains("מקור זה טרם נבדק", text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.MochSourceLabel, text, StringComparison.Ordinal);
        Assert.DoesNotContain("רמ\"י", text, StringComparison.Ordinal);
        Assert.DoesNotContain("לא סומנו פריטים", text, StringComparison.Ordinal);
        Assert.DoesNotContain("אין משכנת", text, StringComparison.Ordinal);
        Assert.DoesNotContain("NotParsed", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Unsupported", text, StringComparison.Ordinal);
        Assert.DoesNotContain("sha256:", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("https://", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(CustomerReportCopy.NeutralIdentity, document.Cover.PreparedBy);
        Assert.DoesNotContain("UTC", document.Cover.CoverDateLine, StringComparison.Ordinal);
        Assert.Contains("16", document.Cover.PropertyAddressLine, StringComparison.Ordinal);
        Assert.Contains("באר שבע", document.Cover.PropertyAddressLine, StringComparison.Ordinal);
        Assert.DoesNotContain(",16", document.Cover.PropertyAddressLine, StringComparison.Ordinal);
        Assert.DoesNotContain(" ,16", document.Cover.PropertyAddressLine, StringComparison.Ordinal);

        var ownership = document.Sections.Single(s => s.Id == "ownership");
        Assert.DoesNotContain(ownership.Blocks, b => b.Title == CustomerReportCopy.CommonShareLabel);
        var unit = FlattenSection(document, "propertyIdentification");
        Assert.Contains("8/224", unit, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.SubParcelLabel, unit, StringComparison.Ordinal);
        Assert.DoesNotContain("דירה 8", unit, StringComparison.Ordinal);
    }

    [Fact]
    public void Customer_v11_keeps_easement_and_remark_facts_without_alarm()
    {
        using var json = Json(BuildSnapshot(
            "ישראל ישראלי",
            "ישראל ישראלי",
            easements: "Parsed",
            remarks: "Parsed",
        extraFacts:
            [
                Fact.Official(
                    Guid.NewGuid(),
                    FactType.RegisteredEasement,
                    FactPayloadSerializer.Serialize(new RegisteredEasementPayload(
                        "21/111",
                        "05/06/2018",
                        "זיקת הנאה",
                        "חלקה",
                        "לפי שטר",
                        "על פני גוש בדיקה")),
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow),
                Fact.Official(
                    Guid.NewGuid(),
                    FactType.RegisteredRemark,
                    FactPayloadSerializer.Serialize(new RegisteredRemarkPayload(
                        "31/221",
                        "09/10/2015",
                        "הערה בדבר העברה לזרים",
                        "ישראל מדינת",
                        "סעיף בדיקה")),
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow)
            ]));
        var document = ReportPdfDocumentBuilder.Build(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null);
        var text = Flatten(document);
        Assert.Contains(CustomerReportCopy.EasementFound, text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.RemarkFound, text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.RemarkNeedsProfessionalReview, text, StringComparison.Ordinal);
        Assert.Contains("הערה בדבר העברה לזרים", text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.BeneficiaryLabel, text, StringComparison.Ordinal);
        Assert.Contains("מדינת ישראל", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ישראל מדינת", text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.LocationLabel, text, StringComparison.Ordinal);
        Assert.DoesNotContain("High risk", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("מונע מכירה", text, StringComparison.Ordinal);
        Assert.DoesNotContain("RegisteredEasement", text, StringComparison.Ordinal);
        var incomplete = FlattenSection(document, "incompleteCoverage");
        Assert.DoesNotContain("זיקות הנאה", incomplete, StringComparison.Ordinal);
        Assert.DoesNotContain("הערות רישום", incomplete, StringComparison.Ordinal);
    }

    [Fact]
    public void Customer_v11_organization_branding_still_renders()
    {
        using var json = Json(BuildSnapshot("ישראל ישראלי", "ישראל ישראלי"));
        var branding = new OrganizationBrandingRevision
        {
            Id = Guid.NewGuid(),
            OrganizationId = Guid.NewGuid(),
            DisplayName = "משרד בדיקה",
            FooterText = "משרד בדיקה",
            ContentHash = "sha256:test",
            CreatedAt = DateTimeOffset.UtcNow
        };
        var document = ReportPdfDocumentBuilder.Build(json.RootElement.GetRawText(), branding, new("Property Intelligence", null), null, null);
        Assert.Equal("משרד בדיקה", document.Cover.PreparedBy);
        Assert.Equal("משרד בדיקה", document.Cover.FooterText);
    }

    [Fact]
    public void Hebrew_address_keeps_house_number_before_comma()
    {
        var formatted = HebrewCustomerText.FormatAddress("רחבת רד\"ק", "16", "באר שבע");
        Assert.Contains("רחבת רד\"ק", formatted, StringComparison.Ordinal);
        Assert.Contains("16", formatted, StringComparison.Ordinal);
        Assert.Contains("באר שבע", formatted, StringComparison.Ordinal);
        Assert.DoesNotContain(" ,16", formatted, StringComparison.Ordinal);
        Assert.DoesNotContain(",16", formatted, StringComparison.Ordinal);
        Assert.Equal("תמ\"א 38", HebrewCustomerText.FormatPlanNumber("תמא/38"));
        Assert.Equal("תמ\"א 15/ג", HebrewCustomerText.FormatPlanNumber("תמא/ 15/ ג"));
        Assert.Equal("605-0145763", HebrewCustomerText.FormatPlanNumber("605-0145763"));
        Assert.Contains("38103 / 0 / 20", HebrewCustomerText.FormatCadastralIdentity("38103", "0", "20"), StringComparison.Ordinal);
        Assert.DoesNotContain("UTC", HebrewCustomerText.CoverDateLine(DateTimeOffset.Parse("2026-09-20T09:13:00Z")), StringComparison.Ordinal);
    }

    [Fact]
    public void Display_normalization_repairs_known_official_phrase_order_only()
    {
        Assert.Equal("מדינת ישראל", HebrewCustomerText.ForDisplay("ישראל מדינת"));
        Assert.Equal("מוטב רשום: מדינת ישראל", HebrewCustomerText.ForDisplay("מוטב רשום: ישראל מדינת"));
        Assert.Equal("חלקה נהנית", HebrewCustomerText.ForDisplay("חלקה נהנית"));
        Assert.Equal("זיקת הנאה", HebrewCustomerText.ForDisplay("זיקת הנאה"));
    }

    private static string FlattenSection(ReportPdfDocument document, string id) =>
        string.Join('\n', document.Sections.Single(s => s.Id == id).Blocks.Select(b => $"{b.Title}\n{b.Text}\n{string.Join(' ', b.Table?.SelectMany(r => r) ?? [])}"));

    private static ReportSnapshot BuildSnapshot(
        string sellerName,
        string ownerName,
        bool withPlans = false,
        string mortgages = "NotParsed",
        string easements = "Unsupported",
        string remarks = "Unsupported",
        IReadOnlyList<Fact>? extraFacts = null)
    {
        var caseId = Guid.NewGuid();
        var evidenceId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var source = new SourceRecord
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            Kind = SourceKind.LandRegistry,
            Channel = SourceChannel.UserProvided,
            AuthorityClass = AuthorityClass.OfficialRegistry,
            Name = "Israel Ministry of Justice land registry extract",
            Locator = new SourceLocator("land-registry-extract:test"),
            RetrievedAt = now
        };
        var soi = new SourceRecord
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            Kind = SourceKind.SurveyOfIsrael,
            Channel = SourceChannel.OfficialApi,
            AuthorityClass = AuthorityClass.Government,
            Name = "Survey of Israel Parcels_ITM",
            Locator = new SourceLocator("soi"),
            RetrievedAt = now
        };
        var evidence = new EvidenceRecord
        {
            Id = evidenceId,
            PropertyCaseId = caseId,
            SourceId = source.Id,
            ContentType = EvidenceContentType.Pdf,
            ContentHash = ContentHash.Sha256("abc"),
            RawPayloadJson = "{}",
            ParserId = ReportCoverageComposer.OfficialTabuPdfParserId,
            ParserVersion = "1.0",
            RetrievedAt = now,
            Source = source
        };
        var soiEvidence = new EvidenceRecord
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            SourceId = soi.Id,
            ContentType = EvidenceContentType.Json,
            ContentHash = ContentHash.Sha256("soi"),
            RawPayloadJson = "{}",
            ParserId = "SoiParcelsItmParser",
            ParserVersion = "1.0",
            RetrievedAt = now,
            Source = soi
        };

        var facts = new List<Fact>
        {
            Fact.Official(caseId, FactType.ParcelIdentity, FactPayloadSerializer.Serialize(new ParcelIdentityPayload("38103", "20", "8")), evidenceId, now),
            Fact.Official(caseId, FactType.PropertyDescription, FactPayloadSerializer.Serialize(new PropertyDescriptionPayload("דירה")), evidenceId, now),
            Fact.Official(caseId, FactType.RegisteredOwnership, FactPayloadSerializer.Serialize(new RegisteredOwnershipPayload(ownerName, OwnershipShare.Create(1, 1), "דירה")), evidenceId, now),
            Fact.Official(caseId, FactType.RegisteredUnitCharacteristics, FactPayloadSerializer.Serialize(new RegisteredUnitCharacteristicsPayload(79, "שלישית", "דירה", OwnershipShare.Create(8, 224))), evidenceId, now)
        };
        if (extraFacts is not null)
        {
            facts.AddRange(extraFacts.Select(f => Fact.Official(
                caseId,
                f.Type,
                f.PayloadJson,
                evidenceId,
                now)));
        }

        var seller = new CaseParty
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            Role = PartyRole.Seller,
            Kind = PartyKind.Person,
            DisplayName = sellerName
        };
        var findings = FindingRuleSet.Evaluate(new AnalysisContext(caseId, seller, facts, now)).ToList();
        IReadOnlyList<CollectionRun>? runs = null;
        IReadOnlyList<Domain.Spatial.SpatialEntity>? entities = null;
        IReadOnlyList<Domain.Spatial.SpatialEntityRelation>? relations = null;
        var evidenceList = new List<EvidenceRecord> { evidence, soiEvidence };

        if (withPlans)
        {
            var parcelEntity = new Domain.Spatial.SpatialEntity { Id = Guid.NewGuid(), Kind = SpatialEntityKind.Parcel, NaturalKey = "38103/20", CreatedAt = now };
            var local = Plan("605-0145763", "תכנית מתאר מקומית", "אישור");
            var national = Plan("תמא/ 15/ ג", "שדה תעופה משלים", "עריכת תכנית תמ\"א");
            var diagnostic = Plan("101-0959734", "בדיקת בלוק העדפות הצגת מפת רקע", "אחר");
            entities = [parcelEntity, local.Entity, national.Entity, diagnostic.Entity];
            relations =
            [
                Rel(parcelEntity.Id, local.Entity.Id, local.Evidence.Id),
                Rel(parcelEntity.Id, national.Entity.Id, national.Evidence.Id),
                Rel(parcelEntity.Id, diagnostic.Entity.Id, diagnostic.Evidence.Id)
            ];
            facts.AddRange([local.Identity, local.Status, national.Identity, national.Status, diagnostic.Identity, diagnostic.Status]);
            evidenceList.AddRange([local.Evidence, national.Evidence, diagnostic.Evidence]);
            runs =
            [
                new CollectionRun
                {
                    Id = Guid.NewGuid(),
                    PropertyCaseId = caseId,
                    Kind = CollectionKind.Planning,
                    State = CollectionState.MatchFound,
                    RetrievedAt = now,
                    SourceName = "Planning Administration XPLAN layer 1",
                    MatchCount = 3
                }
            ];
            findings = FindingRuleSet.Evaluate(new AnalysisContext(caseId, seller, facts, now, relations, entities, CollectionRuns: runs)).ToList();
        }

        return new ReportSnapshotBuilder().Build(new ReportBuildInput(
            Guid.NewGuid(),
            caseId,
            now,
            PropertyAddress.Create("באר שבע", "רחבת רד\"ק", "16"),
            seller,
            facts,
            findings,
            evidenceList,
            relations,
            entities,
            Runs: runs,
            LandRegistrySectionCoverage: new Dictionary<string, string>
            {
                ["cadastralIdentity"] = "Parsed",
                ["unit"] = "Parsed",
                ["ownership"] = "Parsed",
                ["mortgages"] = mortgages,
                ["restrictions"] = "NotParsed",
                ["orders"] = "NotParsed",
                ["easements"] = easements,
                ["remarks"] = remarks
            }));
    }

    private static Fact Absence(EncumbranceKind kind) =>
        Fact.Official(
            Guid.NewGuid(),
            FactType.EncumbranceAbsenceInExtract,
            FactPayloadSerializer.Serialize(new EncumbranceAbsencePayload(kind)),
            Guid.NewGuid(),
            DateTimeOffset.UtcNow);

    private static (Domain.Spatial.SpatialEntity Entity, Fact Identity, Fact Status, EvidenceRecord Evidence) Plan(string number, string name, string station)
    {
        var entity = new Domain.Spatial.SpatialEntity { Id = Guid.NewGuid(), Kind = SpatialEntityKind.Plan, NaturalKey = "xplan:" + number, CreatedAt = DateTimeOffset.UtcNow };
        var evidenceId = Guid.NewGuid();
        var source = new SourceRecord
        {
            Id = Guid.NewGuid(),
            Kind = SourceKind.PlanningAdministration,
            Channel = SourceChannel.OfficialApi,
            AuthorityClass = AuthorityClass.Government,
            Name = "Planning Administration XPLAN layer 1",
            Locator = new SourceLocator("xplan:" + number),
            RetrievedAt = DateTimeOffset.UtcNow
        };
        var evidence = new EvidenceRecord
        {
            Id = evidenceId,
            SourceId = source.Id,
            ContentType = EvidenceContentType.Json,
            ContentHash = ContentHash.Sha256(number),
            RawPayloadJson = "{}",
            ParserId = "XplanLayer1Parser",
            ParserVersion = "1.0",
            RetrievedAt = DateTimeOffset.UtcNow,
            Source = source
        };
        var identity = Fact.Shared(
            entity.Id,
            FactType.PlanIdentity,
            FactOrigin.OfficialRecord,
            VerificationStatus.AssertedFromOfficialRecord,
            FactPayloadSerializer.Serialize(new PlanIdentityPayload(number, number, name, null)),
            evidenceId,
            DateTimeOffset.UtcNow);
        var status = Fact.Shared(
            entity.Id,
            FactType.PlanStatus,
            FactOrigin.OfficialRecord,
            VerificationStatus.AssertedFromOfficialRecord,
            FactPayloadSerializer.Serialize(new PlanStatusPayload(station, "Unknown", null, null)),
            evidenceId,
            DateTimeOffset.UtcNow);
        return (entity, identity, status, evidence);
    }

    private static Domain.Spatial.SpatialEntityRelation Rel(Guid from, Guid to, Guid evidenceId) =>
        new()
        {
            Id = Guid.NewGuid(),
            FromEntityId = from,
            ToEntityId = to,
            RelationType = SpatialRelationType.Intersects,
            Method = SpatialRelationMethod.SpatialPredicate,
            SpatialPredicate = Domain.Spatial.SpatialPredicates.StIntersects,
            EvidenceId = evidenceId,
            AssertedAt = DateTimeOffset.UtcNow
        };

    private static JsonDocument Json(ReportSnapshot snapshot) =>
        JsonDocument.Parse(JsonSerializer.Serialize(snapshot, GenerateReport.SnapshotOptions));

    private static JsonElement Section(JsonDocument json, string id) =>
        json.RootElement.GetProperty("sections").EnumerateArray().First(s => s.GetProperty("id").GetString() == id);

    private static string Flatten(ReportPdfDocument document) =>
        string.Join('\n', document.Sections.SelectMany(s => s.Blocks.Select(b => $"{b.Title}\n{b.Text}\n{string.Join(' ', b.Table?.SelectMany(r => r) ?? [])}")));
}
