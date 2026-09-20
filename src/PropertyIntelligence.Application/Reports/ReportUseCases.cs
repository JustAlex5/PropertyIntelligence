using System.Text.Json;
using System.Text.Json.Serialization;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.LandRegistry;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Reports;

namespace PropertyIntelligence.Application.Reports;

public sealed class GenerateReport
{
    public static readonly JsonSerializerOptions SnapshotOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false
    };

    private readonly ICaseAccessEvaluator _access;
    private readonly ICurrentActorAccessor _actor;
    private readonly IPropertyCaseRepository _repository;
    private readonly ICurrentEligibleSharedKnowledge _eligible;
    private readonly ISpatialKnowledgeRepository _spatial;
    private readonly ISecurityAudit _audit;
    private readonly IClock _clock;
    private readonly ReportSnapshotBuilder _builder = new();

    public GenerateReport(
        ICaseAccessEvaluator access,
        ICurrentActorAccessor actor,
        IPropertyCaseRepository repository,
        ICurrentEligibleSharedKnowledge eligible,
        ISpatialKnowledgeRepository spatial,
        ISecurityAudit audit,
        IClock clock)
    {
        _access = access;
        _actor = actor;
        _repository = repository;
        _eligible = eligible;
        _spatial = spatial;
        _audit = audit;
        _clock = clock;
    }

    public Task<StoredReport> ExecuteAsync(Guid propertyCaseId, CancellationToken cancellationToken) =>
        ExecuteAsync(propertyCaseId, ReportType.SpecificUnitDueDiligence, cancellationToken);

    public async Task<StoredReport> ExecuteAsync(
        Guid propertyCaseId,
        ReportType reportType,
        CancellationToken cancellationToken)
    {
        await _access.RequireAsync(propertyCaseId, CaseAction.GenerateReport, cancellationToken);
        var intake = await _repository.GetIntakeAsync(propertyCaseId, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");

        if (intake.Status != CaseStatus.Analyzed)
        {
            throw new ConflictException("CaseNotAnalyzed", "A report can be generated only after analysis.");
        }

        var now = _clock.UtcNow;
        var shared = await _eligible.GetAsync(propertyCaseId, now, cancellationToken);
        var snapshot = reportType == ReportType.Discovery
            ? await BuildDiscoveryAsync(propertyCaseId, intake, shared, now, cancellationToken)
            : await BuildSpecificUnitAsync(propertyCaseId, intake, shared, now, cancellationToken);
        var json = JsonSerializer.Serialize(snapshot, SnapshotOptions);
        await _repository.AddReportAsync(reportId: snapshot.Id, propertyCaseId, now, snapshot.SchemaVersion, FindingRuleSet.Version, json, cancellationToken);
        await _audit.WriteAsync(new SecurityAuditEvent
        {
            Id = Guid.NewGuid(),
            At = now,
            ActorAccountId = _actor.IsSet ? _actor.AccountId : null,
            Action = SecurityAuditAction.ReportGenerated,
            PropertyCaseId = propertyCaseId
        }, cancellationToken);
        return new StoredReport(snapshot.Id, propertyCaseId, now, json);
    }

    private async Task<ReportSnapshot> BuildSpecificUnitAsync(
        Guid propertyCaseId,
        Domain.Cases.PropertyCaseIntake intake,
        EligibleSharedKnowledge shared,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var privateFacts = await _repository.GetFactsAsync(propertyCaseId, cancellationToken);
        var findings = await _repository.GetFindingsAsync(propertyCaseId, cancellationToken);
        var privateEvidence = await _repository.GetEvidenceAsync(propertyCaseId, cancellationToken);
        var facts = privateFacts.Concat(shared.Facts).ToArray();
        var evidenceById = privateEvidence.Concat(shared.Evidence).GroupBy(e => e.Id).Select(g => g.First()).ToArray();
        return _builder.Build(new ReportBuildInput(
            Guid.NewGuid(),
            propertyCaseId,
            now,
            intake.Address,
            intake.Seller,
            facts,
            findings,
            evidenceById,
            shared.Relations,
            shared.Entities,
            await _repository.GetClaimsAsync(propertyCaseId, cancellationToken),
            await _repository.GetClaimAssessmentsAsync(propertyCaseId, cancellationToken),
            shared.CollectionRuns,
            shared.ObservedEvents,
            ReadTabuSectionCoverage(evidenceById)));
    }

    private async Task<ReportSnapshot> BuildDiscoveryAsync(
        Guid propertyCaseId,
        Domain.Cases.PropertyCaseIntake intake,
        EligibleSharedKnowledge shared,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (intake.ResolvedParcelSpatialEntityId is null)
        {
            throw new ConflictException("ParcelIdentityRequired", "Discovery requires a cadastral-validated parcel.");
        }

        var cadastral = await _spatial.GetReachableSharedKnowledgeAsync(null, intake.ResolvedParcelSpatialEntityId, cancellationToken);
        var facts = DiscoveryKnowledge.PublicFacts(shared.Facts, cadastral.Facts);
        var evidence = DiscoveryKnowledge.PublicEvidence(shared.Evidence, cadastral.Evidence);
        var parcel = await _spatial.GetEntityAsync(intake.ResolvedParcelSpatialEntityId.Value, cancellationToken);
        var context = new AnalysisContext(
            propertyCaseId,
            null,
            facts,
            now,
            shared.Relations,
            shared.Entities,
            [],
            shared.CollectionRuns,
            shared.ObservedEvents);
        var findings = FindingRuleSet.EvaluateDiscovery(context);
        return _builder.Build(new ReportBuildInput(
            Guid.NewGuid(),
            propertyCaseId,
            now,
            intake.Address,
            Seller: null,
            facts,
            findings,
            evidence,
            shared.Relations,
            shared.Entities,
            CaseClaims: [],
            ClaimAssessments: [],
            shared.CollectionRuns,
            shared.ObservedEvents)
        {
            ReportType = ReportType.Discovery,
            ResolvedParcel = parcel
        });
    }

    private static IReadOnlyDictionary<string, string>? ReadTabuSectionCoverage(IReadOnlyList<Domain.Evidence.EvidenceRecord> evidence)
    {
        foreach (var item in evidence.Where(e => e.ParserId == ReportCoverageComposer.OfficialTabuPdfParserId))
        {
            try
            {
                var payload = FactPayloadSerializer.Deserialize<LandRegistryExtractEvidencePayload>(item.RawPayloadJson);
                if (payload.SectionCoverage is { Count: > 0 })
                {
                    return payload.SectionCoverage;
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
            }
        }

        return null;
    }
}

public sealed class GetReport
{
    private readonly ICaseAccessEvaluator _access;
    private readonly IPropertyCaseRepository _repository;

    public GetReport(ICaseAccessEvaluator access, IPropertyCaseRepository repository)
    {
        _access = access;
        _repository = repository;
    }

    public async Task<StoredReport> ExecuteLatestAsync(Guid propertyCaseId, CancellationToken cancellationToken)
    {
        await _access.RequireAsync(propertyCaseId, CaseAction.Read, cancellationToken);
        return await _repository.GetLatestReportAsync(propertyCaseId, cancellationToken)
            ?? throw new NotFoundException("ReportNotFound", "Report was not found.");
    }

    public async Task<StoredReport> ExecuteAsync(Guid propertyCaseId, Guid reportId, CancellationToken cancellationToken)
    {
        await _access.RequireAsync(propertyCaseId, CaseAction.Read, cancellationToken);
        return await _repository.GetReportAsync(propertyCaseId, reportId, cancellationToken)
            ?? throw new NotFoundException("ReportNotFound", "Report was not found.");
    }
}
