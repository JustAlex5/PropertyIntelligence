using System.Security.Cryptography;
using System.Text;

namespace PropertyIntelligence.Application.Identity;

public static class InvitationToken
{
    public static string CreateRaw() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    public static string Hash(string raw)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(raw);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw.Trim()))).ToLowerInvariant();
    }
}
