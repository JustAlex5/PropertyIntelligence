using PropertyIntelligence.Application;
using PropertyIntelligence.Application.LandRegistry;
using PropertyIntelligence.Infrastructure.Fixtures;
using PropertyIntelligence.Infrastructure.Parsing;

namespace PropertyIntelligence.UnitTests.LandRegistry;

public sealed class OfficialTabuMortgageParserTests
{
    private readonly PdfPigDocumentExtractor _extractor = new();
    private readonly OfficialTabuPdfParser _parser = new();

    [Fact]
    public void Empty_mortgage_table_is_parsed_empty()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithMortgages(SyntheticMortgageLayout.EmptyTable));
        Assert.Equal(ParsedSectionStatus.ParsedEmpty, parsed.Mortgages.Status);
        Assert.Null(parsed.Mortgages.Value);
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Unit.Status);
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Ownership.Status);
    }

    [Fact]
    public void Missing_heading_is_not_parsed_empty()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.MatchingFixtureParcel());
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Mortgages.Status);
        Assert.NotEqual(ParsedSectionStatus.ParsedEmpty, parsed.Mortgages.Status);
    }

    [Fact]
    public void Parser_failure_is_not_parsed_empty()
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

    [Fact]
    public void Single_mortgage_is_parsed_with_supported_fields()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithMortgages(SyntheticMortgageLayout.SingleRecord));
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Mortgages.Status);
        var mortgage = Assert.Single(parsed.Mortgages.Value!);
        Assert.Equal(1, mortgage.Rank);
        Assert.Equal("BankA", mortgage.Beneficiary);
        Assert.Equal("01/02/2020", mortgage.RegistrationDateText);
        Assert.Equal("12/345", mortgage.DeedReference);
        Assert.Equal("100000", mortgage.AmountText);
        Assert.Equal("NIS", mortgage.Currency);
        Assert.Equal("משכנתא", mortgage.Nature);
    }

    [Fact]
    public void Multiple_mortgages_are_preserved()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithMortgages(SyntheticMortgageLayout.MultipleRecords));
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Mortgages.Status);
        Assert.Equal(2, parsed.Mortgages.Value!.Count);
        Assert.Equal(1, parsed.Mortgages.Value[0].Rank);
        Assert.Equal("BankA", parsed.Mortgages.Value[0].Beneficiary);
        Assert.Equal(2, parsed.Mortgages.Value[1].Rank);
        Assert.Equal("BankB", parsed.Mortgages.Value[1].Beneficiary);
        Assert.Equal("12/346", parsed.Mortgages.Value[1].DeedReference);
    }

    [Fact]
    public void Heading_without_table_is_not_parsed()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithMortgages(SyntheticMortgageLayout.HeadingOnly));
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Mortgages.Status);
        Assert.NotEqual(ParsedSectionStatus.ParsedEmpty, parsed.Mortgages.Status);
    }

    [Fact]
    public void Mortgage_rows_can_continue_across_a_page_boundary()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithMortgages(SyntheticMortgageLayout.CrossPage));
        Assert.Equal(ParsedSectionStatus.Parsed, parsed.Mortgages.Status);
        var mortgage = Assert.Single(parsed.Mortgages.Value!);
        Assert.Equal(1, mortgage.Rank);
        Assert.Equal("BankA", mortgage.Beneficiary);
        Assert.Equal("6962", parsed.CadastralIdentity.Gush);
    }

    [Fact]
    public void Restrictions_and_orders_without_headings_stay_not_parsed()
    {
        var parsed = Parse(SyntheticTabuPdfSpec.WithMortgages(SyntheticMortgageLayout.EmptyTable));
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Restrictions.Status);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Orders.Status);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Easements.Status);
        Assert.Equal(ParsedSectionStatus.NotParsed, parsed.Remarks.Status);
    }

    private ParsedLandRegistryExtract Parse(SyntheticTabuPdfSpec spec)
    {
        using var stream = new MemoryStream(SyntheticTabuPdfFactory.Create(spec), writable: false);
        return _parser.Parse(_extractor.Extract(stream));
    }
}
