using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Spatial;
using PropertyIntelligence.Infrastructure.Spatial;

namespace PropertyIntelligence.Infrastructure.Collectors.Cadastre;

public sealed class FixtureCadastralParcelProvider(FixtureParcelGeometryProvider geometry, IClock clock) : ICadastralParcelProvider
{
    public const string ProviderName = "Fixture cadastral parcel";

    public async Task<CadastralParcelValidationResult> ValidateAndGetParcelAsync(
        CadastralParcelIdentity identity,
        CancellationToken cancellationToken)
    {
        var locator = $"fixture:cadastre:{identity.Gush}/{identity.GushSuffix}/{identity.Parcel}";
        var retrieved = clock.UtcNow;
        if (identity.Gush != "6962" || identity.GushSuffix != "0" || identity.Parcel != "123")
        {
            return CadastralParcelValidationResult.Failed(
                CadastralValidationStatus.NotFound,
                identity,
                ProviderName,
                locator,
                true,
                retrieved,
                "Fixture cadastre only contains 6962/0/123.");
        }

        var polygon = await geometry.GetParcelPolygonAsync(identity.Gush, identity.Parcel, cancellationToken);
        if (polygon is null)
        {
            return CadastralParcelValidationResult.Failed(
                CadastralValidationStatus.NotFound,
                identity,
                ProviderName,
                locator,
                true,
                retrieved,
                "Fixture parcel geometry was missing.");
        }

        try
        {
            var parsed = GeometryWkt.ParseMultiPolygon(polygon.Wkt, polygon.Srid);
            if (polygon.Srid != 2039 || parsed.IsEmpty || !parsed.IsValid)
            {
                return CadastralParcelValidationResult.Failed(
                    CadastralValidationStatus.InvalidGeometry,
                    identity,
                    ProviderName,
                    locator,
                    true,
                    retrieved,
                    "Fixture parcel geometry was invalid.");
            }

            return new CadastralParcelValidationResult(
                CadastralValidationStatus.Validated,
                identity,
                new CadastralParcelGeometry(2039, GeometryWkt.ToWkt(parsed), parsed.GeometryType),
                null,
                "fixture",
                "fixture",
                ProviderName,
                locator,
                true,
                retrieved,
                "fixture:6962-123",
                null,
                null,
                parsed.Area,
                CadastralParcelValidationResult.ParcelGeometryDisclaimer,
                [
                    CadastralParcelValidationResult.ParcelGeometryDisclaimer,
                    "Fixture cadastral data. Not an official Survey of Israel record."
                ]);
        }
        catch (InvalidOperationException)
        {
            return CadastralParcelValidationResult.Failed(
                CadastralValidationStatus.InvalidGeometry,
                identity,
                ProviderName,
                locator,
                true,
                retrieved,
                "Fixture parcel geometry was invalid.");
        }
    }
}
