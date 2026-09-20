using System.Text.Json;
using PropertyIntelligence.Application;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Identity;

namespace PropertyIntelligence.Infrastructure.Parsing;

internal sealed class MockTabuDocument
{
    public string? FixtureId { get; set; }
    public MockTabuProperty? Property { get; set; }
    public MockTabuOwnership? Ownership { get; set; }
    public MockTabuEncumbrances? Encumbrances { get; set; }
}

internal sealed class MockTabuProperty
{
    public string? Block { get; set; }
    public string? Parcel { get; set; }
    public string? SubParcel { get; set; }
    public string? Description { get; set; }
}

internal sealed class MockTabuOwnership
{
    public string? RegisteredOwnerName { get; set; }
    public MockTabuShare? Share { get; set; }
}

internal sealed class MockTabuShare
{
    public int Numerator { get; set; }
    public int Denominator { get; set; }
}

internal sealed class MockTabuEncumbrances
{
    public List<MockTabuMortgage> Mortgages { get; set; } = [];
    public List<MockTabuCautionNote> CautionNotes { get; set; } = [];
    public List<object> Attachments { get; set; } = [];
    public List<object> CourtOrders { get; set; } = [];
}

internal sealed class MockTabuMortgage
{
    public int Rank { get; set; }
}

internal sealed class MockTabuCautionNote
{
    public string? LegalBasis { get; set; }
}

public sealed class MockTabuParser : ILandRegistryParser
{
    public string ParserId => "MockTabuParser";
    public string ParserVersion => "1.0";

    public ParsedLandRegistry Parse(string json)
    {
        MockTabuDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<MockTabuDocument>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException)
        {
            throw new UnprocessableException("ParseFailed", "The evidence could not be parsed into facts.");
        }

        if (document?.Property is null || document.Ownership is null || document.Encumbrances is null
            || string.IsNullOrWhiteSpace(document.Property.Block)
            || string.IsNullOrWhiteSpace(document.Property.Parcel)
            || string.IsNullOrWhiteSpace(document.Property.SubParcel)
            || string.IsNullOrWhiteSpace(document.Ownership.RegisteredOwnerName)
            || document.Ownership.Share is null)
        {
            throw new UnprocessableException("ParseFailed", "The evidence could not be parsed into facts.");
        }

        var encumbrances = new List<RegisteredEncumbrancePayload>();
        foreach (var mortgage in document.Encumbrances.Mortgages)
        {
            encumbrances.Add(new RegisteredEncumbrancePayload(EncumbranceKind.Mortgage, mortgage.Rank, null, null));
        }

        foreach (var note in document.Encumbrances.CautionNotes)
        {
            encumbrances.Add(new RegisteredEncumbrancePayload(EncumbranceKind.CautionNote, null, note.LegalBasis, null));
        }

        var absent = new List<EncumbranceKind>();
        if (document.Encumbrances.Attachments.Count == 0)
        {
            absent.Add(EncumbranceKind.Attachment);
        }

        if (document.Encumbrances.CourtOrders.Count == 0)
        {
            absent.Add(EncumbranceKind.CourtOrder);
        }

        return new ParsedLandRegistry(
            ParcelRef.Create(document.Property.Block, document.Property.Parcel, document.Property.SubParcel),
            document.Property.Description ?? "apartment",
            document.Ownership.RegisteredOwnerName,
            OwnershipShare.Create(document.Ownership.Share.Numerator, document.Ownership.Share.Denominator),
            encumbrances,
            absent);
    }
}
