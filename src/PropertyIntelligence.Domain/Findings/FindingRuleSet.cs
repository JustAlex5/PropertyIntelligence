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

    public static IReadOnlyList<Finding> Evaluate(AnalysisContext context) =>
        AllRules.SelectMany(rule => rule.Evaluate(context)).ToArray();
}
