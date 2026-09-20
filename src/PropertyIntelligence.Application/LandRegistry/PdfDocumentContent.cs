namespace PropertyIntelligence.Application.LandRegistry;

public sealed record PdfTextBlock(
    string Text,
    double X,
    double Y,
    double Width,
    double Height,
    int PageNumber)
{
    public double Right => X + Width;
    public double Top => Y + Height;
    public double CenterX => X + (Width / 2.0);
    public double CenterY => Y + (Height / 2.0);
}

public sealed record PdfPageContent(int PageNumber, double Width, double Height, IReadOnlyList<PdfTextBlock> TextBlocks);

public sealed record PdfDocumentContent(IReadOnlyList<PdfPageContent> Pages);
