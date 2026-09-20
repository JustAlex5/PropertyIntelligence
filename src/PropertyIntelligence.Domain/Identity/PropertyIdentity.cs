using System.Text;
using System.Text.RegularExpressions;

namespace PropertyIntelligence.Domain.Identity;

public sealed record PropertyAddress(
    string City,
    string Street,
    string HouseNumber,
    string Country = "IL",
    string? Raw = null)
{
    public static PropertyAddress Create(string city, string street, string houseNumber, string? country = null, string? raw = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(city);
        ArgumentException.ThrowIfNullOrWhiteSpace(street);
        ArgumentException.ThrowIfNullOrWhiteSpace(houseNumber);
        return new PropertyAddress(city.Trim(), street.Trim(), houseNumber.Trim(), string.IsNullOrWhiteSpace(country) ? "IL" : country.Trim(), raw?.Trim());
    }
}

public sealed record ParcelRef(string Block, string Parcel, string SubParcel)
{
    public static ParcelRef Create(string block, string parcel, string subParcel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(block);
        ArgumentException.ThrowIfNullOrWhiteSpace(parcel);
        ArgumentException.ThrowIfNullOrWhiteSpace(subParcel);
        return new ParcelRef(block.Trim(), parcel.Trim(), subParcel.Trim());
    }
}

public static class PersonName
{
    private static readonly Regex ExtraWhitespace = new(@"\s+", RegexOptions.Compiled);

    public static string Normalize(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var nfc = value.Normalize(NormalizationForm.FormC).Trim();
        return ExtraWhitespace.Replace(nfc, " ");
    }

    public static bool EqualsNormalized(string left, string right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.Ordinal);
}
