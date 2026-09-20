using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Findings.Rules;

namespace PropertyIntelligence.Domain.Claims;

public static class ClaimAssessmentRuleSet
{
    public const string Version = "1.2";

    public static IReadOnlyList<ClaimAssessment> Evaluate(AnalysisContext context) =>
        context.CaseClaims.Select(claim => Assess(context, claim)).ToArray();

    private static ClaimAssessment Assess(AnalysisContext context, Claim claim)
    {
        if (Claim.IsPinuiBinuiClaim(claim.ClaimType))
        {
            return AssessPinuiBinui(context, claim);
        }

        if (claim.ClaimType == ClaimType.PermitExpectedSoon)
        {
            return ClaimAssessment.Create(
                context.PropertyCaseId,
                claim.Id,
                ClaimAssessmentStatus.UnableToVerify,
                "PermitExpectedSoonUnableToVerifyRule",
                Version,
                FindingExplanation.Create(
                    "PermitTimingNotEstablishedByOfficialSources",
                    new
                    {
                        claimType = claim.ClaimType.ToString(),
                        statement = claim.Statement,
                        status = ClaimAssessmentStatus.UnableToVerify.ToString(),
                        note = "Official sources do not state expected permit timing. The presence of a permit application or issued permit, if any, does not establish that a permit is expected soon.",
                        nextReview = "Municipal engineering / licensing authority. Do not treat this assessment as absence of a permit."
                    }),
                context.EvaluatedAt,
                emittedFindingCode: FindingCode.SellerPermitTimingClaimUnableToVerify);
        }

        if (claim.ClaimType == ClaimType.AllOwnersSigned)
        {
            return ClaimAssessment.Create(
                context.PropertyCaseId,
                claim.Id,
                ClaimAssessmentStatus.UnableToVerify,
                "AllOwnersSignedUnableToVerifyRule",
                Version,
                FindingExplanation.Create(
                    "OwnerSignaturesNotEstablishedByApprovedSources",
                    new
                    {
                        claimType = claim.ClaimType.ToString(),
                        statement = claim.Statement,
                        status = ClaimAssessmentStatus.UnableToVerify.ToString(),
                        note = "Approved sources do not establish owner signatures. Spatial overlap with a declared complex or permit record does not mean that all owners have signed."
                    }),
                context.EvaluatedAt,
                emittedFindingCode: FindingCode.SellerSigningClaimUnableToVerify);
        }

        return ClaimAssessment.Create(
            context.PropertyCaseId,
            claim.Id,
            ClaimAssessmentStatus.UnableToVerify,
            "UnsupportedClaimTypeUnableToVerifyRule",
            Version,
            FindingExplanation.Create(
                "ClaimTypeNotAssessedInThisSlice",
                new
                {
                    claimType = claim.ClaimType.ToString(),
                    statement = claim.Statement,
                    status = ClaimAssessmentStatus.UnableToVerify.ToString(),
                    note = "This claim type has no deterministic verifier in the approved Phase 3 slice."
                }),
            context.EvaluatedAt);
    }

    private static ClaimAssessment AssessPinuiBinui(AnalysisContext context, Claim claim)
    {
        var overlaps = Phase3Relevance.OverlappingDeclaredComplexes(context).ToArray();
        if (overlaps.Length > 0)
        {
            var facts = overlaps.SelectMany(o => new[] { o.Identity.Id, o.Status?.Id }.Where(id => id.HasValue).Select(id => id!.Value)).Distinct().ToArray();
            var evidence = overlaps.SelectMany(o => Phase3Relevance.EvidenceIds(o.Identity, o.Status, o.Relation)).Distinct().ToArray();
            var first = overlaps[0];
            var identity = first.Identity.Payload<UrbanRenewalComplexIdentityPayload>();
            return ClaimAssessment.Create(
                context.PropertyCaseId,
                claim.Id,
                ClaimAssessmentStatus.PartiallySupported,
                "PinuiBinuiClaimPartiallySupportedRule",
                Version,
                FindingExplanation.Create(
                    "DeclaredComplexSpatiallyOverlapsParcelDoesNotEstablishParticipation",
                    new
                    {
                        claimType = claim.ClaimType.ToString(),
                        statement = claim.Statement,
                        status = ClaimAssessmentStatus.PartiallySupported.ToString(),
                        mithamId = identity.MithamId,
                        name = identity.Name,
                        spatialRelationship = "intersects",
                        participation = "notInferredFromGeometry",
                        note = "An officially declared MOCH Pinui-Binui complex was found, and its geometry spatially intersects the parcel. This does not establish that the specific unit participates, that owners have signed, or construction timing."
                    }),
                context.EvaluatedAt,
                facts,
                evidence,
                FindingCode.SellerPinuiBinuiClaimPartiallySupported);
        }

        var urbanRun = CollectionRun.StateFor(context.Runs, CollectionKind.UrbanRenewal);
        if (urbanRun is CollectionState.CollectedNoMatch or CollectionState.MatchFound)
        {
            return ClaimAssessment.Create(
                context.PropertyCaseId,
                claim.Id,
                ClaimAssessmentStatus.NotSupportedByCollectedEvidence,
                "PinuiBinuiClaimNotSupportedRule",
                Version,
                FindingExplanation.Create(
                    "NoDeclaredComplexSpatiallyOverlapsParcel",
                    new
                    {
                        claimType = claim.ClaimType.ToString(),
                        statement = claim.Statement,
                        status = ClaimAssessmentStatus.NotSupportedByCollectedEvidence.ToString(),
                        collectionState = urbanRun.ToString(),
                        note = "A declared-complex query completed and no officially declared Pinui-Binui complex spatially overlapping this parcel was found. This is not a determination that no urban renewal exists elsewhere or that the unit is excluded from every possible process."
                    }),
                context.EvaluatedAt,
                emittedFindingCode: FindingCode.SellerPinuiBinuiClaimNotSupportedByCollectedEvidence);
        }

        return ClaimAssessment.Create(
            context.PropertyCaseId,
            claim.Id,
            ClaimAssessmentStatus.UnableToVerify,
            "PinuiBinuiClaimUnableToVerifyRule",
            Version,
            FindingExplanation.Create(
                "DeclaredComplexCollectionNotSuccessful",
                new
                {
                    claimType = claim.ClaimType.ToString(),
                    statement = claim.Statement,
                    status = ClaimAssessmentStatus.UnableToVerify.ToString(),
                    collectionState = urbanRun.ToString(),
                    note = "The Pinui-Binui claim cannot be assessed from collected official complex evidence. Collection was not successfully completed for this case."
                }),
            context.EvaluatedAt);
    }
}
