using PropertyIntelligence.Application;
using PropertyIntelligence.Application.LandRegistry;
using PropertyIntelligence.Infrastructure.Fixtures;
using PropertyIntelligence.Infrastructure.Parsing;

namespace PropertyIntelligence.UnitTests.LandRegistry;

public sealed class OfficialTabuRightsParserTests
{
    private readonly PdfPigDocumentExtractor _extractor = new();
    private readonly OfficialTabuPdfParser _parser = new();

    [Fact]
    public void Single_easement_is_parsed()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithEasements(SyntheticRightLayout.SingleRecord));
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Easements.Status);
        var easement = Assert.Single(parsed.Easements.Value!);
        Assert.Equal("21/111", easement.DeedReference);
        Assert.Equal("05/06/2018", easement.RegistrationDateText);
        Assert.Equal("זיקת הנאה", easement.Nature);
        Assert.Equal("חלקה", easement.EasementNature);
        Assert.Equal("לפי שטר", easement.Description);
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Unit.Status);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Mortgages.Status);
    }

    [Fact]
    public void Multiple_easements_are_preserved()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithEasements(SyntheticRightLayout.MultipleRecords));
        Assert.Equal(2, parsed.Easements.Value!.Count);
        Assert.Equal("21/111", parsed.Easements.Value[0].DeedReference);
        Assert.Equal("21/112", parsed.Easements.Value[1].DeedReference);
    }

    [Fact]
    public void Easement_continuation_appends_registered_text()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithEasements(SyntheticRightLayout.Continuation));
        var easement = Assert.Single(parsed.Easements.Value!);
        Assert.Contains("על פני", easement.Description, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(easement.ReferencedLocationText));
    }

    [Fact]
    public void Single_remark_is_parsed()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithRemarks(SyntheticRightLayout.SingleRecord));
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Remarks.Status);
        var remark = Assert.Single(parsed.Remarks.Value!);
        Assert.Equal("31/221", remark.DeedReference);
        Assert.Equal("09/10/2015", remark.RegistrationDateText);
        Assert.Equal("הערה בדבר בדיקה", remark.Nature);
        Assert.Equal("RashutA", remark.Beneficiary);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Mortgages.Status);
    }

    [Fact]
    public void Multiple_remarks_are_preserved()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithRemarks(SyntheticRightLayout.MultipleRecords));
        Assert.Equal(2, parsed.Remarks.Value!.Count);
        Assert.Equal("RashutA", parsed.Remarks.Value[0].Beneficiary);
        Assert.Equal("RashutB", parsed.Remarks.Value[1].Beneficiary);
    }

    [Fact]
    public void Remark_continuation_appends_registered_text()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithRemarks(SyntheticRightLayout.Continuation));
        var remark = Assert.Single(parsed.Remarks.Value!);
        Assert.Contains("סעיף בדיקה", remark.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void Malformed_easement_row_is_not_parsed()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithEasements(SyntheticRightLayout.Malformed));
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Easements.Status);
        Assert.NotEqual(ParsedSectionStatus.ParsedEmpty, parsed.Easements.Status);
    }

    [Fact]
    public void Malformed_remark_row_is_not_parsed()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithRemarks(SyntheticRightLayout.Malformed));
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Remarks.Status);
        Assert.NotEqual(ParsedSectionStatus.ParsedEmpty, parsed.Remarks.Status);
    }

    [Fact]
    public void Missing_easement_or_remark_section_is_not_parsed_empty()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithRights(SyntheticRightLayout.Omitted, SyntheticRightLayout.Omitted));
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Easements.Status);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Remarks.Status);
        Assert.NotEqual(ParsedSectionStatus.ParsedEmpty, parsed.Easements.Status);
        Assert.NotEqual(ParsedSectionStatus.ParsedEmpty, parsed.Remarks.Status);
        Assert.Equal("6962", parsed.CadastralIdentity.Gush);
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Ownership.Status);
    }

    [Fact]
    public void Heading_only_is_not_parsed_empty()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.MatchingFixtureParcel());
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Easements.Status);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Remarks.Status);
        Assert.NotEqual(ParsedSectionStatus.ParsedEmpty, parsed.Easements.Status);
        Assert.NotEqual(ParsedSectionStatus.ParsedEmpty, parsed.Remarks.Status);
    }

    private ParsedLandRegistryExtract Parse(SyntheticTabuPdfSpec spec)
    {
        using var stream = new MemoryStream(SyntheticTabuPdfFactory.Create(spec), writable: false);
        return _parser.Parse(_extractor.Extract(stream));
    }
}
