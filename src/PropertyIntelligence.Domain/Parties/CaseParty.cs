namespace PropertyIntelligence.Domain.Parties;

public sealed class CaseParty
{
    public required Guid Id { get; init; }
    public required Guid PropertyCaseId { get; init; }
    public required PartyRole Role { get; init; }
    public required PartyKind Kind { get; init; }
    public required string DisplayName { get; init; }
}
