using System.Security.Cryptography;
using System.Text;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Application.Collections;

internal static class CollectionPreconditions
{
    public static async Task<SpatialEntity> RequireResolvedParcelAsync(
        IPropertyCaseRepository cases,
        ISpatialKnowledgeRepository spatial,
        Guid propertyCaseId,
        CancellationToken cancellationToken)
    {
        var intake = await cases.GetIntakeAsync(propertyCaseId, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");

        if (intake.ResolvedParcelSpatialEntityId is null)
        {
            throw new ConflictException("ParcelIdentityRequired", "Collection requires a cadastral-validated parcel.");
        }

        return await spatial.GetEntityAsync(intake.ResolvedParcelSpatialEntityId.Value, cancellationToken)
            ?? throw new ConflictException("ParcelIdentityRequired", "Collection requires a cadastral-validated parcel.");
    }

    public static async Task<(SpatialEntity Parcel, ParcelGeometryResult Geometry)> RequireResolvedParcelGeometryAsync(
        IPropertyCaseRepository cases,
        ISpatialKnowledgeRepository spatial,
        Guid propertyCaseId,
        CancellationToken cancellationToken)
    {
        var parcelEntity = await RequireResolvedParcelAsync(cases, spatial, propertyCaseId, cancellationToken);
        if (string.IsNullOrWhiteSpace(parcelEntity.GeometryWkt) || parcelEntity.GeometrySrid != 2039)
        {
            throw new UnprocessableException(
                "ParcelGeometryUnavailable",
                "Collection requires a cadastral-validated parcel with EPSG:2039 geometry.");
        }

        var parts = parcelEntity.NaturalKey.Split('/');
        if (parts.Length != 2)
        {
            throw new UnprocessableException("InvalidParcelKey", "Resolved parcel natural key is invalid.");
        }

        var hash = ContentHash.Sha256(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(parcelEntity.GeometryWkt))));
        var geometry = new ParcelGeometryResult(
            parts[0],
            parts[1],
            2039,
            parcelEntity.GeometryWkt,
            $"spatial-entity:{parcelEntity.NaturalKey}",
            "ValidatedCadastralParcel",
            ParcelGeometryPayload.NotLegalCadastralReconstruction,
            parcelEntity.CreatedAt,
            hash);
        return (parcelEntity, geometry);
    }
}
