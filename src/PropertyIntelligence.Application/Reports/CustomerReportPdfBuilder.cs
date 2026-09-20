using System.Text.Json;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Branding;
using PropertyIntelligence.Domain.Reports;

namespace PropertyIntelligence.Application.Reports;

internal static class CustomerReportPdfBuilder
{
    public static ReportPdfDocument Build(
        JsonElement root,
        OrganizationBrandingRevision? branding,
        SystemCoverPresentation? systemCover,
        byte[]? logoBytes,
        string? logoContentType,
        string locale,
        string disclaimerCode,
        string disclaimerText)
    {
        var sections = root.GetProperty("sections").EnumerateArray().ToArray();
        var byId = sections.ToDictionary(
            s => s.GetProperty("id").GetString() ?? "",
            s => s,
            StringComparer.Ordinal);

        var identification = byId.GetValueOrDefault("propertyIdentification");
        var addressLine = AddressLine(identification);
        var (street, houseNumber, city) = AddressParts(identification);
        var cadastralLine = CadastralLine(identification);
        var generatedAt = root.GetProperty("generatedAt").GetDateTimeOffset();
        var hasOrganizationBranding = branding is not null && !string.IsNullOrWhiteSpace(branding.DisplayName);
        var discovery = IsDiscovery(root);
        var preparedBy = hasOrganizationBranding
            ? branding!.DisplayName
            : discovery ? CustomerReportCopy.DiscoveryTitle : CustomerReportCopy.NeutralIdentity;
        _ = systemCover;

        var cover = new ReportPdfCover(
            Title: discovery ? CustomerReportCopy.DiscoveryTitle : CustomerReportCopy.Title,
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
            GeneratedAt: generatedAt,
            SchemaVersion: root.GetProperty("schemaVersion").GetString() ?? "",
            RuleSetVersion: root.GetProperty("ruleSetVersion").GetString() ?? "",
            Locale: locale,
            CustomerFacing: true,
            CadastralLine: cadastralLine,
            PropertyAddressLine: addressLine,
            CoverDateLine: HebrewCustomerText.CoverDateLine(generatedAt),
            AddressStreet: street,
            AddressHouseNumber: houseNumber,
            AddressCity: city);

        var coverage = byId.GetValueOrDefault("coverage");
        var incomplete = HasIncompleteCoverage(coverage, discovery);
        var rendered = new List<ReportPdfRenderedSection>
        {
            BuildSummary(byId.GetValueOrDefault("summary"), byId.GetValueOrDefault("itemsRequiringReview"), incomplete),
            discovery ? BuildParcelIdentity(identification) : BuildUnit(identification)
        };
        if (!discovery)
        {
            rendered.Add(BuildOwnership(byId.GetValueOrDefault("ownership")));
            rendered.Add(BuildRegistry(byId.GetValueOrDefault("encumbrances")));
        }

        if (byId.TryGetValue("planning", out var planning))
        {
            rendered.Add(BuildPlanning(planning, discovery));
        }

        if (byId.TryGetValue("urbanRenewalAndPermits", out var urban) && UrbanHasMaterialContent(urban))
        {
            rendered.Add(BuildUrbanNotice(urban));
        }

        if (discovery)
        {
            rendered.Add(BuildDiscoveryCoverage(coverage));
        }
        else
        {
            var incompleteSection = BuildIncomplete(coverage);
            if (incompleteSection is not null)
            {
                rendered.Add(incompleteSection);
            }
        }

        rendered.Add(BuildReview(byId.GetValueOrDefault("itemsRequiringReview"), incomplete));
        rendered.Add(BuildSources(byId.GetValueOrDefault("sourcesAndMethodology"), coverage, includeCoverageTable: !discovery));

        var customerDisclaimer = root.GetProperty("disclaimer").TryGetProperty("customerText", out var ct)
            ? ct.GetString() ?? CustomerReportCopy.DisclaimerCustomer
            : CustomerReportCopy.DisclaimerCustomer;

        var executive = new ReportPdfExecutive(
            ReviewRequiredCount(byId.GetValueOrDefault("itemsRequiringReview")),
            CustomerReviewLabels(byId.GetValueOrDefault("itemsRequiringReview")),
            rendered.Select(s => s.Id).ToArray(),
            [],
            0,
            new Dictionary<string, int>());

        return new ReportPdfDocument(
            cover,
            executive,
            rendered,
            new ReportPdfDisclaimer(disclaimerCode, customerDisclaimer));
    }

    private static ReportPdfRenderedSection BuildSummary(JsonElement section, JsonElement review, bool incompleteCoverage)
    {
        var blocks = new List<ReportPdfBlock>();
        if (section.ValueKind == JsonValueKind.Object && section.TryGetProperty("bullets", out var bullets))
        {
            foreach (var bullet in bullets.EnumerateArray())
            {
                var text = bullet.GetString() ?? "";
                if (IsFindingsOrClearanceBullet(text))
                {
                    continue;
                }

                blocks.Add(new ReportPdfBlock("text", null, text));
            }
        }

        blocks.Add(new ReportPdfBlock(
            "text",
            null,
            CustomerReportCopy.FindingsSummary(ReviewRequiredCount(review), incompleteCoverage)));
        return new ReportPdfRenderedSection("summary", CustomerReportCopy.SummaryHeading, blocks);
    }

    private static ReportPdfRenderedSection BuildUnit(JsonElement identification)
    {
        var rows = new List<IReadOnlyList<string>>();
        rows.Add([CustomerReportCopy.AddressLabel, AddressLine(identification)]);
        if (identification.ValueKind == JsonValueKind.Object
            && identification.TryGetProperty("parcel", out var parcel)
            && parcel.ValueKind == JsonValueKind.Object)
        {
            rows.Add([CustomerReportCopy.GushLabel, Str(parcel, "block")]);
            rows.Add([CustomerReportCopy.ParcelLabel, Str(parcel, "parcel")]);
            rows.Add([CustomerReportCopy.SubParcelLabel, Str(parcel, "subParcel")]);
        }

        if (identification.ValueKind == JsonValueKind.Object
            && identification.TryGetProperty("registeredUnit", out var unit)
            && unit.ValueKind == JsonValueKind.Object)
        {
            var description = FirstNonEmpty(Str(unit, "unitDescription"), DescriptionText(identification));
            if (!string.IsNullOrWhiteSpace(description))
            {
                rows.Add([CustomerReportCopy.UnitTypeLabel, description]);
            }

            if (unit.TryGetProperty("areaSquareMeters", out var area) && area.ValueKind is JsonValueKind.Number)
            {
                rows.Add([CustomerReportCopy.AreaLabel, $"{area.GetDecimal()} {CustomerReportCopy.SquareMeters}"]);
            }

            var floor = Str(unit, "floorDescription");
            if (!string.IsNullOrWhiteSpace(floor))
            {
                rows.Add([CustomerReportCopy.FloorLabel, floor]);
            }

            if (unit.TryGetProperty("commonPropertyShare", out var common) && common.ValueKind == JsonValueKind.Object)
            {
                rows.Add([CustomerReportCopy.CommonShareLabel, Share(common)]);
            }
        }
        else
        {
            var description = DescriptionText(identification);
            if (!string.IsNullOrWhiteSpace(description))
            {
                rows.Add([CustomerReportCopy.UnitTypeLabel, description]);
            }
        }

        var blocks = new List<ReportPdfBlock>
        {
            new("table", null, "", rows),
            new("note", null, CustomerReportCopy.ApartmentNumberNotInIntake)
        };
        return new ReportPdfRenderedSection("propertyIdentification", CustomerReportCopy.UnitHeading, blocks);
    }

    private static ReportPdfRenderedSection BuildParcelIdentity(JsonElement identification)
    {
        var rows = new List<IReadOnlyList<string>>
        {
            new[] { CustomerReportCopy.SubmittedAddressLabel, AddressLine(identification) }
        };
        var cadastral = CadastralParcel(identification);
        if (cadastral is { } parcel)
        {
            rows.Add([
                CustomerReportCopy.CheckedCadastralLabel,
                HebrewCustomerText.FormatCadastralIdentity(parcel.Gush, parcel.GushSuffix, parcel.Parcel)
            ]);
        }

        return new ReportPdfRenderedSection(
            "propertyIdentification",
            CustomerReportCopy.ParcelIdentityHeading,
            [
                new ReportPdfBlock("table", null, "", rows),
                new ReportPdfBlock("note", null, CustomerReportCopy.AddressParcelNotAutoVerified)
            ]);
    }

    private static ReportPdfRenderedSection BuildOwnership(JsonElement section)
    {
        var blocks = new List<ReportPdfBlock>();
        if (section.ValueKind == JsonValueKind.Object
            && section.TryGetProperty("registered", out var registered)
            && registered.ValueKind == JsonValueKind.Object)
        {
            var name = Str(registered, "ownerDisplayName");
            if (!string.IsNullOrWhiteSpace(name))
            {
                blocks.Add(new ReportPdfBlock("text", CustomerReportCopy.OwnerLabel, name));
            }

            if (registered.TryGetProperty("share", out var share) && share.ValueKind == JsonValueKind.Object)
            {
                blocks.Add(new ReportPdfBlock("text", CustomerReportCopy.OwnershipShareLabel, Share(share)));
            }
        }

        if (section.ValueKind == JsonValueKind.Object && section.TryGetProperty("shareDistinction", out var distinction))
        {
            blocks.Add(new ReportPdfBlock("note", null, distinction.GetString() ?? CustomerReportCopy.ShareDistinction));
        }

        if (section.ValueKind == JsonValueKind.Object && section.TryGetProperty("sellerComparison", out var comparison))
        {
            blocks.Add(new ReportPdfBlock("text", Str(comparison, "customerLabel"), Str(comparison, "customerExplanation")));
        }

        return new ReportPdfRenderedSection("ownership", CustomerReportCopy.OwnershipHeading, blocks);
    }

    private static ReportPdfRenderedSection BuildRegistry(JsonElement section)
    {
        var blocks = new List<ReportPdfBlock>();
        var coverageById = CoverageById(section.ValueKind == JsonValueKind.Object && section.TryGetProperty("coverage", out var coverage)
            ? coverage
            : default);

        AppendMortgageSubsection(blocks, section, coverageById);
        AppendRightSubsection(
            blocks,
            section,
            "easements",
            "tabu.easements",
            CustomerReportCopy.EasementHeading,
            CustomerReportCopy.EasementFound,
            EasementFields,
            CustomerReportCopy.EasementNeedsProfessionalReview,
            coverageById);
        AppendRightSubsection(
            blocks,
            section,
            "remarks",
            "tabu.remarks",
            CustomerReportCopy.RemarkHeading,
            CustomerReportCopy.RemarkFound,
            RemarkFields,
            CustomerReportCopy.RemarkNeedsProfessionalReview,
            coverageById);
        AppendCoverageSubsection(blocks, CustomerReportCopy.RestrictionHeading, coverageById, "tabu.restrictions");
        AppendCoverageSubsection(blocks, CustomerReportCopy.OrderHeading, coverageById, "tabu.orders");

        if (blocks.Count == 0)
        {
            blocks.Add(new ReportPdfBlock("note", null, ReportCoverageCopy.Wording(ReportCoverageState.NotParsed)));
        }

        return new ReportPdfRenderedSection("encumbrances", CustomerReportCopy.RegistryHeading, blocks);
    }

    private static ReportPdfRenderedSection BuildPlanning(JsonElement section, bool discovery)
    {
        var blocks = new List<ReportPdfBlock>();
        var visibleGroups = CustomerPlanningGroups(section, discovery);
        if (section.TryGetProperty("customerSummary", out var summary) && summary.ValueKind == JsonValueKind.Object)
        {
            var wording = discovery
                ? CustomerReportCopy.IntersectingPlansSummary(visibleGroups.Sum(g => PlanCount(g)))
                : Str(summary, "wording");
            blocks.Add(new ReportPdfBlock("text", null, wording));
            var disclaimer = discovery && !string.IsNullOrWhiteSpace(CustomerReportCopy.SpatialDisclaimerDiscovery)
                ? FirstNonEmpty(Str(summary, "spatialDisclaimer"), CustomerReportCopy.SpatialDisclaimerDiscovery)
                : Str(summary, "spatialDisclaimer");
            blocks.Add(new ReportPdfBlock("limitation", null, disclaimer));
            var coverage = Str(summary, "coverageWording");
            if (!string.IsNullOrWhiteSpace(coverage))
            {
                blocks.Add(new ReportPdfBlock("note", null, coverage));
            }
        }

        var ordered = visibleGroups
            .OrderBy(g => Str(g, "id") switch { "local" => 0, "national" => 1, "renewal-named" => 2, _ => 3 })
            .ToArray();
        var primary = ordered.Where(g => Str(g, "id") == "local").ToArray();
        var secondary = ordered.Where(g => Str(g, "id") != "local").ToArray();

        foreach (var group in primary)
        {
            blocks.Add(new ReportPdfBlock("text", Str(group, "title"), PlanLines(group)));
        }

        if (secondary.Length > 0)
        {
            blocks.Add(new ReportPdfBlock("subheading", null, CustomerReportCopy.PlanningDetailHeading));
            foreach (var group in secondary)
            {
                var groupId = Str(group, "id");
                blocks.Add(new ReportPdfBlock("compact", Str(group, "title"), PlanLines(group)));
                if (discovery && groupId == "national")
                {
                    blocks.Add(new ReportPdfBlock("limitation", null, PlanningCustomerPresentation.NationalSpatialNote));
                }
                else if (discovery && groupId == "renewal-named")
                {
                    blocks.Add(new ReportPdfBlock("limitation", null, PlanningCustomerPresentation.RenewalNamedNote));
                }
            }
        }

        return new ReportPdfRenderedSection("planning", CustomerReportCopy.PlanningHeading, blocks);
    }

    private static ReportPdfRenderedSection BuildUrbanNotice(JsonElement section)
    {
        var blocks = new List<ReportPdfBlock>
        {
            new("limitation", null, "חפיפה גיאוגרפית למתחם או להיתר, אם מופיעה, אינה מעידה על השתתפות היחידה או על תחולה סטטוטורית.")
        };
        if (section.TryGetProperty("sourceCoverage", out var coverage))
        {
            foreach (var name in new[] { "declaredComplexes", "permits" })
            {
                if (!coverage.TryGetProperty(name, out var node))
                {
                    continue;
                }

                var state = Str(node, "state");
                var label = name == "permits" ? "היתרים" : "התחדשות עירונית";
                blocks.Add(new ReportPdfBlock("text", label, state switch
                {
                    "NotCollected" => ReportCoverageCopy.Wording(ReportCoverageState.NotCollected),
                    "CollectedNoMatch" => "נבדק — לא נמצאה התאמה במקור שאוסף. זו אינה קביעה שאין פריט.",
                    "Failed" => ReportCoverageCopy.Wording(ReportCoverageState.Failed),
                    "MatchFound" => "נבדק — נמצאה חפיפה גיאוגרפית במקור שאוסף.",
                    _ => state
                }));
            }
        }

        return new ReportPdfRenderedSection("urbanRenewalAndPermits", "התחדשות עירונית והיתרים", blocks);
    }

    private static ReportPdfRenderedSection BuildReview(JsonElement section, bool incompleteCoverage)
    {
        var blocks = new List<ReportPdfBlock>();
        if (section.ValueKind == JsonValueKind.Object
            && section.TryGetProperty("customerItems", out var items)
            && items.ValueKind == JsonValueKind.Array
            && items.GetArrayLength() > 0)
        {
            foreach (var item in items.EnumerateArray())
            {
                blocks.Add(new ReportPdfBlock("text", Str(item, "customerLabel"), Str(item, "customerExplanation")));
            }
        }
        else
        {
            blocks.Add(new ReportPdfBlock(
                "note",
                null,
                CustomerReportCopy.FindingsSummary(0, incompleteCoverage)));
        }

        if (section.ValueKind == JsonValueKind.Object
            && section.TryGetProperty("noClearanceWording", out var clearance)
            && clearance.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(clearance.GetString()))
        {
            blocks.Add(new ReportPdfBlock("limitation", null, clearance.GetString()!));
        }

        return new ReportPdfRenderedSection("itemsRequiringReview", CustomerReportCopy.ReviewHeading, blocks);
    }

    private static ReportPdfRenderedSection BuildSources(JsonElement section, JsonElement coverage, bool includeCoverageTable)
    {
        var blocks = new List<ReportPdfBlock>();
        if (section.ValueKind == JsonValueKind.Object && section.TryGetProperty("items", out var items))
        {
            foreach (var item in items.EnumerateArray())
            {
                blocks.Add(new ReportPdfBlock("text", Str(item, "name"), Str(item, "role")));
            }
        }

        if (includeCoverageTable)
        {
            var rows = SourceCoverageRows(coverage);
            if (rows.Count > 1)
            {
                blocks.Add(new ReportPdfBlock("table", CustomerReportCopy.SourceCoverageHeading, "", rows));
            }
        }

        return new ReportPdfRenderedSection("sourcesAndMethodology", CustomerReportCopy.SourcesHeading, blocks);
    }

    private static ReportPdfRenderedSection BuildDiscoveryCoverage(JsonElement coverage)
    {
        var rows = new List<IReadOnlyList<string>> { new[] { "מקור", "מצב" } };
        foreach (var item in CoverageItems(coverage))
        {
            var id = Str(item, "id");
            if (id is not ("soi" or "xplan" or "moch" or "permits" or "transactions"))
            {
                continue;
            }

            rows.Add(new[] { HebrewCustomerText.CoverageLabel(id, Str(item, "label")), Str(item, "customerWording") });
        }

        var blocks = new List<ReportPdfBlock> { new("table", null, "", rows) };
        var tabu = CoverageItems(coverage).FirstOrDefault(item => Str(item, "id") == "tabu");
        if (tabu.ValueKind == JsonValueKind.Object)
        {
            blocks.Add(new ReportPdfBlock(
                "note",
                HebrewCustomerText.CoverageLabel("tabu", Str(tabu, "label")),
                FirstNonEmpty(Str(tabu, "customerWording"), CustomerReportCopy.TabuOutOfScopeWording)));
        }

        return new ReportPdfRenderedSection("coverage", CustomerReportCopy.CoverageCheckedHeading, blocks);
    }

    private static ReportPdfRenderedSection? BuildIncomplete(JsonElement coverage)
    {
        var rows = new List<IReadOnlyList<string>>();
        rows.Add(new[] { "בדיקה", "מצב" });
        foreach (var item in CoverageItems(coverage))
        {
            var id = Str(item, "id");
            if (!IncludeInIncomplete(id) || !CustomerReportCopy.IsIncompleteCoverageState(Str(item, "state")))
            {
                continue;
            }

            rows.Add(new[] { HebrewCustomerText.CoverageLabel(id, Str(item, "label")), Str(item, "customerWording") });
        }

        if (rows.Count == 1)
        {
            return null;
        }

        return new ReportPdfRenderedSection(
            "incompleteCoverage",
            CustomerReportCopy.IncompleteHeading,
            [new ReportPdfBlock("table", null, "", rows)]);
    }

    private static string AddressLine(JsonElement identification)
    {
        if (identification.ValueKind != JsonValueKind.Object || !identification.TryGetProperty("intakeAddress", out var address))
        {
            return "";
        }

        return HebrewCustomerText.FormatAddress(Str(address, "street"), Str(address, "houseNumber"), Str(address, "city"));
    }

    private static string CadastralLine(JsonElement identification)
    {
        var cadastral = CadastralParcel(identification);
        if (cadastral is { } parcel)
        {
            return HebrewCustomerText.FormatCadastralIdentity(parcel.Gush, parcel.GushSuffix, parcel.Parcel);
        }

        if (identification.ValueKind != JsonValueKind.Object
            || !identification.TryGetProperty("parcel", out var unitParcel)
            || unitParcel.ValueKind != JsonValueKind.Object)
        {
            return "";
        }

        return string.Join('\n', [
            $"{CustomerReportCopy.GushLabel} {Str(unitParcel, "block")}",
            $"{CustomerReportCopy.ParcelLabel} {Str(unitParcel, "parcel")}",
            $"{CustomerReportCopy.SubParcelLabel} {Str(unitParcel, "subParcel")}"
        ]);
    }

    private static (string Gush, string GushSuffix, string Parcel)? CadastralParcel(JsonElement identification)
    {
        if (identification.ValueKind != JsonValueKind.Object
            || !identification.TryGetProperty("cadastralParcel", out var parcel)
            || parcel.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var gush = Str(parcel, "gush");
        var suffix = Str(parcel, "gushSuffix");
        var number = Str(parcel, "parcel");
        if (string.IsNullOrWhiteSpace(gush) && string.IsNullOrWhiteSpace(number))
        {
            return null;
        }

        return (gush, string.IsNullOrWhiteSpace(suffix) ? "0" : suffix, number);
    }

    private static string DescriptionText(JsonElement identification) =>
        identification.ValueKind == JsonValueKind.Object
        && identification.TryGetProperty("description", out var description)
        && description.ValueKind == JsonValueKind.Object
            ? Str(description, "text")
            : "";

    private static string Share(JsonElement share) =>
        $"{share.GetProperty("numerator").GetInt32()}/{share.GetProperty("denominator").GetInt32()}";

    private static string MortgageDetails(JsonElement item, string kindLabel)
    {
        var parts = new List<string>();
        var rank = Str(item, "rank");
        if (!string.IsNullOrWhiteSpace(rank))
        {
            parts.Add($"דרגה {rank}");
        }

        var beneficiary = Str(item, "beneficiary");
        if (!string.IsNullOrWhiteSpace(beneficiary))
        {
            parts.Add($"לטובת {beneficiary}");
        }

        var deed = Str(item, "deedReference");
        if (!string.IsNullOrWhiteSpace(deed))
        {
            parts.Add($"שטר {deed}");
        }

        var date = Str(item, "registrationDateText");
        if (!string.IsNullOrWhiteSpace(date))
        {
            parts.Add($"תאריך {date}");
        }

        var amount = Str(item, "amountText");
        if (!string.IsNullOrWhiteSpace(amount))
        {
            parts.Add($"סכום {amount}");
        }

        var legal = Str(item, "legalBasis");
        if (!string.IsNullOrWhiteSpace(legal) && !string.Equals(legal, kindLabel, StringComparison.Ordinal))
        {
            parts.Add(legal);
        }

        return string.Join(" · ", parts);
    }

    private static void AppendMortgageSubsection(
        List<ReportPdfBlock> blocks,
        JsonElement section,
        IReadOnlyDictionary<string, JsonElement> coverageById)
    {
        blocks.Add(new ReportPdfBlock("subheading", null, CustomerReportCopy.MortgageHeading));
        var mortgageItems = MortgageItems(section);
        if (mortgageItems.Count > 0)
        {
            foreach (var item in mortgageItems)
            {
                blocks.Add(new ReportPdfBlock("card", CustomerReportCopy.MortgageFound, MortgageDetails(item, KindLabel("Mortgage"))));
            }

            return;
        }

        if (HasAbsence(section, "Mortgage"))
        {
            blocks.Add(new ReportPdfBlock("note", null, CustomerReportCopy.MortgageAbsentInExtract));
            return;
        }

        AppendCoverageWording(blocks, coverageById, "tabu.mortgages");
    }

    private static void AppendRightSubsection(
        List<ReportPdfBlock> blocks,
        JsonElement section,
        string propertyName,
        string coverageId,
        string heading,
        string foundWording,
        Func<JsonElement, IReadOnlyList<IReadOnlyList<string>>> fields,
        string reviewNote,
        IReadOnlyDictionary<string, JsonElement> coverageById)
    {
        blocks.Add(new ReportPdfBlock("subheading", null, heading));
        if (HasRecords(section, propertyName))
        {
            foreach (var item in section.GetProperty(propertyName).EnumerateArray())
            {
                var rows = fields(item);
                if (rows.Count > 0)
                {
                    blocks.Add(new ReportPdfBlock("fields", foundWording, "", rows));
                }
                else
                {
                    blocks.Add(new ReportPdfBlock("card", foundWording, ""));
                }
            }

            blocks.Add(new ReportPdfBlock("note", null, reviewNote));
            return;
        }

        AppendCoverageWording(blocks, coverageById, coverageId);
    }

    private static void AppendCoverageSubsection(
        List<ReportPdfBlock> blocks,
        string heading,
        IReadOnlyDictionary<string, JsonElement> coverageById,
        string coverageId)
    {
        blocks.Add(new ReportPdfBlock("subheading", null, heading));
        AppendCoverageWording(blocks, coverageById, coverageId);
    }

    private static void AppendCoverageWording(
        List<ReportPdfBlock> blocks,
        IReadOnlyDictionary<string, JsonElement> coverageById,
        string coverageId)
    {
        if (coverageById.TryGetValue(coverageId, out var item))
        {
            blocks.Add(new ReportPdfBlock("note", null, Str(item, "customerWording")));
            return;
        }

        blocks.Add(new ReportPdfBlock("note", null, ReportCoverageCopy.Wording(ReportCoverageState.NotParsed)));
    }

    private static IReadOnlyList<JsonElement> MortgageItems(JsonElement section)
    {
        if (section.ValueKind != JsonValueKind.Object || !section.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return items.EnumerateArray()
            .Where(item => string.Equals(Str(item, "kind"), "Mortgage", StringComparison.Ordinal))
            .ToArray();
    }

    private static bool HasAbsence(JsonElement section, string kind)
    {
        if (section.ValueKind != JsonValueKind.Object
            || !section.TryGetProperty("absentInThisExtract", out var absent)
            || absent.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        return absent.EnumerateArray().Any(item => string.Equals(Str(item, "kind"), kind, StringComparison.Ordinal));
    }

    private static bool HasRecords(JsonElement section, string propertyName) =>
        section.ValueKind == JsonValueKind.Object
        && section.TryGetProperty(propertyName, out var records)
        && records.ValueKind == JsonValueKind.Array
        && records.GetArrayLength() > 0;

    private static string PlanLines(JsonElement group)
    {
        var lines = new List<string>();
        if (group.TryGetProperty("plans", out var plans) && plans.ValueKind == JsonValueKind.Array)
        {
            foreach (var plan in plans.EnumerateArray())
            {
                var number = HebrewCustomerText.FormatPlanNumber(Str(plan, "planNumber"));
                var name = Str(plan, "planName");
                var station = PlanningCustomerPresentation.CustomerStation(Str(plan, "stationDesc"));
                var identity = string.IsNullOrWhiteSpace(number) ? name : $"{number} — {name}".Trim(' ', '—');
                lines.Add(string.IsNullOrWhiteSpace(station) ? identity : $"{identity} ({station})");
            }
        }

        return string.Join("\n", lines);
    }

    private static JsonElement[] CustomerPlanningGroups(JsonElement section, bool discovery)
    {
        if (!section.TryGetProperty("groups", out var groups) || groups.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return groups.EnumerateArray()
            .Where(group => !discovery || PlanningCustomerPresentation.IncludeInCustomerReport(Str(group, "id")))
            .ToArray();
    }

    private static int PlanCount(JsonElement group) =>
        group.TryGetProperty("plans", out var plans) && plans.ValueKind == JsonValueKind.Array
            ? plans.GetArrayLength()
            : 0;

    private static IReadOnlyList<IReadOnlyList<string>> SourceCoverageRows(JsonElement coverage)
    {
        var rows = new List<IReadOnlyList<string>>();
        rows.Add(new[] { "מקור", "מצב" });
        foreach (var item in CoverageItems(coverage))
        {
            if (!IsSourceLevelCoverage(Str(item, "id")))
            {
                continue;
            }

            rows.Add(new[] { HebrewCustomerText.CoverageLabel(Str(item, "id"), Str(item, "label")), Str(item, "customerWording") });
        }

        return rows;
    }

    private static bool IncludeInIncomplete(string id) =>
        id is "tabu.mortgages" or "tabu.restrictions" or "tabu.orders" or "tabu.easements" or "tabu.remarks"
            or "soi" or "tabu" or "xplan" or "moch" or "permits" or "transactions" or "addressResolution";

    private static bool IsSourceLevelCoverage(string id) =>
        id is "soi" or "tabu" or "xplan" or "moch" or "permits" or "transactions" or "addressResolution";

    private static bool IsDiscovery(JsonElement root) =>
        root.TryGetProperty("reportType", out var reportType)
        && string.Equals(reportType.GetString(), ReportType.Discovery.ToString(), StringComparison.OrdinalIgnoreCase);

    private static bool HasIncompleteCoverage(JsonElement coverage, bool discovery = false) =>
        CoverageItems(coverage).Any(item =>
            IncludeInIncomplete(Str(item, "id"))
            && !(discovery && Str(item, "id") == "tabu")
            && Str(item, "qualifier") != CustomerReportCopy.TabuOutOfScopeQualifier
            && CustomerReportCopy.IsIncompleteCoverageState(Str(item, "state")));

    private static bool UrbanHasMaterialContent(JsonElement section)
    {
        if (section.ValueKind != JsonValueKind.Object || !section.TryGetProperty("sourceCoverage", out var coverage))
        {
            return false;
        }

        foreach (var name in new[] { "declaredComplexes", "permits" })
        {
            if (!coverage.TryGetProperty(name, out var node))
            {
                continue;
            }

            var state = Str(node, "state");
            if (state is "MatchFound" or "CollectedNoMatch" or "Failed")
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFindingsOrClearanceBullet(string text) =>
        text.Contains("לא סומנו", StringComparison.Ordinal)
        || text.Contains("סומנו", StringComparison.Ordinal)
        || text.Contains("סומן נושא", StringComparison.Ordinal)
        || text.Contains("נושאים לבדיקה מקצועית", StringComparison.Ordinal)
        || text.Contains("לא נוצרו ממצאים", StringComparison.Ordinal)
        || text.Contains("הנכס נקי", StringComparison.Ordinal);

    private static IEnumerable<JsonElement> CoverageItems(JsonElement coverage)
    {
        if (coverage.ValueKind != JsonValueKind.Object || !coverage.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var item in items.EnumerateArray())
        {
            yield return item;
        }
    }

    private static IReadOnlyDictionary<string, JsonElement> CoverageById(JsonElement coverage)
    {
        var map = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (coverage.ValueKind != JsonValueKind.Array)
        {
            return map;
        }

        foreach (var item in coverage.EnumerateArray())
        {
            var id = Str(item, "id");
            if (id.Length > 0)
            {
                map[id] = item;
            }
        }

        return map;
    }

    private static (string Street, string HouseNumber, string City) AddressParts(JsonElement identification)
    {
        if (identification.ValueKind != JsonValueKind.Object || !identification.TryGetProperty("intakeAddress", out var address))
        {
            return ("", "", "");
        }

        return (Str(address, "street"), Str(address, "houseNumber"), Str(address, "city"));
    }

    private static IReadOnlyList<IReadOnlyList<string>> EasementFields(JsonElement item)
    {
        var rows = new List<IReadOnlyList<string>>();
        AddField(rows, CustomerReportCopy.NatureLabel, Combine(Str(item, "nature"), Str(item, "easementNature")));
        AddField(rows, CustomerReportCopy.DeedLabel, Numeric(Str(item, "deedReference")));
        AddField(rows, CustomerReportCopy.DateLabel, Numeric(Str(item, "registrationDateText")));
        AddField(rows, CustomerReportCopy.DescriptionLabel, Str(item, "description"));
        AddField(rows, CustomerReportCopy.LocationLabel, Str(item, "referencedLocationText"));
        return rows;
    }

    private static IReadOnlyList<IReadOnlyList<string>> RemarkFields(JsonElement item)
    {
        var rows = new List<IReadOnlyList<string>>();
        AddField(rows, CustomerReportCopy.NatureLabel, Str(item, "nature"));
        AddField(rows, CustomerReportCopy.BeneficiaryLabel, Str(item, "beneficiary"));
        AddField(rows, CustomerReportCopy.DeedLabel, Numeric(Str(item, "deedReference")));
        AddField(rows, CustomerReportCopy.DateLabel, Numeric(Str(item, "registrationDateText")));
        AddField(rows, CustomerReportCopy.DescriptionLabel, Str(item, "description"));
        return rows;
    }

    private static void AddField(List<IReadOnlyList<string>> rows, string label, string? value)
    {
        var display = HebrewCustomerText.ForDisplay(value);
        if (!string.IsNullOrWhiteSpace(display))
        {
            rows.Add(new[] { label, display });
        }
    }

    private static string Combine(params string[] values) =>
        string.Join(" · ", values.Select(HebrewCustomerText.ForDisplay).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct());

    private static string Numeric(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "" : HebrewCustomerText.Ltr(value);

    private static string KindLabel(string kind) =>
        kind switch
        {
            "Mortgage" => "משכנתא",
            "Restriction" => "הגבלה",
            "CourtOrder" => "צו",
            "CautionNote" => "הערת אזהרה",
            "Attachment" => "עיקול",
            _ => kind
        };

    private static int ReviewRequiredCount(JsonElement review) =>
        review.ValueKind == JsonValueKind.Object
        && review.TryGetProperty("customerItems", out var items)
        && items.ValueKind == JsonValueKind.Array
            ? items.GetArrayLength()
            : 0;

    private static IReadOnlyList<string> CustomerReviewLabels(JsonElement review)
    {
        if (review.ValueKind != JsonValueKind.Object || !review.TryGetProperty("customerItems", out var items))
        {
            return [];
        }

        return items.EnumerateArray().Select(i => Str(i, "customerLabel")).Where(s => s.Length > 0).ToArray();
    }

    private static string FirstNonEmpty(params string[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";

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
}
