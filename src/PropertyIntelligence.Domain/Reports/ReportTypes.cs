namespace PropertyIntelligence.Domain.Reports;

public static class ReportTypes
{
    public static ReportType ParseOrDefault(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return ReportType.SpecificUnitDueDiligence;
        }

        if (Enum.TryParse<ReportType>(value.Trim(), ignoreCase: true, out var parsed))
        {
            return parsed;
        }

        throw new ArgumentException("reportType is not supported.");
    }

    public static bool IsDiscovery(ReportType reportType) => reportType == ReportType.Discovery;
}
