using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Application.LandRegistry;

public sealed record CadastralIdentityGateResult(
    bool IsMatch,
    string ValidatedGush,
    string ValidatedParcel,
    string ParsedGush,
    string ParsedParcel,
    string ParsedSubParcel)
{
    public string Code => IsMatch ? "CadastralIdentityMatch" : "CadastralIdentityMismatch";
}

public static class CadastralIdentityGate
{
    public static CadastralIdentityGateResult Evaluate(
        ParsedCadastralIdentity parsed,
        CadastralParcelIdentity validated)
    {
        ArgumentNullException.ThrowIfNull(parsed);
        ArgumentNullException.ThrowIfNull(validated);
        var match = string.Equals(parsed.Gush, validated.Gush, StringComparison.Ordinal)
            && string.Equals(parsed.Parcel, validated.Parcel, StringComparison.Ordinal);
        return new CadastralIdentityGateResult(
            match,
            validated.Gush,
            validated.Parcel,
            parsed.Gush,
            parsed.Parcel,
            parsed.SubParcel);
    }

    public static bool TryParseParcelNaturalKey(string? naturalKey, out string gush, out string parcel)
    {
        gush = "";
        parcel = "";
        if (string.IsNullOrWhiteSpace(naturalKey))
        {
            return false;
        }

        var parts = naturalKey.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
        {
            return false;
        }

        gush = parts[0];
        parcel = parts[1];
        return gush.Length > 0 && parcel.Length > 0;
    }
}
