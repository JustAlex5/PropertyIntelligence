using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Parties;

namespace PropertyIntelligence.UnitTests;

internal static class AnalysisFixture
{
    public static AnalysisContext Context(string sellerName, params Fact[] facts) =>
        new(
            Guid.NewGuid(),
            new CaseParty
            {
                Id = Guid.NewGuid(),
                PropertyCaseId = Guid.Empty,
                Role = PartyRole.Seller,
                Kind = PartyKind.Person,
                DisplayName = sellerName
            },
            facts,
            DateTimeOffset.UtcNow);

    public static Fact Ownership(string ownerName, Guid? evidenceId = null)
    {
        var evidence = evidenceId ?? Guid.NewGuid();
        return Fact.Official(
            Guid.NewGuid(),
            FactType.RegisteredOwnership,
            FactPayloadSerializer.Serialize(new RegisteredOwnershipPayload(ownerName, OwnershipShare.Create(1, 1), "apartment")),
            evidence,
            DateTimeOffset.UtcNow);
    }

    public static Fact Encumbrance(EncumbranceKind kind, int? rank = null, string? legalBasis = null)
    {
        var evidence = Guid.NewGuid();
        return Fact.Official(
            Guid.NewGuid(),
            FactType.RegisteredEncumbrance,
            FactPayloadSerializer.Serialize(new RegisteredEncumbrancePayload(kind, rank, legalBasis, null)),
            evidence,
            DateTimeOffset.UtcNow);
    }
}
