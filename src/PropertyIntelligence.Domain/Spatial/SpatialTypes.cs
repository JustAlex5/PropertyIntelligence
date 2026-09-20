namespace PropertyIntelligence.Domain.Spatial;

public sealed class SpatialEntity
{
    public required Guid Id { get; init; }
    public required SpatialEntityKind Kind { get; init; }
    public required string NaturalKey { get; init; }
    public string? DisplayName { get; init; }
    public string? GeometryWkt { get; init; }
    public int? GeometrySrid { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }

    public static string SubParcelKey(string block, string parcel, string subParcel) =>
        $"{block}/{parcel}/{subParcel}";

    public static string ParcelKey(string block, string parcel) => $"{block}/{parcel}";

    public static string PlanKey(string mpId) => $"xplan:mp_id:{mpId}";

    public static string UrbanRenewalProjectKey(string mithamId) => $"moch:mitham:{mithamId}";
}

public sealed class SpatialEntityRelation
{
    public required Guid Id { get; init; }
    public required Guid FromEntityId { get; init; }
    public required Guid ToEntityId { get; init; }
    public required SpatialRelationType RelationType { get; init; }
    public required SpatialRelationMethod Method { get; init; }
    public string? SpatialPredicate { get; init; }
    public required Guid EvidenceId { get; init; }
    public required DateTimeOffset AssertedAt { get; init; }
    public Guid? SupersededById { get; init; }
}

public sealed record RelevanceStep(
    SpatialEntityKind FromKind,
    string FromKey,
    SpatialRelationType Relation,
    SpatialEntityKind ToKind,
    string ToKey,
    SpatialRelationMethod Method,
    string? Predicate);

public sealed class PropertyIdentity
{
    public required Guid Id { get; init; }
    public required Guid SpatialEntityId { get; init; }
    public required string Block { get; init; }
    public required string Parcel { get; init; }
    public required string SubParcel { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}

public static class SpatialPredicates
{
    public const string StIntersects = "ST_Intersects";
}

public static class ActivePlanningStations
{
    public static readonly IReadOnlySet<string> WatchList = new HashSet<string>(StringComparer.Ordinal)
    {
        "הפקדה להתנגדויות/השגות",
        "דיון בהתנגדויות ותיקונים",
        "בהליך אישור",
        "בבדיקה תכנונית"
    };

    public static bool IsActiveProcedure(string? stationDesc) =>
        !string.IsNullOrWhiteSpace(stationDesc) && WatchList.Contains(stationDesc);
}
