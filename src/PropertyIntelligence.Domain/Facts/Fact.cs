using PropertyIntelligence.Domain.Evidence;

namespace PropertyIntelligence.Domain.Facts;

public sealed record FactEvidenceLink(Guid EvidenceId, FactEvidenceRole Role);

public sealed class Fact
{
    public required Guid Id { get; init; }
    public Guid? PropertyCaseId { get; init; }
    public Guid? SpatialEntityId { get; init; }
    public required FactType Type { get; init; }
    public required FactOrigin Origin { get; init; }
    public required VerificationStatus VerificationStatus { get; init; }
    public required string PayloadJson { get; init; }
    public required DateTimeOffset AssertedAt { get; init; }
    public Guid? SupersededByFactId { get; init; }
    public required IReadOnlyList<FactEvidenceLink> EvidenceLinks { get; init; }

    public IEnumerable<Guid> EvidenceIds => EvidenceLinks.Select(x => x.EvidenceId);

    public T Payload<T>() => FactPayloadSerializer.Deserialize<T>(PayloadJson);

    public static Fact Official(Guid caseId, FactType type, string payloadJson, Guid evidenceId, DateTimeOffset assertedAt) =>
        new()
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            Type = type,
            Origin = FactOrigin.OfficialRecord,
            VerificationStatus = VerificationStatus.AssertedFromOfficialRecord,
            PayloadJson = payloadJson,
            AssertedAt = assertedAt,
            EvidenceLinks = [new FactEvidenceLink(evidenceId, FactEvidenceRole.Primary)]
        };

    public static Fact Shared(
        Guid spatialEntityId,
        FactType type,
        FactOrigin origin,
        VerificationStatus verificationStatus,
        string payloadJson,
        Guid evidenceId,
        DateTimeOffset assertedAt) =>
        new()
        {
            Id = Guid.NewGuid(),
            SpatialEntityId = spatialEntityId,
            Type = type,
            Origin = origin,
            VerificationStatus = verificationStatus,
            PayloadJson = payloadJson,
            AssertedAt = assertedAt,
            EvidenceLinks = [new FactEvidenceLink(evidenceId, FactEvidenceRole.Primary)]
        };
}
