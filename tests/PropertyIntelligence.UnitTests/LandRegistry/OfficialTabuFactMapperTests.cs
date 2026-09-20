using PropertyIntelligence.Application.LandRegistry;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Infrastructure.Parsing;

namespace PropertyIntelligence.UnitTests.LandRegistry;

public sealed class OfficialTabuFactMapperTests
{
    [Fact]
    public void Unsupported_or_not_parsed_sections_do_not_create_absence_facts()
    {
        var parsed = new ParsedLandRegistryExtract(
            new ParsedCadastralIdentity("38103", "20", "8"),
            ParsedSection<ParsedUnitCharacteristics>.Parsed(new ParsedUnitCharacteristics(79, "שניה", "דירה", OwnershipShare.Create(8, 224))),
            ParsedSection<ParsedOwnership>.Parsed(new ParsedOwnership(
                [new ParsedOwnerEntry("Synthetic Owner A", false, OwnershipShare.Create(1, 1))],
                OwnershipShare.Create(1, 1),
                true)),
            ParsedSection<IReadOnlyList<ParsedMortgageRecord>>.NotParsed("mortgage heading missing"),
            ParsedSection<object>.NotParsed("restriction heading missing"),
            ParsedSection<object>.NotParsed("orders heading missing"),
            ParsedSection<IReadOnlyList<ParsedEasementRecord>>.Unsupported("easements present but unmapped"),
            ParsedSection<IReadOnlyList<ParsedRemarkRecord>>.Unsupported("remarks present but unmapped"),
            new ParsedLandRegistryDocumentMetadata("לשכת רישום מקרקעין בדיקה", "CondominiumRegisterExtract", DateTimeOffset.UnixEpoch, OfficialTabuPdfParser.Id, OfficialTabuPdfParser.Version));

        var facts = OfficialTabuFactMapper.ToAuthoritativeFacts(Guid.NewGuid(), Guid.NewGuid(), parsed, DateTimeOffset.UnixEpoch);
        Assert.DoesNotContain(facts, f => f.Type == FactType.EncumbranceAbsenceInExtract);
        Assert.DoesNotContain(facts, f => f.Type == FactType.RegisteredEncumbrance);
        Assert.Contains(facts, f => f.Type == FactType.ParcelIdentity);
        Assert.Contains(facts, f => f.Type == FactType.RegisteredOwnership);
        Assert.Contains(facts, f => f.Type == FactType.RegisteredUnitCharacteristics);
        var unit = facts.Single(f => f.Type == FactType.RegisteredUnitCharacteristics).Payload<RegisteredUnitCharacteristicsPayload>();
        Assert.Equal(79, unit.AreaSquareMeters);
        Assert.Equal(8, unit.CommonPropertyShare!.Numerator);
        Assert.Equal(224, unit.CommonPropertyShare.Denominator);
        var ownership = facts.Single(f => f.Type == FactType.RegisteredOwnership).Payload<RegisteredOwnershipPayload>();
        Assert.Equal(1, ownership.Share.Numerator);
        Assert.Equal(1, ownership.Share.Denominator);
        Assert.NotEqual(unit.CommonPropertyShare, ownership.Share);
    }

    [Fact]
    public void Parsed_empty_mortgage_section_may_create_absence()
    {
        var parsed = new ParsedLandRegistryExtract(
            new ParsedCadastralIdentity("38103", "20", "8"),
            ParsedSection<ParsedUnitCharacteristics>.NotParsed("n/a"),
            ParsedSection<ParsedOwnership>.Parsed(new ParsedOwnership(
                [new ParsedOwnerEntry("Synthetic Owner A", false, OwnershipShare.Create(1, 1))],
                OwnershipShare.Create(1, 1),
                true)),
            ParsedSection<IReadOnlyList<ParsedMortgageRecord>>.Empty("mortgage table covered and empty"),
            ParsedSection<object>.NotParsed("n/a"),
            ParsedSection<object>.NotParsed("n/a"),
            ParsedSection<IReadOnlyList<ParsedEasementRecord>>.NotParsed("n/a"),
            ParsedSection<IReadOnlyList<ParsedRemarkRecord>>.NotParsed("n/a"),
            new ParsedLandRegistryDocumentMetadata(null, null, DateTimeOffset.UnixEpoch, OfficialTabuPdfParser.Id, OfficialTabuPdfParser.Version));

        var facts = OfficialTabuFactMapper.ToAuthoritativeFacts(Guid.NewGuid(), Guid.NewGuid(), parsed, DateTimeOffset.UnixEpoch);
        var absence = Assert.Single(facts, f => f.Type == FactType.EncumbranceAbsenceInExtract);
        Assert.Equal(EncumbranceKind.Mortgage, absence.Payload<EncumbranceAbsencePayload>().Kind);
        Assert.DoesNotContain(facts, f => f.Type == FactType.RegisteredEncumbrance);
    }

    [Fact]
    public void Parsed_mortgage_records_create_private_encumbrance_facts_not_absence()
    {
        var parsed = new ParsedLandRegistryExtract(
            new ParsedCadastralIdentity("6962", "123", "8"),
            ParsedSection<ParsedUnitCharacteristics>.NotParsed("n/a"),
            ParsedSection<ParsedOwnership>.Parsed(new ParsedOwnership(
                [new ParsedOwnerEntry("Synthetic Owner A", false, OwnershipShare.Create(1, 1))],
                OwnershipShare.Create(1, 1),
                true)),
            ParsedSection<IReadOnlyList<ParsedMortgageRecord>>.Parsed(
            [
                new ParsedMortgageRecord(1, "Synthetic Mortgage Bank", "01/02/2020", "12/345", "100000", "NIS", "משכנתא"),
                new ParsedMortgageRecord(2, "Synthetic Second Bank", "03/04/2021", "12/346", "50000", "NIS", "משכנתא")
            ]),
            ParsedSection<object>.Unsupported("restrictions unmapped"),
            ParsedSection<object>.NotParsed("orders heading missing"),
            ParsedSection<IReadOnlyList<ParsedEasementRecord>>.Unsupported("easements unmapped"),
            ParsedSection<IReadOnlyList<ParsedRemarkRecord>>.Unsupported("remarks unmapped"),
            new ParsedLandRegistryDocumentMetadata(null, null, DateTimeOffset.UnixEpoch, OfficialTabuPdfParser.Id, OfficialTabuPdfParser.Version));

        var facts = OfficialTabuFactMapper.ToAuthoritativeFacts(Guid.NewGuid(), Guid.NewGuid(), parsed, DateTimeOffset.UnixEpoch);
        Assert.DoesNotContain(facts, f => f.Type == FactType.EncumbranceAbsenceInExtract);
        var mortgages = facts.Where(f => f.Type == FactType.RegisteredEncumbrance).Select(f => f.Payload<RegisteredEncumbrancePayload>()).ToArray();
        Assert.Equal(2, mortgages.Length);
        Assert.All(mortgages, m => Assert.Equal(EncumbranceKind.Mortgage, m.Kind));
        Assert.Equal(1, mortgages[0].Rank);
        Assert.Equal("Synthetic Mortgage Bank", mortgages[0].Beneficiary);
        Assert.Equal("12/345", mortgages[0].DeedReference);
        Assert.Equal(2, mortgages[1].Rank);
        Assert.All(facts, f => Assert.NotNull(f.PropertyCaseId));
        Assert.All(facts, f => Assert.Null(f.SpatialEntityId));
    }

    [Fact]
    public void Unsupported_restriction_or_easement_does_not_create_absence()
    {
        var parsed = new ParsedLandRegistryExtract(
            new ParsedCadastralIdentity("6962", "123", "8"),
            ParsedSection<ParsedUnitCharacteristics>.NotParsed("n/a"),
            ParsedSection<ParsedOwnership>.Parsed(new ParsedOwnership(
                [new ParsedOwnerEntry("Synthetic Owner A", false, OwnershipShare.Create(1, 1))],
                OwnershipShare.Create(1, 1),
                true)),
            ParsedSection<IReadOnlyList<ParsedMortgageRecord>>.NotParsed("missing"),
            ParsedSection<object>.Unsupported("restrictions heading present but unmapped"),
            ParsedSection<object>.Unsupported("orders heading present but unmapped"),
            ParsedSection<IReadOnlyList<ParsedEasementRecord>>.Unsupported("easements"),
            ParsedSection<IReadOnlyList<ParsedRemarkRecord>>.Unsupported("remarks"),
            new ParsedLandRegistryDocumentMetadata(null, null, DateTimeOffset.UnixEpoch, OfficialTabuPdfParser.Id, OfficialTabuPdfParser.Version));

        var facts = OfficialTabuFactMapper.ToAuthoritativeFacts(Guid.NewGuid(), Guid.NewGuid(), parsed, DateTimeOffset.UnixEpoch);
        Assert.DoesNotContain(facts, f => f.Type == FactType.EncumbranceAbsenceInExtract);
        Assert.DoesNotContain(facts, f => f.Type == FactType.RegisteredEncumbrance);
        Assert.DoesNotContain(facts, f => f.Type == FactType.RegisteredEasement);
        Assert.DoesNotContain(facts, f => f.Type == FactType.RegisteredRemark);
    }

    [Fact]
    public void Parsed_easements_and_remarks_create_private_facts_not_absence()
    {
        var parsed = new ParsedLandRegistryExtract(
            new ParsedCadastralIdentity("6962", "123", "8"),
            ParsedSection<ParsedUnitCharacteristics>.NotParsed("n/a"),
            ParsedSection<ParsedOwnership>.Parsed(new ParsedOwnership(
                [new ParsedOwnerEntry("Synthetic Owner A", false, OwnershipShare.Create(1, 1))],
                OwnershipShare.Create(1, 1),
                true)),
            ParsedSection<IReadOnlyList<ParsedMortgageRecord>>.NotParsed("missing"),
            ParsedSection<object>.NotParsed("n/a"),
            ParsedSection<object>.NotParsed("n/a"),
            ParsedSection<IReadOnlyList<ParsedEasementRecord>>.Parsed(
            [
                new ParsedEasementRecord("21/111", "05/06/2018", "זיקת הנאה", "חלקה", "לפי שטר", "על פני גוש בדיקה")
            ]),
            ParsedSection<IReadOnlyList<ParsedRemarkRecord>>.Parsed(
            [
                new ParsedRemarkRecord("31/221", "09/10/2015", "הערה בדבר בדיקה", "RashutA", "סעיף בדיקה")
            ]),
            new ParsedLandRegistryDocumentMetadata(null, null, DateTimeOffset.UnixEpoch, OfficialTabuPdfParser.Id, OfficialTabuPdfParser.Version));

        var facts = OfficialTabuFactMapper.ToAuthoritativeFacts(Guid.NewGuid(), Guid.NewGuid(), parsed, DateTimeOffset.UnixEpoch);
        Assert.DoesNotContain(facts, f => f.Type == FactType.EncumbranceAbsenceInExtract);
        Assert.DoesNotContain(facts, f => f.Type == FactType.RegisteredEncumbrance);
        var easement = Assert.Single(facts, f => f.Type == FactType.RegisteredEasement).Payload<RegisteredEasementPayload>();
        Assert.Equal("21/111", easement.DeedReference);
        Assert.Equal("זיקת הנאה", easement.Nature);
        var remark = Assert.Single(facts, f => f.Type == FactType.RegisteredRemark).Payload<RegisteredRemarkPayload>();
        Assert.Equal("RashutA", remark.Beneficiary);
        Assert.Equal("הערה בדבר בדיקה", remark.Nature);
        Assert.All(facts, f => Assert.Null(f.SpatialEntityId));
    }
}
