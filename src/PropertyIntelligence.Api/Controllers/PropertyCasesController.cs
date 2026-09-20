using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PropertyIntelligence.Api.Contracts;
using PropertyIntelligence.Application.Access;
using PropertyIntelligence.Application.Analysis;
using PropertyIntelligence.Application.Claims;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Application.PropertyCases;
using PropertyIntelligence.Application.Reports;
using PropertyIntelligence.Application.Resolution;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Reports;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/property-cases")]
public sealed class PropertyCasesController(
    CreatePropertyCase createPropertyCase,
    ListPropertyCases listPropertyCases,
    GetPropertyCase getPropertyCase,
    ListCaseAccess listCaseAccess,
    GrantCaseAccess grantCaseAccess,
    RevokeCaseAccess revokeCaseAccess,
    IngestFixtureEvidence ingestFixtureEvidence,
    ResolvePropertyCase resolvePropertyCase,
    ValidateAndBindCadastralParcel validateAndBindCadastralParcel,
    CollectPlanningKnowledge collectPlanningKnowledge,
    CollectUrbanRenewalKnowledge collectUrbanRenewalKnowledge,
    CollectPermitKnowledge collectPermitKnowledge,
    CreateClaim createClaim,
    GetClaims getClaims,
    AnalyzePropertyCase analyzePropertyCase,
    GetFindings getFindings,
    GenerateReport generateReport,
    GetReport getReport,
    GenerateReportPdf generateReportPdf,
    GetReportPdf getReportPdf,
    IngestOfficialLandRegistryExtract ingestOfficialLandRegistryExtract,
    GetLandRegistryExtract getLandRegistryExtract,
    GetLandRegistryExtractContent getLandRegistryExtractContent) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreatePropertyCaseRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Address.City)
            || string.IsNullOrWhiteSpace(request.Address.Street)
            || string.IsNullOrWhiteSpace(request.Address.HouseNumber))
        {
            throw new ArgumentException("City, street, and house number are required.");
        }

        var result = await createPropertyCase.ExecuteAsync(
            new CreatePropertyCaseCommand(
                request.Address.City,
                request.Address.Street,
                request.Address.HouseNumber,
                string.IsNullOrWhiteSpace(request.Seller?.Name) ? null : request.Seller.Name,
                request.OrganizationId),
            cancellationToken);
        return Created($"/api/v1/property-cases/{result.Id}", ToCaseResponse(result));
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(new { items = (await listPropertyCases.ExecuteAsync(cancellationToken)).Select(ToCaseResponse) });

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(ToCaseResponse(await getPropertyCase.ExecuteAsync(id, cancellationToken)));

    [HttpPost("{id:guid}/evidence")]
    public async Task<IActionResult> AttachEvidence(Guid id, [FromBody] IngestEvidenceRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.FixtureId))
        {
            throw new ArgumentException("fixtureId is required.");
        }

        var evidence = await ingestFixtureEvidence.ExecuteAsync(new IngestFixtureCommand(id, request.FixtureId), cancellationToken);
        return Created($"/api/v1/property-cases/{id}/evidence/{evidence.Id}", evidence);
    }

    [HttpPost("{id:guid}/land-registry-extracts")]
    [RequestSizeLimit(20 * 1024 * 1024 + 4096)]
    [RequestFormLimits(MultipartBodyLengthLimit = 20 * 1024 * 1024 + 4096)]
    public async Task<IActionResult> UploadLandRegistryExtract(Guid id, IFormFile file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new ArgumentException("A land-registry PDF is required.");
        }

        await using var stream = file.OpenReadStream();
        var evidence = await ingestOfficialLandRegistryExtract.ExecuteAsync(
            new IngestOfficialLandRegistryExtractCommand(id, stream, file.ContentType, file.FileName),
            cancellationToken);
        return Created($"/api/v1/property-cases/{id}/land-registry-extracts/{evidence.Id}", evidence);
    }

    [HttpGet("{id:guid}/land-registry-extracts/{evidenceId:guid}")]
    public async Task<IActionResult> GetLandRegistryExtractMetadata(Guid id, Guid evidenceId, CancellationToken cancellationToken) =>
        Ok(await getLandRegistryExtract.ExecuteAsync(id, evidenceId, cancellationToken));

    [HttpGet("{id:guid}/land-registry-extracts/{evidenceId:guid}/content")]
    public async Task<IActionResult> DownloadLandRegistryExtract(Guid id, Guid evidenceId, CancellationToken cancellationToken)
    {
        var download = await getLandRegistryExtractContent.ExecuteAsync(id, evidenceId, cancellationToken);
        return File(download.Content, download.ContentType, download.FileName);
    }

    [HttpPost("{id:guid}/resolution")]
    public async Task<IActionResult> Resolve(Guid id, CancellationToken cancellationToken)
    {
        var result = await resolvePropertyCase.ExecuteAsync(id, cancellationToken);
        return Ok(new
        {
            propertyCaseId = id,
            status = result.Status.ToString(),
            propertyId = result.PropertyId,
            parcelSpatialEntityId = result.ParcelSpatialEntityId,
            subParcelSpatialEntityId = result.SubParcelSpatialEntityId,
            candidates = result.Candidates
        });
    }

    [HttpPost("{id:guid}/cadastral-validation")]
    public async Task<IActionResult> ValidateCadastralParcel(
        Guid id,
        [FromBody] ValidateCadastralParcelRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Gush) || string.IsNullOrWhiteSpace(request.Parcel))
        {
            throw new ArgumentException("Gush and parcel are required.");
        }

        var result = await validateAndBindCadastralParcel.ExecuteAsync(
            id,
            CadastralParcelIdentity.Create(request.Gush, request.GushSuffix, request.Parcel),
            cancellationToken);
        var validation = result.Validation;
        return Ok(new
        {
            propertyCaseId = id,
            status = result.Status.ToString(),
            parcelSpatialEntityId = result.ParcelSpatialEntityId,
            identity = new
            {
                gush = validation.Identity.Gush,
                gushSuffix = validation.Identity.GushSuffix,
                parcel = validation.Identity.Parcel,
                naturalKey = validation.Identity.ParcelNaturalKey
            },
            localityCode = validation.LocalityCode,
            localityName = validation.LocalityName,
            cadastralStatus = validation.CadastralStatus,
            source = validation.ProviderName,
            locator = validation.Locator,
            isFixture = validation.IsFixture,
            retrievedAt = validation.RetrievedAt,
            sourceRecordId = validation.SourceRecordId,
            sourceLastUpdatedAt = validation.SourceLastUpdatedAt,
            registeredAreaInformational = validation.RegisteredAreaInformational,
            shapeAreaDiagnostic = validation.ShapeAreaDiagnostic,
            geometrySrid = validation.Geometry?.Srid,
            geometryType = validation.Geometry?.GeometryType,
            disclaimerCode = validation.DisclaimerCode,
            limitations = validation.Limitations,
            addressAssociation = "NotValidatedInThisSlice"
        });
    }

    [HttpPost("{id:guid}/collections/planning")]
    public async Task<IActionResult> CollectPlanning(Guid id, CancellationToken cancellationToken)
    {
        var result = await collectPlanningKnowledge.ExecuteAsync(id, cancellationToken);
        return Ok(result);
    }

    [HttpPost("{id:guid}/collections/urban-renewal")]
    public async Task<IActionResult> CollectUrbanRenewal(Guid id, CancellationToken cancellationToken)
    {
        var result = await collectUrbanRenewalKnowledge.ExecuteAsync(id, cancellationToken);
        return Ok(result);
    }

    [HttpPost("{id:guid}/collections/permits")]
    public async Task<IActionResult> CollectPermits(Guid id, CancellationToken cancellationToken)
    {
        var result = await collectPermitKnowledge.ExecuteAsync(id, cancellationToken);
        return Ok(result);
    }

    [HttpPost("{id:guid}/claims")]
    public async Task<IActionResult> CreateClaim(Guid id, [FromBody] CreateClaimRequest request, CancellationToken cancellationToken)
    {
        var claim = await createClaim.ExecuteAsync(
            new CreateClaimCommand(id, request.ClaimType, request.Statement, request.SubjectHint, request.AssertedBy),
            cancellationToken);
        return Created($"/api/v1/property-cases/{id}/claims/{claim.Id}", new
        {
            id = claim.Id,
            propertyCaseId = claim.PropertyCaseId,
            claimType = claim.ClaimType.ToString(),
            statement = claim.Statement,
            subjectHint = claim.SubjectHint,
            assertedBy = claim.AssertedBy.ToString(),
            recordedAt = claim.RecordedAt
        });
    }

    [HttpGet("{id:guid}/claims")]
    public async Task<IActionResult> Claims(Guid id, CancellationToken cancellationToken) =>
        Ok(new { propertyCaseId = id, claims = await getClaims.ExecuteAsync(id, cancellationToken) });

    [HttpPost("{id:guid}/analysis")]
    public async Task<IActionResult> Analyze(Guid id, [FromQuery] string? reportType, CancellationToken cancellationToken)
    {
        var type = ReportTypes.ParseOrDefault(reportType);
        if (type == ReportType.Discovery)
        {
            await analyzePropertyCase.ExecuteDiscoveryAsync(id, cancellationToken);
        }
        else
        {
            await analyzePropertyCase.ExecuteAsync(id, cancellationToken);
        }

        return Ok(new { propertyCaseId = id, findings = await getFindings.ExecuteAsync(id, cancellationToken) });
    }

    [HttpGet("{id:guid}/findings")]
    public async Task<IActionResult> Findings(Guid id, CancellationToken cancellationToken) =>
        Ok(new { propertyCaseId = id, findings = await getFindings.ExecuteAsync(id, cancellationToken) });

    [HttpPost("{id:guid}/reports")]
    public async Task<IActionResult> CreateReport(Guid id, [FromQuery] string? reportType, CancellationToken cancellationToken)
    {
        var report = await generateReport.ExecuteAsync(id, ReportTypes.ParseOrDefault(reportType), cancellationToken);
        return Created($"/api/v1/property-cases/{id}/reports/{report.Id}", AsJson(report.SnapshotJson));
    }

    [HttpGet("{id:guid}/report")]
    public async Task<IActionResult> LatestReport(Guid id, CancellationToken cancellationToken)
    {
        var report = await getReport.ExecuteLatestAsync(id, cancellationToken);
        return Ok(AsJson(report.SnapshotJson));
    }

    [HttpGet("{id:guid}/reports/{reportId:guid}")]
    public async Task<IActionResult> ReportById(Guid id, Guid reportId, CancellationToken cancellationToken)
    {
        var report = await getReport.ExecuteAsync(id, reportId, cancellationToken);
        return Ok(AsJson(report.SnapshotJson));
    }

    [HttpPost("{id:guid}/reports/{reportId:guid}/pdf")]
    public async Task<IActionResult> CreatePdf(Guid id, Guid reportId, CancellationToken cancellationToken)
    {
        var pdf = await generateReportPdf.ExecuteAsync(id, reportId, cancellationToken);
        return Ok(pdf);
    }

    [HttpGet("{id:guid}/reports/{reportId:guid}/pdf")]
    public async Task<IActionResult> LatestPdf(Guid id, Guid reportId, CancellationToken cancellationToken)
    {
        var pdf = await getReportPdf.ExecuteLatestAsync(id, reportId, cancellationToken);
        return File(pdf.Content, pdf.ContentType, pdf.FileName);
    }

    [HttpGet("{id:guid}/reports/{reportId:guid}/pdfs/{pdfId:guid}")]
    public async Task<IActionResult> PdfById(Guid id, Guid reportId, Guid pdfId, CancellationToken cancellationToken)
    {
        var pdf = await getReportPdf.ExecuteAsync(id, reportId, pdfId, cancellationToken);
        return File(pdf.Content, pdf.ContentType, pdf.FileName);
    }

    [HttpGet("{id:guid}/access")]
    public async Task<IActionResult> Access(Guid id, CancellationToken cancellationToken) =>
        Ok(new { propertyCaseId = id, grants = await listCaseAccess.ExecuteAsync(id, cancellationToken) });

    [HttpPost("{id:guid}/access")]
    public async Task<IActionResult> GrantAccess(Guid id, [FromBody] GrantCaseAccessRequest request, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<CaseAccessGrantRole>(request.Role, ignoreCase: true, out var role))
        {
            throw new ArgumentException("role is not supported.");
        }

        var grant = await grantCaseAccess.ExecuteAsync(
            new GrantCaseAccessCommand(id, request.AccountId, request.OrganizationId, role),
            cancellationToken);
        return Created($"/api/v1/property-cases/{id}/access/{grant.Id}", grant);
    }

    [HttpDelete("{id:guid}/access/{grantId:guid}")]
    public async Task<IActionResult> RevokeAccess(Guid id, Guid grantId, CancellationToken cancellationToken)
    {
        await revokeCaseAccess.ExecuteAsync(id, grantId, cancellationToken);
        return NoContent();
    }

    private static object ToCaseResponse(PropertyCaseSummary result) => new
    {
        id = result.Id,
        status = result.Status.ToString(),
        address = new
        {
            city = result.Address.City,
            street = result.Address.Street,
            houseNumber = result.Address.HouseNumber,
            country = result.Address.Country
        },
        seller = result.SellerName is null
            ? null
            : new { name = result.SellerName, kind = result.SellerKind?.ToString() },
        parcel = result.Parcel is null
            ? null
            : new { block = result.Parcel.Block, parcel = result.Parcel.Parcel, subParcel = result.Parcel.SubParcel },
        propertyId = result.PropertyId,
        resolvedParcelSpatialEntityId = result.ResolvedParcelSpatialEntityId,
        evidenceCount = result.EvidenceCount,
        findingCount = result.FindingCount,
        latestReportId = result.LatestReportId
    };

    private static JsonElement AsJson(string snapshotJson) => JsonSerializer.Deserialize<JsonElement>(snapshotJson);
}
