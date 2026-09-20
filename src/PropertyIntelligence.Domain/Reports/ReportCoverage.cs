using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;

namespace PropertyIntelligence.Domain.Reports;

public enum ReportCoverageState
{
    Collected,
    Parsed,
    ParsedEmpty,
    NotParsed,
    Unsupported,
    NotCollected,
    Failed
}

public sealed record ReportCoverageItem(
    string Id,
    string Label,
    ReportCoverageState State,
    string CustomerWording,
    string? Qualifier = null);

public static class ReportCoverageCopy
{
    public static string Wording(ReportCoverageState state, string? sourceSpecific = null) =>
        state switch
        {
            ReportCoverageState.Collected or ReportCoverageState.Parsed => sourceSpecific ?? "נבדק",
            ReportCoverageState.ParsedEmpty => "נבדק — לא נמצאו פריטים בסעיף זה במסמך שנבדק",
            ReportCoverageState.NotParsed => "לא ניתן היה לקבוע מהמסמך שנקלט",
            ReportCoverageState.Unsupported => "המידע קיים במקור אך אינו מפוענח בשלב זה",
            ReportCoverageState.NotCollected => "מקור זה טרם נבדק",
            ReportCoverageState.Failed => "הבדיקה לא הושלמה",
            _ => state.ToString()
        };

    public static string Mortgage(ReportCoverageState state) =>
        state switch
        {
            ReportCoverageState.Collected or ReportCoverageState.Parsed => "נמצאה משכנתא רשומה",
            ReportCoverageState.ParsedEmpty => "נבדק — לא נמצאה משכנתא רשומה בנסח שנבדק",
            _ => Wording(state)
        };

    public static string Easement(ReportCoverageState state) =>
        state switch
        {
            ReportCoverageState.Collected or ReportCoverageState.Parsed => CustomerReportCopy.EasementFound,
            _ => Wording(state)
        };

    public static string Remark(ReportCoverageState state) =>
        state switch
        {
            ReportCoverageState.Collected or ReportCoverageState.Parsed => CustomerReportCopy.RemarkFound,
            _ => Wording(state)
        };
}

public static class ReportCoverageComposer
{
    public const string OfficialTabuPdfParserId = "OfficialTabuPdfParser";
    public const string MockTabuParserId = "MockTabuParser";

    public static IReadOnlyList<ReportCoverageItem> Compose(
        IReadOnlyList<EvidenceRecord> evidence,
        IReadOnlyList<Fact> facts,
        IReadOnlyList<CollectionRun> runs,
        IReadOnlyDictionary<string, string>? tabuSections)
    {
        var items = new List<ReportCoverageItem>
        {
            Source(
                "soi",
                "המרכז למיפוי ישראל (SOI)",
                evidence.Any(e => e.Source.Kind == SourceKind.SurveyOfIsrael) || facts.Any(f => f.Type == FactType.ParcelGeometry)
                    ? ReportCoverageState.Collected
                    : ReportCoverageState.NotCollected,
                evidence.Any(e => e.Source.Kind == SourceKind.SurveyOfIsrael) ? "Validated" : null),
            PlanningItem(runs),
            TabuDocument(evidence, facts)
        };

        items.AddRange(TabuSections(facts, evidence, tabuSections));
        items.Add(CollectionItem("moch", CustomerReportCopy.MochSourceLabel, CollectionKind.UrbanRenewal, runs));
        items.Add(CollectionItem("permits", "היתרי בנייה עירוניים", CollectionKind.Permits, runs));
        return items;
    }

    public static IReadOnlyList<ReportCoverageItem> ComposeDiscovery(
        IReadOnlyList<EvidenceRecord> evidence,
        IReadOnlyList<Fact> facts,
        IReadOnlyList<CollectionRun> runs,
        bool cadastralParcelBound)
    {
        var publicEvidence = DiscoveryProjection.PublicEvidence(evidence);
        var publicFacts = DiscoveryProjection.PublicFacts(facts);
        return
        [
            new ReportCoverageItem(
                "addressResolution",
                "שיוך כתובת לחלקה",
                cadastralParcelBound ? ReportCoverageState.Collected : ReportCoverageState.NotCollected,
                cadastralParcelBound
                    ? CustomerReportCopy.AddressParcelNotAutoVerified
                    : ReportCoverageCopy.Wording(ReportCoverageState.NotCollected),
                cadastralParcelBound ? "NotValidatedInThisSlice" : null),
            new ReportCoverageItem(
                "soi",
                "המרכז למיפוי ישראל (SOI)",
                publicEvidence.Any(e => e.Source.Kind == SourceKind.SurveyOfIsrael) || publicFacts.Any(f => f.Type == FactType.ParcelGeometry)
                    ? ReportCoverageState.Collected
                    : ReportCoverageState.NotCollected,
                publicEvidence.Any(e => e.Source.Kind == SourceKind.SurveyOfIsrael)
                    ? CustomerReportCopy.SoiParcelValidatedWording
                    : ReportCoverageCopy.Wording(ReportCoverageState.NotCollected),
                publicEvidence.Any(e => e.Source.Kind == SourceKind.SurveyOfIsrael) ? "Validated" : null),
            PlanningItem(runs),
            CollectionItem("moch", CustomerReportCopy.MochSourceLabel, CollectionKind.UrbanRenewal, runs),
            CollectionItem("permits", "היתרי בנייה עירוניים", CollectionKind.Permits, runs),
            new ReportCoverageItem(
                "transactions",
                "היסטוריית עסקאות",
                ReportCoverageState.NotCollected,
                ReportCoverageCopy.Wording(ReportCoverageState.NotCollected)),
            new ReportCoverageItem(
                "tabu",
                "נסח רישום מקרקעין",
                ReportCoverageState.NotCollected,
                CustomerReportCopy.TabuOutOfScopeWording,
                CustomerReportCopy.TabuOutOfScopeQualifier)
        ];
    }

    private static ReportCoverageItem PlanningItem(IReadOnlyList<CollectionRun> runs)
    {
        var state = CollectionRun.StateFor(runs, CollectionKind.Planning);
        var reportState = state switch
        {
            CollectionState.MatchFound or CollectionState.CollectedNoMatch => ReportCoverageState.Collected,
            CollectionState.Failed => ReportCoverageState.Failed,
            _ => ReportCoverageState.NotCollected
        };
        var wording = state switch
        {
            CollectionState.MatchFound => "נבדק — נמצאו רשומות שמתחמן הגיאוגרפי חופף לחלקה",
            CollectionState.CollectedNoMatch => "נבדק — לא נמצאה חפיפה גיאוגרפית במקור שאוסף. זו אינה קביעה שאין תכנית",
            CollectionState.Failed => ReportCoverageCopy.Wording(ReportCoverageState.Failed),
            _ => ReportCoverageCopy.Wording(ReportCoverageState.NotCollected)
        };
        return new ReportCoverageItem(
            "xplan",
            "מנהל התכנון / XPLAN",
            reportState,
            wording,
            state == CollectionState.NotCollected ? null : state.ToString());
    }

    private static ReportCoverageItem TabuDocument(IReadOnlyList<EvidenceRecord> evidence, IReadOnlyList<Fact> facts)
    {
        var hasOfficial = evidence.Any(e => e.ParserId == OfficialTabuPdfParserId);
        var hasMock = evidence.Any(e => e.ParserId == MockTabuParserId || e.Source.Kind == SourceKind.LandRegistry);
        if (hasOfficial || facts.Any(f => f.Type == FactType.RegisteredOwnership && f.Origin == FactOrigin.OfficialRecord))
        {
            return new ReportCoverageItem(
                "tabu",
                "נסח רישום מקרקעין",
                ReportCoverageState.Collected,
                "נבדק",
                hasOfficial ? "Validated" : "Collected");
        }

        return new ReportCoverageItem(
            "tabu",
            "נסח רישום מקרקעין",
            hasMock ? ReportCoverageState.Collected : ReportCoverageState.NotCollected,
            hasMock ? "נבדק" : ReportCoverageCopy.Wording(ReportCoverageState.NotCollected));
    }

    private static IEnumerable<ReportCoverageItem> TabuSections(
        IReadOnlyList<Fact> facts,
        IReadOnlyList<EvidenceRecord> evidence,
        IReadOnlyDictionary<string, string>? tabuSections)
    {
        yield return Section("tabu.cadastral", "זהות קדסטרלית בנסח", "cadastralIdentity", facts, evidence, tabuSections, FactType.ParcelIdentity);
        yield return Section("tabu.unit", "יחידה רשומה", "unit", facts, evidence, tabuSections, FactType.RegisteredUnitCharacteristics);
        yield return Section("tabu.ownership", "בעלות רשומה", "ownership", facts, evidence, tabuSections, FactType.RegisteredOwnership);
        yield return EncumbranceSection("tabu.mortgages", "משכנתאות / שעבודים", "mortgages", EncumbranceKind.Mortgage, facts, evidence, tabuSections);
        yield return EncumbranceSection("tabu.restrictions", "הגבלות", "restrictions", EncumbranceKind.Restriction, facts, evidence, tabuSections);
        yield return EncumbranceSection("tabu.orders", "צווים", "orders", EncumbranceKind.CourtOrder, facts, evidence, tabuSections);
        yield return NamedSection("tabu.easements", "זיקות הנאה", "easements", facts, evidence, tabuSections, FactType.RegisteredEasement, ReportCoverageCopy.Easement);
        yield return NamedSection("tabu.remarks", "הערות רישום", "remarks", facts, evidence, tabuSections, FactType.RegisteredRemark, ReportCoverageCopy.Remark);
    }

    private static ReportCoverageItem Section(
        string id,
        string label,
        string key,
        IReadOnlyList<Fact> facts,
        IReadOnlyList<EvidenceRecord> evidence,
        IReadOnlyDictionary<string, string>? tabuSections,
        FactType factType)
    {
        if (TryMap(tabuSections, key, out var mapped))
        {
            return new ReportCoverageItem(id, label, mapped, ReportCoverageCopy.Wording(mapped), mapped.ToString());
        }

        if (facts.Any(f => f.Type == factType))
        {
            return new ReportCoverageItem(id, label, ReportCoverageState.Parsed, ReportCoverageCopy.Wording(ReportCoverageState.Parsed), "Parsed");
        }

        if (!HasLandRegistry(evidence, facts))
        {
            return new ReportCoverageItem(id, label, ReportCoverageState.NotCollected, ReportCoverageCopy.Wording(ReportCoverageState.NotCollected));
        }

        return new ReportCoverageItem(id, label, ReportCoverageState.NotParsed, ReportCoverageCopy.Wording(ReportCoverageState.NotParsed), "NotParsed");
    }

    private static ReportCoverageItem EncumbranceSection(
        string id,
        string label,
        string key,
        EncumbranceKind kind,
        IReadOnlyList<Fact> facts,
        IReadOnlyList<EvidenceRecord> evidence,
        IReadOnlyDictionary<string, string>? tabuSections)
    {
        if (TryMap(tabuSections, key, out var mapped))
        {
            return new ReportCoverageItem(id, label, mapped, EncumbranceWording(kind, mapped), mapped.ToString());
        }

        if (facts.Any(f => f.Type == FactType.RegisteredEncumbrance && f.Payload<RegisteredEncumbrancePayload>().Kind == kind))
        {
            return new ReportCoverageItem(id, label, ReportCoverageState.Parsed, EncumbranceWording(kind, ReportCoverageState.Parsed), "Parsed");
        }

        if (facts.Any(f => f.Type == FactType.EncumbranceAbsenceInExtract && f.Payload<EncumbranceAbsencePayload>().Kind == kind))
        {
            return new ReportCoverageItem(id, label, ReportCoverageState.ParsedEmpty, EncumbranceWording(kind, ReportCoverageState.ParsedEmpty), "ParsedEmpty");
        }

        if (!HasLandRegistry(evidence, facts))
        {
            return new ReportCoverageItem(id, label, ReportCoverageState.NotCollected, ReportCoverageCopy.Wording(ReportCoverageState.NotCollected));
        }

        var fallback = ReportCoverageState.NotParsed;
        return new ReportCoverageItem(id, label, fallback, EncumbranceWording(kind, fallback), fallback.ToString());
    }

    private static string EncumbranceWording(EncumbranceKind kind, ReportCoverageState state) =>
        kind == EncumbranceKind.Mortgage
            ? ReportCoverageCopy.Mortgage(state)
            : ReportCoverageCopy.Wording(state);

    private static ReportCoverageItem NamedSection(
        string id,
        string label,
        string key,
        IReadOnlyList<Fact> facts,
        IReadOnlyList<EvidenceRecord> evidence,
        IReadOnlyDictionary<string, string>? tabuSections,
        FactType factType,
        Func<ReportCoverageState, string> wording)
    {
        if (TryMap(tabuSections, key, out var mapped))
        {
            return new ReportCoverageItem(id, label, mapped, wording(mapped), mapped.ToString());
        }

        if (facts.Any(f => f.Type == factType))
        {
            return new ReportCoverageItem(id, label, ReportCoverageState.Parsed, wording(ReportCoverageState.Parsed), "Parsed");
        }

        if (!HasLandRegistry(evidence, facts))
        {
            return new ReportCoverageItem(id, label, ReportCoverageState.NotCollected, ReportCoverageCopy.Wording(ReportCoverageState.NotCollected));
        }

        var fallback = ReportCoverageState.NotParsed;
        return new ReportCoverageItem(id, label, fallback, wording(fallback), fallback.ToString());
    }

    private static ReportCoverageItem CollectionItem(
        string id,
        string label,
        CollectionKind kind,
        IReadOnlyList<CollectionRun> runs)
    {
        var state = CollectionRun.StateFor(runs, kind);
        var reportState = state switch
        {
            CollectionState.MatchFound or CollectionState.CollectedNoMatch => ReportCoverageState.Collected,
            CollectionState.Failed => ReportCoverageState.Failed,
            _ => ReportCoverageState.NotCollected
        };
        var wording = state switch
        {
            CollectionState.CollectedNoMatch => "נבדק — לא נמצאה התאמה במקור שאוסף. זו היעדרות בהקשר המקור, לא קביעה שאין פריט",
            CollectionState.MatchFound => "נבדק",
            CollectionState.Failed => ReportCoverageCopy.Wording(ReportCoverageState.Failed),
            _ => ReportCoverageCopy.Wording(ReportCoverageState.NotCollected)
        };
        return new ReportCoverageItem(id, label, reportState, wording, state == CollectionState.NotCollected ? null : state.ToString());
    }

    private static ReportCoverageItem Source(string id, string label, ReportCoverageState state, string? qualifier) =>
        new(id, label, state, ReportCoverageCopy.Wording(state), qualifier);

    private static bool HasLandRegistry(IReadOnlyList<EvidenceRecord> evidence, IReadOnlyList<Fact> facts) =>
        evidence.Any(e => e.Source.Kind == SourceKind.LandRegistry)
        || facts.Any(f => f.Type is FactType.RegisteredOwnership or FactType.ParcelIdentity);

    private static bool TryMap(IReadOnlyDictionary<string, string>? tabuSections, string key, out ReportCoverageState state)
    {
        state = ReportCoverageState.NotCollected;
        if (tabuSections is null || !tabuSections.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        return Enum.TryParse(raw, ignoreCase: true, out state);
    }
}
