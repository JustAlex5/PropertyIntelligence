using PropertyIntelligence.Application;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.LandRegistry;
using UglyToad.PdfPig;

namespace PropertyIntelligence.Infrastructure.Parsing;

public sealed class PdfPigDocumentExtractor : IPdfDocumentExtractor
{
    public PdfDocumentContent Extract(Stream pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        try
        {
            using var document = PdfDocument.Open(pdf);
            var pages = new List<PdfPageContent>(document.NumberOfPages);
            foreach (var page in document.GetPages())
            {
                var blocks = new List<PdfTextBlock>();
                foreach (var word in page.GetWords())
                {
                    var text = word.Text?.Trim() ?? "";
                    if (text.Length == 0)
                    {
                        continue;
                    }

                    var box = word.BoundingBox;
                    blocks.Add(new PdfTextBlock(
                        text,
                        box.Left,
                        box.Bottom,
                        box.Width,
                        box.Height,
                        page.Number));
                }

                pages.Add(new PdfPageContent(page.Number, page.Width, page.Height, blocks));
            }

            return new PdfDocumentContent(pages);
        }
        catch (UnprocessableException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new UnprocessableException("ParseFailed", "The land-registry PDF could not be extracted.");
        }
    }
}
