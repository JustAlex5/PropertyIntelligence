namespace PropertyIntelligence.Application.Collections;

public sealed class KnowledgeFreshnessOptions
{
    public string PolicyId { get; set; } = "SourceAgeAndVersionPolicy";
    public string PolicyVersion { get; set; } = "1.0";
    public int SingleFlightLockTimeoutSeconds { get; set; } = 30;
    public int LeaderWorkTimeoutSeconds { get; set; } = 60;
    public Dictionary<string, SourceFreshnessOptions> Sources { get; set; } = new(StringComparer.Ordinal);
}

public sealed class SourceFreshnessOptions
{
    public double? MaxAgeHours { get; set; }
    public string? CollectorId { get; set; }
    public string? CollectorVersion { get; set; }
    public string? ParserId { get; set; }
    public string? ParserVersion { get; set; }
}
