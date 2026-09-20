using PropertyIntelligence.Domain.Facts;

namespace PropertyIntelligence.Domain.Findings.Rules;

public sealed class RegisteredMortgageRule : IFindingRule
{
    public string RuleId => "RegisteredMortgageRule";
    public string Version => "1.0";

    public IReadOnlyList<Finding> Evaluate(AnalysisContext context)
    {
        var findings = new List<Finding>();
        foreach (var fact in OfficialEncumbrances(context, EncumbranceKind.Mortgage))
        {
            var payload = fact.Payload<RegisteredEncumbrancePayload>();
            findings.Add(Finding.Create(
                context.PropertyCaseId,
                FindingCode.RegisteredMortgageFound,
                FindingSeverity.ReviewRequired,
                RuleId,
                Version,
                FindingExplanation.Create(
                    "MortgageInOfficialExtract",
                    new Dictionary<string, string?> { ["rank"] = payload.Rank?.ToString() }),
                [fact.Id],
                fact.EvidenceIds.ToArray(),
                context.EvaluatedAt));
        }

        return findings;
    }

    internal static IEnumerable<Fact> OfficialEncumbrances(AnalysisContext context, EncumbranceKind kind) =>
        context.Facts.Where(f =>
            f.Type == FactType.RegisteredEncumbrance
            && f.Origin == FactOrigin.OfficialRecord
            && f.Payload<RegisteredEncumbrancePayload>().Kind == kind);
}
