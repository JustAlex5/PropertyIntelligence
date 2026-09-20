using System.Text.Json;
using PropertyIntelligence.Domain.Branding;

namespace PropertyIntelligence.Application.Reports;

public sealed record ReportPdfDocument(
    ReportPdfCover Cover,
    ReportPdfExecutive Executive,
    IReadOnlyList<ReportPdfRenderedSection> Sections,
    ReportPdfDisclaimer Disclaimer);

public sealed record ReportPdfCover(
    string Title,
    string PreparedBy,
    string? Address,
    string? Phone,
    string? Email,
    string? Website,
    string? FooterText,
    string? ProfessionalRegistrationText,
    string? LogoContentType,
    byte[]? LogoBytes,
    Guid ReportId,
    Guid PropertyCaseId,
    DateTimeOffset GeneratedAt,
    string SchemaVersion,
    string RuleSetVersion,
    string Locale,
    bool CustomerFacing = false,
    string? CadastralLine = null,
    string? PropertyAddressLine = null,
    string? CoverDateLine = null,
    string? AddressStreet = null,
    string? AddressHouseNumber = null,
    string? AddressCity = null);

public sealed record ReportPdfExecutive(
    int ReviewRequiredCount,
    IReadOnlyList<string> ReviewCodes,
    IReadOnlyList<string> PresentSectionIds,
    IReadOnlyList<ReportPdfCoverageLine> Coverage,
    int ClaimCount,
    IReadOnlyDictionary<string, int> ClaimStatusCounts);

public sealed record ReportPdfCoverageLine(string Source, string State, string? Note);

public sealed record ReportPdfRenderedSection(
    string Id,
    string Heading,
    IReadOnlyList<ReportPdfBlock> Blocks);

public sealed record ReportPdfBlock(
    string Kind,
    string? Title,
    string Text,
    IReadOnlyList<IReadOnlyList<string>>? Table = null);

public sealed record ReportPdfDisclaimer(string Code, string Text);

public static class ReportPdfDocumentBuilder
{
    public const string DefaultLocale = "he-IL";

    public static ReportPdfDocument Build(
        string snapshotJson,
        OrganizationBrandingRevision? branding,
        SystemCoverPresentation? systemCover,
        byte[]? logoBytes,
        string? logoContentType,
        string locale = DefaultLocale)
    {
        using var document = JsonDocument.Parse(snapshotJson);
        var root = document.RootElement;
        var sections = root.GetProperty("sections").EnumerateArray().ToArray();
        var byId = sections.ToDictionary(
            s => s.GetProperty("id").GetString() ?? "",
            s => s,
            StringComparer.Ordinal);

        var disclaimer = root.GetProperty("disclaimer");
        var disclaimerCode = disclaimer.GetProperty("code").GetString() ?? "NotALegalOpinion";
        var disclaimerText = disclaimer.GetProperty("text").GetString()
            ?? "This report identifies matters for professional review. It does not state that a transaction is legally valid or invalid, and it is not a substitute for legal advice.";

        var schema = root.TryGetProperty("schemaVersion", out var schemaEl) ? schemaEl.GetString() ?? "" : "";
        if (schema is "1.3" or "1.4" or "1.5")
        {
            return CustomerReportPdfBuilder.Build(root, branding, systemCover, logoBytes, logoContentType, locale, disclaimerCode, disclaimerText);
        }

        var preparedBy = branding?.DisplayName ?? systemCover?.DisplayName ?? "Property Intelligence";
        var cover = new ReportPdfCover(
            Title: Copy.CoverTitle(locale),
            PreparedBy: preparedBy,
            Address: branding?.Address,
            Phone: branding?.Phone,
            Email: branding?.Email,
            Website: branding?.Website,
            FooterText: branding?.FooterText,
            ProfessionalRegistrationText: branding?.ProfessionalRegistrationText,
            LogoContentType: logoContentType,
            LogoBytes: logoBytes,
            ReportId: root.GetProperty("id").GetGuid(),
            PropertyCaseId: root.GetProperty("propertyCaseId").GetGuid(),
            GeneratedAt: root.GetProperty("generatedAt").GetDateTimeOffset(),
            SchemaVersion: root.GetProperty("schemaVersion").GetString() ?? "",
            RuleSetVersion: root.GetProperty("ruleSetVersion").GetString() ?? "",
            Locale: locale);

        var rendered = new List<ReportPdfRenderedSection>();
        rendered.Add(BuildPropertyIdentification(byId["propertyIdentification"], locale));
        rendered.Add(BuildOwnership(byId["ownership"], locale));
        rendered.Add(BuildEncumbrances(byId["encumbrances"], locale));

        if (byId.TryGetValue("planning", out var planning))
        {
            rendered.Add(BuildPlanning(planning, locale));
        }

        if (byId.TryGetValue("urbanRenewalAndPermits", out var urban))
        {
            rendered.Add(BuildUrbanRenewal(urban, locale));
            rendered.Add(BuildPermits(urban, locale));
            if (TryBuildClaims(urban, locale, out var claims))
            {
                rendered.Add(claims);
            }
        }

        rendered.Add(BuildReviewItems(byId["itemsRequiringReview"], byId.GetValueOrDefault("urbanRenewalAndPermits"), locale));
        rendered.Add(BuildEvidence(byId["sourcesAndEvidence"], locale));
        rendered.Add(BuildLimitations(byId, locale));

        var executive = BuildExecutive(byId, rendered, locale);
        return new ReportPdfDocument(
            cover,
            executive,
            rendered,
            new ReportPdfDisclaimer(disclaimerCode, disclaimerText));
    }

    public static ReportPdfExecutive BuildExecutive(
        IReadOnlyDictionary<string, JsonElement> byId,
        IReadOnlyList<ReportPdfRenderedSection> rendered,
        string locale)
    {
        var review = CollectReviewCodes(byId);
        var coverage = new List<ReportPdfCoverageLine>();
        if (byId.ContainsKey("planning"))
        {
            coverage.Add(new ReportPdfCoverageLine(Copy.PlanningHeading(locale), "Present", null));
        }

        JsonElement urban = default;
        if (byId.TryGetValue("urbanRenewalAndPermits", out urban)
            && urban.TryGetProperty("sourceCoverage", out var sourceCoverage))
        {
            coverage.Add(CoverageLine(sourceCoverage, "declaredComplexes", Copy.UrbanRenewalHeading(locale)));
            coverage.Add(CoverageLine(sourceCoverage, "permits", Copy.PermitsHeading(locale)));
        }

        var claimCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var claimCount = 0;
        if (urban.ValueKind == JsonValueKind.Object
            && urban.TryGetProperty("claimsChecked", out var claims)
            && claims.ValueKind == JsonValueKind.Array)
        {
            foreach (var claim in claims.EnumerateArray())
            {
                claimCount++;
                var status = claim.TryGetProperty("status", out var s) ? s.GetString() ?? "Unknown" : "Unknown";
                claimCounts[status] = claimCounts.GetValueOrDefault(status) + 1;
            }
        }

        return new ReportPdfExecutive(
            review.Count,
            review,
            rendered.Select(s => s.Id).ToArray(),
            coverage,
            claimCount,
            claimCounts);
    }

    private static ReportPdfCoverageLine CoverageLine(JsonElement sourceCoverage, string name, string label)
    {
        if (!sourceCoverage.TryGetProperty(name, out var node))
        {
            return new ReportPdfCoverageLine(label, "Unknown", null);
        }

        var state = node.TryGetProperty("state", out var st) ? st.GetString() ?? "Unknown" : "Unknown";
        var note = node.TryGetProperty("note", out var n) ? n.GetString() : null;
        return new ReportPdfCoverageLine(label, state, note);
    }

    private static IReadOnlyList<string> CollectReviewCodes(IReadOnlyDictionary<string, JsonElement> byId)
    {
        var codes = new List<string>();
        AddReviewCodes(byId.GetValueOrDefault("itemsRequiringReview"), codes);
        if (byId.TryGetValue("urbanRenewalAndPermits", out var urban))
        {
            AddReviewCodes(urban.TryGetProperty("reviewItems", out var items) ? items : default, codes);
        }

        return codes.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static void AddReviewCodes(JsonElement container, List<string> codes)
    {
        JsonElement items = container;
        if (container.ValueKind == JsonValueKind.Object && container.TryGetProperty("items", out var nested))
        {
            items = nested;
        }

        if (items.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in items.EnumerateArray())
        {
            if (item.TryGetProperty("code", out var code))
            {
                var value = code.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    codes.Add(value);
                }
            }
        }
    }

    private static ReportPdfRenderedSection BuildPropertyIdentification(JsonElement section, string locale)
    {
        var blocks = new List<ReportPdfBlock>();
        if (section.TryGetProperty("intakeAddress", out var address))
        {
            var city = Str(address, "city");
            var street = Str(address, "street");
            var house = Str(address, "houseNumber");
            var country = Str(address, "country");
            blocks.Add(new ReportPdfBlock("text", Copy.AddressLabel(locale), $"{street} {house}, {city}".Trim(' ', ',') + (string.IsNullOrWhiteSpace(country) ? "" : $", {country}")));
        }

        if (section.TryGetProperty("parcel", out var parcel) && parcel.ValueKind == JsonValueKind.Object)
        {
            blocks.Add(new ReportPdfBlock(
                "table",
                Copy.CadastralLabel(locale),
                "",
                [
                    [Copy.BlockLabel(locale), Str(parcel, "block")],
                    [Copy.ParcelLabel(locale), Str(parcel, "parcel")],
                    [Copy.SubParcelLabel(locale), Str(parcel, "subParcel")],
                    ["Evidence", Str(parcel, "evidenceId")]
                ]));
        }
        else
        {
            blocks.Add(new ReportPdfBlock("note", null, Copy.NotInSnapshot(locale, Copy.CadastralLabel(locale))));
        }

        if (section.TryGetProperty("description", out var description) && description.ValueKind == JsonValueKind.Object)
        {
            blocks.Add(new ReportPdfBlock("text", Copy.DescriptionLabel(locale), Str(description, "text")));
        }

        return new ReportPdfRenderedSection("propertyIdentification", Copy.PropertyHeading(locale), blocks);
    }

    private static ReportPdfRenderedSection BuildOwnership(JsonElement section, string locale)
    {
        var blocks = new List<ReportPdfBlock>();
        if (section.TryGetProperty("registered", out var registered) && registered.ValueKind == JsonValueKind.Object)
        {
            var share = registered.TryGetProperty("share", out var sh) && sh.ValueKind == JsonValueKind.Object
                ? $"{sh.GetProperty("numerator").GetInt32()}/{sh.GetProperty("denominator").GetInt32()}"
                : "";
            blocks.Add(new ReportPdfBlock("text", Copy.RegisteredOwnerLabel(locale), $"{Str(registered, "ownerDisplayName")} {share}".Trim()));
            blocks.Add(new ReportPdfBlock("text", "Evidence", Str(registered, "evidenceId")));
        }
        else
        {
            blocks.Add(new ReportPdfBlock("note", null, Copy.NotInSnapshot(locale, Copy.RegisteredOwnerLabel(locale))));
        }

        if (section.TryGetProperty("seller", out var seller))
        {
            blocks.Add(new ReportPdfBlock("text", Copy.SellerLabel(locale), Str(seller, "name")));
        }

        if (section.TryGetProperty("findings", out var findings) && findings.ValueKind == JsonValueKind.Array)
        {
            foreach (var finding in findings.EnumerateArray())
            {
                blocks.Add(new ReportPdfBlock("text", Copy.FindingLabel(locale), $"{Str(finding, "code")} ({Str(finding, "severity")})"));
            }
        }

        return new ReportPdfRenderedSection("ownership", Copy.OwnershipHeading(locale), blocks);
    }

    private static ReportPdfRenderedSection BuildEncumbrances(JsonElement section, string locale)
    {
        var blocks = new List<ReportPdfBlock>();
        var rows = new List<IReadOnlyList<string>>();
        if (section.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                var codes = item.TryGetProperty("findingCodes", out var fc) && fc.ValueKind == JsonValueKind.Array
                    ? string.Join(", ", fc.EnumerateArray().Select(x => x.GetString()))
                    : "";
                rows.Add([Str(item, "kind"), Str(item, "rank"), Str(item, "legalBasis"), codes, Str(item, "evidenceId")]);
            }
        }

        if (rows.Count > 0)
        {
            blocks.Add(new ReportPdfBlock(
                "table",
                Copy.EncumbrancesHeading(locale),
                "",
                [
                    [Copy.KindLabel(locale), Copy.RankLabel(locale), Copy.LegalBasisLabel(locale), Copy.FindingLabel(locale), "Evidence"],
                    ..rows
                ]));
        }

        if (section.TryGetProperty("absentInThisExtract", out var absent) && absent.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in absent.EnumerateArray())
            {
                blocks.Add(new ReportPdfBlock("note", null, Copy.AbsentInExtract(locale, Str(item, "kind"))));
            }
        }

        return new ReportPdfRenderedSection("encumbrances", Copy.EncumbrancesHeading(locale), blocks);
    }

    private static ReportPdfRenderedSection BuildPlanning(JsonElement section, string locale)
    {
        var blocks = new List<ReportPdfBlock>();
        if (section.TryGetProperty("coverageNote", out var coverage))
        {
            blocks.Add(new ReportPdfBlock("note", Str(coverage, "code"), Str(coverage, "text")));
        }

        if (section.TryGetProperty("applicabilityNote", out var applicability))
        {
            blocks.Add(new ReportPdfBlock("limitation", Str(applicability, "code"), Str(applicability, "text")));
        }

        if (section.TryGetProperty("plans", out var plans) && plans.ValueKind == JsonValueKind.Array)
        {
            foreach (var plan in plans.EnumerateArray())
            {
                var relationship = Str(plan, "spatialRelationship");
                var applicabilityValue = Str(plan, "statutoryApplicability");
                blocks.Add(new ReportPdfBlock(
                    "text",
                    First(Str(plan, "planNumber"), Str(plan, "mpId")),
                    Copy.PlanLine(locale, Str(plan, "planName"), relationship, applicabilityValue, Str(plan, "evidenceId"))));
            }
        }

        return new ReportPdfRenderedSection("planning", Copy.PlanningHeading(locale), blocks);
    }

    private static ReportPdfRenderedSection BuildUrbanRenewal(JsonElement section, string locale)
    {
        var blocks = new List<ReportPdfBlock>();
        if (section.TryGetProperty("applicabilityNote", out var applicability))
        {
            blocks.Add(new ReportPdfBlock("limitation", Str(applicability, "code"), Str(applicability, "text")));
        }

        if (section.TryGetProperty("sourceCoverage", out var coverage)
            && coverage.TryGetProperty("declaredComplexes", out var declared))
        {
            blocks.Add(new ReportPdfBlock("text", Copy.CollectionStateLabel(locale), Str(declared, "state")));
        }

        if (section.TryGetProperty("declaredComplexes", out var complexes) && complexes.ValueKind == JsonValueKind.Array)
        {
            foreach (var complex in complexes.EnumerateArray())
            {
                blocks.Add(new ReportPdfBlock(
                    "text",
                    First(Str(complex, "name"), Str(complex, "mithamId")),
                    Copy.ComplexLine(
                        locale,
                        Str(complex, "spatialRelationship"),
                        Str(complex, "participation"),
                        Str(complex, "statutoryApplicability"),
                        Str(complex, "evidenceId"))));
            }
        }

        return new ReportPdfRenderedSection("urbanRenewal", Copy.UrbanRenewalHeading(locale), blocks);
    }

    private static ReportPdfRenderedSection BuildPermits(JsonElement section, string locale)
    {
        var blocks = new List<ReportPdfBlock>();
        if (!section.TryGetProperty("permits", out var permits))
        {
            return new ReportPdfRenderedSection("permits", Copy.PermitsHeading(locale), blocks);
        }

        var state = Str(permits, "collectionState");
        blocks.Add(new ReportPdfBlock("text", Copy.CollectionStateLabel(locale), state));

        if (string.Equals(state, "CollectedNoMatch", StringComparison.Ordinal)
            && permits.TryGetProperty("noneFoundWording", out var noneFound)
            && noneFound.ValueKind == JsonValueKind.String)
        {
            blocks.Add(new ReportPdfBlock("wording", "CollectedNoMatch", noneFound.GetString() ?? ""));
        }
        else if (string.Equals(state, "Failed", StringComparison.Ordinal)
            && permits.TryGetProperty("failedWording", out var failed)
            && failed.ValueKind == JsonValueKind.String)
        {
            blocks.Add(new ReportPdfBlock("wording", "Failed", failed.GetString() ?? ""));
        }

        AddPermitItems(permits, "applications", blocks, locale);
        AddPermitItems(permits, "issued", blocks, locale);
        return new ReportPdfRenderedSection("permits", Copy.PermitsHeading(locale), blocks);
    }

    private static void AddPermitItems(JsonElement permits, string name, List<ReportPdfBlock> blocks, string locale)
    {
        if (!permits.TryGetProperty(name, out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in items.EnumerateArray())
        {
            blocks.Add(new ReportPdfBlock(
                "text",
                First(Str(item, "permissionNum"), Str(item, "requestNum")),
                Copy.PermitLine(locale, Str(item, "kind"), Str(item, "spatialRelationship"), Str(item, "appliesToSubParcel"), Str(item, "evidenceId"))));
        }
    }

    private static bool TryBuildClaims(JsonElement section, string locale, out ReportPdfRenderedSection claimsSection)
    {
        claimsSection = new ReportPdfRenderedSection("claims", Copy.ClaimsHeading(locale), []);
        if (!section.TryGetProperty("claimsChecked", out var claims) || claims.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var items = claims.EnumerateArray().ToArray();
        if (items.Length == 0)
        {
            return false;
        }

        var blocks = new List<ReportPdfBlock>();
        foreach (var claim in items)
        {
            var status = Str(claim, "status");
            blocks.Add(new ReportPdfBlock(
                "text",
                $"{Str(claim, "claimType")} — {status}",
                Copy.ClaimLine(locale, Str(claim, "statement"), status, Str(claim, "ruleId"), Str(claim, "why"))));
        }

        claimsSection = new ReportPdfRenderedSection("claims", Copy.ClaimsHeading(locale), blocks);
        return true;
    }

    private static ReportPdfRenderedSection BuildReviewItems(JsonElement review, JsonElement urban, string locale)
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        var blocks = new List<ReportPdfBlock>();
        AddReviewBlocks(review.TryGetProperty("items", out var items) ? items : default, codes, blocks);
        if (urban.ValueKind == JsonValueKind.Object && urban.TryGetProperty("reviewItems", out var urbanItems))
        {
            AddReviewBlocks(urbanItems, codes, blocks);
        }

        if (blocks.Count == 0)
        {
            blocks.Add(new ReportPdfBlock("note", null, Copy.NoReviewItems(locale)));
        }

        return new ReportPdfRenderedSection("itemsRequiringReview", Copy.ReviewHeading(locale), blocks);
    }

    private static void AddReviewBlocks(JsonElement items, HashSet<string> seen, List<ReportPdfBlock> blocks)
    {
        if (items.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in items.EnumerateArray())
        {
            var code = Str(item, "code");
            var rule = Str(item, "ruleId");
            var key = $"{code}|{rule}";
            if (!seen.Add(key))
            {
                continue;
            }

            var explanation = item.TryGetProperty("explanation", out var exp) && exp.ValueKind == JsonValueKind.Object
                ? Str(exp, "code")
                : "";
            blocks.Add(new ReportPdfBlock("text", code, $"{rule} {explanation}".Trim()));
        }
    }

    private static ReportPdfRenderedSection BuildEvidence(JsonElement section, string locale)
    {
        var rows = new List<IReadOnlyList<string>>();
        rows.Add(["Evidence", Copy.SourceLabel(locale), "Kind", "Channel", "Authority", "Locator", "Hash"]);
        if (section.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                rows.Add([
                    Str(item, "evidenceId"),
                    Str(item, "sourceName"),
                    Str(item, "kind"),
                    Str(item, "channel"),
                    Str(item, "authorityClass"),
                    Str(item, "locator"),
                    Str(item, "contentHash")
                ]);
            }
        }

        return new ReportPdfRenderedSection(
            "sourcesAndEvidence",
            Copy.EvidenceHeading(locale),
            [new ReportPdfBlock("table", null, "", rows)]);
    }

    private static ReportPdfRenderedSection BuildLimitations(IReadOnlyDictionary<string, JsonElement> byId, string locale)
    {
        var blocks = new List<ReportPdfBlock>();
        if (byId.TryGetValue("planning", out var planning))
        {
            if (planning.TryGetProperty("coverageNote", out var coverage))
            {
                blocks.Add(new ReportPdfBlock("limitation", Str(coverage, "code"), Str(coverage, "text")));
            }

            if (planning.TryGetProperty("applicabilityNote", out var applicability))
            {
                blocks.Add(new ReportPdfBlock("limitation", Str(applicability, "code"), Str(applicability, "text")));
            }
        }

        if (byId.TryGetValue("urbanRenewalAndPermits", out var urban))
        {
            if (urban.TryGetProperty("applicabilityNote", out var applicability))
            {
                blocks.Add(new ReportPdfBlock("limitation", Str(applicability, "code"), Str(applicability, "text")));
            }

            if (urban.TryGetProperty("sourceCoverage", out var coverage))
            {
                foreach (var name in new[] { "declaredComplexes", "permits" })
                {
                    if (!coverage.TryGetProperty(name, out var node))
                    {
                        continue;
                    }

                    var state = Str(node, "state");
                    var note = node.TryGetProperty("note", out var n) ? n.GetString() : null;
                    blocks.Add(new ReportPdfBlock("text", $"{name}: {state}", string.IsNullOrWhiteSpace(note) ? Copy.CoverageStateNote(locale, state) : note!));
                }
            }
        }

        if (blocks.Count == 0)
        {
            blocks.Add(new ReportPdfBlock("note", null, Copy.NoAdditionalCoverage(locale)));
        }

        return new ReportPdfRenderedSection("coverage", Copy.LimitationsHeading(locale), blocks);
    }

    private static string Str(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return "";
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.Number => value.ToString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => value.ToString()
        };
    }

    private static string First(params string[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";

    private static class Copy
    {
        public static string CoverTitle(string locale) => Hebrew(locale) ? "דוח בדיקת נכס מקצועי" : "Professional property review report";
        public static string PropertyHeading(string locale) => Hebrew(locale) ? "זיהוי הנכס" : "Property identification";
        public static string OwnershipHeading(string locale) => Hebrew(locale) ? "בעלות" : "Ownership";
        public static string EncumbrancesHeading(string locale) => Hebrew(locale) ? "שעבודים ורישומים" : "Encumbrances";
        public static string PlanningHeading(string locale) => Hebrew(locale) ? "תכנון" : "Planning";
        public static string UrbanRenewalHeading(string locale) => Hebrew(locale) ? "התחדשות עירונית" : "Urban renewal";
        public static string PermitsHeading(string locale) => Hebrew(locale) ? "היתרים" : "Permits";
        public static string ClaimsHeading(string locale) => Hebrew(locale) ? "בדיקת טענות" : "Claim verification";
        public static string ReviewHeading(string locale) => Hebrew(locale) ? "פריטים לבדיקה מקצועית" : "Items requiring professional review";
        public static string EvidenceHeading(string locale) => Hebrew(locale) ? "עקיבות ראיות ומקורות" : "Evidence and source traceability";
        public static string LimitationsHeading(string locale) => Hebrew(locale) ? "כיסוי ומגבלות" : "Coverage and limitations";
        public static string AddressLabel(string locale) => Hebrew(locale) ? "כתובת" : "Address";
        public static string CadastralLabel(string locale) => Hebrew(locale) ? "זהות קדסטרלית" : "Cadastral identity";
        public static string BlockLabel(string locale) => Hebrew(locale) ? "גוש" : "Block";
        public static string ParcelLabel(string locale) => Hebrew(locale) ? "חלקה" : "Parcel";
        public static string SubParcelLabel(string locale) => Hebrew(locale) ? "תת-חלקה" : "Sub-parcel";
        public static string DescriptionLabel(string locale) => Hebrew(locale) ? "תיאור" : "Description";
        public static string RegisteredOwnerLabel(string locale) => Hebrew(locale) ? "בעלים רשום" : "Registered owner";
        public static string SellerLabel(string locale) => Hebrew(locale) ? "מוכר" : "Seller";
        public static string FindingLabel(string locale) => Hebrew(locale) ? "ממצא" : "Finding";
        public static string KindLabel(string locale) => Hebrew(locale) ? "סוג" : "Kind";
        public static string RankLabel(string locale) => Hebrew(locale) ? "דרגה" : "Rank";
        public static string LegalBasisLabel(string locale) => Hebrew(locale) ? "בסיס משפטי" : "Legal basis";
        public static string CollectionStateLabel(string locale) => Hebrew(locale) ? "מצב איסוף" : "Collection state";
        public static string SourceLabel(string locale) => Hebrew(locale) ? "מקור" : "Source";

        public static string NotInSnapshot(string locale, string label) =>
            Hebrew(locale) ? $"{label} אינו מופיע בתצלום הזה." : $"{label} is not in this snapshot.";

        public static string AbsentInExtract(string locale, string kind) =>
            Hebrew(locale)
                ? $"{kind} לא הופיע בקטע הרישום שנאסף. זו היעדרות בהקשר הקטע בלבד, ולא קביעה שהנכס נקי משעבוד."
                : $"{kind} is absent in this extract. This is extract-scoped absence, not a determination that the property is clear of attachments.";

        public static string PlanLine(string locale, string name, string relationship, string applicability, string evidenceId)
        {
            var spatial = SpatialPhrase(locale, relationship);
            var limit = Hebrew(locale)
                ? "חפיפה מרחבית אינה קובעת תחולה סטטוטורית."
                : "Spatial overlap does not establish statutory applicability.";
            return $"{name} — {spatial}; statutoryApplicability={applicability}. {limit} Evidence {evidenceId}".Trim();
        }

        public static string ComplexLine(string locale, string relationship, string participation, string applicability, string evidenceId)
        {
            var spatial = SpatialPhrase(locale, relationship);
            var limit = Hebrew(locale)
                ? "חפיפה מרחבית אינה אומרת שהיחידה משתתפת בפרויקט או שהתכנית חלה."
                : "Spatial overlap does not mean the unit participates in the project or that the plan applies.";
            return $"{spatial}; participation={participation}; statutoryApplicability={applicability}. {limit} Evidence {evidenceId}".Trim();
        }

        public static string PermitLine(string locale, string kind, string relationship, string applies, string evidenceId)
        {
            var spatial = SpatialPhrase(locale, relationship);
            var limit = Hebrew(locale)
                ? "חפיפה מרחבית אינה מאשרת שההיתר חל על תת-החלקה."
                : "Spatial overlap does not mean the permit authorizes works in this sub-parcel.";
            return $"{kind} — {spatial}; appliesToSubParcel={applies}. {limit} Evidence {evidenceId}".Trim();
        }

        public static string ClaimLine(string locale, string statement, string status, string ruleId, string why)
        {
            var statusText = status switch
            {
                "UnableToVerify" => Hebrew(locale)
                    ? "UnableToVerify — לא ניתן לאמת מתוך הראיות שנאספו. זה אינו קובע שהטענה שקרית."
                    : "UnableToVerify — not verified from collected evidence. This does not mean the claim is false.",
                "NotSupportedByCollectedEvidence" => Hebrew(locale)
                    ? "NotSupportedByCollectedEvidence — לא נתמך בראיות שנאספו. זה אינו קובע שהטענה שקרית."
                    : "NotSupportedByCollectedEvidence — not supported by collected evidence. This does not mean the claim is false.",
                "PartiallySupported" => "PartiallySupported",
                _ => status
            };
            return $"{statement}\n{statusText}\n{ruleId} {why}".Trim();
        }

        public static string CoverageStateNote(string locale, string state) =>
            state switch
            {
                "CollectedNoMatch" => Hebrew(locale)
                    ? "CollectedNoMatch — לא נמצאה התאמה במקור שאוסף. זו היעדרות בהקשר המקור, לא קביעה שאין היתר או פרויקט."
                    : "CollectedNoMatch — no match in the collected source. This is source-scoped absence, not a determination that no permit or project exists.",
                "Failed" => Hebrew(locale)
                    ? "Failed — האיסוף נכשל. היעדרות אינה נקבעת."
                    : "Failed — collection failed. Absence is not determined.",
                "NotCollected" => Hebrew(locale) ? "NotCollected — לא נאסף." : "NotCollected — not collected.",
                "MatchFound" => Hebrew(locale) ? "MatchFound — נמצאה התאמה מרחבית." : "MatchFound — a spatial match was recorded.",
                _ => state
            };

        public static string NoReviewItems(string locale) =>
            Hebrew(locale) ? "אין פריטים מסומנים לבדיקה מקצועית בתצלום הזה." : "No items are marked for professional review in this snapshot.";

        public static string NoAdditionalCoverage(string locale) =>
            Hebrew(locale) ? "אין הערות כיסוי נוספות מעבר לקטעים שמופיעים." : "No additional coverage notes beyond the sections present.";

        public static string SpatialPhrase(string locale, string relationship)
        {
            if (string.Equals(relationship, "intersects", StringComparison.OrdinalIgnoreCase))
            {
                return Hebrew(locale)
                    ? "Intersects — חפיפה מרחבית של גאומטריות"
                    : "Intersects — geometries overlap spatially";
            }

            return relationship;
        }

        public static string ExecutiveIntro(string locale) =>
            Hebrew(locale)
                ? "סיכום סטטוס דטרמיניסטי מתוך תצלום הדוח. אין ציון, המלצת רכישה, או חוות דעת משפטית."
                : "Deterministic status from the report snapshot. No score, purchase recommendation, or legal opinion.";

        private static bool Hebrew(string locale) =>
            locale.StartsWith("he", StringComparison.OrdinalIgnoreCase);
    }

    public static string ExecutiveIntro(string locale) => Copy.ExecutiveIntro(locale);

    public static string ForbiddenUnqualifiedPermitAbsence => "There is no permit.";
    public static string ForbiddenPlanApplies => "the plan applies";
    public static string ForbiddenUnitParticipates => "the unit participates in the project";
    public static string ForbiddenClaimFalse => "the claim is false";
}
