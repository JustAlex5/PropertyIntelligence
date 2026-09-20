using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Findings;

namespace PropertyIntelligence.Application.Analysis;

public sealed record FindingListItem(
    Guid Id,
    string Code,
    string Severity,
    string RuleId,
    string RuleVersion,
    FindingExplanation Explanation,
    IReadOnlyList<FindingFactRef> Facts,
    IReadOnlyList<FindingEvidenceRef> Evidence);

public sealed record FindingFactRef(Guid Id, string Type);

public sealed record FindingEvidenceRef(Guid Id, string SourceName, string? AuthorityClass);

public sealed class GetFindings
{
    private readonly ICaseAccessEvaluator _access;
    private readonly IPropertyCaseRepository _repository;
    private readonly ISpatialKnowledgeRepository _spatial;

    public GetFindings(ICaseAccessEvaluator access, IPropertyCaseRepository repository, ISpatialKnowledgeRepository spatial)
    {
        _access = access;
        _repository = repository;
        _spatial = spatial;
    }

    public async Task<IReadOnlyList<FindingListItem>> ExecuteAsync(Guid propertyCaseId, CancellationToken cancellationToken)
    {
        await _access.RequireAsync(propertyCaseId, CaseAction.Read, cancellationToken);
        _ = await _repository.GetIntakeAsync(propertyCaseId, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");
        var findings = await _repository.GetFindingsAsync(propertyCaseId, cancellationToken);
        var factIds = findings.SelectMany(f => f.FactIds).Distinct().ToArray();
        var evidenceIds = findings.SelectMany(f => f.EvidenceIds).Distinct().ToArray();
        var facts = (await _spatial.GetFactsByIdsAsync(factIds, cancellationToken)).ToDictionary(f => f.Id);
        var evidence = (await _spatial.GetEvidenceByIdsAsync(evidenceIds, cancellationToken)).ToDictionary(e => e.Id);

        return findings.Select(finding => new FindingListItem(
            finding.Id,
            finding.Code.ToString(),
            finding.Severity.ToString(),
            finding.RuleId,
            finding.RuleVersion,
            finding.Explanation,
            finding.FactIds.Select(id => facts.TryGetValue(id, out var fact)
                ? new FindingFactRef(fact.Id, fact.Type.ToString())
                : new FindingFactRef(id, "Unknown")).ToArray(),
            finding.EvidenceIds.Select(id => evidence.TryGetValue(id, out var ev)
                ? new FindingEvidenceRef(ev.Id, ev.Source.Name, ev.Source.AuthorityClass.ToString())
                : new FindingEvidenceRef(id, "Unknown", null)).ToArray())).ToArray();
    }
}
