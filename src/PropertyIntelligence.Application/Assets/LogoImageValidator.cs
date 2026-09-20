using System.Buffers.Binary;
using System.Text;

namespace PropertyIntelligence.Application.Assets;

public sealed record LogoValidationResult(string ContentType, int Width, int Height);

public static class LogoImageValidator
{
    public const int DefaultMaxBytes = 2 * 1024 * 1024;
    public const int MaxEdgePx = 4096;
    public const int MaxPixels = 8_000_000;

    public static readonly IReadOnlySet<string> AllowedContentTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp"
    };

    public static LogoValidationResult Validate(ReadOnlySpan<byte> bytes, string? declaredContentType, int maxBytes = DefaultMaxBytes)
    {
        if (bytes.Length == 0)
        {
            throw new ArgumentException("Logo file is empty.");
        }

        if (bytes.Length > maxBytes)
        {
            throw new ArgumentException($"Logo exceeds the maximum size of {maxBytes} bytes.");
        }

        if (LooksLikeSvg(bytes) || LooksLikeExecutable(bytes))
        {
            throw new ArgumentException("Logo must be a JPEG, PNG, or WebP image.");
        }

        var sniffed = SniffContentType(bytes)
            ?? throw new ArgumentException("Logo must be a JPEG, PNG, or WebP image.");

        if (!string.IsNullOrWhiteSpace(declaredContentType)
            && !string.Equals(NormalizeContentType(declaredContentType), sniffed, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Logo Content-Type does not match the file contents.");
        }

        var (width, height) = ReadDimensions(bytes, sniffed);
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentException("Logo image dimensions are invalid.");
        }

        if (width > MaxEdgePx || height > MaxEdgePx || (long)width * height > MaxPixels)
        {
            throw new ArgumentException("Logo image dimensions are unreasonably large.");
        }

        return new LogoValidationResult(sniffed, width, height);
    }

    public static string SanitizeFileName(string? original)
    {
        if (string.IsNullOrWhiteSpace(original))
        {
            return "logo";
        }

        var name = Path.GetFileName(original.Trim());
        var builder = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            builder.Append(char.IsLetterOrDigit(ch) || ch is '.' or '-' or '_' ? ch : '_');
        }

        var sanitized = builder.ToString().Trim('.', ' ');
        return string.IsNullOrWhiteSpace(sanitized) ? "logo" : sanitized[..Math.Min(sanitized.Length, 180)];
    }

    private static string NormalizeContentType(string value)
    {
        var trimmed = value.Trim();
        var semi = trimmed.IndexOf(';');
        return semi >= 0 ? trimmed[..semi].Trim() : trimmed;
    }

    private static string? SniffContentType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (bytes.Length >= 8
            && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
        {
            return "image/png";
        }

        if (bytes.Length >= 12
            && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
            && bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P')
        {
            return "image/webp";
        }

        return null;
    }

    private static bool LooksLikeSvg(ReadOnlySpan<byte> bytes)
    {
        var start = 0;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            start = 3;
        }

        while (start < bytes.Length && (bytes[start] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
        {
            start++;
        }

        if (start >= bytes.Length || bytes[start] != (byte)'<')
        {
            return false;
        }

        var probeLength = Math.Min(bytes.Length - start, 512);
        var text = Encoding.UTF8.GetString(bytes.Slice(start, probeLength));
        return text.Contains("<svg", StringComparison.OrdinalIgnoreCase)
            || text.Contains("<!DOCTYPE svg", StringComparison.OrdinalIgnoreCase);
    }

    private static bool LooksLikeExecutable(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 2 && bytes[0] == (byte)'M' && bytes[1] == (byte)'Z'
        || bytes.Length >= 4 && bytes[0] == 0x7F && bytes[1] == (byte)'E' && bytes[2] == (byte)'L' && bytes[3] == (byte)'F'
        || bytes.Length >= 4 && bytes[0] == 0xCA && bytes[1] == 0xFE && bytes[2] == 0xBA && bytes[3] == 0xBE;

    private static (int Width, int Height) ReadDimensions(ReadOnlySpan<byte> bytes, string contentType)
    {
        return contentType switch
        {
            "image/png" => ReadPng(bytes),
            "image/jpeg" => ReadJpeg(bytes),
            "image/webp" => ReadWebp(bytes),
            _ => throw new ArgumentException("Unsupported logo image type.")
        };
    }

    private static (int Width, int Height) ReadPng(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 24)
        {
            throw new ArgumentException("PNG image is truncated.");
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(bytes[16..20]);
        var height = BinaryPrimitives.ReadInt32BigEndian(bytes[20..24]);
        return (width, height);
    }

    private static (int Width, int Height) ReadJpeg(ReadOnlySpan<byte> bytes)
    {
        var i = 2;
        while (i + 9 < bytes.Length)
        {
            if (bytes[i] != 0xFF)
            {
                i++;
                continue;
            }

            var marker = bytes[i + 1];
            if (marker == 0xD8 || marker == 0xD9)
            {
                i += 2;
                continue;
            }

            if (i + 3 >= bytes.Length)
            {
                break;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[(i + 2)..(i + 4)]);
            if (marker is 0xC0 or 0xC1 or 0xC2 or 0xC3)
            {
                if (i + 8 >= bytes.Length)
                {
                    break;
                }

                var height = BinaryPrimitives.ReadUInt16BigEndian(bytes[(i + 5)..(i + 7)]);
                var width = BinaryPrimitives.ReadUInt16BigEndian(bytes[(i + 7)..(i + 9)]);
                return (width, height);
            }

            i += 2 + length;
        }

        throw new ArgumentException("JPEG image dimensions could not be read.");
    }

    private static (int Width, int Height) ReadWebp(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 20)
        {
            throw new ArgumentException("WebP image is truncated.");
        }

        var fourcc = Encoding.ASCII.GetString(bytes.Slice(12, 4));
        if (fourcc == "VP8X" && bytes.Length >= 30)
        {
            var width = 1 + bytes[24] + (bytes[25] << 8) + (bytes[26] << 16);
            var height = 1 + bytes[27] + (bytes[28] << 8) + (bytes[29] << 16);
            return (width, height);
        }

        if (fourcc == "VP8 " && bytes.Length >= 30)
        {
            var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes[26..28]) & 0x3FFF;
            var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[28..30]) & 0x3FFF;
            return (width, height);
        }

        if (fourcc == "VP8L" && bytes.Length >= 25)
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(bytes[21..25]);
            var width = (int)((bits & 0x3FFF) + 1);
            var height = (int)(((bits >> 14) & 0x3FFF) + 1);
            return (width, height);
        }

        throw new ArgumentException("WebP image dimensions could not be read.");
    }
}
