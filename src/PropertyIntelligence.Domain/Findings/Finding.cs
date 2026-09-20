using System.Text.Json;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Parties;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Domain.Findings;

public sealed record FindingExplanation(string Code, JsonElement Parameters)
{
    public static FindingExplanation Create(string code, object parameters) =>
        new(code, JsonSerializer.SerializeToElement(parameters, FactPayloadSerializer.Options));
}

public sealed class Finding
{
    public required Guid Id { get; init; }
    public required Guid PropertyCaseId { get; init; }
    public required FindingCode Code { get; init; }
    public required FindingSeverity Severity { get; init; }
    public required string RuleId { get; init; }
    public required string RuleVersion { get; init; }
    public required FindingExplanation Explanation { get; init; }
    public required IReadOnlyList<Guid> FactIds { get; init; }
    public required IReadOnlyList<Guid> EvidenceIds { get; init; }
    public IReadOnlyList<Guid> ClaimIds { get; init; } = [];
    public required DateTimeOffset CreatedAt { get; init; }

    public static Finding Create(
        Guid caseId,
        FindingCode code,
        FindingSeverity severity,
        string ruleId,
        string ruleVersion,
        FindingExplanation explanation,
        IReadOnlyList<Guid> factIds,
        IReadOnlyList<Guid> evidenceIds,
        DateTimeOffset createdAt,
        IReadOnlyList<Guid>? claimIds = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            Code = code,
            Severity = severity,
            RuleId = ruleId,
            RuleVersion = ruleVersion,
            Explanation = explanation,
            FactIds = factIds,
            EvidenceIds = evidenceIds,
            ClaimIds = claimIds ?? [],
            CreatedAt = createdAt
        };
}

public sealed record AnalysisContext(
    Guid PropertyCaseId,
    CaseParty? Seller,
    IReadOnlyList<Fact> Facts,
    DateTimeOffset EvaluatedAt,
    IReadOnlyList<SpatialEntityRelation>? Relations = null,
    IReadOnlyList<SpatialEntity>? SpatialEntities = null,
    IReadOnlyList<Claim>? Claims = null,
    IReadOnlyList<CollectionRun>? CollectionRuns = null,
    IReadOnlyList<ObservedEvent>? ObservedEvents = null)
{
    public IReadOnlyList<SpatialEntityRelation> RelevanceRelations => Relations ?? [];
    public IReadOnlyList<SpatialEntity> Entities => SpatialEntities ?? [];
    public IReadOnlyList<Claim> CaseClaims => Claims ?? [];
    public IReadOnlyList<CollectionRun> Runs => CollectionRuns ?? [];
    public IReadOnlyList<ObservedEvent> Events => ObservedEvents ?? [];
}

public interface IFindingRule
{
    string RuleId { get; }
    string Version { get; }
    IReadOnlyList<Finding> Evaluate(AnalysisContext context);
}
