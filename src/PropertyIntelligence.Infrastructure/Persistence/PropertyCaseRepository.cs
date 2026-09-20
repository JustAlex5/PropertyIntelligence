using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Cases;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Parties;
using PropertyIntelligence.Infrastructure.Persistence.Entities;

namespace PropertyIntelligence.Infrastructure.Persistence;

public sealed class PropertyCaseRepository(PropertyIntelligenceDbContext db) : IPropertyCaseRepository
{
    public async Task AddAsync(PropertyCaseIntake intake, CancellationToken cancellationToken)
    {
        db.PropertyCases.Add(new PropertyCaseEntity
        {
            Id = intake.Id,
            Status = intake.Status.ToString(),
            CreatedAt = intake.CreatedAt,
            UpdatedAt = intake.UpdatedAt,
            AccessState = intake.AccessState.ToString(),
            OwnerAccountId = intake.OwnerAccountId,
            OwnerOrganizationId = intake.OwnerOrganizationId,
            CreatedByAccountId = intake.CreatedByAccountId,
            Address = new PropertyAddressEntity
            {
                PropertyCaseId = intake.Id,
                City = intake.Address.City,
                Street = intake.Address.Street,
                HouseNumber = intake.Address.HouseNumber,
                Country = intake.Address.Country,
                Raw = intake.Address.Raw
            },
            Parties = intake.Seller is null
                ? []
                :
                [
                    new PartyEntity
                    {
                        Id = intake.Seller.Id,
                        PropertyCaseId = intake.Id,
                        Role = intake.Seller.Role.ToString(),
                        Kind = intake.Seller.Kind.ToString(),
                        DisplayName = intake.Seller.DisplayName
                    }
                ]
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<PropertyCaseIntake?> GetIntakeAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await db.PropertyCases
            .AsNoTracking()
            .Include(x => x.Address)
            .Include(x => x.Parcel)
            .Include(x => x.Parties)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (entity is null)
        {
            return null;
        }

        var sellerRow = entity.Parties.SingleOrDefault(p => p.Role == PartyRole.Seller.ToString());
        return new PropertyCaseIntake
        {
            Id = entity.Id,
            Status = Enum.Parse<CaseStatus>(entity.Status),
            Address = new PropertyAddress(entity.Address.City, entity.Address.Street, entity.Address.HouseNumber, entity.Address.Country, entity.Address.Raw),
            Parcel = entity.Parcel is null ? null : new ParcelRef(entity.Parcel.Block, entity.Parcel.Parcel, entity.Parcel.SubParcel),
            PropertyId = entity.PropertyId,
            ResolvedParcelSpatialEntityId = entity.ResolvedParcelSpatialEntityId,
            Seller = sellerRow is null
                ? null
                : new CaseParty
                {
                    Id = sellerRow.Id,
                    PropertyCaseId = entity.Id,
                    Role = Enum.Parse<PartyRole>(sellerRow.Role),
                    Kind = Enum.Parse<PartyKind>(sellerRow.Kind),
                    DisplayName = sellerRow.DisplayName
                },
            AccessState = Enum.TryParse<CaseAccessState>(entity.AccessState, out var accessState)
                ? accessState
                : CaseAccessState.LegacyUnauthenticated,
            OwnerAccountId = entity.OwnerAccountId,
            OwnerOrganizationId = entity.OwnerOrganizationId,
            CreatedByAccountId = entity.CreatedByAccountId,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt
        };
    }

    public async Task UpdateParcelAndStatusAsync(Guid id, ParcelRef parcel, CaseStatus status, CancellationToken cancellationToken)
    {
        var entity = await db.PropertyCases.Include(x => x.Parcel).FirstAsync(x => x.Id == id, cancellationToken);
        entity.Status = status.ToString();
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        if (entity.Parcel is null)
        {
            entity.Parcel = new ParcelEntity
            {
                PropertyCaseId = id,
                Block = parcel.Block,
                Parcel = parcel.Parcel,
                SubParcel = parcel.SubParcel
            };
        }
        else
        {
            entity.Parcel.Block = parcel.Block;
            entity.Parcel.Parcel = parcel.Parcel;
            entity.Parcel.SubParcel = parcel.SubParcel;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateStatusAsync(Guid id, CaseStatus status, CancellationToken cancellationToken)
    {
        var entity = await db.PropertyCases.FirstAsync(x => x.Id == id, cancellationToken);
        entity.Status = status.ToString();
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<int> CountEvidenceAsync(Guid caseId, CancellationToken cancellationToken) =>
        db.Evidence.CountAsync(x => x.PropertyCaseId == caseId, cancellationToken);

    public Task<int> CountFindingsAsync(Guid caseId, CancellationToken cancellationToken) =>
        db.Findings.CountAsync(x => x.PropertyCaseId == caseId, cancellationToken);

    public async Task<Guid?> LatestReportIdAsync(Guid caseId, CancellationToken cancellationToken) =>
        await db.Reports
            .Where(x => x.PropertyCaseId == caseId)
            .OrderByDescending(x => x.GeneratedAt)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> HasFixtureAsync(Guid caseId, string fixtureId, CancellationToken cancellationToken) =>
        db.Sources.AnyAsync(x => x.PropertyCaseId == caseId && x.Locator != null && x.Locator.Contains(fixtureId), cancellationToken);

    public Task<bool> HasPrivateEvidenceHashAsync(Guid caseId, string contentHash, CancellationToken cancellationToken) =>
        db.Evidence.AnyAsync(x => x.PropertyCaseId == caseId && x.ContentHash == contentHash, cancellationToken);

    public async Task AddEvidenceAsync(SourceRecord source, EvidenceRecord evidence, CancellationToken cancellationToken)
    {
        db.Sources.Add(new SourceEntity
        {
            Id = source.Id,
            PropertyCaseId = source.PropertyCaseId,
            Kind = source.Kind.ToString(),
            Channel = source.Channel.ToString(),
            AuthorityClass = source.AuthorityClass.ToString(),
            Name = source.Name,
            Locator = source.Locator?.Value,
            RetrievedAt = source.RetrievedAt
        });
        db.Evidence.Add(new EvidenceEntity
        {
            Id = evidence.Id,
            PropertyCaseId = evidence.PropertyCaseId,
            SourceId = evidence.SourceId,
            ContentType = evidence.ContentType.ToString(),
            ContentHash = evidence.ContentHash.ToString(),
            RawPayload = evidence.RawPayloadJson,
            ParserId = evidence.ParserId,
            ParserVersion = evidence.ParserVersion,
            RetrievedAt = evidence.RetrievedAt
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EvidenceRecord>> GetEvidenceAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var rows = await db.Evidence.AsNoTracking().Include(x => x.Source).Where(x => x.PropertyCaseId == caseId).ToListAsync(cancellationToken);
        return rows.Select(PersistenceMapping.ToEvidence).ToArray();
    }

    public async Task AddFactsAsync(Guid caseId, IReadOnlyList<Fact> facts, CancellationToken cancellationToken)
    {
        _ = caseId;
        InsertFacts(facts);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ReplaceFactsAsync(Guid caseId, IReadOnlyList<Fact> facts, CancellationToken cancellationToken)
    {
        await db.Facts.Where(x => x.PropertyCaseId == caseId).ExecuteDeleteAsync(cancellationToken);
        InsertFacts(facts);
        await db.SaveChangesAsync(cancellationToken);
    }

    private void InsertFacts(IReadOnlyList<Fact> facts)
    {
        foreach (var fact in facts)
        {
            db.Facts.Add(new FactEntity
            {
                Id = fact.Id,
                PropertyCaseId = fact.PropertyCaseId,
                FactType = fact.Type.ToString(),
                Origin = fact.Origin.ToString(),
                VerificationStatus = fact.VerificationStatus.ToString(),
                Payload = fact.PayloadJson,
                AssertedAt = fact.AssertedAt,
                EvidenceLinks = fact.EvidenceLinks.Select(l => new FactEvidenceEntity
                {
                    FactId = fact.Id,
                    EvidenceId = l.EvidenceId,
                    Role = l.Role.ToString()
                }).ToList()
            });
        }
    }

    public async Task ReplaceFindingsAsync(Guid caseId, IReadOnlyList<Finding> findings, CancellationToken cancellationToken)
    {
        await db.Findings.Where(x => x.PropertyCaseId == caseId).ExecuteDeleteAsync(cancellationToken);
        foreach (var finding in findings)
        {
            db.Findings.Add(new FindingEntity
            {
                Id = finding.Id,
                PropertyCaseId = finding.PropertyCaseId,
                Code = finding.Code.ToString(),
                Severity = finding.Severity.ToString(),
                RuleId = finding.RuleId,
                RuleVersion = finding.RuleVersion,
                ExplanationCode = finding.Explanation.Code,
                ExplanationParams = finding.Explanation.Parameters.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                    ? "{}"
                    : finding.Explanation.Parameters.GetRawText(),
                CreatedAt = finding.CreatedAt,
                Facts = finding.FactIds.Select(id => new FindingFactEntity { FindingId = finding.Id, FactId = id }).ToList(),
                Evidence = finding.EvidenceIds.Select(id => new FindingEvidenceEntity { FindingId = finding.Id, EvidenceId = id }).ToList(),
                Claims = finding.ClaimIds.Select(id => new FindingClaimEntity { FindingId = finding.Id, ClaimId = id }).ToList()
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Fact>> GetFactsAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var rows = await db.Facts.AsNoTracking().Include(x => x.EvidenceLinks).Where(x => x.PropertyCaseId == caseId).ToListAsync(cancellationToken);
        return rows.Select(PersistenceMapping.ToFact).ToArray();
    }

    public async Task<IReadOnlyList<Finding>> GetFindingsAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var rows = await db.Findings.AsNoTracking().Include(x => x.Facts).Include(x => x.Evidence).Include(x => x.Claims)
            .Where(x => x.PropertyCaseId == caseId).ToListAsync(cancellationToken);
        return rows.Select(x => new Finding
        {
            Id = x.Id,
            PropertyCaseId = x.PropertyCaseId,
            Code = Enum.Parse<FindingCode>(x.Code),
            Severity = Enum.Parse<FindingSeverity>(x.Severity),
            RuleId = x.RuleId,
            RuleVersion = x.RuleVersion,
            Explanation = new FindingExplanation(
                x.ExplanationCode,
                JsonDocument.Parse(x.ExplanationParams).RootElement.Clone()),
            FactIds = x.Facts.Select(f => f.FactId).ToArray(),
            EvidenceIds = x.Evidence.Select(e => e.EvidenceId).ToArray(),
            ClaimIds = x.Claims.Select(c => c.ClaimId).ToArray(),
            CreatedAt = x.CreatedAt
        }).ToArray();
    }

    public async Task AddReportAsync(Guid reportId, Guid caseId, DateTimeOffset generatedAt, string schemaVersion, string ruleSetVersion, string snapshotJson, CancellationToken cancellationToken)
    {
        db.Reports.Add(new ReportEntity
        {
            Id = reportId,
            PropertyCaseId = caseId,
            SchemaVersion = schemaVersion,
            RuleSetVersion = ruleSetVersion,
            Snapshot = snapshotJson,
            GeneratedAt = generatedAt
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<StoredReport?> GetLatestReportAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var row = await db.Reports.AsNoTracking()
            .Where(x => x.PropertyCaseId == caseId)
            .OrderByDescending(x => x.GeneratedAt)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : new StoredReport(row.Id, row.PropertyCaseId, row.GeneratedAt, row.Snapshot);
    }

    public async Task<StoredReport?> GetReportAsync(Guid caseId, Guid reportId, CancellationToken cancellationToken)
    {
        var row = await db.Reports.AsNoTracking()
            .FirstOrDefaultAsync(x => x.PropertyCaseId == caseId && x.Id == reportId, cancellationToken);
        return row is null ? null : new StoredReport(row.Id, row.PropertyCaseId, row.GeneratedAt, row.Snapshot);
    }

    public async Task AddClaimAsync(Claim claim, CancellationToken cancellationToken)
    {
        db.Claims.Add(new ClaimEntity
        {
            Id = claim.Id,
            PropertyCaseId = claim.PropertyCaseId,
            ClaimType = claim.ClaimType.ToString(),
            Statement = claim.Statement,
            SubjectHint = claim.SubjectHint,
            AssertedBy = claim.AssertedBy.ToString(),
            RecordedAt = claim.RecordedAt,
            SourceEvidenceId = claim.SourceEvidenceId,
            StructuredParameters = string.IsNullOrWhiteSpace(claim.StructuredParametersJson) ? "{}" : claim.StructuredParametersJson
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Claim>> GetClaimsAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var rows = await db.Claims.AsNoTracking().Where(x => x.PropertyCaseId == caseId).OrderBy(x => x.RecordedAt).ToListAsync(cancellationToken);
        return rows.Select(x => new Claim
        {
            Id = x.Id,
            PropertyCaseId = x.PropertyCaseId,
            ClaimType = Enum.Parse<ClaimType>(x.ClaimType),
            Statement = x.Statement,
            SubjectHint = x.SubjectHint,
            AssertedBy = Enum.Parse<ClaimAssertedBy>(x.AssertedBy),
            RecordedAt = x.RecordedAt,
            SourceEvidenceId = x.SourceEvidenceId,
            StructuredParametersJson = x.StructuredParameters
        }).ToArray();
    }

    public async Task ReplaceClaimAssessmentsAsync(Guid caseId, IReadOnlyList<ClaimAssessment> assessments, CancellationToken cancellationToken)
    {
        await db.ClaimAssessments.Where(x => x.PropertyCaseId == caseId).ExecuteDeleteAsync(cancellationToken);
        foreach (var assessment in assessments)
        {
            db.ClaimAssessments.Add(new ClaimAssessmentEntity
            {
                Id = assessment.Id,
                PropertyCaseId = assessment.PropertyCaseId,
                ClaimId = assessment.ClaimId,
                Status = assessment.Status.ToString(),
                RuleId = assessment.RuleId,
                RuleVersion = assessment.RuleVersion,
                ExplanationCode = assessment.Explanation.Code,
                ExplanationParams = assessment.Explanation.Parameters.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                    ? "{}"
                    : assessment.Explanation.Parameters.GetRawText(),
                CreatedAt = assessment.CreatedAt,
                Facts = assessment.FactIds.Select(id => new ClaimAssessmentFactEntity { AssessmentId = assessment.Id, FactId = id }).ToList(),
                Evidence = assessment.EvidenceIds.Select(id => new ClaimAssessmentEvidenceEntity { AssessmentId = assessment.Id, EvidenceId = id }).ToList()
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ClaimAssessment>> GetClaimAssessmentsAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var rows = await db.ClaimAssessments.AsNoTracking().Include(x => x.Facts).Include(x => x.Evidence)
            .Where(x => x.PropertyCaseId == caseId).ToListAsync(cancellationToken);
        return rows.Select(x => new ClaimAssessment
        {
            Id = x.Id,
            PropertyCaseId = x.PropertyCaseId,
            ClaimId = x.ClaimId,
            Status = Enum.Parse<ClaimAssessmentStatus>(x.Status),
            RuleId = x.RuleId,
            RuleVersion = x.RuleVersion,
            Explanation = new FindingExplanation(
                x.ExplanationCode,
                JsonDocument.Parse(x.ExplanationParams).RootElement.Clone()),
            FactIds = x.Facts.Select(f => f.FactId).ToArray(),
            EvidenceIds = x.Evidence.Select(e => e.EvidenceId).ToArray(),
            CreatedAt = x.CreatedAt
        }).ToArray();
    }

    public async Task UpsertCollectionRunAsync(CollectionRun run, CancellationToken cancellationToken)
    {
        await db.CollectionRuns.Where(x => x.PropertyCaseId == run.PropertyCaseId && x.Kind == run.Kind.ToString())
            .ExecuteDeleteAsync(cancellationToken);
        db.CollectionRuns.Add(new CollectionRunEntity
        {
            Id = run.Id,
            PropertyCaseId = run.PropertyCaseId,
            Kind = run.Kind.ToString(),
            State = run.State.ToString(),
            RetrievedAt = run.RetrievedAt,
            SourceName = run.SourceName,
            Note = run.Note,
            MatchCount = run.MatchCount,
            ErrorCode = run.ErrorCode,
            Acquisition = run.Acquisition?.ToString(),
            SharedCollectionObservationId = run.SharedCollectionObservationId,
            CollectorId = run.CollectorId,
            CollectorVersion = run.CollectorVersion,
            ParserId = run.ParserId,
            ParserVersion = run.ParserVersion
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CollectionRun>> GetCollectionRunsAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var rows = await db.CollectionRuns.AsNoTracking().Where(x => x.PropertyCaseId == caseId).ToListAsync(cancellationToken);
        return rows.Select(x => new CollectionRun
        {
            Id = x.Id,
            PropertyCaseId = x.PropertyCaseId,
            Kind = Enum.Parse<CollectionKind>(x.Kind),
            State = Enum.Parse<CollectionState>(x.State),
            RetrievedAt = x.RetrievedAt,
            SourceName = x.SourceName,
            Note = x.Note,
            MatchCount = x.MatchCount,
            ErrorCode = x.ErrorCode,
            Acquisition = string.IsNullOrWhiteSpace(x.Acquisition) ? null : Enum.Parse<CollectionAcquisition>(x.Acquisition),
            SharedCollectionObservationId = x.SharedCollectionObservationId,
            CollectorId = x.CollectorId,
            CollectorVersion = x.CollectorVersion,
            ParserId = x.ParserId,
            ParserVersion = x.ParserVersion
        }).ToArray();
    }
}
