using System.Text.RegularExpressions;

namespace PropertyIntelligence.Domain.Reports;

public static class RegisteredOwnerDisplay
{
    private static readonly string[] RegistryPhrases =
    [
        "תמורה ללא מכר",
        "בשלמות"
    ];

    private static readonly Regex ExtractNumber = new(
        @"\b\d{2,}/\d{2,4}/\d{1,}\b",
        RegexOptions.Compiled);

    private static readonly Regex ExtraWhitespace = new(@"\s+", RegexOptions.Compiled);

    public static string ForCustomer(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return raw;
        }

        var text = raw;
        foreach (var phrase in RegistryPhrases)
        {
            text = text.Replace(phrase, " ", StringComparison.Ordinal);
        }

        text = ExtractNumber.Replace(text, " ");
        text = ExtraWhitespace.Replace(text, " ").Trim();
        return string.IsNullOrWhiteSpace(text) ? raw.Trim() : text;
    }
}
