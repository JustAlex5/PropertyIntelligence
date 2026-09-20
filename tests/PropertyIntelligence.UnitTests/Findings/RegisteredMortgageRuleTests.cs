using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Findings.Rules;

namespace PropertyIntelligence.UnitTests.Findings;

public sealed class RegisteredMortgageRuleTests
{
    private readonly RegisteredMortgageRule _rule = new();

    [Fact]
    public void Registered_mortgage_fact_produces_finding()
    {
        var fact = AnalysisFixture.Encumbrance(EncumbranceKind.Mortgage, rank: 1);
        var findings = _rule.Evaluate(AnalysisFixture.Context("ישראל ישראלי", fact));
        var finding = Assert.Single(findings);
        Assert.Equal(FindingCode.RegisteredMortgageFound, finding.Code);
        Assert.Equal(FindingSeverity.ReviewRequired, finding.Severity);
        Assert.Contains(fact.Id, finding.FactIds);
        Assert.NotEmpty(finding.EvidenceIds);
    }

    [Fact]
    public void Does_not_fire_without_mortgage()
    {
        var fact = AnalysisFixture.Encumbrance(EncumbranceKind.CautionNote, legalBasis: "126");
        var findings = _rule.Evaluate(AnalysisFixture.Context("ישראל ישראלי", fact));
        Assert.Empty(findings);
    }
}
