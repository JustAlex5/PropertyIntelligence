using System.Text.Json;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Findings.Rules;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.UnitTests.Findings;

public sealed class Phase3RulesTests
{
    [Fact]
    public void Overlapping_declared_complex_does_not_claim_unit_participation()
    {
        var (context, identity) = Phase3Analysis.OverlappingComplex();
        var finding = Assert.Single(new OfficiallyDeclaredUrbanRenewalComplexRule().Evaluate(context));
        Assert.Equal(FindingCode.OfficiallyDeclaredUrbanRenewalComplexSpatiallyOverlapsParcel, finding.Code);
        var json = finding.Explanation.Parameters.GetRawText();
        Assert.Contains("notInferredFromGeometry", json, StringComparison.Ordinal);
        Assert.Contains("spatially intersects the parcel", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("does not establish that the specific unit participates", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("owners have signed", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("construction timing", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PropertyIsInUrbanRenewalProject", json, StringComparison.Ordinal);
        Assert.Contains(identity.Id, finding.FactIds);
        Assert.DoesNotContain(context.Facts, f => f.Type.ToString().Contains("Participat", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Permit_application_and_issued_permit_remain_distinct()
    {
        var context = Phase3Analysis.Permits();
        var applications = new PermitApplicationSpatiallyOverlapsParcelRule().Evaluate(context);
        var issued = new IssuedBuildingPermitSpatiallyOverlapsParcelRule().Evaluate(context);
        Assert.Single(applications);
        Assert.Single(issued);
        Assert.Equal(FindingCode.PermitApplicationSpatiallyOverlapsParcel, applications[0].Code);
        Assert.Equal(FindingCode.IssuedBuildingPermitSpatiallyOverlapsParcel, issued[0].Code);
        Assert.Contains("TLV-APP-1001", applications[0].Explanation.Parameters.GetRawText());
        Assert.Contains("2024-001", issued[0].Explanation.Parameters.GetRawText());
    }

    [Fact]
    public void Coverage_limitation_does_not_fire_without_phase3_collection()
    {
        var (context, _) = PlanningAnalysis.ApprovedPlan();
        Assert.Empty(new UrbanRenewalPermitCoverageLimitationRule().Evaluate(context));
        Assert.Empty(new OfficiallyDeclaredUrbanRenewalComplexRule().Evaluate(context));
    }
}

public sealed class ClaimAssessmentRulesTests
{
    [Fact]
    public void Pinui_binui_claim_with_overlapping_complex_is_partially_supported()
    {
        var (baseContext, _) = Phase3Analysis.OverlappingComplex();
        var claim = Phase3Analysis.Claim(ClaimType.UrbanRenewalClaim, "The property is undergoing Pinui-Binui.");
        var context = Phase3Analysis.WithClaims(baseContext, [claim], [
            new CollectionRun
            {
                Id = Guid.NewGuid(),
                PropertyCaseId = baseContext.PropertyCaseId,
                Kind = CollectionKind.UrbanRenewal,
                State = CollectionState.MatchFound,
                RetrievedAt = DateTimeOffset.UtcNow,
                SourceName = "MOCH",
                MatchCount = 1
            }
        ]);
        var assessment = Assert.Single(ClaimAssessmentRuleSet.Evaluate(context));
        Assert.Equal(ClaimAssessmentStatus.PartiallySupported, assessment.Status);
        Assert.Equal(FindingCode.SellerPinuiBinuiClaimPartiallySupported, assessment.EmittedFindingCode);
        var json = assessment.Explanation.Parameters.GetRawText();
        Assert.Contains("does not establish that the specific unit participates", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("owners have signed", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("construction timing", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Permit_expected_soon_is_unable_to_verify_even_with_application()
    {
        var context = Phase3Analysis.WithClaims(Phase3Analysis.Permits(), [
            Phase3Analysis.Claim(ClaimType.PermitExpectedSoon, "A building permit is expected soon.")
        ]);
        var assessment = Assert.Single(ClaimAssessmentRuleSet.Evaluate(context));
        Assert.Equal(ClaimAssessmentStatus.UnableToVerify, assessment.Status);
        Assert.Equal(FindingCode.SellerPermitTimingClaimUnableToVerify, assessment.EmittedFindingCode);
        Assert.NotEqual("Verified", assessment.Status.ToString());
    }

    [Fact]
    public void All_owners_signed_is_unable_to_verify()
    {
        var (baseContext, _) = Phase3Analysis.OverlappingComplex();
        var context = Phase3Analysis.WithClaims(baseContext, [
            Phase3Analysis.Claim(ClaimType.AllOwnersSigned, "All owners have signed.")
        ]);
        var assessment = Assert.Single(ClaimAssessmentRuleSet.Evaluate(context));
        Assert.Equal(ClaimAssessmentStatus.UnableToVerify, assessment.Status);
        Assert.Equal(FindingCode.SellerSigningClaimUnableToVerify, assessment.EmittedFindingCode);
    }

    [Fact]
    public void Pinui_binui_claim_with_successful_empty_collection_is_not_supported()
    {
        var claim = Phase3Analysis.Claim(ClaimType.UrbanRenewalClaim, "The property is undergoing Pinui-Binui.");
        var context = new AnalysisContext(
            Guid.NewGuid(),
            AnalysisFixture.Context("ישראל ישראלי").Seller,
            [],
            DateTimeOffset.UtcNow,
            Claims: [claim],
            CollectionRuns:
            [
                new CollectionRun
                {
                    Id = Guid.NewGuid(),
                    PropertyCaseId = Guid.NewGuid(),
                    Kind = CollectionKind.UrbanRenewal,
                    State = CollectionState.CollectedNoMatch,
                    RetrievedAt = DateTimeOffset.UtcNow,
                    SourceName = "MOCH",
                    MatchCount = 0
                }
            ]);
        var assessment = Assert.Single(ClaimAssessmentRuleSet.Evaluate(context));
        Assert.Equal(ClaimAssessmentStatus.NotSupportedByCollectedEvidence, assessment.Status);
    }
}

internal static class Phase3Analysis
{
    public static (AnalysisContext Context, Fact Identity) OverlappingComplex()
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
        var project = new SpatialEntity
        {
            Id = Guid.NewGuid(),
            Kind = SpatialEntityKind.UrbanRenewalProject,
            NaturalKey = SpatialEntity.UrbanRenewalProjectKey("4017"),
            DisplayName = "רקאנטי",
            CreatedAt = DateTimeOffset.UtcNow
        };
        var evidenceId = Guid.NewGuid();
        var identity = Fact.Shared(
            project.Id,
            FactType.UrbanRenewalComplexIdentity,
            FactOrigin.OfficialRecord,
            VerificationStatus.AssertedFromOfficialRecord,
            FactPayloadSerializer.Serialize(new UrbanRenewalComplexIdentityPayload("4017", "רקאנטי", "5000", "פינוי בינוי", null, null)),
            evidenceId,
            DateTimeOffset.UtcNow);
        var status = Fact.Shared(
            project.Id,
            FactType.UrbanRenewalComplexStatus,
            FactOrigin.OfficialRecord,
            VerificationStatus.AssertedFromOfficialRecord,
            FactPayloadSerializer.Serialize(new UrbanRenewalComplexStatusPayload("תכנית מאושרת - אחרי רישוי", false, DateTimeOffset.Parse("2024-05-10T00:00:00Z"), "1")),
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
            ToEntityId = project.Id,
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
            [sub, parcel, project]);
        return (context, identity);
    }

    public static AnalysisContext Permits()
    {
        var parcel = new SpatialEntity
        {
            Id = Guid.NewGuid(),
            Kind = SpatialEntityKind.Parcel,
            NaturalKey = "6962/123",
            CreatedAt = DateTimeOffset.UtcNow
        };
        var appEvidence = Guid.NewGuid();
        var issuedEvidence = Guid.NewGuid();
        var application = Fact.Shared(
            parcel.Id,
            FactType.PermitApplicationIdentity,
            FactOrigin.OfficialRecord,
            VerificationStatus.AssertedFromOfficialRecord,
            FactPayloadSerializer.Serialize(new PermitApplicationIdentityPayload("TLV-APP-1001", "12", "שדרות בן גוריון 10", null, "כן")),
            appEvidence,
            DateTimeOffset.UtcNow);
        var issued = Fact.Shared(
            parcel.Id,
            FactType.BuildingPermitIdentity,
            FactOrigin.OfficialRecord,
            VerificationStatus.AssertedFromOfficialRecord,
            FactPayloadSerializer.Serialize(new BuildingPermitIdentityPayload("TLV-ISS-2002", "2024-001", DateTimeOffset.UtcNow, null, "שדרות בן גוריון 10")),
            issuedEvidence,
            DateTimeOffset.UtcNow);
        return new AnalysisContext(
            Guid.NewGuid(),
            AnalysisFixture.Context("ישראל ישראלי").Seller,
            [application, issued],
            DateTimeOffset.UtcNow,
            SpatialEntities: [parcel]);
    }

    public static Claim Claim(ClaimType type, string statement) =>
        new()
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = Guid.NewGuid(),
            ClaimType = type,
            Statement = statement,
            AssertedBy = ClaimAssertedBy.Seller,
            RecordedAt = DateTimeOffset.UtcNow
        };

    public static AnalysisContext WithClaims(
        AnalysisContext context,
        IReadOnlyList<Claim> claims,
        IReadOnlyList<CollectionRun>? runs = null) =>
        new(
            context.PropertyCaseId,
            context.Seller,
            context.Facts,
            context.EvaluatedAt,
            context.RelevanceRelations,
            context.Entities,
            claims,
            runs,
            context.Events);
}
