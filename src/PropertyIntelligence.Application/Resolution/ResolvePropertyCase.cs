using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Application.Resolution;

public sealed record ResolvePropertyResult(
    AddressResolutionStatus Status,
    Guid? PropertyId,
    Guid? ParcelSpatialEntityId,
    Guid? SubParcelSpatialEntityId,
    IReadOnlyList<AddressParcelCandidate> Candidates);

public sealed class ResolvePropertyCase
{
    private readonly ICaseAccessEvaluator _access;
    private readonly IPropertyCaseRepository _cases;
    private readonly ISpatialKnowledgeRepository _spatial;
    private readonly ISharedKnowledgeWriter _writer;
    private readonly IAddressResolver _addressResolver;
    private readonly ValidateAndBindCadastralParcel _validateCadastre;
    private readonly ILandRegistryParser _parser;
    private readonly IClock _clock;

    public ResolvePropertyCase(
        ICaseAccessEvaluator access,
        IPropertyCaseRepository cases,
        ISpatialKnowledgeRepository spatial,
        ISharedKnowledgeWriter writer,
        IAddressResolver addressResolver,
        ValidateAndBindCadastralParcel validateCadastre,
        ILandRegistryParser parser,
        IClock clock)
    {
        _access = access;
        _cases = cases;
        _spatial = spatial;
        _writer = writer;
        _addressResolver = addressResolver;
        _validateCadastre = validateCadastre;
        _parser = parser;
        _clock = clock;
    }

    public async Task<ResolvePropertyResult> ExecuteAsync(Guid propertyCaseId, CancellationToken cancellationToken)
    {
        await _access.RequireAsync(propertyCaseId, CaseAction.Modify, cancellationToken);
        var intake = await _cases.GetIntakeAsync(propertyCaseId, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");

        var tabuParcel = await TryReadTabuParcelAsync(propertyCaseId, cancellationToken);
        if (tabuParcel is not null)
        {
            return await BindFromSubParcelAsync(intake.Id, tabuParcel, cancellationToken);
        }

        var resolution = await _addressResolver.ResolveAsync(intake.Address, cancellationToken);
        if (resolution.Status == AddressResolutionStatus.Unique && resolution.Candidates.Count == 1)
        {
            var candidate = resolution.Candidates[0];
            var cadastre = await _validateCadastre.ExecuteAsync(
                propertyCaseId,
                CadastralParcelIdentity.Create(candidate.Block, "0", candidate.Parcel),
                cancellationToken);
            if (!cadastre.Validation.IsValidated || cadastre.ParcelSpatialEntityId is null)
            {
                return new ResolvePropertyResult(
                    AddressResolutionStatus.Unique,
                    null,
                    null,
                    null,
                    resolution.Candidates);
            }

            return new ResolvePropertyResult(
                AddressResolutionStatus.Unique,
                null,
                cadastre.ParcelSpatialEntityId,
                null,
                resolution.Candidates);
        }

        if (resolution.Status == AddressResolutionStatus.Ambiguous)
        {
            var now = _clock.UtcNow;
            var finding = Finding.Create(
                intake.Id,
                FindingCode.AddressResolvedToMultipleParcels,
                FindingSeverity.ReviewRequired,
                "AddressResolutionRule",
                "1.0",
                FindingExplanation.Create(
                    "AddressMapsToMultipleParcels",
                    new
                    {
                        candidateCount = resolution.Candidates.Count,
                        note = "The address resolved to multiple parcels. No unit Property was created. Spatial overlap of planning records is not evaluated until a unique parcel is known."
                    }),
                [],
                [],
                now);
            await _cases.ReplaceFindingsAsync(intake.Id, [finding], cancellationToken);
        }

        return new ResolvePropertyResult(resolution.Status, null, null, null, resolution.Candidates);
    }

    private async Task<ResolvePropertyResult> BindFromSubParcelAsync(Guid caseId, ParcelRef parcelRef, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var existing = await _spatial.GetPropertyByParcelRefAsync(parcelRef.Block, parcelRef.Parcel, parcelRef.SubParcel, cancellationToken);
        if (existing is not null)
        {
            var sub = await _spatial.GetEntityAsync(existing.SpatialEntityId, cancellationToken)
                ?? throw new InvalidOperationException("Property spatial entity is missing.");
            var included = (await _spatial.GetCurrentRelationsFromAsync(sub.Id, cancellationToken))
                .First(r => r.RelationType == SpatialRelationType.IncludedIn);
            await _spatial.SetCasePropertyAsync(caseId, existing.Id, included.ToEntityId, cancellationToken);
            return new ResolvePropertyResult(
                AddressResolutionStatus.Unique,
                existing.Id,
                included.ToEntityId,
                sub.Id,
                [new AddressParcelCandidate(parcelRef.Block, parcelRef.Parcel, null, null)]);
        }

        var cadastre = await _validateCadastre.ExecuteAsync(
            caseId,
            CadastralParcelIdentity.Create(parcelRef.Block, "0", parcelRef.Parcel),
            cancellationToken);
        if (!cadastre.Validation.IsValidated || cadastre.ParcelSpatialEntityId is null)
        {
            throw new UnprocessableException(
                "CadastralParcelNotValidated",
                $"Tabu cadastral identity {parcelRef.Block}/{parcelRef.Parcel} was not validated against the official cadastral source ({cadastre.Status}).");
        }

        var parcel = await _spatial.GetEntityAsync(cadastre.ParcelSpatialEntityId.Value, cancellationToken)
            ?? throw new InvalidOperationException("Validated parcel spatial entity is missing.");
        var subParcel = await _writer.GetOrCreateEntityAsync(
            SpatialEntityKind.SubParcel,
            SpatialEntity.SubParcelKey(parcelRef.Block, parcelRef.Parcel, parcelRef.SubParcel),
            SpatialEntity.SubParcelKey(parcelRef.Block, parcelRef.Parcel, parcelRef.SubParcel),
            now,
            cancellationToken);
        await EnsureIncludedInAsync(subParcel, parcel, now, cancellationToken);

        var property = await _spatial.AddPropertyAsync(
            new PropertyIdentity
            {
                Id = Guid.NewGuid(),
                SpatialEntityId = subParcel.Id,
                Block = parcelRef.Block,
                Parcel = parcelRef.Parcel,
                SubParcel = parcelRef.SubParcel,
                CreatedAt = now
            },
            cancellationToken);
        await _spatial.SetCasePropertyAsync(caseId, property.Id, parcel.Id, cancellationToken);
        return new ResolvePropertyResult(
            AddressResolutionStatus.Unique,
            property.Id,
            parcel.Id,
            subParcel.Id,
            [new AddressParcelCandidate(parcelRef.Block, parcelRef.Parcel, null, null)]);
    }

    private async Task EnsureIncludedInAsync(SpatialEntity subParcel, SpatialEntity parcel, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var current = await _spatial.GetCurrentRelationsFromAsync(subParcel.Id, cancellationToken);
        if (current.Any(r => r.RelationType == SpatialRelationType.IncludedIn && r.ToEntityId == parcel.Id))
        {
            return;
        }

        var payload = FactPayloadSerializer.Serialize(new
        {
            from = subParcel.NaturalKey,
            to = parcel.NaturalKey,
            method = SpatialRelationMethod.CadastralHierarchy.ToString()
        });
        var hash = ContentHash.Sha256(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))));
        var existing = await _writer.FindEvidenceByHashAsync(hash.ToString(), cancellationToken);
        EvidenceRecord evidence;
        if (existing is not null)
        {
            evidence = existing;
        }
        else
        {
            var sourceId = Guid.NewGuid();
            var evidenceId = Guid.NewGuid();
            var source = new SourceRecord
            {
                Id = sourceId,
                SpatialEntityId = subParcel.Id,
                Kind = SourceKind.Other,
                Channel = SourceChannel.ManualEntry,
                AuthorityClass = AuthorityClass.Unknown,
                Name = "CadastralKeyHierarchy",
                Locator = new SourceLocator($"{subParcel.NaturalKey}->{parcel.NaturalKey}"),
                RetrievedAt = now
            };
            evidence = new EvidenceRecord
            {
                Id = evidenceId,
                SpatialEntityId = subParcel.Id,
                SourceId = sourceId,
                ContentType = EvidenceContentType.Json,
                ContentHash = hash,
                RawPayloadJson = payload,
                ParserId = "CadastralKeyHierarchy",
                ParserVersion = "1.0",
                RetrievedAt = now,
                Source = source
            };
            evidence = await _writer.AddSharedEvidenceAsync(source, evidence, cancellationToken);
        }

        await _writer.AddCurrentRelationAsync(
            new SpatialEntityRelation
            {
                Id = Guid.NewGuid(),
                FromEntityId = subParcel.Id,
                ToEntityId = parcel.Id,
                RelationType = SpatialRelationType.IncludedIn,
                Method = SpatialRelationMethod.CadastralHierarchy,
                SpatialPredicate = null,
                EvidenceId = evidence.Id,
                AssertedAt = now
            },
            cancellationToken);
    }

    private async Task<ParcelRef?> TryReadTabuParcelAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var facts = await _cases.GetFactsAsync(caseId, cancellationToken);
        var identity = facts.FirstOrDefault(f => f.Type == FactType.ParcelIdentity);
        if (identity is not null)
        {
            var payload = identity.Payload<ParcelIdentityPayload>();
            return ParcelRef.Create(payload.Block, payload.Parcel, payload.SubParcel);
        }

        var evidence = await _cases.GetEvidenceAsync(caseId, cancellationToken);
        foreach (var item in evidence.Where(e => e.Source.Kind == SourceKind.LandRegistry))
        {
            try
            {
                return _parser.Parse(item.RawPayloadJson).Parcel;
            }
            catch (Exception ex) when (ex is UnprocessableException or JsonException or ArgumentException)
            {
                // Resolution peeks at Tabu; analysis remains the fact writer.
            }
        }

        return null;
    }
}
