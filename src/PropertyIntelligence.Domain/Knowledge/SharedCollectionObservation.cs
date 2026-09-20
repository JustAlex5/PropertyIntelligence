namespace PropertyIntelligence.Domain.Knowledge;

public sealed class SharedCollectionObservation
{
    public required Guid Id { get; init; }
    public required KnowledgeSourceKey SourceKey { get; init; }
    public required Guid SpatialEntityId { get; init; }
    public required CollectionState Result { get; init; }
    public required DateTimeOffset CollectedAt { get; init; }
    public required string CollectorId { get; init; }
    public required string CollectorVersion { get; init; }
    public required string ParserId { get; init; }
    public required string ParserVersion { get; init; }
    public required string PolicyId { get; init; }
    public required string PolicyVersion { get; init; }
    public string? ResultFingerprint { get; init; }
    public string? ErrorCode { get; init; }
    public Guid? SupersededById { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }

    public bool IsSuccessful =>
        Result is CollectionState.MatchFound or CollectionState.CollectedNoMatch;
}

public static class KnowledgeSourceCatalog
{
    public const string XplanCollectorId = "XplanLayer1Collector";
    public const string MochCollectorId = "MochDeclaredComplexesCollector";
    public const string TelAvivPermitCollectorId = "TelAvivIView2Layer772Collector";
    public const string DefaultSemanticVersion = "1.0";

    public static KnowledgeSourceKey ForKind(CollectionKind kind) =>
        kind switch
        {
            CollectionKind.Planning => KnowledgeSourceKey.XplanLayer1,
            CollectionKind.UrbanRenewal => KnowledgeSourceKey.MochDeclaredComplexes,
            CollectionKind.Permits => KnowledgeSourceKey.TelAvivIView2Layer772,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown collection kind.")
        };

    public static CollectionKind ForSource(KnowledgeSourceKey source) =>
        source switch
        {
            KnowledgeSourceKey.XplanLayer1 => CollectionKind.Planning,
            KnowledgeSourceKey.MochDeclaredComplexes => CollectionKind.UrbanRenewal,
            KnowledgeSourceKey.TelAvivIView2Layer772 => CollectionKind.Permits,
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown knowledge source.")
        };
}

public static class CollectionResultFingerprint
{
    public static string Empty(KnowledgeSourceKey source) =>
        $"sha256:empty-result:{source}";

    public static string FromEvidenceHashes(IEnumerable<string> contentHashes)
    {
        var joined = string.Join("|", contentHashes.OrderBy(x => x, StringComparer.Ordinal));
        return string.IsNullOrEmpty(joined)
            ? "sha256:empty-result"
            : $"sha256:evidence:{joined}";
    }
}
