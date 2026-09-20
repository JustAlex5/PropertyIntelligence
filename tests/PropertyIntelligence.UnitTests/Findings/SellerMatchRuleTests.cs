using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Findings.Rules;

namespace PropertyIntelligence.UnitTests.Findings;

public sealed class SellerMatchRuleTests
{
    private readonly SellerMatchRule _rule = new();

    [Fact]
    public void Matching_names_produce_seller_matches_finding()
    {
        var fact = AnalysisFixture.Ownership("ישראל ישראלי");
        var findings = _rule.Evaluate(AnalysisFixture.Context("ישראל ישראלי", fact));

        var match = Assert.Single(findings);
        Assert.Equal(FindingCode.SellerMatchesRegisteredOwner, match.Code);
        Assert.Equal(FindingSeverity.Info, match.Severity);
        Assert.DoesNotContain(findings, f => f.Code == FindingCode.SellerDoesNotMatchRegisteredOwner);
        Assert.Contains(fact.Id, match.FactIds);
        Assert.NotEmpty(match.EvidenceIds);
    }

    [Fact]
    public void Extra_inner_spaces_still_match()
    {
        var fact = AnalysisFixture.Ownership("ישראל ישראלי");
        var findings = _rule.Evaluate(AnalysisFixture.Context("ישראל  ישראלי", fact));
        Assert.Equal(FindingCode.SellerMatchesRegisteredOwner, Assert.Single(findings).Code);
    }

    [Fact]
    public void Different_names_produce_mismatch_finding()
    {
        var fact = AnalysisFixture.Ownership("ישראל ישראלי");
        var findings = _rule.Evaluate(AnalysisFixture.Context("יוסף כהן", fact));
        var mismatch = Assert.Single(findings);
        Assert.Equal(FindingCode.SellerDoesNotMatchRegisteredOwner, mismatch.Code);
        Assert.Equal(FindingSeverity.ReviewRequired, mismatch.Severity);
    }

    [Fact]
    public void Placeholder_seller_does_not_create_mismatch()
    {
        var fact = AnalysisFixture.Ownership("ישראל ישראלי");
        var findings = _rule.Evaluate(AnalysisFixture.Context("Report E2E Seller", fact));
        Assert.Empty(findings);
    }

    [Fact]
    public void Missing_seller_does_not_create_mismatch()
    {
        var fact = AnalysisFixture.Ownership("ישראל ישראלי");
        var findings = _rule.Evaluate(AnalysisFixture.Context("Test Seller", fact));
        Assert.Empty(findings);
    }

    [Fact]
    public void Absent_seller_is_not_evaluable()
    {
        var fact = AnalysisFixture.Ownership("ישראל ישראלי");
        var findings = _rule.Evaluate(new AnalysisContext(Guid.NewGuid(), null, [fact], DateTimeOffset.UtcNow));
        Assert.Empty(findings);
    }

    [Fact]
    public void Does_not_emit_legal_validity_codes()
    {
        var findings = _rule.Evaluate(AnalysisFixture.Context("ישראל ישראלי", AnalysisFixture.Ownership("ישראל ישראלי")));
        Assert.All(findings, f =>
        {
            Assert.DoesNotContain("Safe", f.Code.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Valid", f.Code.ToString(), StringComparison.OrdinalIgnoreCase);
        });
    }
}
