using PropertyIntelligence.Application;
using PropertyIntelligence.Application.LandRegistry;
using PropertyIntelligence.Infrastructure.Fixtures;
using PropertyIntelligence.Infrastructure.Parsing;

namespace PropertyIntelligence.UnitTests.LandRegistry;

public sealed class OfficialTabuPdfParserTests
{
    private readonly PdfPigDocumentExtractor _extractor = new();
    private readonly OfficialTabuPdfParser _parser = new();

    [Fact]
    public void Synthetic_matching_document_parses_supported_fields()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.MatchingFixtureParcel());
        Assert.Equal("6962", parsed.CadastralIdentity.Gush);
        Assert.Equal("123", parsed.CadastralIdentity.Parcel);
        Assert.Equal("8", parsed.CadastralIdentity.SubParcel);
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Unit.Status);
        Assert.Equal(91, parsed.Unit.Value!.AreaSquareMeters);
        Assert.Equal("שניה", parsed.Unit.Value.FloorDescription);
        Assert.Equal("דירה", parsed.Unit.Value.UnitDescription);
        Assert.Equal(3, parsed.Unit.Value.CommonPropertyShare!.Numerator);
        Assert.Equal(100, parsed.Unit.Value.CommonPropertyShare.Denominator);
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Ownership.Status);
        Assert.True(parsed.Ownership.Value!.ShareIsEntirety);
        Assert.Equal(1, parsed.Ownership.Value.Share!.Numerator);
        Assert.Equal(1, parsed.Ownership.Value.Share.Denominator);
        Assert.NotEqual(parsed.Unit.Value.CommonPropertyShare, parsed.Ownership.Value.Share);
        Assert.Single(parsed.Ownership.Value.Entries);
        Assert.True(parsed.Ownership.Value.Entries[0].HasDisplayName);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Mortgages.Status);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Restrictions.Status);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Orders.Status);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Easements.Status);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Remarks.Status);
        Assert.Contains("לשכת רישום מקרקעין", parsed.Metadata.RegistryOffice);
        Assert.Equal("CondominiumRegisterExtract", parsed.Metadata.ExtractType);
        Assert.Equal(OfficialTabuPdfParser.Id, parsed.Metadata.ParserId);
    }

    [Fact]
    public void Apartment_number_is_not_used_as_subparcel()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.ApartmentNotSubParcel());
        Assert.Equal("17", parsed.CadastralIdentity.SubParcel);
        Assert.NotEqual("8", parsed.CadastralIdentity.SubParcel);
    }

    [Fact]
    public void Mock_parser_does_not_accept_pdf_bytes()
    {
        var pdf = SyntheticTabuPdfFactory.Create(SyntheticTabuPdfSpec.MatchingFixtureParcel());
        var mock = new MockTabuParser();
        var failed = Assert.Throws<UnprocessableException>(() => mock.Parse(System.Text.Encoding.UTF8.GetString(pdf)));
        Assert.Equal("ParseFailed", failed.Code);
    }

    [Fact]
    [Trait("Category", "LiveExternal")]
    public void Real_official_pdf_parses_golden_cadastral_identity_when_gated()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("RUN_REAL_TABU"), "1", StringComparison.Ordinal))
        {
            return;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
        {
            dir = dir.Parent;
        }

        var path = Path.Combine(dir?.FullName ?? "", "data", "נסח.pdf");
        Assert.True(File.Exists(path));
        using var stream = File.OpenRead(path);
        var parsed = _parser.Parse(_extractor.Extract(stream));
        Assert.Equal("38103", parsed.CadastralIdentity.Gush);
        Assert.Equal("20", parsed.CadastralIdentity.Parcel);
        Assert.Equal("8", parsed.CadastralIdentity.SubParcel);
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Unit.Status);
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Ownership.Status);
        Assert.True(parsed.Ownership.Value!.ShareIsEntirety);
        Assert.Equal(1, parsed.Ownership.Value.Share!.Numerator);
        Assert.Equal(1, parsed.Ownership.Value.Share.Denominator);
        Assert.NotNull(parsed.Unit.Value!.CommonPropertyShare);
        Assert.NotEqual(parsed.Unit.Value.CommonPropertyShare, parsed.Ownership.Value.Share);
        Assert.Equal(8, parsed.Unit.Value.CommonPropertyShare!.Numerator);
        Assert.Equal(224, parsed.Unit.Value.CommonPropertyShare.Denominator);
        Assert.Equal(79, parsed.Unit.Value.AreaSquareMeters);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Unit.Value.FloorDescription));
        Assert.False(string.IsNullOrWhiteSpace(parsed.Unit.Value.UnitDescription));
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Mortgages.Status);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Restrictions.Status);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Orders.Status);
        Assert.Single(parsed.Ownership.Value.Entries);
        Assert.True(parsed.Ownership.Value.Entries[0].HasDisplayName);
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Easements.Status);
        Assert.True(parsed.Easements.Value!.Count >= 1);
        Assert.Contains(parsed.Easements.Value, e =>
            !string.IsNullOrWhiteSpace(e.DeedReference)
            || !string.IsNullOrWhiteSpace(e.RegistrationDateText)
            || !string.IsNullOrWhiteSpace(e.Description)
            || !string.IsNullOrWhiteSpace(e.Nature));
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Remarks.Status);
        Assert.True(parsed.Remarks.Value!.Count >= 1);
        Assert.Contains(parsed.Remarks.Value, r =>
            !string.IsNullOrWhiteSpace(r.Nature) || !string.IsNullOrWhiteSpace(r.DeedReference));
    }

    [Fact]
    public void Unknown_content_without_identity_labels_fails_explicitly()
    {
        var empty = new PdfDocumentContent(
        [
            new PdfPageContent(1, 595, 842,
            [
                new PdfTextBlock("SYNTHETIC TEST DOCUMENT — NOT AN OFFICIAL EXTRACT", 40, 800, 200, 12, 1)
            ])
        ]);
        var failed = Assert.Throws<UnprocessableException>(() => _parser.Parse(empty));
        Assert.Equal("ParseFailed", failed.Code);
    }

    private ParsedLandRegistryExtract Parse(SyntheticTabuPdfSpec spec)
    {
        using var stream = new MemoryStream(SyntheticTabuPdfFactory.Create(spec), writable: false);
        return _parser.Parse(_extractor.Extract(stream));
    }
}
