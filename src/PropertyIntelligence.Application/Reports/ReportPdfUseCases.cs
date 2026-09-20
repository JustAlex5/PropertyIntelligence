using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Branding;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Assets;
using PropertyIntelligence.Domain.Branding;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Reports;

namespace PropertyIntelligence.Application.Reports;

public sealed record ReportPdfMetadata(
    Guid Id,
    Guid ReportId,
    Guid PropertyCaseId,
    Guid? BrandingRevisionId,
    Guid AssetId,
    string RendererId,
    string RendererVersion,
    DateTimeOffset CreatedAt,
    long ByteSize,
    string ContentType);

public sealed record ReportPdfDownload(Stream Content, string ContentType, string FileName, ReportPdfMetadata Metadata);

public sealed class GenerateReportPdf(
    ICaseAccessEvaluator access,
    ICurrentActorAccessor actor,
    IPropertyCaseRepository cases,
    IOrganizationRepository organizations,
    IBrandingRepository branding,
    IAssetStore assets,
    IReportPdfRepository pdfs,
    IReportPdfRenderer renderer,
    ISecurityAudit audit,
    IClock clock)
{
    public async Task<ReportPdfMetadata> ExecuteAsync(Guid propertyCaseId, Guid reportId, CancellationToken cancellationToken)
    {
        await access.RequireAsync(propertyCaseId, CaseAction.GenerateReport, cancellationToken);
        var intake = await cases.GetIntakeAsync(propertyCaseId, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");
        var report = await cases.GetReportAsync(propertyCaseId, reportId, cancellationToken)
            ?? throw new NotFoundException("ReportNotFound", "Report was not found.");

        var (revision, systemCover) = await ResolveCoverAsync(intake.OwnerOrganizationId, cancellationToken);
        var existing = await pdfs.FindByIdentityAsync(
            reportId,
            revision?.Id,
            ReportPdf.QuestRendererVersion,
            cancellationToken);
        if (existing is not null)
        {
            return await ToMetadataAsync(existing, cancellationToken);
        }

        byte[]? logoBytes = null;
        string? logoContentType = null;
        if (revision?.LogoAssetId is { } logoId)
        {
            var logo = await assets.GetAsync(logoId, cancellationToken);
            if (logo is not null)
            {
                logoContentType = logo.ContentType;
                await using var stream = await assets.OpenReadAsync(logo.Id, cancellationToken);
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, cancellationToken);
                logoBytes = buffer.ToArray();
            }
        }

        var rendered = await renderer.RenderAsync(
            new ReportPdfRenderRequest(
                report.SnapshotJson,
                revision,
                systemCover,
                logoBytes,
                logoContentType,
                ReportPdfDocumentBuilder.DefaultLocale),
            cancellationToken);

        var now = clock.UtcNow;
        var assetId = Guid.NewGuid();
        Asset? createdAsset = null;
        try
        {
            createdAsset = await assets.CreateAsync(
                new AssetWriteRequest(
                    assetId,
                    AssetCustodyKind.PropertyCase,
                    null,
                    propertyCaseId,
                    AssetPurpose.ReportPdf,
                    rendered.ContentType,
                    $"report-{reportId:D}.pdf",
                    actor.AccountId),
                new MemoryStream(rendered.Bytes),
                cancellationToken);

            var pdf = new ReportPdf
            {
                Id = Guid.NewGuid(),
                ReportId = reportId,
                PropertyCaseId = propertyCaseId,
                BrandingRevisionId = revision?.Id,
                AssetId = createdAsset.Id,
                RendererId = rendered.RendererId,
                RendererVersion = rendered.RendererVersion,
                CreatedAt = now,
                CreatedByAccountId = actor.AccountId
            };
            await pdfs.AddAsync(pdf, cancellationToken);
            await audit.WriteAsync(new SecurityAuditEvent
            {
                Id = Guid.NewGuid(),
                At = now,
                ActorAccountId = actor.AccountId,
                Action = SecurityAuditAction.ReportPdfGenerated,
                PropertyCaseId = propertyCaseId,
                OrganizationId = intake.OwnerOrganizationId,
                CorrelationId = pdf.Id.ToString("D")
            }, cancellationToken);
            return new ReportPdfMetadata(
                pdf.Id,
                pdf.ReportId,
                pdf.PropertyCaseId,
                pdf.BrandingRevisionId,
                pdf.AssetId,
                pdf.RendererId,
                pdf.RendererVersion,
                pdf.CreatedAt,
                createdAsset.ByteSize,
                createdAsset.ContentType);
        }
        catch (ConflictException)
        {
            if (createdAsset is not null)
            {
                await assets.DeleteAsync(createdAsset.Id, CancellationToken.None);
            }

            var raced = await pdfs.FindByIdentityAsync(reportId, revision?.Id, ReportPdf.QuestRendererVersion, cancellationToken)
                ?? throw new ConflictException("ReportPdfExists", "A PDF for this report identity already exists.");
            return await ToMetadataAsync(raced, cancellationToken);
        }
        catch
        {
            if (createdAsset is not null)
            {
                await assets.DeleteAsync(createdAsset.Id, CancellationToken.None);
            }

            throw;
        }
    }

    private async Task<(OrganizationBrandingRevision? Revision, SystemCoverPresentation? SystemCover)> ResolveCoverAsync(
        Guid? organizationId,
        CancellationToken cancellationToken)
    {
        if (organizationId is null)
        {
            return (null, new SystemCoverPresentation("Property Intelligence", "System / account cover"));
        }

        var current = await BrandingResolution.LoadOrDefaultAsync(organizations, branding, organizationId.Value, cancellationToken);
        var hash = OrganizationBrandingRevision.ComputeContentHash(current);
        var existing = await branding.FindRevisionByHashAsync(organizationId.Value, hash, cancellationToken);
        if (existing is not null)
        {
            return (existing, null);
        }

        return (await branding.AddRevisionAsync(OrganizationBrandingRevision.Freeze(current, clock.UtcNow), cancellationToken), null);
    }

    private async Task<ReportPdfMetadata> ToMetadataAsync(ReportPdf pdf, CancellationToken cancellationToken)
    {
        var asset = await assets.GetAsync(pdf.AssetId, cancellationToken)
            ?? throw new NotFoundException("ReportPdfNotFound", "Report PDF was not found.");
        return new ReportPdfMetadata(
            pdf.Id,
            pdf.ReportId,
            pdf.PropertyCaseId,
            pdf.BrandingRevisionId,
            pdf.AssetId,
            pdf.RendererId,
            pdf.RendererVersion,
            pdf.CreatedAt,
            asset.ByteSize,
            asset.ContentType);
    }
}

public sealed class GetReportPdf(
    ICaseAccessEvaluator access,
    IReportPdfRepository pdfs,
    IAssetStore assets)
{
    public async Task<ReportPdfDownload> ExecuteLatestAsync(Guid propertyCaseId, Guid reportId, CancellationToken cancellationToken)
    {
        await access.RequireAsync(propertyCaseId, CaseAction.Read, cancellationToken);
        var pdf = await pdfs.GetLatestAsync(propertyCaseId, reportId, cancellationToken)
            ?? throw new NotFoundException("ReportPdfNotFound", "Report PDF was not found.");
        return await OpenAsync(pdf, cancellationToken);
    }

    public async Task<ReportPdfDownload> ExecuteAsync(Guid propertyCaseId, Guid reportId, Guid pdfId, CancellationToken cancellationToken)
    {
        await access.RequireAsync(propertyCaseId, CaseAction.Read, cancellationToken);
        var pdf = await pdfs.GetAsync(propertyCaseId, reportId, pdfId, cancellationToken)
            ?? throw new NotFoundException("ReportPdfNotFound", "Report PDF was not found.");
        return await OpenAsync(pdf, cancellationToken);
    }

    private async Task<ReportPdfDownload> OpenAsync(ReportPdf pdf, CancellationToken cancellationToken)
    {
        var asset = await assets.GetAsync(pdf.AssetId, cancellationToken)
            ?? throw new NotFoundException("ReportPdfNotFound", "Report PDF was not found.");
        if (asset.PropertyCaseId != pdf.PropertyCaseId || asset.Purpose != AssetPurpose.ReportPdf)
        {
            throw new NotFoundException("ReportPdfNotFound", "Report PDF was not found.");
        }

        var metadata = new ReportPdfMetadata(
            pdf.Id,
            pdf.ReportId,
            pdf.PropertyCaseId,
            pdf.BrandingRevisionId,
            pdf.AssetId,
            pdf.RendererId,
            pdf.RendererVersion,
            pdf.CreatedAt,
            asset.ByteSize,
            asset.ContentType);
        return new ReportPdfDownload(
            await assets.OpenReadAsync(asset.Id, cancellationToken),
            asset.ContentType,
            $"report-{pdf.ReportId:D}.pdf",
            metadata);
    }
}
