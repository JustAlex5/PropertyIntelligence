using Microsoft.EntityFrameworkCore;
using PropertyIntelligence.Application;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain.Reports;
using PropertyIntelligence.Infrastructure.Persistence.Entities;

namespace PropertyIntelligence.Infrastructure.Persistence;

public sealed class ReportPdfRepository(PropertyIntelligenceDbContext db) : IReportPdfRepository
{
    public async Task<ReportPdf?> FindByIdentityAsync(
        Guid reportId,
        Guid? brandingRevisionId,
        string rendererVersion,
        CancellationToken cancellationToken)
    {
        var row = await db.ReportPdfs.AsNoTracking()
            .Where(x => x.ReportId == reportId && x.RendererVersion == rendererVersion)
            .Where(x => brandingRevisionId == null ? x.BrandingRevisionId == null : x.BrandingRevisionId == brandingRevisionId)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<ReportPdf?> GetLatestAsync(Guid propertyCaseId, Guid reportId, CancellationToken cancellationToken)
    {
        var row = await db.ReportPdfs.AsNoTracking()
            .Where(x => x.PropertyCaseId == propertyCaseId && x.ReportId == reportId)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<ReportPdf?> GetAsync(Guid propertyCaseId, Guid reportId, Guid pdfId, CancellationToken cancellationToken)
    {
        var row = await db.ReportPdfs.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == pdfId && x.PropertyCaseId == propertyCaseId && x.ReportId == reportId,
                cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task AddAsync(ReportPdf reportPdf, CancellationToken cancellationToken)
    {
        db.ReportPdfs.Add(new ReportPdfEntity
        {
            Id = reportPdf.Id,
            ReportId = reportPdf.ReportId,
            PropertyCaseId = reportPdf.PropertyCaseId,
            BrandingRevisionId = reportPdf.BrandingRevisionId,
            AssetId = reportPdf.AssetId,
            RendererId = reportPdf.RendererId,
            RendererVersion = reportPdf.RendererVersion,
            CreatedAt = reportPdf.CreatedAt,
            CreatedByAccountId = reportPdf.CreatedByAccountId
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UniqueConstraint.IsViolation(ex))
        {
            db.ChangeTracker.Clear();
            throw new ConflictException("ReportPdfExists", "A PDF for this report identity already exists.");
        }
    }

    private static ReportPdf ToDomain(ReportPdfEntity row) =>
        new()
        {
            Id = row.Id,
            ReportId = row.ReportId,
            PropertyCaseId = row.PropertyCaseId,
            BrandingRevisionId = row.BrandingRevisionId,
            AssetId = row.AssetId,
            RendererId = row.RendererId,
            RendererVersion = row.RendererVersion,
            CreatedAt = row.CreatedAt,
            CreatedByAccountId = row.CreatedByAccountId
        };
}
