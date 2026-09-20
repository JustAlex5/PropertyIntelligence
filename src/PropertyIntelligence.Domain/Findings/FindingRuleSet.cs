using PropertyIntelligence.Domain.Findings.Rules;

namespace PropertyIntelligence.Domain.Findings;

public static class FindingRuleSet
{
    public const string Version = "1.3";

    public static IReadOnlyList<IFindingRule> Phase1Rules { get; } =
    [
        new SellerMatchRule(),
        new RegisteredMortgageRule(),
        new CautionNoteRule()
    ];

    public static IReadOnlyList<IFindingRule> AllRules { get; } =
    [
        ..Phase1Rules,
        new IntersectingPlanRule(),
        new ActivePlanningProcedureRule(),
        new XplanCoverageLimitationRule(),
        new OfficiallyDeclaredUrbanRenewalComplexRule(),
        new PermitApplicationSpatiallyOverlapsParcelRule(),
        new IssuedBuildingPermitSpatiallyOverlapsParcelRule(),
        new ConstructionStartDateObservedRule(),
        new Tama38FlagOnMunicipalPermitRule(),
        new UrbanRenewalPermitCoverageLimitationRule()
    ];

    public static IReadOnlyList<IFindingRule> DiscoveryRules { get; } =
    [
        new IntersectingPlanRule(),
        new ActivePlanningProcedureRule(),
        new XplanCoverageLimitationRule()
    ];

    public static IReadOnlyList<Finding> Evaluate(AnalysisContext context) =>
        AllRules.SelectMany(rule => rule.Evaluate(context)).ToArray();

    public static IReadOnlyList<Finding> EvaluateDiscovery(AnalysisContext context)
    {
        var planningRan = context.Runs.Any(r =>
            r.Kind == CollectionKind.Planning
            && r.State is CollectionState.MatchFound or CollectionState.CollectedNoMatch or CollectionState.Failed);
        if (!planningRan)
        {
            return [];
        }

        return DiscoveryRules.SelectMany(rule => rule.Evaluate(context)).ToArray();
    }
}
