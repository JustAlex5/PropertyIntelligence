namespace PropertyIntelligence.Domain.Reports;

public sealed class ReportPdf
{
    public const string QuestRendererId = "QuestPdfReportRenderer";
    public const string QuestRendererVersion = "2026.9.0-pi.1";

    public required Guid Id { get; init; }
    public required Guid ReportId { get; init; }
    public required Guid PropertyCaseId { get; init; }
    public Guid? BrandingRevisionId { get; init; }
    public required Guid AssetId { get; init; }
    public required string RendererId { get; init; }
    public required string RendererVersion { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required Guid CreatedByAccountId { get; init; }
}
