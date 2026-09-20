using PropertyIntelligence.Application.Resolution;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Reports;

namespace PropertyIntelligence.Application.Reports;

internal static class DiscoveryKnowledge
{
    public static bool HasPrivateLandRegistry(
        IEnumerable<Fact> facts,
        IEnumerable<EvidenceRecord> evidence) =>
        facts.Any(DiscoveryProjection.IsPrivateTabuFact)
        || evidence.Any(DiscoveryProjection.IsPrivateLandRegistryEvidence);

    public static IReadOnlyList<Fact> PublicFacts(
        IEnumerable<Fact> sharedFacts,
        IEnumerable<Fact>? cadastralFacts = null) =>
        DiscoveryProjection.PublicFacts(
            sharedFacts.Concat(CadastralFacts(cadastralFacts)));

    public static IReadOnlyList<EvidenceRecord> PublicEvidence(
        IEnumerable<EvidenceRecord> sharedEvidence,
        IEnumerable<EvidenceRecord>? cadastralEvidence = null) =>
        DiscoveryProjection.PublicEvidence(
            sharedEvidence.Concat(CadastralEvidence(cadastralEvidence)));

    private static IEnumerable<Fact> CadastralFacts(IEnumerable<Fact>? facts) =>
        facts?.Where(f => f.Type == FactType.ParcelGeometry) ?? [];

    private static IEnumerable<EvidenceRecord> CadastralEvidence(IEnumerable<EvidenceRecord>? evidence) =>
        evidence?.Where(e =>
            e.Source.Kind == SourceKind.SurveyOfIsrael
            || string.Equals(e.ParserId, ValidateAndBindCadastralParcel.ParserId, StringComparison.Ordinal))
        ?? [];
}
