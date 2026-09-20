using PropertyIntelligence.Domain.Findings;

namespace PropertyIntelligence.Domain.Reports;

public static class CustomerReportCopy
{
    public const string Title = "דוח בדיקת נכס";
    public const string DiscoveryTitle = "דוח גילוי נכס";
    public const string SummaryHeading = "תקציר הבדיקה";
    public const string UnitHeading = "הנכס והיחידה הרשומה";
    public const string ParcelIdentityHeading = "הנכס והחלקה הקדסטרלית";
    public const string OwnershipHeading = "רישום ובעלות";
    public const string CoverageHeading = "מה נבדק ומה לא נבדק";
    public const string CoverageCheckedHeading = "מה נבדק ומה טרם נבדק";
    public const string SourceCoverageHeading = "כיסוי מקורות";
    public const string SubmittedAddressLabel = "כתובת שנמסרה לבדיקה";
    public const string CheckedCadastralLabel = "זיהוי קדסטרלי שנבדק";
    public const string PlanningHeading = "תכנון";
    public const string PlanningDetailHeading = "פירוט תכנוני";
    public const string ReviewHeading = "ממצאים הדורשים תשומת לב";
    public const string IncompleteHeading = "בדיקות שלא הושלמו";
    public const string SourcesHeading = "מקורות ומתודולוגיה";
    public const string DisclaimerHeading = "הבהרה";
    public const string RegistryHeading = "שעבודים, זכויות והערות";
    public const string MortgageHeading = "משכנתאות / שעבודים";
    public const string EasementHeading = "זיקות הנאה";
    public const string RemarkHeading = "הערות רישום";
    public const string RestrictionHeading = "הגבלות";
    public const string OrderHeading = "צווים";
    public const string NeutralIdentity = "דוח בדיקת נכס";
    public const string MortgageFound = "נמצאה משכנתא רשומה";
    public const string MortgageAbsentInExtract = "נבדק — לא נמצאה משכנתא רשומה בנסח שנבדק";
    public const string EasementFound = "נמצאה זיקת הנאה רשומה";
    public const string RemarkFound = "נמצאה הערה רשומה בנסח.";
    public const string RemarkNeedsProfessionalReview =
        "משמעות ההערה עשויה לדרוש בדיקה מקצועית בהתאם לנסיבות העסקה.";
    public const string EasementNeedsProfessionalReview =
        "עצם הרישום אינו קובע את תוקפה המשפטי של הזכות על היחידה הנבדקת או על העסקה.";

    public const string GushLabel = "גוש";
    public const string ParcelLabel = "חלקה";
    public const string SubParcelLabel = "תת-חלקה";
    public const string AddressLabel = "כתובת שנקלטה";
    public const string UnitTypeLabel = "סוג היחידה הרשומה";
    public const string AreaLabel = "שטח רשום";
    public const string FloorLabel = "קומה";
    public const string CommonShareLabel = "החלק ברכוש המשותף";
    public const string OwnershipShareLabel = "חלק הבעלות הרשום";
    public const string OwnerLabel = "בעלים רשום";
    public const string SellerLabel = "שם מוכר שנמסר לבדיקה";
    public const string SquareMeters = "מ\"ר";
    public const string MochSourceLabel = "מתחמי התחדשות עירונית (משרד הבינוי והשיכון)";
    public const string NatureLabel = "מהות";
    public const string DeedLabel = "שטר";
    public const string DateLabel = "תאריך";
    public const string DescriptionLabel = "תיאור רשום";
    public const string LocationLabel = "מיקום/חלקה כפי שנרשם";
    public const string BeneficiaryLabel = "מוטב רשום";

    public const string SpatialDisclaimer =
        "חפיפה גיאוגרפית אינה מעידה כשלעצמה שהתכנית חלה סטטוטורית על היחידה, שהיחידה משתתפת בה, שמגיעות זכויות בנייה, או שתתבצע בנייה.";

    public const string SpatialDisclaimerDiscovery =
        "חפיפה גיאוגרפית אינה מעידה כשלעצמה שהתכנית חלה סטטוטורית על החלקה, שהנכס משתתף בה, שמגיעות זכויות בנייה, או שתתבצע בנייה.";

    public const string NoClearance =
        "היעדר ממצאים בדוח זה אינו קובע שהנכס נקי, שהרישום שלם, או שהעסקה תקפה.";

    public const string AddressParcelNotAutoVerified =
        "החלקה הקדסטרלית נמסרה לבדיקה ואומתה מול מקור קדסטרי רשמי. השיוך בין הכתובת שנמסרה לבין החלקה לא אומת אוטומטית במסגרת דוח זה.";

    public const string DiscoveryDueDiligenceBoundary =
        "דוח הגילוי מתמקד במידע ציבורי ברמת הנכס והחלקה. בדיקת נסח רישום, בעלות וזכויות רשומות מתבצעת במסגרת בדיקת נאותות ליחידה מסוימת.";

    public const string TabuOutOfScopeWording = "לא נכלל בדוח זה. נסח רישום אינו חלק מדוח הגילוי.";

    public const string SoiParcelValidatedWording = "החלקה הקדסטרלית אומתה מול מקור רשמי";

    public const string TabuOutOfScopeQualifier = "OutOfScope";

    public const string DisclaimerCustomer =
        "דוח זה מזהה נושאים לבדיקה מקצועית. הוא אינו חוות דעת משפטית, אינו שמאות, ואינו המלצת רכישה. הוא אינו קובע אם עסקה תקפה או בטלה.";

    public const string ApartmentNumberNotInIntake =
        "מספר דירה לא נמסר בקליטת התיק, ולכן אינו מוצג. תת-חלקה אינה מספר דירה.";

    public const string ShareDistinction =
        "חלק הבעלות וחלק ברכוש המשותף הם מושגים נפרדים.";

    public static string IntersectingPlansSummary(int count) =>
        $"נמצאו {count} רשומות תכנון שמתחמן הגיאוגרפי חופף לחלקה שנבדקה.";

    public static string ReviewCount(int count) => FindingsSummary(count, incompleteCoverage: true);

    public static string FindingsSummary(int count, bool incompleteCoverage) =>
        count switch
        {
            1 => "סומן נושא אחד הדורש תשומת לב.",
            > 1 => $"סומנו {count} נושאים הדורשים תשומת לב.",
            _ => incompleteCoverage
                ? "לא נוצרו ממצאים נוספים על בסיס המידע שפוענח. חלק מהבדיקות טרם הושלמו ומפורטות בנפרד."
                : "לא נוצרו ממצאים נוספים על בסיס המידע שפוענח."
        };

    public static bool IsIncompleteCoverageState(string? state) =>
        state is "NotParsed" or "Unsupported" or "NotCollected" or "Failed";

    public static (string Label, string Explanation) Finding(FindingCode code) =>
        code switch
        {
            FindingCode.SellerDoesNotMatchRegisteredOwner => (
                "כדאי לבדוק התאמה מול הבעלות הרשומה",
                "שם המוכר שנמסר לבדיקה אינו תואם את שם הבעלים הרשום בנסח שנבדק. יש לאמת את זהות הצדדים מול מסמכי הרישום. זו אינה קביעה משפטית לגבי הבעלות."),
            FindingCode.SellerMatchesRegisteredOwner => (
                "שם המוכר שנמסר תואם את הבעלים הרשום",
                "ההתאמה היא בין השמות כפי שנקלטו. היא אינה קובעת שהמוכר הוא הבעלים החוקי או שהעסקה תקפה."),
            FindingCode.RegisteredMortgageFound => (
                "נמצאה משכנתא רשומה",
                "נמצאה משכנתא רשומה בנסח שנבדק. הפרטים הם כפי שנרשמו בנסח. זו אינה קביעה שהחוב סולק ואינה המלצה על כדאיות העסקה."),
            FindingCode.CautionNoteFound => (
                "בנסח שנבדק מופיעה הערת אזהרה",
                "נמצאה הערת אזהרה בנסח הרישום שנבדק. יש לבדוק את בסיסה המשפטי מול הנסח ועם ייעוץ מקצועי."),
            FindingCode.ActivePlanningProcedureFound => (
                "נמצאה תכנית בשלב פעיל שמתחמה הגיאוגרפי חופף לחלקה",
                "רשומת תכנון בשלב פעיל חופפת גיאוגרפית לחלקה. חפיפה גיאוגרפית אינה קובעת תחולה סטטוטורית על החלקה."),
            FindingCode.AddressResolvedToMultipleParcels => (
                "הכתובת משויכת ליותר מחלקה אחת",
                "יש לאמת איזו חלקה שייכת ליחידה הנבדקת."),
            FindingCode.OfficiallyDeclaredUrbanRenewalComplexSpatiallyOverlapsParcel => (
                "מתחם התחדשות מוכרז חופף גיאוגרפית לחלקה",
                "חפיפה גיאוגרפית אינה אומרת שהיחידה משתתפת בפרויקט או שמגיעות זכויות."),
            FindingCode.PermitApplicationSpatiallyOverlapsParcel => (
                "בקשת היתר חופפת גיאוגרפית לחלקה",
                "חפיפה גיאוגרפית אינה מאשרת שההיתר חל על היחידה הרשומה."),
            FindingCode.IssuedBuildingPermitSpatiallyOverlapsParcel => (
                "היתר בנייה שהוצא חופף גיאוגרפית לחלקה",
                "חפיפה גיאוגרפית אינה מאשרת שההיתר חל על היחידה הרשומה."),
            FindingCode.ConstructionStartDateObserved => (
                "נרשם תאריך תחילת בנייה במקור שאוסף",
                "הנתון לקוח מהמקור שאוסף ואינו מאשר היקף עבודות ביחידה."),
            FindingCode.Tama38FlagOnMunicipalPermit => (
                "במקור העירוני סומן דגל תמ\"א 38",
                "הסימון הוא מהמקור העירוני שאוסף. הוא אינו קובע זכויות ביחידה."),
            FindingCode.SellerPinuiBinuiClaimPartiallySupported => (
                "טענת התחדשות נתמכת חלקית בראיות שנאספו",
                "התמיכה חלקית בלבד ומתייחסת לראיות שנאספו. זו אינה המלצת עסקה."),
            FindingCode.SellerPinuiBinuiClaimNotSupportedByCollectedEvidence => (
                "טענת התחדשות לא נתמכה בראיות שנאספו",
                "היעדר תמיכה בראיות שנאספו אינו קובע שהטענה שקרית."),
            FindingCode.SellerPermitTimingClaimUnableToVerify => (
                "לא ניתן לאמת את טענת מועד ההיתר מהראיות שנאספו",
                "אי-אפשרות לאימות אינה קובעת שהטענה שקרית."),
            FindingCode.SellerSigningClaimUnableToVerify => (
                "לא ניתן לאמת את טענת החתימה מהראיות שנאספו",
                "אי-אפשרות לאימות אינה קובעת שהטענה שקרית."),
            FindingCode.IntersectingPlanFound => (
                "תכנית שמתחמה חופף לחלקה",
                SpatialDisclaimer),
            FindingCode.XplanCoverageLimitedToOnlinePlans => (
                "כיסוי התכנון מוגבל לתכניות מקוונות",
                "כיסוי שכבת התכנון המקוונת הוא מתכניות שהוגשו באינטרנט בערך משנת 2011. תכניות ישנות יותר עשויות להתקיים ואינן מופיעות כאן."),
            FindingCode.UrbanRenewalPermitCoverageLimitation => (
                "מגבלת כיסוי להתחדשות ולהיתרים",
                "המקורות להתחדשות עירונית ולהיתרים מוגבלים. מקור שלא נאסף אינו 'לא נמצא'."),
            _ => ("נושא לבדיקה מקצועית", "הפריט מסומן לבדיקה מקצועית על בסיס הראיות שנאספו.")
        };

    public static bool IncludeInCustomerReview(FindingCode code) =>
        code is not (
            FindingCode.IntersectingPlanFound
            or FindingCode.XplanCoverageLimitedToOnlinePlans
            or FindingCode.UrbanRenewalPermitCoverageLimitation
            or FindingCode.SellerMatchesRegisteredOwner);

    public static string PlanningGroupTitle(string id) =>
        id switch
        {
            "national" => "תכניות ארציות / תמ\"א",
            "renewal-named" => "רשומות ששמם מציין התחדשות",
            "diagnostic" => "רשומות אחרות במקור התכנון",
            _ => "תכניות מקומיות / מפורטות"
        };

    public static (string Label, string Explanation) ActivePlanningCustomer(string? planNumber, string? stationDesc)
    {
        var number = HebrewCustomerText.FormatPlanNumber(planNumber);
        var station = PlanningCustomerPresentation.CustomerStation(stationDesc);
        var identity = string.IsNullOrWhiteSpace(number)
            ? ""
            : string.IsNullOrWhiteSpace(station)
                ? number
                : $"{number} — {station}";
        var label = string.IsNullOrWhiteSpace(identity)
            ? "נמצאה תכנית בשלב פעיל שמתחמה הגיאוגרפי חופף לחלקה"
            : $"נמצאה תכנית בשלב פעיל שמתחמה הגיאוגרפי חופף לחלקה: {identity}";
        var explanation = string.IsNullOrWhiteSpace(identity)
            ? "רשומת תכנון בשלב פעיל חופפת גיאוגרפית לחלקה. חפיפה גיאוגרפית אינה קובעת תחולה סטטוטורית על החלקה."
            : $"נמצאה תכנית בשלב פעיל שמתחמה הגיאוגרפי חופף לחלקה: {identity}. חפיפה גיאוגרפית אינה קובעת תחולה סטטוטורית על החלקה.";
        return (label, explanation);
    }

    public static string SellerNotEvaluated =>
        "השוואת מוכר לבעלות הרשומה לא בוצעה, כי לא נמסר שם מוכר ממשי לבדיקה.";

    public static string SellerNotProvided =>
        "לא נמסר שם מוכר לבדיקה.";
}
