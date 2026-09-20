using System.Text.Json;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Findings.Rules;

namespace PropertyIntelligence.UnitTests.Findings;

public sealed class CautionNoteRuleTests
{
    private readonly CautionNoteRule _rule = new();

    [Fact]
    public void Section_126_caution_note_produces_finding()
    {
        var fact = AnalysisFixture.Encumbrance(EncumbranceKind.CautionNote, legalBasis: "126");
        var findings = _rule.Evaluate(AnalysisFixture.Context("ישראל ישראלי", fact));
        var finding = Assert.Single(findings);
        Assert.Equal(FindingCode.CautionNoteFound, finding.Code);
        Assert.Equal(FindingSeverity.ReviewRequired, finding.Severity);
        Assert.Equal("126", finding.Explanation.Parameters.GetProperty("legalBasis").GetString());
        Assert.Contains(fact.Id, finding.FactIds);
        Assert.NotEmpty(finding.EvidenceIds);
    }

    [Fact]
    public void Does_not_fire_for_mortgage_only()
    {
        var findings = _rule.Evaluate(AnalysisFixture.Context("ישראל ישראלי", AnalysisFixture.Encumbrance(EncumbranceKind.Mortgage, rank: 1)));
        Assert.Empty(findings);
    }
}
