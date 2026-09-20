using System.Text;
using PropertyIntelligence.Application.Assets;

namespace PropertyIntelligence.Application.LandRegistry;

public static class LandRegistryPdfValidator
{
    public const int DefaultMaxBytes = 20 * 1024 * 1024;
    public const string PdfContentType = "application/pdf";

    public static void Validate(ReadOnlySpan<byte> bytes, string? declaredContentType, int maxBytes = DefaultMaxBytes)
    {
        if (bytes.Length == 0)
        {
            throw new ArgumentException("A land-registry PDF is required.");
        }

        if (bytes.Length > maxBytes)
        {
            throw new ArgumentException($"The land-registry PDF exceeds the maximum size of {maxBytes} bytes.");
        }

        if (bytes.Length < 5
            || bytes[0] != (byte)'%'
            || bytes[1] != (byte)'P'
            || bytes[2] != (byte)'D'
            || bytes[3] != (byte)'F')
        {
            throw new UnprocessableException("InvalidDocument", "The uploaded file is not a PDF.");
        }

        if (!string.IsNullOrWhiteSpace(declaredContentType))
        {
            var normalized = declaredContentType.Trim();
            var semi = normalized.IndexOf(';');
            if (semi >= 0)
            {
                normalized = normalized[..semi].Trim();
            }

            if (!string.Equals(normalized, PdfContentType, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(normalized, "application/x-pdf", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Content-Type must be application/pdf.");
            }
        }
    }

    public static string SanitizeFileName(string? original)
    {
        var sanitized = LogoImageValidator.SanitizeFileName(original);
        if (string.Equals(sanitized, "logo", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(original))
        {
            return "tabu.pdf";
        }

        return sanitized.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? sanitized : sanitized + ".pdf";
    }

    public static string RedactForLog(string? value)
    {
        _ = value;
        return "[redacted]";
    }

    public static bool LooksLikeIdentityNumber(string text)
    {
        var digits = new StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsDigit(ch))
            {
                digits.Append(ch);
            }
        }

        return digits.Length is >= 8 and <= 9;
    }
}
