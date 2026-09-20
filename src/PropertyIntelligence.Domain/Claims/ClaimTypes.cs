using PropertyIntelligence.Domain.Findings;

namespace PropertyIntelligence.Domain.Claims;

public sealed class Claim
{
    public required Guid Id { get; init; }
    public required Guid PropertyCaseId { get; init; }
    public required ClaimType ClaimType { get; init; }
    public required string Statement { get; init; }
    public string? SubjectHint { get; init; }
    public required ClaimAssertedBy AssertedBy { get; init; }
    public required DateTimeOffset RecordedAt { get; init; }
    public Guid? SourceEvidenceId { get; init; }
    public string StructuredParametersJson { get; init; } = "{}";

    public static bool IsPinuiBinuiClaim(ClaimType type) =>
        type is ClaimType.UrbanRenewalClaim or ClaimType.PinuiBinuiUnderway;
}

public sealed class ClaimAssessment
{
    public required Guid Id { get; init; }
    public required Guid PropertyCaseId { get; init; }
    public required Guid ClaimId { get; init; }
    public required ClaimAssessmentStatus Status { get; init; }
    public required string RuleId { get; init; }
    public required string RuleVersion { get; init; }
    public required FindingExplanation Explanation { get; init; }
    public required IReadOnlyList<Guid> FactIds { get; init; }
    public required IReadOnlyList<Guid> EvidenceIds { get; init; }
    public FindingCode? EmittedFindingCode { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }

    public static ClaimAssessment Create(
        Guid caseId,
        Guid claimId,
        ClaimAssessmentStatus status,
        string ruleId,
        string ruleVersion,
        FindingExplanation explanation,
        DateTimeOffset createdAt,
        IReadOnlyList<Guid>? factIds = null,
        IReadOnlyList<Guid>? evidenceIds = null,
        FindingCode? emittedFindingCode = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            ClaimId = claimId,
            Status = status,
            RuleId = ruleId,
            RuleVersion = ruleVersion,
            Explanation = explanation,
            FactIds = factIds ?? [],
            EvidenceIds = evidenceIds ?? [],
            EmittedFindingCode = emittedFindingCode,
            CreatedAt = createdAt
        };

    public Finding? ToFinding()
    {
        if (EmittedFindingCode is not { } code)
        {
            return null;
        }

        var severity = code is FindingCode.SellerPinuiBinuiClaimPartiallySupported
            or FindingCode.SellerPinuiBinuiClaimNotSupportedByCollectedEvidence
            or FindingCode.SellerPermitTimingClaimUnableToVerify
            or FindingCode.SellerSigningClaimUnableToVerify
            ? FindingSeverity.ReviewRequired
            : FindingSeverity.Info;

        return Finding.Create(
            PropertyCaseId,
            code,
            severity,
            RuleId,
            RuleVersion,
            Explanation,
            FactIds,
            EvidenceIds,
            CreatedAt,
            [ClaimId]);
    }
}

public sealed class CollectionRun
{
    public required Guid Id { get; init; }
    public required Guid PropertyCaseId { get; init; }
    public required CollectionKind Kind { get; init; }
    public required CollectionState State { get; init; }
    public required DateTimeOffset RetrievedAt { get; init; }
    public required string SourceName { get; init; }
    public string? Note { get; init; }
    public int MatchCount { get; init; }
    public string? ErrorCode { get; init; }
    public CollectionAcquisition? Acquisition { get; init; }
    public Guid? SharedCollectionObservationId { get; init; }
    public string? CollectorId { get; init; }
    public string? CollectorVersion { get; init; }
    public string? ParserId { get; init; }
    public string? ParserVersion { get; init; }

    public static CollectionState StateFor(IReadOnlyList<CollectionRun> runs, CollectionKind kind) =>
        runs.FirstOrDefault(r => r.Kind == kind)?.State ?? CollectionState.NotCollected;
}

public sealed class ObservedEvent
{
    public required Guid Id { get; init; }
    public required Guid SpatialEntityId { get; init; }
    public required Guid EvidenceId { get; init; }
    public required DateTimeOffset ObservedAt { get; init; }
    public required ObservedMilestone Milestone { get; init; }
    public required string Label { get; init; }
}
