using System.Security.Cryptography;
using System.Text;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Application.Resolution;

public sealed record BindCadastralParcelResult(
    CadastralValidationStatus Status,
    Guid? ParcelSpatialEntityId,
    CadastralParcelValidationResult Validation);

public sealed class ValidateAndBindCadastralParcel
{
    public const string ParserId = "SoiParcelsItmParser";
    public const string ParserVersion = "1.0";

    private readonly ICaseAccessEvaluator _access;
    private readonly ISpatialKnowledgeRepository _spatial;
    private readonly ISharedKnowledgeWriter _writer;
    private readonly ICadastralParcelProvider _provider;
    private readonly IClock _clock;

    public ValidateAndBindCadastralParcel(
        ICaseAccessEvaluator access,
        ISpatialKnowledgeRepository spatial,
        ISharedKnowledgeWriter writer,
        ICadastralParcelProvider provider,
        IClock clock)
    {
        _access = access;
        _spatial = spatial;
        _writer = writer;
        _provider = provider;
        _clock = clock;
    }

    public async Task<BindCadastralParcelResult> ExecuteAsync(
        Guid propertyCaseId,
        CadastralParcelIdentity identity,
        CancellationToken cancellationToken)
    {
        await _access.RequireAsync(propertyCaseId, CaseAction.Modify, cancellationToken);
        var validation = await _provider.ValidateAndGetParcelAsync(identity, cancellationToken);
        if (!validation.IsValidated || validation.Geometry is null)
        {
            return new BindCadastralParcelResult(validation.Status, null, validation);
        }

        var now = _clock.UtcNow;
        var parcel = await _writer.GetOrCreateEntityAsync(
            SpatialEntityKind.Parcel,
            identity.ParcelNaturalKey,
            identity.ParcelNaturalKey,
            now,
            cancellationToken);
        await _writer.UpdateGeometryAsync(parcel.Id, validation.Geometry.Wkt, validation.Geometry.Srid, cancellationToken);
        await PersistValidationEvidenceAsync(parcel, validation, now, cancellationToken);
        await _spatial.SetCaseResolvedParcelAsync(propertyCaseId, parcel.Id, cancellationToken);
        var bound = await _spatial.GetEntityAsync(parcel.Id, cancellationToken) ?? parcel;
        return new BindCadastralParcelResult(CadastralValidationStatus.Validated, bound.Id, validation);
    }

    private async Task PersistValidationEvidenceAsync(
        SpatialEntity parcel,
        CadastralParcelValidationResult validation,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var geometry = validation.Geometry!;
        var hash = ContentHash.Sha256(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(geometry.Wkt))));
        var existing = await _writer.FindEvidenceByHashAsync(hash.ToString(), cancellationToken);
        if (existing is not null)
        {
            return;
        }

        var sourceId = Guid.NewGuid();
        var evidenceId = Guid.NewGuid();
        var source = new SourceRecord
        {
            Id = sourceId,
            SpatialEntityId = parcel.Id,
            Kind = validation.IsFixture ? SourceKind.Other : SourceKind.SurveyOfIsrael,
            Channel = SourceChannel.OfficialApi,
            AuthorityClass = AuthorityClass.Government,
            Name = validation.ProviderName,
            Locator = new SourceLocator(validation.Locator),
            RetrievedAt = validation.RetrievedAt
        };
        var evidence = new EvidenceRecord
        {
            Id = evidenceId,
            SpatialEntityId = parcel.Id,
            SourceId = sourceId,
            ContentType = EvidenceContentType.Json,
            ContentHash = hash,
            RawPayloadJson = FactPayloadSerializer.Serialize(new
            {
                gush = validation.Identity.Gush,
                gushSuffix = validation.Identity.GushSuffix,
                parcel = validation.Identity.Parcel,
                srid = geometry.Srid,
                wkt = geometry.Wkt,
                geometryType = geometry.GeometryType,
                localityCode = validation.LocalityCode,
                localityName = validation.LocalityName,
                cadastralStatus = validation.CadastralStatus,
                sourceRecordId = validation.SourceRecordId,
                sourceLastUpdatedAt = validation.SourceLastUpdatedAt,
                registeredAreaInformational = validation.RegisteredAreaInformational,
                shapeAreaDiagnostic = validation.ShapeAreaDiagnostic,
                isFixture = validation.IsFixture,
                disclaimerCode = validation.DisclaimerCode,
                limitations = validation.Limitations,
                addressAssociation = "NotValidatedInThisSlice"
            }),
            ParserId = ParserId,
            ParserVersion = ParserVersion,
            RetrievedAt = now,
            Source = source
        };
        var createdId = evidence.Id;
        evidence = await _writer.AddSharedEvidenceAsync(source, evidence, cancellationToken);
        if (evidence.Id != createdId)
        {
            return;
        }

        await _writer.AddSharedFactsAsync(
            [
                Fact.Shared(
                    parcel.Id,
                    FactType.ParcelGeometry,
                    FactOrigin.CollectorNormalized,
                    VerificationStatus.AssertedFromOfficialRecord,
                    FactPayloadSerializer.Serialize(new ParcelGeometryPayload(
                        geometry.Srid,
                        hash.Hex,
                        validation.DisclaimerCode)),
                    evidence.Id,
                    now)
            ],
            cancellationToken);
    }
}
