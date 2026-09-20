using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Parties;
using PropertyIntelligence.Domain.Reports;

namespace PropertyIntelligence.UnitTests.Reports;

public sealed class ReportSnapshotBuilderTests
{
    [Fact]
    public void Snapshot_includes_disclaimer_and_review_items_without_legal_validity()
    {
        var caseId = Guid.NewGuid();
        var evidenceId = Guid.NewGuid();
        var source = new SourceRecord
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            Kind = SourceKind.LandRegistry,
            Channel = SourceChannel.UserProvided,
            AuthorityClass = AuthorityClass.OfficialRegistry,
            Name = "Israel Land Registry extract",
            Locator = new SourceLocator("testdata/land-registry/mock-tabu-ben-gurion-10.json"),
            RetrievedAt = DateTimeOffset.UtcNow
        };
        var evidence = new EvidenceRecord
        {
            Id = evidenceId,
            PropertyCaseId = source.PropertyCaseId,
            SourceId = source.Id,
            ContentType = EvidenceContentType.Json,
            ContentHash = ContentHash.Sha256("abc"),
            RawPayloadJson = "{}",
            ParserId = "MockTabuParser",
            ParserVersion = "1.0",
            RetrievedAt = source.RetrievedAt,
            Source = source
        };
        var ownership = Fact.Official(caseId, FactType.RegisteredOwnership,
            FactPayloadSerializer.Serialize(new RegisteredOwnershipPayload("ישראל ישראלי", OwnershipShare.Create(1, 1), "apartment")),
            evidenceId, source.RetrievedAt);
        var mortgage = Fact.Official(caseId, FactType.RegisteredEncumbrance,
            FactPayloadSerializer.Serialize(new RegisteredEncumbrancePayload(EncumbranceKind.Mortgage, 1, null, null)),
            evidenceId, source.RetrievedAt);
        var findings = FindingRuleSet.Evaluate(new AnalysisContext(
            caseId,
            new CaseParty
            {
                Id = Guid.NewGuid(),
                PropertyCaseId = caseId,
                Role = PartyRole.Seller,
                Kind = PartyKind.Person,
                DisplayName = "ישראל ישראלי"
            },
            [ownership, mortgage],
            DateTimeOffset.UtcNow));

        var snapshot = new ReportSnapshotBuilder().Build(new ReportBuildInput(
            Guid.NewGuid(),
            caseId,
            DateTimeOffset.UtcNow,
            PropertyAddress.Create("תל אביב-יפו", "שדרות בן גוריון", "10"),
            new CaseParty
            {
                Id = Guid.NewGuid(),
                PropertyCaseId = caseId,
                Role = PartyRole.Seller,
                Kind = PartyKind.Person,
                DisplayName = "ישראל ישראלי"
            },
            [ownership, mortgage],
            findings,
            [evidence]));

        Assert.Equal("1.4", snapshot.SchemaVersion);
        Assert.Equal("NotALegalOpinion", snapshot.Disclaimer.Code);
        Assert.DoesNotContain("safe to buy", snapshot.Disclaimer.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(snapshot.Sections, s => SectionId(s) == "itemsRequiringReview");
        Assert.Contains(snapshot.Sections, s => SectionId(s) == "sourcesAndEvidence");
    }

    private static string? SectionId(object section)
    {
        var prop = section.GetType().GetProperty("id");
        return prop?.GetValue(section) as string;
    }
}
