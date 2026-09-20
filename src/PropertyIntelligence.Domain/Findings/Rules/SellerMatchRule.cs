using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Identity;

namespace PropertyIntelligence.Domain.Findings.Rules;

public sealed class SellerMatchRule : IFindingRule
{
    public string RuleId => "SellerMatchRule";
    public string Version => "1.1";

    public IReadOnlyList<Finding> Evaluate(AnalysisContext context)
    {
        if (!SellerIdentity.IsEvaluable(context.Seller?.DisplayName))
        {
            return [];
        }

        var sellerName = context.Seller!.DisplayName;
        var findings = new List<Finding>();
        foreach (var fact in context.Facts.Where(f => f.Type == FactType.RegisteredOwnership && f.Origin == FactOrigin.OfficialRecord))
        {
            var payload = fact.Payload<RegisteredOwnershipPayload>();
            var match = PersonName.EqualsNormalized(sellerName, payload.OwnerDisplayName);
            findings.Add(Finding.Create(
                context.PropertyCaseId,
                match ? FindingCode.SellerMatchesRegisteredOwner : FindingCode.SellerDoesNotMatchRegisteredOwner,
                match ? FindingSeverity.Info : FindingSeverity.ReviewRequired,
                RuleId,
                Version,
                FindingExplanation.Create(
                    match ? "SellerNameEqualsRegisteredOwner" : "SellerNameDoesNotEqualRegisteredOwner",
                    new Dictionary<string, string?>
                    {
                        ["sellerName"] = sellerName,
                        ["registeredOwnerName"] = payload.OwnerDisplayName
                    }),
                [fact.Id],
                fact.EvidenceIds.ToArray(),
                context.EvaluatedAt));
        }

        return findings;
    }
}
