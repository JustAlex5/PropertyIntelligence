using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Parties;

namespace PropertyIntelligence.Domain.Cases;

public sealed class PropertyCaseIntake
{
    public required Guid Id { get; init; }
    public required CaseStatus Status { get; init; }
    public required PropertyAddress Address { get; init; }
    public ParcelRef? Parcel { get; init; }
    public Guid? PropertyId { get; init; }
    public Guid? ResolvedParcelSpatialEntityId { get; init; }
    public required CaseParty Seller { get; init; }
    public CaseAccessState AccessState { get; init; } = CaseAccessState.LegacyUnauthenticated;
    public Guid? OwnerAccountId { get; init; }
    public Guid? OwnerOrganizationId { get; init; }
    public Guid? CreatedByAccountId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }

    public CaseOwnerKind OwnerKind =>
        OwnerAccountId is not null ? CaseOwnerKind.Account
        : OwnerOrganizationId is not null ? CaseOwnerKind.Organization
        : CaseOwnerKind.None;
}
