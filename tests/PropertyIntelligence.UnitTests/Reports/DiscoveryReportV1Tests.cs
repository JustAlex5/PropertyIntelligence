using System.Text.Json;
using PropertyIntelligence.Application.Reports;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Parties;
using PropertyIntelligence.Domain.Reports;
using PropertyIntelligence.Domain.Spatial;
using PropertyIntelligence.Infrastructure.Rendering;

namespace PropertyIntelligence.UnitTests.Reports;

public sealed class DiscoveryReportV1Tests
{
    [Fact]
    public void Discovery_snapshot_has_report_type_and_schema_1_5()
    {
        using var json = Json(BuildDiscovery());
        Assert.Equal("1.5", json.RootElement.GetProperty("schemaVersion").GetString());
        Assert.Equal("Discovery", json.RootElement.GetProperty("reportType").GetString());
    }

    [Fact]
    public void Specific_unit_snapshot_omits_default_report_type_and_stays_1_4()
    {
        var snapshot = new ReportSnapshotBuilder().Build(SpecificUnitInput());
        using var json = Json(snapshot);
        Assert.Equal("1.4", json.RootElement.GetProperty("schemaVersion").GetString());
        Assert.False(json.RootElement.TryGetProperty("reportType", out _));
        Assert.Equal(ReportType.SpecificUnitDueDiligence, snapshot.ReportType);
    }

    [Fact]
    public void Historical_snapshot_without_report_type_deserializes_as_specific_unit()
    {
        const string legacy = """{"id":"00000000-0000-0000-0000-000000000001","propertyCaseId":"00000000-0000-0000-0000-000000000002","generatedAt":"2026-01-01T00:00:00+00:00","schemaVersion":"1.4","ruleSetVersion":"1.3","disclaimer":{"code":"NotALegalOpinion","text":"x"},"sections":[]}""";
        var snapshot = JsonSerializer.Deserialize<ReportSnapshot>(legacy, GenerateReport.SnapshotOptions);
        Assert.NotNull(snapshot);
        Assert.Equal(ReportType.SpecificUnitDueDiligence, snapshot!.ReportType);
        Assert.Equal("1.4", snapshot.SchemaVersion);
    }

    [Fact]
    public void Discovery_snapshot_contains_parcel_but_not_subparcel_or_private_tabu()
    {
        using var json = Json(BuildDiscovery(includePrivateTabu: true));
        var raw = json.RootElement.GetRawText();
        var identification = Section(json, "propertyIdentification");
        var cadastral = identification.GetProperty("cadastralParcel");
        Assert.Equal("38103", cadastral.GetProperty("gush").GetString());
        Assert.Equal("0", cadastral.GetProperty("gushSuffix").GetString());
        Assert.Equal("20", cadastral.GetProperty("parcel").GetString());
        Assert.False(identification.TryGetProperty("parcel", out _));
        Assert.Equal(JsonValueKind.Null, identification.GetProperty("registeredUnit").ValueKind);
        Assert.DoesNotContain("\"id\":\"ownership\"", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("\"id\":\"encumbrances\"", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("RegisteredOwnership", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("Private Owner Secret", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("\"subParcel\":\"8\"", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("משכנת", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("זיקת", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("הערת", raw, StringComparison.Ordinal);
    }

    [Fact]
    public void Discovery_coverage_keeps_not_collected_and_forces_tabu_not_collected()
    {
        using var json = Json(BuildDiscovery(includePrivateTabu: true));
        var coverage = Section(json, "coverage").GetProperty("items").EnumerateArray()
            .ToDictionary(x => x.GetProperty("id").GetString()!);
        Assert.Equal("Collected", coverage["soi"].GetProperty("state").GetString());
        Assert.Equal("Validated", coverage["soi"].GetProperty("qualifier").GetString());
        Assert.Contains("אומתה מול מקור רשמי", coverage["soi"].GetProperty("customerWording").GetString());
        Assert.DoesNotContain("שיוך", coverage["soi"].GetProperty("customerWording").GetString());
        Assert.Equal("Collected", coverage["xplan"].GetProperty("state").GetString());
        Assert.Equal("MatchFound", coverage["xplan"].GetProperty("qualifier").GetString());
        Assert.Equal("NotCollected", coverage["moch"].GetProperty("state").GetString());
        Assert.Equal("NotCollected", coverage["permits"].GetProperty("state").GetString());
        Assert.Equal("NotCollected", coverage["transactions"].GetProperty("state").GetString());
        Assert.Equal("NotCollected", coverage["tabu"].GetProperty("state").GetString());
        Assert.Equal(CustomerReportCopy.TabuOutOfScopeQualifier, coverage["tabu"].GetProperty("qualifier").GetString());
        Assert.Contains("טרם נבדק", coverage["moch"].GetProperty("customerWording").GetString());
        Assert.Contains("טרם נבדק", coverage["permits"].GetProperty("customerWording").GetString());
        Assert.Contains("טרם נבדק", coverage["transactions"].GetProperty("customerWording").GetString());
        Assert.Contains("אינו חלק", coverage["tabu"].GetProperty("customerWording").GetString());
        Assert.Contains("לא נכלל", coverage["tabu"].GetProperty("customerWording").GetString());
        Assert.DoesNotContain("טרם נבדק", coverage["tabu"].GetProperty("customerWording").GetString());
        Assert.DoesNotContain("אין היתר", coverage["permits"].GetProperty("customerWording").GetString());
        Assert.DoesNotContain("אין עסקאות", coverage["transactions"].GetProperty("customerWording").GetString());
    }

    [Fact]
    public void Discovery_groups_plans_instead_of_one_warning_per_plan()
    {
        using var json = Json(BuildDiscovery(planCount: 9));
        var planning = Section(json, "planning");
        Assert.Equal(9, planning.GetProperty("customerSummary").GetProperty("intersectingPlanCount").GetInt32());
        Assert.Contains(CustomerReportCopy.IntersectingPlansSummary(8), planning.GetProperty("customerSummary").GetProperty("wording").GetString());
        Assert.True(planning.GetProperty("groups").GetArrayLength() >= 2);
        Assert.True(planning.GetProperty("groups").GetArrayLength() < 9);
        Assert.Contains(
            planning.GetProperty("plans").EnumerateArray().Select(p => p.GetProperty("planNumber").GetString()),
            number => number == "605-1059401");
        var review = Section(json, "itemsRequiringReview").GetProperty("customerItems");
        Assert.True(review.GetArrayLength() < 9);
        Assert.DoesNotContain(
            review.EnumerateArray().Select(item => item.GetProperty("code").GetString()),
            code => code == "IntersectingPlanFound");
    }

    [Fact]
    public void Discovery_analysis_does_not_require_tabu_or_ownership()
    {
        var context = DiscoveryContext(includeOwnership: false);
        var findings = FindingRuleSet.EvaluateDiscovery(context);
        Assert.DoesNotContain(findings, f => f.Code == FindingCode.SellerMatchesRegisteredOwner);
        Assert.DoesNotContain(findings, f => f.Code == FindingCode.RegisteredMortgageFound);
        Assert.Contains(findings, f => f.Code == FindingCode.IntersectingPlanFound);
        Assert.Contains(findings, f => f.Code == FindingCode.XplanCoverageLimitedToOnlinePlans);
    }

    [Fact]
    public async Task Discovery_pdf_uses_existing_renderer_without_private_sections()
    {
        using var json = Json(BuildDiscovery(includePrivateTabu: true, planCount: 9));
        var document = ReportPdfDocumentBuilder.Build(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null);
        Assert.Equal("1.5", document.Cover.SchemaVersion);
        Assert.Equal(CustomerReportCopy.DiscoveryTitle, document.Cover.Title);
        Assert.DoesNotContain(document.Sections, s => s.Id is "ownership" or "encumbrances");
        var text = Flatten(document);
        Assert.Equal(CustomerReportCopy.ParcelIdentityHeading, document.Sections.Single(s => s.Id == "propertyIdentification").Heading);
        Assert.Contains("38103 / 0 / 20", text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.SubmittedAddressLabel, text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.CheckedCadastralLabel, text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.AddressParcelNotAutoVerified, text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.DiscoveryDueDiligenceBoundary, text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.SoiParcelValidatedWording, text, StringComparison.Ordinal);
        Assert.Contains("605-0999991", text, StringComparison.Ordinal);
        Assert.Contains("הפקדה", text, StringComparison.Ordinal);
        Assert.Contains(PlanningCustomerPresentation.RenewalNamedNote, text, StringComparison.Ordinal);
        Assert.Contains(PlanningCustomerPresentation.NationalSpatialNote, text, StringComparison.Ordinal);
        Assert.Contains("תמ\"א 38", text, StringComparison.Ordinal);
        Assert.Contains("תמ\"א 15/ג", text, StringComparison.Ordinal);
        Assert.DoesNotContain("תת-חלקה", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Private Owner Secret", text, StringComparison.Ordinal);
        Assert.DoesNotContain(CustomerReportCopy.OwnerLabel, text, StringComparison.Ordinal);
        Assert.DoesNotContain(CustomerReportCopy.MortgageHeading, text, StringComparison.Ordinal);
        Assert.DoesNotContain(CustomerReportCopy.IncompleteHeading, text, StringComparison.Ordinal);
        Assert.DoesNotContain("גיאומטריה קדסטרלית", text, StringComparison.Ordinal);
        Assert.DoesNotContain("שירות כתובות ארצי", text, StringComparison.Ordinal);
        Assert.DoesNotContain("הצגת מפת רקע", text, StringComparison.Ordinal);
        Assert.DoesNotContain("על היחידה", text, StringComparison.Ordinal);
        Assert.DoesNotContain("יש 1 נושאים", text, StringComparison.Ordinal);
        Assert.DoesNotContain("סומנו 1 ממצאים", text, StringComparison.Ordinal);
        Assert.Contains(CustomerReportCopy.FindingsSummary(1, true), text, StringComparison.Ordinal);
        Assert.Equal(1, text.Split(CustomerReportCopy.FindingsSummary(1, true), StringSplitOptions.None).Length - 1);
        Assert.Contains("טרם נבדק", text, StringComparison.Ordinal);
        Assert.DoesNotContain("אין היתר", text, StringComparison.Ordinal);
        Assert.Contains(document.Sections, s => s.Id == "coverage");
        Assert.DoesNotContain(document.Sections, s => s.Id == "incompleteCoverage");
        Assert.DoesNotContain(CustomerReportCopy.NoClearance, FlattenSection(document, "itemsRequiringReview"), StringComparison.Ordinal);
        Assert.Contains(", באר שבע", document.Cover.PropertyAddressLine, StringComparison.Ordinal);
        Assert.DoesNotContain("רד\"ק, 16", document.Cover.PropertyAddressLine, StringComparison.Ordinal);

        var result = await new QuestPdfReportRenderer().RenderAsync(
            new(json.RootElement.GetRawText(), null, new("Property Intelligence", null), null, null, "he-IL"),
            CancellationToken.None);
        Assert.True(result.Bytes.Length > 100);
        Assert.False(PdfByteText.Contains(result.Bytes, "Private Owner Secret"));
        Assert.False(PdfByteText.Contains(result.Bytes, "SubParcel"));
    }

    [Fact]
    public void Report_types_parse_without_magic_strings_in_callers()
    {
        Assert.Equal(ReportType.SpecificUnitDueDiligence, ReportTypes.ParseOrDefault(null));
        Assert.Equal(ReportType.SpecificUnitDueDiligence, ReportTypes.ParseOrDefault(""));
        Assert.Equal(ReportType.Discovery, ReportTypes.ParseOrDefault("Discovery"));
        Assert.Throws<ArgumentException>(() => ReportTypes.ParseOrDefault("Other"));
    }

    [Fact]
    public void Diagnostic_plans_are_classified_from_source_station_and_name()
    {
        Assert.True(PlanningCustomerPresentation.IsDiagnostic("בדיקת בלוק העדפות הצגת מפת רקע", "אחר"));
        Assert.Equal("diagnostic", PlanningCustomerPresentation.GroupId("999-0000001", "הצגת מפת רקע", "אחר"));
        Assert.False(PlanningCustomerPresentation.IncludeInCustomerReport("diagnostic"));
        Assert.True(PlanningCustomerPresentation.IncludeInCustomerReport("local"));
        Assert.True(PlanningCustomerPresentation.IncludeInCustomerReport("national"));
    }

    [Fact]
    public void Active_planning_customer_item_identifies_source_backed_plan_and_station()
    {
        using var json = Json(BuildDiscovery(planCount: 9));
        var item = Section(json, "itemsRequiringReview").GetProperty("customerItems")[0];
        Assert.Equal("ActivePlanningProcedureFound", item.GetProperty("code").GetString());
        Assert.Contains("605-0999991", item.GetProperty("customerLabel").GetString(), StringComparison.Ordinal);
        Assert.Contains("הפקדה", item.GetProperty("customerExplanation").GetString(), StringComparison.Ordinal);
        Assert.Contains("אינה קובעת תחולה סטטוטורית על החלקה", item.GetProperty("customerExplanation").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Discovery_summary_does_not_duplicate_findings_and_keeps_due_diligence_boundary()
    {
        using var json = Json(BuildDiscovery(planCount: 9));
        var bullets = Section(json, "summary").GetProperty("bullets").EnumerateArray()
            .Select(x => x.GetString() ?? "")
            .ToArray();
        Assert.Contains(CustomerReportCopy.DiscoveryDueDiligenceBoundary, bullets);
        Assert.DoesNotContain(bullets, bullet => bullet.Contains("יש ", StringComparison.Ordinal) && bullet.Contains("נושאים", StringComparison.Ordinal));
        Assert.DoesNotContain(bullets, bullet => bullet.Contains("סומנו", StringComparison.Ordinal) || bullet.Contains("סומן נושא", StringComparison.Ordinal));
        Assert.Equal(JsonValueKind.Null, Section(json, "itemsRequiringReview").GetProperty("noClearanceWording").ValueKind);
        Assert.Contains("החלקה", Section(json, "planning").GetProperty("customerSummary").GetProperty("spatialDisclaimer").GetString());
        Assert.DoesNotContain("היחידה", Section(json, "planning").GetProperty("customerSummary").GetProperty("spatialDisclaimer").GetString());
    }

    private static ReportSnapshot BuildDiscovery(bool includePrivateTabu = false, int planCount = 3)
    {
        var input = DiscoveryInput(includePrivateTabu, planCount);
        return new ReportSnapshotBuilder().Build(input);
    }

    private static ReportBuildInput SpecificUnitInput()
    {
        var caseId = Guid.NewGuid();
        var evidenceId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var source = LandRegistrySource(caseId, now);
        var evidence = LandRegistryEvidence(caseId, source, evidenceId, now);
        var ownership = Fact.Official(
            caseId,
            FactType.RegisteredOwnership,
            FactPayloadSerializer.Serialize(new RegisteredOwnershipPayload("ישראל ישראלי", OwnershipShare.Create(1, 1), "דירה")),
            evidenceId,
            now);
        var seller = new CaseParty
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            Role = PartyRole.Seller,
            Kind = PartyKind.Person,
            DisplayName = "ישראל ישראלי"
        };
        return new ReportBuildInput(
            Guid.NewGuid(),
            caseId,
            now,
            PropertyAddress.Create("תל אביב-יפו", "שדרות בן גוריון", "10"),
            seller,
            [ownership],
            FindingRuleSet.Evaluate(new AnalysisContext(caseId, seller, [ownership], now)),
            [evidence]);
    }

    private static ReportBuildInput DiscoveryInput(bool includePrivateTabu, int planCount)
    {
        var now = DateTimeOffset.UtcNow;
        var context = DiscoveryContext(includeOwnership: includePrivateTabu, planCount: planCount);
        var parcel = context.Entities.Single(e => e.Kind == SpatialEntityKind.Parcel);
        var facts = includePrivateTabu
            ? context.Facts
            : DiscoveryProjection.PublicFacts(context.Facts);
        var evidence = includePrivateTabu
            ? DiscoveryEvidence(context, includePrivateTabu)
            : DiscoveryProjection.PublicEvidence(DiscoveryEvidence(context, includePrivateTabu));
        return new ReportBuildInput(
            Guid.NewGuid(),
            context.PropertyCaseId,
            now,
            PropertyAddress.Create("באר שבע", "רחבת רד\"ק", "16"),
            Seller: null,
            facts,
            FindingRuleSet.EvaluateDiscovery(context),
            evidence,
            context.RelevanceRelations,
            context.Entities,
            Runs: context.Runs)
        {
            ReportType = ReportType.Discovery,
            ResolvedParcel = parcel
        };
    }

    private static AnalysisContext DiscoveryContext(bool includeOwnership, int planCount = 3)
    {
        var caseId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var parcel = new SpatialEntity { Id = Guid.NewGuid(), Kind = SpatialEntityKind.Parcel, NaturalKey = "38103/20", CreatedAt = now };
        var soi = PublicEvidence(caseId, SourceKind.SurveyOfIsrael, "Survey of Israel Parcels_ITM", "SoiParcelsItmParser", now);
        var geometry = Fact.Shared(
            parcel.Id,
            FactType.ParcelGeometry,
            FactOrigin.OfficialRecord,
            VerificationStatus.AssertedFromOfficialRecord,
            FactPayloadSerializer.Serialize(new ParcelGeometryPayload(2039, "hash", "disclaimer")),
            soi.Id,
            now);
        var facts = new List<Fact> { geometry };
        var evidence = new List<EvidenceRecord> { soi };
        var entities = new List<SpatialEntity> { parcel };
        var relations = new List<SpatialEntityRelation>();
        var plans = Plans(planCount);
        foreach (var plan in plans)
        {
            entities.Add(plan.Entity);
            facts.Add(plan.Identity);
            facts.Add(plan.Status);
            evidence.Add(plan.Evidence);
            relations.Add(Rel(parcel.Id, plan.Entity.Id, plan.Evidence.Id));
        }

        if (includeOwnership)
        {
            var tabu = LandRegistryEvidence(caseId, LandRegistrySource(caseId, now), Guid.NewGuid(), now);
            evidence.Add(tabu);
            facts.Add(Fact.Official(
                caseId,
                FactType.RegisteredOwnership,
                FactPayloadSerializer.Serialize(new RegisteredOwnershipPayload("Private Owner Secret", OwnershipShare.Create(1, 1), "דירה")),
                tabu.Id,
                now));
            facts.Add(Fact.Official(
                caseId,
                FactType.ParcelIdentity,
                FactPayloadSerializer.Serialize(new ParcelIdentityPayload("38103", "20", "8")),
                tabu.Id,
                now));
            facts.Add(Fact.Official(
                caseId,
                FactType.RegisteredEncumbrance,
                FactPayloadSerializer.Serialize(new RegisteredEncumbrancePayload(EncumbranceKind.Mortgage, 1, null, null)),
                tabu.Id,
                now));
        }

        var run = new CollectionRun
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            Kind = CollectionKind.Planning,
            State = CollectionState.MatchFound,
            RetrievedAt = now,
            SourceName = "Planning Administration XPLAN layer 1",
            MatchCount = planCount
        };
        return new AnalysisContext(caseId, null, facts, now, relations, entities, CollectionRuns: [run]);
    }

    private static IReadOnlyList<EvidenceRecord> DiscoveryEvidence(AnalysisContext context, bool includePrivateTabu)
    {
        var soi = context.Facts.First(f => f.Type == FactType.ParcelGeometry).EvidenceIds.First();
        return includePrivateTabu
            ? context.Facts.SelectMany(f => f.EvidenceIds).Distinct().Select(id =>
                id == soi
                    ? PublicEvidence(context.PropertyCaseId, SourceKind.SurveyOfIsrael, "Survey of Israel", "SoiParcelsItmParser", context.EvaluatedAt, id)
                    : EvidenceFor(context, id)).ToArray()
            : context.Facts.Where(DiscoveryProjection.IsPublicFact).SelectMany(f => f.EvidenceIds).Distinct()
                .Select(id => EvidenceFor(context, id)).ToArray();
    }

    private static EvidenceRecord EvidenceFor(AnalysisContext context, Guid id)
    {
        var ownership = context.Facts.FirstOrDefault(f => f.Type == FactType.RegisteredOwnership && f.EvidenceIds.Contains(id));
        if (ownership is not null)
        {
            return LandRegistryEvidence(context.PropertyCaseId, LandRegistrySource(context.PropertyCaseId, context.EvaluatedAt), id, context.EvaluatedAt);
        }

        var geometry = context.Facts.FirstOrDefault(f => f.Type == FactType.ParcelGeometry && f.EvidenceIds.Contains(id));
        if (geometry is not null)
        {
            return PublicEvidence(context.PropertyCaseId, SourceKind.SurveyOfIsrael, "Survey of Israel Parcels_ITM", "SoiParcelsItmParser", context.EvaluatedAt, id);
        }

        return PublicEvidence(context.PropertyCaseId, SourceKind.PlanningAdministration, "Planning Administration XPLAN layer 1", "XplanLayer1Parser", context.EvaluatedAt, id);
    }

    private static IReadOnlyList<(SpatialEntity Entity, Fact Identity, Fact Status, EvidenceRecord Evidence)> Plans(int count)
    {
        var specs = new (string Number, string Name, string Station)[]
        {
            ("605-0145763", "תכנית מתאר מקומית באר שבע", "אישור"),
            ("27/117/03/5", "תכנית מפורטת מקומית", "אישור"),
            ("605-1450758", "תכנית מקומית נוספת", "אישור"),
            ("תמא/38", "חיזוק מבנים מפני רעידות אדמה", "אישור"),
            ("תמא/ 15/ ג", "שדה תעופה משלים", "עריכת תכנית תמ\"א"),
            ("605-1059401", "תכנית התחדשות מגרשית באר שבע", "אישור"),
            ("101-0959734", "בדיקת בלוק העדפות הצגת מפת רקע", "אחר"),
            ("605-0999991", "תכנית מקומית בהפקדה", "הפקדה להתנגדויות/השגות"),
            ("605-0888882", "תכנית מקומית מאושרת", "אישור")
        };
        return specs.Take(count).Select(spec => Plan(spec.Number, spec.Name, spec.Station)).ToArray();
    }

    private static (SpatialEntity Entity, Fact Identity, Fact Status, EvidenceRecord Evidence) Plan(string number, string name, string station)
    {
        var entity = new SpatialEntity { Id = Guid.NewGuid(), Kind = SpatialEntityKind.Plan, NaturalKey = "xplan:" + number, CreatedAt = DateTimeOffset.UtcNow };
        var evidence = PublicEvidence(null, SourceKind.PlanningAdministration, "Planning Administration XPLAN layer 1", "XplanLayer1Parser", DateTimeOffset.UtcNow);
        var identity = Fact.Shared(
            entity.Id,
            FactType.PlanIdentity,
            FactOrigin.OfficialRecord,
            VerificationStatus.AssertedFromOfficialRecord,
            FactPayloadSerializer.Serialize(new PlanIdentityPayload(number, number, name, null)),
            evidence.Id,
            DateTimeOffset.UtcNow);
        var status = Fact.Shared(
            entity.Id,
            FactType.PlanStatus,
            FactOrigin.OfficialRecord,
            VerificationStatus.AssertedFromOfficialRecord,
            FactPayloadSerializer.Serialize(new PlanStatusPayload(station, "Unknown", null, null)),
            evidence.Id,
            DateTimeOffset.UtcNow);
        return (entity, identity, status, evidence);
    }

    private static SpatialEntityRelation Rel(Guid from, Guid to, Guid evidenceId) =>
        new()
        {
            Id = Guid.NewGuid(),
            FromEntityId = from,
            ToEntityId = to,
            RelationType = SpatialRelationType.Intersects,
            Method = SpatialRelationMethod.SpatialPredicate,
            SpatialPredicate = SpatialPredicates.StIntersects,
            EvidenceId = evidenceId,
            AssertedAt = DateTimeOffset.UtcNow
        };

    private static SourceRecord LandRegistrySource(Guid caseId, DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            Kind = SourceKind.LandRegistry,
            Channel = SourceChannel.UserProvided,
            AuthorityClass = AuthorityClass.OfficialRegistry,
            Name = "Israel land registry extract",
            Locator = new SourceLocator("land-registry-extract:test"),
            RetrievedAt = now
        };

    private static EvidenceRecord LandRegistryEvidence(Guid caseId, SourceRecord source, Guid evidenceId, DateTimeOffset now) =>
        new()
        {
            Id = evidenceId,
            PropertyCaseId = caseId,
            SourceId = source.Id,
            ContentType = EvidenceContentType.Pdf,
            ContentHash = ContentHash.Sha256("tabu"),
            RawPayloadJson = "{}",
            ParserId = ReportCoverageComposer.OfficialTabuPdfParserId,
            ParserVersion = "1.0",
            RetrievedAt = now,
            Source = source
        };

    private static EvidenceRecord PublicEvidence(
        Guid? caseId,
        SourceKind kind,
        string name,
        string parserId,
        DateTimeOffset now,
        Guid? id = null)
    {
        var source = new SourceRecord
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            Kind = kind,
            Channel = SourceChannel.OfficialApi,
            AuthorityClass = AuthorityClass.Government,
            Name = name,
            Locator = new SourceLocator(parserId),
            RetrievedAt = now
        };
        return new EvidenceRecord
        {
            Id = id ?? Guid.NewGuid(),
            PropertyCaseId = caseId,
            SourceId = source.Id,
            ContentType = EvidenceContentType.Json,
            ContentHash = ContentHash.Sha256(parserId + (id ?? Guid.NewGuid())),
            RawPayloadJson = "{}",
            ParserId = parserId,
            ParserVersion = "1.0",
            RetrievedAt = now,
            Source = source
        };
    }

    private static JsonDocument Json(ReportSnapshot snapshot) =>
        JsonDocument.Parse(JsonSerializer.Serialize(snapshot, GenerateReport.SnapshotOptions));

    private static JsonElement Section(JsonDocument json, string id) =>
        json.RootElement.GetProperty("sections").EnumerateArray().First(s => s.GetProperty("id").GetString() == id);

    private static string Flatten(ReportPdfDocument document) =>
        string.Join('\n', document.Sections.SelectMany(s => s.Blocks.Select(b => $"{b.Title}\n{b.Text}\n{string.Join(' ', b.Table?.SelectMany(r => r) ?? [])}")));

    private static string FlattenSection(ReportPdfDocument document, string id) =>
        string.Join('\n', document.Sections.Single(s => s.Id == id).Blocks.Select(b => $"{b.Title}\n{b.Text}\n{string.Join(' ', b.Table?.SelectMany(r => r) ?? [])}"));
}
