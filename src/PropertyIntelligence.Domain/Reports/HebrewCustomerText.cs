namespace PropertyIntelligence.Domain.Reports;

public static class HebrewCustomerText
{
    private const char LtrIsolate = '\u2068';
    private const char PopIsolate = '\u2069';

    private static readonly string[] CanonicalOfficialPhrases =
    [
        "מדינת ישראל"
    ];

    public static string FormatAddress(string? street, string? houseNumber, string? city)
    {
        var streetText = street?.Trim() ?? "";
        var number = houseNumber?.Trim() ?? "";
        var cityText = city?.Trim() ?? "";
        if (streetText.Length == 0 && number.Length == 0 && cityText.Length == 0)
        {
            return "";
        }

        if (number.Length == 0)
        {
            return string.Join(", ", new[] { streetText, cityText }.Where(v => v.Length > 0));
        }

        var left = string.IsNullOrWhiteSpace(streetText) ? Ltr(number) : $"{streetText} {Ltr(number)}";
        return cityText.Length == 0 ? left : $"{left}, {cityText}";
    }

    public static string FormatCadastralIdentity(string? gush, string? gushSuffix, string? parcel)
    {
        var block = gush?.Trim() ?? "";
        var suffix = string.IsNullOrWhiteSpace(gushSuffix) ? "0" : gushSuffix.Trim();
        var number = parcel?.Trim() ?? "";
        if (block.Length == 0 && number.Length == 0)
        {
            return "";
        }

        return Ltr($"{block} / {suffix} / {number}");
    }

    public static string FormatPlanNumber(string? planNumber)
    {
        if (string.IsNullOrWhiteSpace(planNumber))
        {
            return "";
        }

        var raw = planNumber.Trim();
        var normalized = raw.Replace("תמ\"א", "תמא", StringComparison.Ordinal);
        var index = normalized.IndexOf("תמא", StringComparison.Ordinal);
        if (index < 0)
        {
            return raw;
        }

        var rest = normalized[(index + "תמא".Length)..]
            .Replace(" ", "", StringComparison.Ordinal)
            .Trim('/');
        return rest.Length == 0 ? "תמ\"א" : $"תמ\"א {rest}";
    }

    public static string FormatReportDate(DateTimeOffset generatedAt)
    {
        var local = TimeZoneInfo.ConvertTime(generatedAt, IsraelTimeZone);
        return local.ToString("dd.MM.yyyy HH:mm");
    }

    public static string CoverDateLine(DateTimeOffset generatedAt) =>
        $"תאריך הדוח: {Ltr(FormatReportDate(generatedAt))}";

    public static string Ltr(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }

        return $"{LtrIsolate}{value.Trim()}{PopIsolate}";
    }

    public static string ForDisplay(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value ?? "";
        }

        var text = value.Trim();
        foreach (var canonical in CanonicalOfficialPhrases)
        {
            var reversed = ReverseWords(canonical);
            if (reversed.Length > 0 && !string.Equals(reversed, canonical, StringComparison.Ordinal))
            {
                text = text.Replace(reversed, canonical, StringComparison.Ordinal);
            }
        }

        return text;
    }

    public static string CoverageLabel(string id, string label) =>
        id == "moch" ? CustomerReportCopy.MochSourceLabel : label;

    private static string ReverseWords(string phrase)
    {
        var tokens = phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 2)
        {
            return phrase;
        }

        Array.Reverse(tokens);
        return string.Join(" ", tokens);
    }

    private static TimeZoneInfo IsraelTimeZone
    {
        get
        {
            foreach (var id in new[] { "Asia/Jerusalem", "Israel Standard Time" })
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(id);
                }
                catch (TimeZoneNotFoundException)
                {
                }
                catch (InvalidTimeZoneException)
                {
                }
            }

            return TimeZoneInfo.CreateCustomTimeZone(
                "Israel",
                TimeSpan.FromHours(3),
                "Israel",
                "Israel Standard Time");
        }
    }
}
