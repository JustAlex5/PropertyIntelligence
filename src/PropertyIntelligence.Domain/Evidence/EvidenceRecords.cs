namespace PropertyIntelligence.Domain.Evidence;

public sealed record SourceLocator(string? Value);

public sealed record ContentHash(string Algorithm, string Hex)
{
    public static ContentHash Sha256(string hex) => new("sha256", hex.ToLowerInvariant());

    public override string ToString() => $"{Algorithm}:{Hex}";
}

public sealed class SourceRecord
{
    public required Guid Id { get; init; }
    public Guid? PropertyCaseId { get; init; }
    public Guid? SpatialEntityId { get; init; }
    public required SourceKind Kind { get; init; }
    public required SourceChannel Channel { get; init; }
    public required AuthorityClass AuthorityClass { get; init; }
    public required string Name { get; init; }
    public SourceLocator? Locator { get; init; }
    public required DateTimeOffset RetrievedAt { get; init; }
}

public sealed class EvidenceRecord
{
    public required Guid Id { get; init; }
    public Guid? PropertyCaseId { get; init; }
    public Guid? SpatialEntityId { get; init; }
    public required Guid SourceId { get; init; }
    public required EvidenceContentType ContentType { get; init; }
    public required ContentHash ContentHash { get; init; }
    public required string RawPayloadJson { get; init; }
    public string? ParserId { get; init; }
    public string? ParserVersion { get; init; }
    public required DateTimeOffset RetrievedAt { get; init; }
    public required SourceRecord Source { get; init; }
}
