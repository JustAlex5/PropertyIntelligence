using PropertyIntelligence.Application.LandRegistry;

namespace PropertyIntelligence.Application.Abstractions;

public interface IPdfDocumentExtractor
{
    PdfDocumentContent Extract(Stream pdf);
}

public interface IOfficialTabuPdfParser
{
    string ParserId { get; }
    string ParserVersion { get; }
    ParsedLandRegistryExtract Parse(PdfDocumentContent document);
}
