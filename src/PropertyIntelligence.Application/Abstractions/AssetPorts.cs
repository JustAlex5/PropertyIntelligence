using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Assets;
using PropertyIntelligence.Domain.Branding;
using PropertyIntelligence.Domain.Reports;

namespace PropertyIntelligence.Application.Abstractions;

public sealed record AssetWriteRequest(
    Guid AssetId,
    AssetCustodyKind CustodyKind,
    Guid? OrganizationId,
    Guid? PropertyCaseId,
    AssetPurpose Purpose,
    string ContentType,
    string OriginalFileName,
    Guid CreatedByAccountId);

public interface IAssetStore
{
    Task<Asset> CreateAsync(AssetWriteRequest request, Stream content, CancellationToken cancellationToken);
    Task<Asset?> GetAsync(Guid assetId, CancellationToken cancellationToken);
    Task<Stream> OpenReadAsync(Guid assetId, CancellationToken cancellationToken);
    Task DeleteAsync(Guid assetId, CancellationToken cancellationToken);
}

public interface IBrandingRepository
{
    Task<OrganizationBranding?> GetCurrentAsync(Guid organizationId, CancellationToken cancellationToken);
    Task UpsertCurrentAsync(OrganizationBranding branding, CancellationToken cancellationToken);
    Task<OrganizationBrandingRevision?> GetRevisionAsync(Guid revisionId, CancellationToken cancellationToken);
    Task<OrganizationBrandingRevision?> FindRevisionByHashAsync(Guid organizationId, string contentHash, CancellationToken cancellationToken);
    Task<OrganizationBrandingRevision> AddRevisionAsync(OrganizationBrandingRevision revision, CancellationToken cancellationToken);
}

public interface IReportPdfRepository
{
    Task<ReportPdf?> FindByIdentityAsync(Guid reportId, Guid? brandingRevisionId, string rendererVersion, CancellationToken cancellationToken);
    Task<ReportPdf?> GetLatestAsync(Guid propertyCaseId, Guid reportId, CancellationToken cancellationToken);
    Task<ReportPdf?> GetAsync(Guid propertyCaseId, Guid reportId, Guid pdfId, CancellationToken cancellationToken);
    Task AddAsync(ReportPdf reportPdf, CancellationToken cancellationToken);
}

public sealed record ReportPdfRenderRequest(
    string SnapshotJson,
    OrganizationBrandingRevision? BrandingRevision,
    SystemCoverPresentation? SystemCover,
    byte[]? LogoBytes,
    string? LogoContentType,
    string Locale);

public sealed record ReportPdfRenderResult(byte[] Bytes, string ContentType, string RendererId, string RendererVersion);

public interface IReportPdfRenderer
{
    Task<ReportPdfRenderResult> RenderAsync(ReportPdfRenderRequest request, CancellationToken cancellationToken);
}
