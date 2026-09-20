using PropertyIntelligence.Domain.Facts;

namespace PropertyIntelligence.Domain.Findings.Rules;

public sealed class CautionNoteRule : IFindingRule
{
    public string RuleId => "CautionNoteRule";
    public string Version => "1.0";

    public IReadOnlyList<Finding> Evaluate(AnalysisContext context)
    {
        var findings = new List<Finding>();
        foreach (var fact in RegisteredMortgageRule.OfficialEncumbrances(context, EncumbranceKind.CautionNote))
        {
            var payload = fact.Payload<RegisteredEncumbrancePayload>();
            findings.Add(Finding.Create(
                context.PropertyCaseId,
                FindingCode.CautionNoteFound,
                FindingSeverity.ReviewRequired,
                RuleId,
                Version,
                FindingExplanation.Create(
                    "CautionNoteInOfficialExtract",
                    new Dictionary<string, string?> { ["legalBasis"] = payload.LegalBasis }),
                [fact.Id],
                fact.EvidenceIds.ToArray(),
                context.EvaluatedAt));
        }

        return findings;
    }
}
