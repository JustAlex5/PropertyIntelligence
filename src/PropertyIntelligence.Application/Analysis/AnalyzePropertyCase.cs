using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.LandRegistry;
using PropertyIntelligence.Application.Reports;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Assets;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Application.Analysis;

public sealed class AnalyzePropertyCase
{
    private readonly ICaseAccessEvaluator _access;
    private readonly IPropertyCaseRepository _repository;
    private readonly ICurrentEligibleSharedKnowledge _eligible;
    private readonly ILandRegistryParser _parser;
    private readonly IPdfDocumentExtractor _extractor;
    private readonly IOfficialTabuPdfParser _officialParser;
    private readonly IAssetStore _assets;
    private readonly ISpatialKnowledgeRepository _spatial;
    private readonly IClock _clock;

    public AnalyzePropertyCase(
        ICaseAccessEvaluator access,
        IPropertyCaseRepository repository,
        ICurrentEligibleSharedKnowledge eligible,
        ILandRegistryParser parser,
        IPdfDocumentExtractor extractor,
        IOfficialTabuPdfParser officialParser,
        IAssetStore assets,
        ISpatialKnowledgeRepository spatial,
        IClock clock)
    {
        _access = access;
        _repository = repository;
        _eligible = eligible;
        _parser = parser;
        _extractor = extractor;
        _officialParser = officialParser;
        _assets = assets;
        _spatial = spatial;
        _clock = clock;
    }

    public async Task<IReadOnlyList<Finding>> ExecuteAsync(Guid propertyCaseId, CancellationToken cancellationToken)
    {
        await _access.RequireAsync(propertyCaseId, CaseAction.Analyze, cancellationToken);
        var intake = await _repository.GetIntakeAsync(propertyCaseId, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");

        var evidence = await _repository.GetEvidenceAsync(propertyCaseId, cancellationToken);
        if (evidence.Count == 0)
        {
            throw new ConflictException("NoEvidence", "Analysis requires at least one evidence item.");
        }

        var facts = new List<Fact>();
        foreach (var item in evidence)
        {
            if (item.ContentType == EvidenceContentType.Json)
            {
                facts.AddRange(ParseMockJsonFacts(propertyCaseId, item));
                continue;
            }

            if (item.ContentType == EvidenceContentType.Pdf)
            {
                facts.AddRange(await ParseOfficialPdfFactsAsync(propertyCaseId, intake.ResolvedParcelSpatialEntityId, item, cancellationToken));
                continue;
            }

            throw new UnprocessableException("UnsupportedEvidenceContentType", "This evidence content type is not supported for analysis.");
        }

        if (facts.All(f => f.Type != FactType.RegisteredOwnership))
        {
            throw new UnprocessableException("ParseFailed", "The evidence could not be parsed into facts.");
        }

        var now = _clock.UtcNow;
        var shared = await _eligible.GetAsync(propertyCaseId, now, cancellationToken);
        var unionFacts = facts.Concat(shared.Facts).ToArray();
        var claims = await _repository.GetClaimsAsync(propertyCaseId, cancellationToken);
        var context = new AnalysisContext(
            propertyCaseId,
            intake.Seller,
            unionFacts,
            now,
            shared.Relations,
            shared.Entities,
            claims,
            shared.CollectionRuns,
            shared.ObservedEvents);
        var findings = FindingRuleSet.Evaluate(context).ToList();
        var assessments = ClaimAssessmentRuleSet.Evaluate(context);
        findings.AddRange(assessments.Select(a => a.ToFinding()).OfType<Finding>());

        var parcelPayload = facts.First(f => f.Type == FactType.ParcelIdentity).Payload<ParcelIdentityPayload>();
        var parcel = ParcelRef.Create(parcelPayload.Block, parcelPayload.Parcel, parcelPayload.SubParcel);

        await _repository.ReplaceFactsAsync(propertyCaseId, facts, cancellationToken);
        await _repository.ReplaceFindingsAsync(propertyCaseId, findings, cancellationToken);
        await _repository.ReplaceClaimAssessmentsAsync(propertyCaseId, assessments, cancellationToken);
        await _repository.UpdateParcelAndStatusAsync(propertyCaseId, parcel, CaseStatus.Analyzed, cancellationToken);
        return findings;
    }

    public async Task<IReadOnlyList<Finding>> ExecuteDiscoveryAsync(Guid propertyCaseId, CancellationToken cancellationToken)
    {
        await _access.RequireAsync(propertyCaseId, CaseAction.Analyze, cancellationToken);
        var intake = await _repository.GetIntakeAsync(propertyCaseId, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");
        if (intake.ResolvedParcelSpatialEntityId is null)
        {
            throw new ConflictException("ParcelIdentityRequired", "Discovery analysis requires a cadastral-validated parcel.");
        }

        var now = _clock.UtcNow;
        var shared = await _eligible.GetAsync(propertyCaseId, now, cancellationToken);
        var cadastral = await _spatial.GetReachableSharedKnowledgeAsync(null, intake.ResolvedParcelSpatialEntityId, cancellationToken);
        var publicFacts = DiscoveryKnowledge.PublicFacts(shared.Facts, cadastral.Facts);
        var context = new AnalysisContext(
            propertyCaseId,
            intake.Seller,
            publicFacts,
            now,
            shared.Relations,
            shared.Entities,
            [],
            shared.CollectionRuns,
            shared.ObservedEvents);
        var findings = FindingRuleSet.EvaluateDiscovery(context).ToList();

        var privateFacts = await _repository.GetFactsAsync(propertyCaseId, cancellationToken);
        var privateEvidence = await _repository.GetEvidenceAsync(propertyCaseId, cancellationToken);
        if (!DiscoveryKnowledge.HasPrivateLandRegistry(privateFacts, privateEvidence))
        {
            await _repository.ReplaceFindingsAsync(propertyCaseId, findings, cancellationToken);
        }

        await _repository.UpdateStatusAsync(propertyCaseId, CaseStatus.Analyzed, cancellationToken);
        return findings;
    }

    private IReadOnlyList<Fact> ParseMockJsonFacts(Guid propertyCaseId, EvidenceRecord item)
    {
        ParsedLandRegistry parsed;
        try
        {
            parsed = _parser.Parse(item.RawPayloadJson);
        }
        catch (Exception ex) when (ex is not UnprocessableException)
        {
            throw new UnprocessableException("ParseFailed", "The evidence could not be parsed into facts.");
        }

        var assertedAt = item.RetrievedAt;
        var facts = new List<Fact>
        {
            Fact.Official(
                propertyCaseId,
                FactType.ParcelIdentity,
                FactPayloadSerializer.Serialize(new ParcelIdentityPayload(parsed.Parcel.Block, parsed.Parcel.Parcel, parsed.Parcel.SubParcel)),
                item.Id,
                assertedAt),
            Fact.Official(
                propertyCaseId,
                FactType.PropertyDescription,
                FactPayloadSerializer.Serialize(new PropertyDescriptionPayload(parsed.Description)),
                item.Id,
                assertedAt),
            Fact.Official(
                propertyCaseId,
                FactType.RegisteredOwnership,
                FactPayloadSerializer.Serialize(new RegisteredOwnershipPayload(parsed.OwnerDisplayName, parsed.Share, parsed.Description)),
                item.Id,
                assertedAt)
        };

        foreach (var encumbrance in parsed.Encumbrances)
        {
            facts.Add(Fact.Official(
                propertyCaseId,
                FactType.RegisteredEncumbrance,
                FactPayloadSerializer.Serialize(encumbrance),
                item.Id,
                assertedAt));
        }

        foreach (var absent in parsed.AbsentInExtract)
        {
            facts.Add(Fact.Official(
                propertyCaseId,
                FactType.EncumbranceAbsenceInExtract,
                FactPayloadSerializer.Serialize(new EncumbranceAbsencePayload(absent)),
                item.Id,
                assertedAt));
        }

        return facts;
    }

    private async Task<IReadOnlyList<Fact>> ParseOfficialPdfFactsAsync(
        Guid propertyCaseId,
        Guid? resolvedParcelSpatialEntityId,
        EvidenceRecord item,
        CancellationToken cancellationToken)
    {
        if (resolvedParcelSpatialEntityId is null)
        {
            throw new ConflictException("ParcelIdentityRequired", "Official Tabu analysis requires a cadastral-validated parcel.");
        }

        var parcelEntity = await _spatial.GetEntityAsync(resolvedParcelSpatialEntityId.Value, cancellationToken)
            ?? throw new ConflictException("ParcelIdentityRequired", "Official Tabu analysis requires a cadastral-validated parcel.");
        if (!CadastralIdentityGate.TryParseParcelNaturalKey(parcelEntity.NaturalKey, out var gush, out var parcelNumber))
        {
            throw new UnprocessableException("InvalidParcelKey", "Resolved parcel natural key is invalid.");
        }

        var payload = FactPayloadSerializer.Deserialize<LandRegistryExtractEvidencePayload>(item.RawPayloadJson);
        var asset = await _assets.GetAsync(payload.AssetId, cancellationToken)
            ?? throw new UnprocessableException("ParseFailed", "The land-registry extract asset is missing.");
        if (asset.PropertyCaseId != propertyCaseId
            || asset.Purpose != AssetPurpose.LandRegistryExtract
            || asset.CustodyKind != AssetCustodyKind.PropertyCase)
        {
            throw new UnprocessableException("ParseFailed", "The land-registry extract asset is not case-private.");
        }

        await using var stream = await _assets.OpenReadAsync(asset.Id, cancellationToken);
        var parsed = _officialParser.Parse(_extractor.Extract(stream));
        var gate = CadastralIdentityGate.Evaluate(
            parsed.CadastralIdentity,
            CadastralParcelIdentity.Create(gush, "0", parcelNumber));
        if (!gate.IsMatch)
        {
            throw new UnprocessableException(
                "CadastralIdentityMismatch",
                "The land-registry extract cadastral identity does not match the validated parcel for this case.");
        }

        return OfficialTabuFactMapper.ToAuthoritativeFacts(propertyCaseId, item.Id, parsed, item.RetrievedAt);
    }
}
