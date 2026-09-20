using System.Text.Json;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Findings.Rules;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.UnitTests.Findings;

public sealed class PlanningRulesTests
{
    [Fact]
    public void Intersecting_plan_includes_relevance_chain_and_does_not_claim_applicability()
    {
        var (context, identity) = PlanningAnalysis.ApprovedPlan();
        var findings = new IntersectingPlanRule().Evaluate(context);
        var finding = Assert.Single(findings);

        Assert.Equal(FindingCode.IntersectingPlanFound, finding.Code);
        Assert.Equal(FindingSeverity.Info, finding.Severity);
        Assert.Contains(identity.Id, finding.FactIds);
        Assert.Equal("PlanSpatiallyIntersectsParcel", finding.Explanation.Code);
        var json = finding.Explanation.Parameters.GetRawText();
        Assert.Contains("intersects", json, StringComparison.Ordinal);
        Assert.Contains("notInferredFromGeometry", json, StringComparison.Ordinal);
        Assert.Contains("IncludedIn", json, StringComparison.Ordinal);
        Assert.Contains("ST_Intersects", json, StringComparison.Ordinal);
        Assert.Contains("spatially overlaps", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("applies to the property", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("governed by", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(findings, f => f.Code.ToString().Contains("Applies", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Watch_list_station_emits_active_procedure_finding()
    {
        var (context, _) = PlanningAnalysis.DepositedPlan();
        var findings = new ActivePlanningProcedureRule().Evaluate(context);
        var finding = Assert.Single(findings);
        Assert.Equal(FindingCode.ActivePlanningProcedureFound, finding.Code);
        Assert.Equal(FindingSeverity.ReviewRequired, finding.Severity);
        Assert.Contains("spatially overlaps", finding.Explanation.Parameters.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unknown_station_does_not_emit_active_procedure()
    {
        var (context, _) = PlanningAnalysis.ApprovedPlan("מסמך מדיניות");
        Assert.Empty(new ActivePlanningProcedureRule().Evaluate(context));
        Assert.Equal(FindingCode.IntersectingPlanFound, Assert.Single(new IntersectingPlanRule().Evaluate(context)).Code);
    }

    [Fact]
    public void Phase1_rules_still_run_with_empty_shared_set()
    {
        var fact = AnalysisFixture.Ownership("ישראל ישראלי");
        var context = AnalysisFixture.Context("ישראל ישראלי", fact);
        var findings = FindingRuleSet.Evaluate(context);
        Assert.Contains(findings, f => f.Code == FindingCode.SellerMatchesRegisteredOwner);
        Assert.DoesNotContain(findings, f => f.Code is FindingCode.IntersectingPlanFound or FindingCode.ActivePlanningProcedureFound);
    }

    [Fact]
    public void Coverage_limitation_fires_when_planning_collection_is_present()
    {
        var (context, _) = PlanningAnalysis.ApprovedPlan();
        var finding = Assert.Single(new XplanCoverageLimitationRule().Evaluate(context));
        Assert.Equal(FindingCode.XplanCoverageLimitedToOnlinePlans, finding.Code);
        Assert.Equal(FindingSeverity.Info, finding.Severity);
    }
}

internal static class PlanningAnalysis
{
    public static (AnalysisContext Context, Fact Identity) ApprovedPlan(string station = "אישור")
    {
        var sub = new SpatialEntity
        {
            Id = Guid.NewGuid(),
            Kind = SpatialEntityKind.SubParcel,
            NaturalKey = "6962/123/17",
            CreatedAt = DateTimeOffset.UtcNow
        };
        var parcel = new SpatialEntity
        {
            Id = Guid.NewGuid(),
            Kind = SpatialEntityKind.Parcel,
            NaturalKey = "6962/123",
            CreatedAt = DateTimeOffset.UtcNow
        };
        var plan = new SpatialEntity
        {
            Id = Guid.NewGuid(),
            Kind = SpatialEntityKind.Plan,
            NaturalKey = "xplan:mp_id:99001001",
            CreatedAt = DateTimeOffset.UtcNow
        };
        var evidenceId = Guid.NewGuid();
        var identity = Fact.Shared(
            plan.Id,
            FactType.PlanIdentity,
            FactOrigin.OfficialRecord,
            VerificationStatus.AssertedFromOfficialRecord,
            FactPayloadSerializer.Serialize(new PlanIdentityPayload("99001001", "תא/5555", "תכנית בדיקה", "https://mavat.iplan.gov.il/SV4/1/99001001")),
            evidenceId,
            DateTimeOffset.UtcNow);
        var status = Fact.Shared(
            plan.Id,
            FactType.PlanStatus,
            FactOrigin.OfficialRecord,
            VerificationStatus.AssertedFromOfficialRecord,
            FactPayloadSerializer.Serialize(new PlanStatusPayload(station, "Unknown", null, null)),
            evidenceId,
            DateTimeOffset.UtcNow);
        var included = new SpatialEntityRelation
        {
            Id = Guid.NewGuid(),
            FromEntityId = sub.Id,
            ToEntityId = parcel.Id,
            RelationType = SpatialRelationType.IncludedIn,
            Method = SpatialRelationMethod.CadastralHierarchy,
            EvidenceId = Guid.NewGuid(),
            AssertedAt = DateTimeOffset.UtcNow
        };
        var intersects = new SpatialEntityRelation
        {
            Id = Guid.NewGuid(),
            FromEntityId = parcel.Id,
            ToEntityId = plan.Id,
            RelationType = SpatialRelationType.Intersects,
            Method = SpatialRelationMethod.SpatialPredicate,
            SpatialPredicate = SpatialPredicates.StIntersects,
            EvidenceId = evidenceId,
            AssertedAt = DateTimeOffset.UtcNow
        };
        var context = new AnalysisContext(
            Guid.NewGuid(),
            AnalysisFixture.Context("ישראל ישראלי").Seller,
            [identity, status],
            DateTimeOffset.UtcNow,
            [included, intersects],
            [sub, parcel, plan]);
        return (context, identity);
    }

    public static (AnalysisContext Context, Fact Identity) DepositedPlan() =>
        ApprovedPlan("הפקדה להתנגדויות/השגות");
}
