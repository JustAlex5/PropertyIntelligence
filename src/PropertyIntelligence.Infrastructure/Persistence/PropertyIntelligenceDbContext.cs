using Microsoft.EntityFrameworkCore;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Infrastructure.Persistence.Entities;

namespace PropertyIntelligence.Infrastructure.Persistence;

public sealed class PropertyIntelligenceDbContext(DbContextOptions<PropertyIntelligenceDbContext> options) : DbContext(options)
{
    public DbSet<PropertyCaseEntity> PropertyCases => Set<PropertyCaseEntity>();
    public DbSet<PropertyAddressEntity> Addresses => Set<PropertyAddressEntity>();
    public DbSet<ParcelEntity> Parcels => Set<ParcelEntity>();
    public DbSet<PartyEntity> Parties => Set<PartyEntity>();
    public DbSet<SourceEntity> Sources => Set<SourceEntity>();
    public DbSet<EvidenceEntity> Evidence => Set<EvidenceEntity>();
    public DbSet<FactEntity> Facts => Set<FactEntity>();
    public DbSet<FactEvidenceEntity> FactEvidence => Set<FactEvidenceEntity>();
    public DbSet<FindingEntity> Findings => Set<FindingEntity>();
    public DbSet<FindingFactEntity> FindingFacts => Set<FindingFactEntity>();
    public DbSet<FindingEvidenceEntity> FindingEvidence => Set<FindingEvidenceEntity>();
    public DbSet<ReportEntity> Reports => Set<ReportEntity>();
    public DbSet<ClaimEntity> Claims => Set<ClaimEntity>();
    public DbSet<ClaimAssessmentEntity> ClaimAssessments => Set<ClaimAssessmentEntity>();
    public DbSet<CollectionRunEntity> CollectionRuns => Set<CollectionRunEntity>();
    public DbSet<SharedCollectionObservationRow> SharedCollectionObservations => Set<SharedCollectionObservationRow>();
    public DbSet<SharedCollectionObservationEvidenceRow> SharedCollectionObservationEvidence => Set<SharedCollectionObservationEvidenceRow>();
    public DbSet<CollectionFlightResultRow> CollectionFlightResults => Set<CollectionFlightResultRow>();
    public DbSet<ObservedEventRow> ObservedEvents => Set<ObservedEventRow>();
    public DbSet<SpatialEntityRow> SpatialEntities => Set<SpatialEntityRow>();
    public DbSet<SpatialEntityRelationRow> SpatialEntityRelations => Set<SpatialEntityRelationRow>();
    public DbSet<SharedPropertyRow> Properties => Set<SharedPropertyRow>();
    public DbSet<AccountEntity> Accounts => Set<AccountEntity>();
    public DbSet<OrganizationEntity> Organizations => Set<OrganizationEntity>();
    public DbSet<OrganizationMemberEntity> OrganizationMembers => Set<OrganizationMemberEntity>();
    public DbSet<OrganizationInvitationEntity> OrganizationInvitations => Set<OrganizationInvitationEntity>();
    public DbSet<CaseAccessEntity> CaseAccess => Set<CaseAccessEntity>();
    public DbSet<SecurityAuditEventEntity> SecurityAuditEvents => Set<SecurityAuditEventEntity>();
    public DbSet<OrganizationBrandingEntity> OrganizationBranding => Set<OrganizationBrandingEntity>();
    public DbSet<OrganizationBrandingRevisionEntity> OrganizationBrandingRevisions => Set<OrganizationBrandingRevisionEntity>();
    public DbSet<AssetEntity> Assets => Set<AssetEntity>();
    public DbSet<ReportPdfEntity> ReportPdfs => Set<ReportPdfEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("postgis");

        modelBuilder.Entity<PropertyCaseEntity>(e =>
        {
            e.ToTable("property_cases", t => t.HasCheckConstraint(
                "property_cases_owner_xor",
                "(\"AccessState\" = 'LegacyUnauthenticated' AND \"OwnerAccountId\" IS NULL AND \"OwnerOrganizationId\" IS NULL) OR (\"AccessState\" IN ('Active', 'Archived') AND ((\"OwnerAccountId\" IS NOT NULL AND \"OwnerOrganizationId\" IS NULL) OR (\"OwnerAccountId\" IS NULL AND \"OwnerOrganizationId\" IS NOT NULL)))"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).IsRequired();
            e.Property(x => x.AccessState).IsRequired().HasDefaultValue(CaseAccessState.LegacyUnauthenticated.ToString());
            e.HasIndex(x => x.OwnerAccountId);
            e.HasIndex(x => x.OwnerOrganizationId);
            e.HasOne(x => x.Address).WithOne().HasForeignKey<PropertyAddressEntity>(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Parcel).WithOne().HasForeignKey<ParcelEntity>(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Parties).WithOne().HasForeignKey(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Sources).WithOne().HasForeignKey(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Evidence).WithOne().HasForeignKey(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Facts).WithOne().HasForeignKey(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Findings).WithOne().HasForeignKey(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Reports).WithOne().HasForeignKey(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Claims).WithOne().HasForeignKey(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.ClaimAssessments).WithOne().HasForeignKey(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.CollectionRuns).WithOne().HasForeignKey(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<SharedPropertyRow>().WithMany().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SpatialEntityRow>().WithMany().HasForeignKey(x => x.ResolvedParcelSpatialEntityId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AccountEntity>().WithMany().HasForeignKey(x => x.OwnerAccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<OrganizationEntity>().WithMany().HasForeignKey(x => x.OwnerOrganizationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AccountEntity>().WithMany().HasForeignKey(x => x.CreatedByAccountId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PropertyAddressEntity>(e =>
        {
            e.ToTable("property_addresses");
            e.HasKey(x => x.PropertyCaseId);
        });

        modelBuilder.Entity<ParcelEntity>(e =>
        {
            e.ToTable("parcels");
            e.HasKey(x => x.PropertyCaseId);
        });

        modelBuilder.Entity<PartyEntity>(e =>
        {
            e.ToTable("parties");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.PropertyCaseId);
        });

        modelBuilder.Entity<SourceEntity>(e =>
        {
            e.ToTable("sources", t => t.HasCheckConstraint(
                "sources_custody_xor",
                "(\"PropertyCaseId\" IS NOT NULL AND \"SpatialEntityId\" IS NULL) OR (\"PropertyCaseId\" IS NULL AND \"SpatialEntityId\" IS NOT NULL)"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.PropertyCaseId);
            e.HasIndex(x => x.SpatialEntityId);
            e.HasMany(x => x.Evidence).WithOne(x => x.Source).HasForeignKey(x => x.SourceId);
            e.HasOne<SpatialEntityRow>().WithMany().HasForeignKey(x => x.SpatialEntityId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EvidenceEntity>(e =>
        {
            e.ToTable("evidence", t => t.HasCheckConstraint(
                "evidence_custody_xor",
                "(\"PropertyCaseId\" IS NOT NULL AND \"SpatialEntityId\" IS NULL) OR (\"PropertyCaseId\" IS NULL AND \"SpatialEntityId\" IS NOT NULL)"));
            e.HasKey(x => x.Id);
            e.Property(x => x.RawPayload).HasColumnType("jsonb");
            e.HasIndex(x => x.PropertyCaseId);
            e.HasIndex(x => x.SpatialEntityId);
            e.HasIndex(x => x.ContentHash)
                .IsUnique()
                .HasFilter("\"SpatialEntityId\" IS NOT NULL");
            e.HasIndex(x => new { x.PropertyCaseId, x.ContentHash })
                .IsUnique()
                .HasFilter("\"PropertyCaseId\" IS NOT NULL");
            e.HasOne<SpatialEntityRow>().WithMany().HasForeignKey(x => x.SpatialEntityId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FactEntity>(e =>
        {
            e.ToTable("facts", t => t.HasCheckConstraint(
                "facts_custody_xor",
                "(\"PropertyCaseId\" IS NOT NULL AND \"SpatialEntityId\" IS NULL) OR (\"PropertyCaseId\" IS NULL AND \"SpatialEntityId\" IS NOT NULL)"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Payload).HasColumnType("jsonb");
            e.HasIndex(x => new { x.PropertyCaseId, x.FactType });
            e.HasIndex(x => new { x.SpatialEntityId, x.FactType });
            e.HasMany(x => x.EvidenceLinks).WithOne().HasForeignKey(x => x.FactId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<SpatialEntityRow>().WithMany().HasForeignKey(x => x.SpatialEntityId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FactEvidenceEntity>(e =>
        {
            e.ToTable("fact_evidence");
            e.HasKey(x => new { x.FactId, x.EvidenceId });
        });

        modelBuilder.Entity<FindingEntity>(e =>
        {
            e.ToTable("findings");
            e.HasKey(x => x.Id);
            e.Property(x => x.ExplanationParams).HasColumnType("jsonb");
            e.HasIndex(x => x.PropertyCaseId);
            e.HasMany(x => x.Facts).WithOne().HasForeignKey(x => x.FindingId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Evidence).WithOne().HasForeignKey(x => x.FindingId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Claims).WithOne().HasForeignKey(x => x.FindingId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FindingFactEntity>(e =>
        {
            e.ToTable("finding_facts");
            e.HasKey(x => new { x.FindingId, x.FactId });
        });

        modelBuilder.Entity<FindingEvidenceEntity>(e =>
        {
            e.ToTable("finding_evidence");
            e.HasKey(x => new { x.FindingId, x.EvidenceId });
        });

        modelBuilder.Entity<FindingClaimEntity>(e =>
        {
            e.ToTable("finding_claims");
            e.HasKey(x => new { x.FindingId, x.ClaimId });
        });

        modelBuilder.Entity<ReportEntity>(e =>
        {
            e.ToTable("reports");
            e.HasKey(x => x.Id);
            e.Property(x => x.Snapshot).HasColumnType("jsonb");
            e.HasIndex(x => new { x.PropertyCaseId, x.GeneratedAt });
        });

        modelBuilder.Entity<SpatialEntityRow>(e =>
        {
            e.ToTable("spatial_entities", t => t.HasCheckConstraint(
                "spatial_entities_kind_chk",
                "\"Kind\" IN ('SubParcel', 'Building', 'Parcel', 'PlanningArea', 'UrbanRenewalProject', 'Plan')"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.Kind, x.NaturalKey }).IsUnique();
            e.Property(x => x.Geom).HasColumnType("geometry(MultiPolygon, 2039)");
            e.HasIndex(x => x.Geom).HasMethod("GIST").HasFilter("\"Geom\" IS NOT NULL");
        });

        modelBuilder.Entity<SpatialEntityRelationRow>(e =>
        {
            e.ToTable("spatial_entity_relations", t =>
            {
                t.HasCheckConstraint("spatial_rel_type_chk", "\"RelationType\" IN ('Contains', 'Within', 'Intersects', 'IncludedIn', 'Covers')");
                t.HasCheckConstraint("spatial_rel_method_chk", "\"Method\" IN ('CadastralHierarchy', 'SpatialPredicate', 'OfficialAttribute')");
                t.HasCheckConstraint("spatial_rel_not_self", "\"FromEntityId\" <> \"ToEntityId\"");
            });
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.FromEntityId, x.ToEntityId, x.RelationType })
                .IsUnique()
                .HasFilter("\"SupersededById\" IS NULL");
            e.HasOne(x => x.FromEntity).WithMany().HasForeignKey(x => x.FromEntityId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ToEntity).WithMany().HasForeignKey(x => x.ToEntityId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<EvidenceEntity>().WithMany().HasForeignKey(x => x.EvidenceId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SharedPropertyRow>(e =>
        {
            e.ToTable("properties");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.SpatialEntityId).IsUnique();
            e.HasIndex(x => new { x.Block, x.Parcel, x.SubParcel }).IsUnique();
            e.HasOne<SpatialEntityRow>().WithMany().HasForeignKey(x => x.SpatialEntityId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ClaimEntity>(e =>
        {
            e.ToTable("claims");
            e.HasKey(x => x.Id);
            e.Property(x => x.StructuredParameters).HasColumnType("jsonb");
            e.HasIndex(x => x.PropertyCaseId);
            e.HasOne<EvidenceEntity>().WithMany().HasForeignKey(x => x.SourceEvidenceId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ClaimAssessmentEntity>(e =>
        {
            e.ToTable("claim_assessments");
            e.HasKey(x => x.Id);
            e.Property(x => x.ExplanationParams).HasColumnType("jsonb");
            e.HasIndex(x => x.PropertyCaseId);
            e.HasIndex(x => x.ClaimId);
            e.HasOne<ClaimEntity>().WithMany().HasForeignKey(x => x.ClaimId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Facts).WithOne().HasForeignKey(x => x.AssessmentId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Evidence).WithOne().HasForeignKey(x => x.AssessmentId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ClaimAssessmentFactEntity>(e =>
        {
            e.ToTable("claim_assessment_facts");
            e.HasKey(x => new { x.AssessmentId, x.FactId });
        });

        modelBuilder.Entity<ClaimAssessmentEvidenceEntity>(e =>
        {
            e.ToTable("claim_assessment_evidence");
            e.HasKey(x => new { x.AssessmentId, x.EvidenceId });
        });

        modelBuilder.Entity<CollectionRunEntity>(e =>
        {
            e.ToTable("collection_runs", t =>
            {
                t.HasCheckConstraint(
                    "collection_runs_kind_chk",
                    "\"Kind\" IN ('Planning', 'UrbanRenewal', 'Permits')");
                t.HasCheckConstraint(
                    "collection_runs_acquisition_chk",
                    "\"Acquisition\" IS NULL OR \"Acquisition\" IN ('ExternalQuery', 'ReusedSharedObservation')");
            });
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.PropertyCaseId, x.Kind }).IsUnique();
            e.HasOne<SharedCollectionObservationRow>().WithMany().HasForeignKey(x => x.SharedCollectionObservationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SharedCollectionObservationRow>(e =>
        {
            e.ToTable("shared_collection_observations", t =>
            {
                t.HasCheckConstraint(
                    "shared_obs_source_chk",
                    "\"SourceKey\" IN ('XplanLayer1', 'MochDeclaredComplexes', 'TelAvivIView2Layer772')");
                t.HasCheckConstraint(
                    "shared_obs_result_chk",
                    "\"Result\" IN ('MatchFound', 'CollectedNoMatch', 'Failed')");
            });
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.SourceKey, x.SpatialEntityId })
                .IsUnique()
                .HasFilter("\"SupersededById\" IS NULL AND \"Result\" IN ('MatchFound', 'CollectedNoMatch')");
            e.HasIndex(x => new { x.SpatialEntityId, x.SourceKey, x.CollectedAt });
            e.HasOne<SpatialEntityRow>().WithMany().HasForeignKey(x => x.SpatialEntityId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SharedCollectionObservationRow>().WithMany().HasForeignKey(x => x.SupersededById)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Evidence).WithOne().HasForeignKey(x => x.ObservationId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SharedCollectionObservationEvidenceRow>(e =>
        {
            e.ToTable("shared_collection_observation_evidence");
            e.HasKey(x => new { x.ObservationId, x.EvidenceId });
            e.HasOne<EvidenceEntity>().WithMany().HasForeignKey(x => x.EvidenceId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CollectionFlightResultRow>(e =>
        {
            e.ToTable("collection_flight_results", t => t.HasCheckConstraint(
                "collection_flight_outcome_chk",
                "\"Outcome\" IN ('Success', 'Failed')"));
            e.HasKey(x => x.CanonicalKey);
            e.Property(x => x.CanonicalKey).HasMaxLength(512);
            e.HasIndex(x => x.ObservationId);
        });

        modelBuilder.Entity<ObservedEventRow>(e =>
        {
            e.ToTable("observed_events");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.SpatialEntityId, x.EvidenceId, x.Milestone }).IsUnique();
            e.HasOne<SpatialEntityRow>().WithMany().HasForeignKey(x => x.SpatialEntityId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<EvidenceEntity>().WithMany().HasForeignKey(x => x.EvidenceId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AccountEntity>(e =>
        {
            e.ToTable("accounts");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ExternalIdentityProvider, x.ExternalIdentityId }).IsUnique();
            e.Property(x => x.ExternalIdentityProvider).IsRequired();
            e.Property(x => x.ExternalIdentityId).IsRequired();
            e.Property(x => x.Status).IsRequired();
            e.Property(x => x.PreferredUsageType).IsRequired();
        });

        modelBuilder.Entity<OrganizationEntity>(e =>
        {
            e.ToTable("organizations");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired();
            e.HasOne<AccountEntity>().WithMany().HasForeignKey(x => x.CreatedByAccountId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OrganizationMemberEntity>(e =>
        {
            e.ToTable("organization_members", t => t.HasCheckConstraint(
                "organization_members_role_chk",
                "\"Role\" IN ('Owner', 'Admin', 'Member')"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.OrganizationId, x.AccountId })
                .IsUnique()
                .HasFilter("\"RevokedAt\" IS NULL");
            e.HasIndex(x => x.OrganizationId);
            e.HasOne<OrganizationEntity>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AccountEntity>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OrganizationInvitationEntity>(e =>
        {
            e.ToTable("organization_invitations", t => t.HasCheckConstraint(
                "organization_invitations_role_chk",
                "\"Role\" IN ('Owner', 'Admin', 'Member')"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.OrganizationId);
            e.HasOne<OrganizationEntity>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AccountEntity>().WithMany().HasForeignKey(x => x.InvitedByAccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AccountEntity>().WithMany().HasForeignKey(x => x.AcceptedByAccountId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CaseAccessEntity>(e =>
        {
            e.ToTable("case_access", t =>
            {
                t.HasCheckConstraint(
                    "case_access_grantee_xor",
                    "(\"AccountId\" IS NOT NULL AND \"OrganizationId\" IS NULL) OR (\"AccountId\" IS NULL AND \"OrganizationId\" IS NOT NULL)");
                t.HasCheckConstraint(
                    "case_access_role_chk",
                    "\"Role\" IN ('Collaborator', 'Viewer')");
            });
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.PropertyCaseId, x.AccountId })
                .IsUnique()
                .HasFilter("\"RevokedAt\" IS NULL AND \"AccountId\" IS NOT NULL");
            e.HasIndex(x => new { x.PropertyCaseId, x.OrganizationId })
                .IsUnique()
                .HasFilter("\"RevokedAt\" IS NULL AND \"OrganizationId\" IS NOT NULL");
            e.HasIndex(x => x.PropertyCaseId).HasFilter("\"RevokedAt\" IS NULL");
            e.HasOne<PropertyCaseEntity>().WithMany().HasForeignKey(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AccountEntity>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<OrganizationEntity>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AccountEntity>().WithMany().HasForeignKey(x => x.GrantedByAccountId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SecurityAuditEventEntity>(e =>
        {
            e.ToTable("security_audit_events");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.At);
            e.HasIndex(x => x.PropertyCaseId);
            e.HasIndex(x => x.OrganizationId);
        });

        modelBuilder.Entity<AssetEntity>(e =>
        {
            e.ToTable("assets", t =>
            {
                t.HasCheckConstraint(
                    "assets_custody_xor",
                    "(\"OrganizationId\" IS NOT NULL AND \"PropertyCaseId\" IS NULL) OR (\"OrganizationId\" IS NULL AND \"PropertyCaseId\" IS NOT NULL)");
                t.HasCheckConstraint(
                    "assets_purpose_chk",
                    "\"Purpose\" IN ('Logo', 'ReportPdf', 'LandRegistryExtract')");
                t.HasCheckConstraint(
                    "assets_custody_kind_chk",
                    "\"CustodyKind\" IN ('Organization', 'PropertyCase')");
            });
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.StorageKey).IsUnique();
            e.HasIndex(x => new { x.OrganizationId, x.ContentHash })
                .HasFilter("\"OrganizationId\" IS NOT NULL");
            e.HasIndex(x => new { x.PropertyCaseId, x.ContentHash })
                .HasFilter("\"PropertyCaseId\" IS NOT NULL");
            e.Property(x => x.StorageKey).IsRequired();
            e.Property(x => x.ContentType).IsRequired();
            e.Property(x => x.ContentHash).IsRequired();
            e.Property(x => x.OriginalFileName).IsRequired();
            e.Property(x => x.CustodyKind).IsRequired();
            e.Property(x => x.Purpose).IsRequired();
            e.HasOne<OrganizationEntity>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PropertyCaseEntity>().WithMany().HasForeignKey(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AccountEntity>().WithMany().HasForeignKey(x => x.CreatedByAccountId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OrganizationBrandingEntity>(e =>
        {
            e.ToTable("organization_branding");
            e.HasKey(x => x.OrganizationId);
            e.Property(x => x.DisplayName).IsRequired();
            e.HasOne<OrganizationEntity>().WithOne().HasForeignKey<OrganizationBrandingEntity>(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AssetEntity>().WithMany().HasForeignKey(x => x.LogoAssetId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OrganizationBrandingRevisionEntity>(e =>
        {
            e.ToTable("organization_branding_revisions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.OrganizationId, x.ContentHash }).IsUnique();
            e.Property(x => x.DisplayName).IsRequired();
            e.Property(x => x.ContentHash).IsRequired();
            e.HasOne<OrganizationEntity>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AssetEntity>().WithMany().HasForeignKey(x => x.LogoAssetId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ReportPdfEntity>(e =>
        {
            e.ToTable("report_pdfs");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ReportId, x.BrandingRevisionId, x.RendererVersion })
                .IsUnique()
                .HasFilter("\"BrandingRevisionId\" IS NOT NULL");
            e.HasIndex(x => new { x.ReportId, x.RendererVersion })
                .IsUnique()
                .HasFilter("\"BrandingRevisionId\" IS NULL");
            e.HasIndex(x => new { x.PropertyCaseId, x.ReportId, x.CreatedAt });
            e.Property(x => x.RendererId).IsRequired();
            e.Property(x => x.RendererVersion).IsRequired();
            e.HasOne<ReportEntity>().WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PropertyCaseEntity>().WithMany().HasForeignKey(x => x.PropertyCaseId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<OrganizationBrandingRevisionEntity>().WithMany().HasForeignKey(x => x.BrandingRevisionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AssetEntity>().WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AccountEntity>().WithMany().HasForeignKey(x => x.CreatedByAccountId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
