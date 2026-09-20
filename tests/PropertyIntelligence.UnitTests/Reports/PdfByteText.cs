using System.Text;

namespace PropertyIntelligence.UnitTests.Reports;

internal static class PdfByteText
{
    public static bool Contains(byte[] pdf, string value)
    {
        if (pdf.Length >= 4 && Encoding.ASCII.GetString(pdf, 0, 4) != "%PDF")
        {
            return false;
        }

        var latin = Encoding.Latin1.GetString(pdf);
        if (latin.Contains(value, StringComparison.Ordinal))
        {
            return true;
        }

        if (Encoding.UTF8.GetString(pdf).Contains(value, StringComparison.Ordinal))
        {
            return true;
        }

        var utf16Be = Encoding.BigEndianUnicode.GetBytes(value);
        var utf16Le = Encoding.Unicode.GetBytes(value);
        return IndexOf(pdf, utf16Be) >= 0 || IndexOf(pdf, utf16Le) >= 0;
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            var match = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return i;
            }
        }

        return -1;
    }
}
