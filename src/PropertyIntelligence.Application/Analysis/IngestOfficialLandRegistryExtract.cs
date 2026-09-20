using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.LandRegistry;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Application.Analysis;

public sealed record IngestOfficialLandRegistryExtractCommand(
    Guid PropertyCaseId,
    Stream Content,
    string? DeclaredContentType,
    string? OriginalFileName);

public sealed record LandRegistryExtractMetadataDto(
    Guid Id,
    string ContentType,
    string ContentHash,
    string OriginalFileName,
    DateTimeOffset RetrievedAt,
    string SourceName,
    AuthorityClass AuthorityClass,
    SourceChannel Channel,
    string? ParserId,
    string? ParserVersion,
    bool IdentityAccepted,
    string? Gush,
    string? Parcel,
    string? SubParcel,
    IReadOnlyList<string> FactTypes,
    IReadOnlyDictionary<string, string> SectionCoverage);

public sealed record LandRegistryExtractDownload(
    Stream Content,
    string ContentType,
    string FileName,
    LandRegistryExtractMetadataDto Metadata);

public sealed class IngestOfficialLandRegistryExtract(
    ICaseAccessEvaluator access,
    IPropertyCaseRepository cases,
    ISpatialKnowledgeRepository spatial,
    IAssetStore assets,
    ICurrentActor actor,
    IPdfDocumentExtractor extractor,
    IOfficialTabuPdfParser parser,
    ISecurityAudit audit,
    IClock clock,
    ILogger<IngestOfficialLandRegistryExtract> logger)
{
    public async Task<LandRegistryExtractMetadataDto> ExecuteAsync(
        IngestOfficialLandRegistryExtractCommand command,
        CancellationToken cancellationToken)
    {
        await access.RequireAsync(command.PropertyCaseId, CaseAction.Modify, cancellationToken);
        var intake = await cases.GetIntakeAsync(command.PropertyCaseId, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");
        var validated = await RequireValidatedParcelAsync(intake, cancellationToken);

        await using var buffer = new MemoryStream();
        await command.Content.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();
        LandRegistryPdfValidator.Validate(bytes, command.DeclaredContentType);
        var fileName = LandRegistryPdfValidator.SanitizeFileName(command.OriginalFileName);
        var hash = ContentHash.Sha256(Convert.ToHexString(SHA256.HashData(bytes)));
        if (await cases.HasPrivateEvidenceHashAsync(intake.Id, hash.ToString(), cancellationToken))
        {
            throw new ConflictException("DuplicateLandRegistryExtract", "This land-registry extract is already attached to the case.");
        }

        using var extractStream = new MemoryStream(bytes, writable: false);
        var parsed = parser.Parse(extractor.Extract(extractStream));
        parsed = parsed with { Metadata = parsed.Metadata with { ExtractedAt = clock.UtcNow } };
        var gate = CadastralIdentityGate.Evaluate(parsed.CadastralIdentity, validated);
        var now = clock.UtcNow;
        var sourceId = Guid.NewGuid();
        var evidenceId = Guid.NewGuid();
        var asset = await assets.CreateAsync(
            new AssetWriteRequest(
                Guid.NewGuid(),
                AssetCustodyKind.PropertyCase,
                null,
                intake.Id,
                AssetPurpose.LandRegistryExtract,
                LandRegistryPdfValidator.PdfContentType,
                fileName,
                actor.AccountId),
            new MemoryStream(bytes, writable: false),
            cancellationToken);

        var payload = new LandRegistryExtractEvidencePayload(
            asset.Id,
            fileName,
            LandRegistryPdfValidator.PdfContentType,
            asset.ByteSize,
            gate.IsMatch,
            parsed.CadastralIdentity.Gush,
            parsed.CadastralIdentity.Parcel,
            parsed.CadastralIdentity.SubParcel,
            parsed.SectionCoverage.ToDictionary(kv => kv.Key, kv => kv.Value));
        var source = new SourceRecord
        {
            Id = sourceId,
            PropertyCaseId = intake.Id,
            Kind = SourceKind.LandRegistry,
            Channel = SourceChannel.UserProvided,
            AuthorityClass = AuthorityClass.OfficialRegistry,
            Name = "Israel Ministry of Justice land registry extract",
            Locator = new SourceLocator($"land-registry-extract:{evidenceId:N}"),
            RetrievedAt = now
        };
        var evidence = new EvidenceRecord
        {
            Id = evidenceId,
            PropertyCaseId = intake.Id,
            SourceId = sourceId,
            ContentType = EvidenceContentType.Pdf,
            ContentHash = hash,
            RawPayloadJson = FactPayloadSerializer.Serialize(payload),
            ParserId = parser.ParserId,
            ParserVersion = parser.ParserVersion,
            RetrievedAt = now,
            Source = source
        };
        await cases.AddEvidenceAsync(source, evidence, cancellationToken);

        IReadOnlyList<Fact> facts = [];
        if (gate.IsMatch)
        {
            facts = OfficialTabuFactMapper.ToAuthoritativeFacts(intake.Id, evidenceId, parsed, now);
            if (facts.All(f => f.Type != FactType.RegisteredOwnership))
            {
                throw new UnprocessableException("ParseFailed", "The land-registry extract could not be parsed into facts.");
            }

            await cases.AddFactsAsync(intake.Id, facts, cancellationToken);
        }

        await audit.WriteAsync(new SecurityAuditEvent
        {
            Id = Guid.NewGuid(),
            At = now,
            ActorAccountId = actor.AccountId,
            Action = SecurityAuditAction.LandRegistryExtractUploaded,
            PropertyCaseId = intake.Id
        }, cancellationToken);

        logger.LogInformation(
            "Official Tabu extract stored. CaseId={CaseId} EvidenceId={EvidenceId} IdentityAccepted={IdentityAccepted} ParsedGush={ParsedGush} ParsedParcel={ParsedParcel} ParsedSubParcel={ParsedSubParcel}",
            intake.Id,
            evidenceId,
            gate.IsMatch,
            parsed.CadastralIdentity.Gush,
            parsed.CadastralIdentity.Parcel,
            parsed.CadastralIdentity.SubParcel);

        if (!gate.IsMatch)
        {
            throw new UnprocessableException(
                "CadastralIdentityMismatch",
                "The land-registry extract cadastral identity does not match the validated parcel for this case.");
        }

        return ToDto(evidence, payload, facts.Select(f => f.Type.ToString()).ToArray(), parsed.SectionCoverage);
    }

    internal static LandRegistryExtractMetadataDto ToDto(
        EvidenceRecord evidence,
        LandRegistryExtractEvidencePayload payload,
        IReadOnlyList<string> factTypes,
        IReadOnlyDictionary<string, string> coverage) =>
        new(
            evidence.Id,
            evidence.ContentType.ToString(),
            evidence.ContentHash.ToString(),
            payload.OriginalFileName,
            evidence.RetrievedAt,
            evidence.Source.Name,
            evidence.Source.AuthorityClass,
            evidence.Source.Channel,
            evidence.ParserId,
            evidence.ParserVersion,
            payload.IdentityAccepted,
            payload.ParsedGush,
            payload.ParsedParcel,
            payload.ParsedSubParcel,
            factTypes,
            coverage);

    private async Task<CadastralParcelIdentity> RequireValidatedParcelAsync(
        Domain.Cases.PropertyCaseIntake intake,
        CancellationToken cancellationToken)
    {
        if (intake.ResolvedParcelSpatialEntityId is null)
        {
            throw new ConflictException("ParcelIdentityRequired", "Official Tabu ingest requires a cadastral-validated parcel.");
        }

        var parcel = await spatial.GetEntityAsync(intake.ResolvedParcelSpatialEntityId.Value, cancellationToken)
            ?? throw new ConflictException("ParcelIdentityRequired", "Official Tabu ingest requires a cadastral-validated parcel.");
        if (parcel.Kind != SpatialEntityKind.Parcel
            || !CadastralIdentityGate.TryParseParcelNaturalKey(parcel.NaturalKey, out var gush, out var parcelNumber))
        {
            throw new UnprocessableException("InvalidParcelKey", "Resolved parcel natural key is invalid.");
        }

        return CadastralParcelIdentity.Create(gush, "0", parcelNumber);
    }
}

public sealed class GetLandRegistryExtract(
    ICaseAccessEvaluator access,
    IPropertyCaseRepository cases)
{
    public async Task<LandRegistryExtractMetadataDto> ExecuteAsync(
        Guid propertyCaseId,
        Guid evidenceId,
        CancellationToken cancellationToken)
    {
        await access.RequireAsync(propertyCaseId, CaseAction.Read, cancellationToken);
        var evidence = (await cases.GetEvidenceAsync(propertyCaseId, cancellationToken))
            .FirstOrDefault(e => e.Id == evidenceId)
            ?? throw new NotFoundException("EvidenceNotFound", "Land-registry extract was not found.");
        if (evidence.ContentType != EvidenceContentType.Pdf)
        {
            throw new NotFoundException("EvidenceNotFound", "Land-registry extract was not found.");
        }

        var payload = FactPayloadSerializer.Deserialize<LandRegistryExtractEvidencePayload>(evidence.RawPayloadJson);
        return IngestOfficialLandRegistryExtract.ToDto(evidence, payload, Array.Empty<string>(), payload.SectionCoverage ?? new Dictionary<string, string>());
    }
}

public sealed class GetLandRegistryExtractContent(
    ICaseAccessEvaluator access,
    IPropertyCaseRepository cases,
    IAssetStore assets)
{
    public async Task<LandRegistryExtractDownload> ExecuteAsync(
        Guid propertyCaseId,
        Guid evidenceId,
        CancellationToken cancellationToken)
    {
        await access.RequireAsync(propertyCaseId, CaseAction.Read, cancellationToken);
        var evidence = (await cases.GetEvidenceAsync(propertyCaseId, cancellationToken))
            .FirstOrDefault(e => e.Id == evidenceId)
            ?? throw new NotFoundException("EvidenceNotFound", "Land-registry extract was not found.");
        if (evidence.ContentType != EvidenceContentType.Pdf)
        {
            throw new NotFoundException("EvidenceNotFound", "Land-registry extract was not found.");
        }

        var payload = FactPayloadSerializer.Deserialize<LandRegistryExtractEvidencePayload>(evidence.RawPayloadJson);
        var asset = await assets.GetAsync(payload.AssetId, cancellationToken)
            ?? throw new NotFoundException("EvidenceNotFound", "Land-registry extract was not found.");
        if (asset.PropertyCaseId != propertyCaseId
            || asset.Purpose != AssetPurpose.LandRegistryExtract
            || asset.CustodyKind != AssetCustodyKind.PropertyCase)
        {
            throw new NotFoundException("EvidenceNotFound", "Land-registry extract was not found.");
        }

        var metadata = IngestOfficialLandRegistryExtract.ToDto(evidence, payload, Array.Empty<string>(), payload.SectionCoverage ?? new Dictionary<string, string>());
        return new LandRegistryExtractDownload(
            await assets.OpenReadAsync(asset.Id, cancellationToken),
            asset.ContentType,
            payload.OriginalFileName,
            metadata);
    }
}
