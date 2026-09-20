using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;

namespace PropertyIntelligence.Domain.Reports;

public static class DiscoveryProjection
{
    public static bool IsPrivateTabuFact(Fact fact) =>
        fact.Type is FactType.ParcelIdentity
            or FactType.PropertyDescription
            or FactType.RegisteredOwnership
            or FactType.RegisteredUnitCharacteristics
            or FactType.RegisteredEncumbrance
            or FactType.RegisteredEasement
            or FactType.RegisteredRemark
            or FactType.EncumbranceAbsenceInExtract;

    public static bool IsPublicFact(Fact fact) => !IsPrivateTabuFact(fact);

    public static bool IsPrivateLandRegistryEvidence(EvidenceRecord evidence) =>
        evidence.Source.Kind == SourceKind.LandRegistry
        || string.Equals(evidence.ParserId, ReportCoverageComposer.OfficialTabuPdfParserId, StringComparison.Ordinal)
        || string.Equals(evidence.ParserId, ReportCoverageComposer.MockTabuParserId, StringComparison.Ordinal);

    public static bool IsPublicEvidence(EvidenceRecord evidence) => !IsPrivateLandRegistryEvidence(evidence);

    public static bool IsDiscoveryFinding(FindingCode code) =>
        code is FindingCode.IntersectingPlanFound
            or FindingCode.ActivePlanningProcedureFound
            or FindingCode.XplanCoverageLimitedToOnlinePlans
            or FindingCode.AddressResolvedToMultipleParcels;

    public static IReadOnlyList<Fact> PublicFacts(IEnumerable<Fact> facts) =>
        facts.Where(IsPublicFact).ToArray();

    public static IReadOnlyList<EvidenceRecord> PublicEvidence(IEnumerable<EvidenceRecord> evidence) =>
        evidence.Where(IsPublicEvidence).ToArray();

    public static IReadOnlyList<Finding> PublicFindings(IEnumerable<Finding> findings) =>
        findings.Where(f => IsDiscoveryFinding(f.Code)).ToArray();
}
