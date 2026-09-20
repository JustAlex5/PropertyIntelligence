using System.Text.RegularExpressions;

namespace PropertyIntelligence.Domain.Identity;

public static class SellerIdentity
{
    private static readonly HashSet<string> Placeholders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Report E2E Seller",
        "Test Seller",
        "Placeholder Seller",
        "Dummy Seller",
        "Sample Seller"
    };

    private static readonly Regex TestPrefix = new(
        @"^(Test|Dummy|Placeholder|Sample|Fake)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool IsProvided(string? displayName) =>
        !string.IsNullOrWhiteSpace(displayName);

    public static bool IsEvaluable(string? displayName)
    {
        if (!IsProvided(displayName))
        {
            return false;
        }

        var normalized = PersonName.Normalize(displayName!);
        if (Placeholders.Contains(normalized))
        {
            return false;
        }

        if (normalized.Contains("E2E Seller", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !TestPrefix.IsMatch(normalized);
    }
}
