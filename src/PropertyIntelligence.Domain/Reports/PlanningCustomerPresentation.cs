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

    private static bool Contains(string? value, string token) =>
        !string.IsNullOrWhiteSpace(value) && value.Contains(token, StringComparison.Ordinal);
}
