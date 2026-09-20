namespace PropertyIntelligence.Domain.Reports;

public static class PlanningCustomerPresentation
{
    public static string GroupId(string? planNumber, string? planName, string? stationDesc)
    {
        if (IsNational(planNumber, planName))
        {
            return "national";
        }

        if (Contains(planName, "התחדשות") || Contains(planName, "פינוי"))
        {
            return "renewal-named";
        }

        if (IsDiagnostic(planName, stationDesc))
        {
            return "diagnostic";
        }

        return "local";
    }

    public static bool IsNational(string? planNumber, string? planName) =>
        Contains(planNumber, "תמא") || Contains(planName, "תמא") || Contains(planNumber, "תמ\"א") || Contains(planName, "תמ\"א");

    public static bool IsDiagnostic(string? planName, string? stationDesc) =>
        string.Equals(stationDesc, "אחר", StringComparison.Ordinal)
        || Contains(planName, "בדיקת")
        || Contains(planName, "הצגת מפת");

    public static bool IncludeInCustomerReport(string? groupId) =>
        !string.Equals(groupId, "diagnostic", StringComparison.Ordinal);

    public static string CustomerStation(string? stationDesc)
    {
        if (string.IsNullOrWhiteSpace(stationDesc))
        {
            return "";
        }

        var station = stationDesc.Trim();
        return station.StartsWith("הפקדה", StringComparison.Ordinal) ? "הפקדה" : station;
    }

    public static string NationalSpatialNote =>
        "שכבות תכנון ארציות שמתחמן הממופה חופף לחלקה. אין בכך קביעה שהתכנית חלה על הנכס או שהנכס זכאי לזכויות מכוחה.";

    public static string RenewalNamedNote =>
        "שם הרשומה מתייחס להתחדשות. חפיפה גיאוגרפית אינה מעידה שהנכס משתתף בפרויקט התחדשות עירונית.";

    private static bool Contains(string? value, string token) =>
        !string.IsNullOrWhiteSpace(value) && value.Contains(token, StringComparison.Ordinal);
}
