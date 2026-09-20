using Microsoft.EntityFrameworkCore;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Knowledge;
using PropertyIntelligence.Domain.Spatial;
using PropertyIntelligence.Infrastructure.Persistence.Entities;
using PropertyIntelligence.Infrastructure.Spatial;

namespace PropertyIntelligence.Infrastructure.Persistence;

public sealed class SpatialKnowledgeRepository(PropertyIntelligenceDbContext db)
    : ISpatialKnowledgeRepository, ISharedKnowledgeWriter, ISharedCollectionObservationStore
{
    public async Task<PropertyIdentity?> GetPropertyByParcelRefAsync(string block, string parcel, string subParcel, CancellationToken cancellationToken)
    {
        var row = await db.Properties.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Block == block && x.Parcel == parcel && x.SubParcel == subParcel, cancellationToken);
        return row is null ? null : ToProperty(row);
    }

    public async Task<PropertyIdentity> AddPropertyAsync(PropertyIdentity property, CancellationToken cancellationToken)
    {
        db.Properties.Add(new SharedPropertyRow
        {
            Id = property.Id,
            SpatialEntityId = property.SpatialEntityId,
            Block = property.Block,
            Parcel = property.Parcel,
            SubParcel = property.SubParcel,
            CreatedAt = property.CreatedAt
        });
        await db.SaveChangesAsync(cancellationToken);
        return property;
    }

    public async Task SetCasePropertyAsync(Guid caseId, Guid propertyId, Guid resolvedParcelSpatialEntityId, CancellationToken cancellationToken)
    {
        var entity = await db.PropertyCases.FirstAsync(x => x.Id == caseId, cancellationToken);
        entity.PropertyId = propertyId;
        entity.ResolvedParcelSpatialEntityId = resolvedParcelSpatialEntityId;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SetCaseResolvedParcelAsync(Guid caseId, Guid resolvedParcelSpatialEntityId, CancellationToken cancellationToken)
    {
        var entity = await db.PropertyCases.FirstAsync(x => x.Id == caseId, cancellationToken);
        entity.ResolvedParcelSpatialEntityId = resolvedParcelSpatialEntityId;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<SpatialEntity?> GetEntityAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.SpatialEntities.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return row is null ? null : ToEntity(row);
    }

    public async Task<SpatialEntity?> GetEntityByKeyAsync(SpatialEntityKind kind, string naturalKey, CancellationToken cancellationToken)
    {
        var kindName = kind.ToString();
        var row = await db.SpatialEntities.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Kind == kindName && x.NaturalKey == naturalKey, cancellationToken);
        return row is null ? null : ToEntity(row);
    }

    public async Task<IReadOnlyList<SpatialEntity>> GetEntitiesAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var rows = await db.SpatialEntities.AsNoTracking().Where(x => ids.Contains(x.Id)).ToListAsync(cancellationToken);
        return rows.Select(ToEntity).ToArray();
    }

    public async Task<IReadOnlyList<SpatialEntityRelation>> GetCurrentRelationsFromAsync(Guid fromEntityId, CancellationToken cancellationToken)
    {
        var rows = await db.SpatialEntityRelations.AsNoTracking()
            .Where(x => x.FromEntityId == fromEntityId && x.SupersededById == null)
            .ToListAsync(cancellationToken);
        return rows.Select(ToRelation).ToArray();
    }

    public async Task<IReadOnlyList<Fact>> GetFactsByIdsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var rows = await db.Facts.AsNoTracking().Include(x => x.EvidenceLinks)
            .Where(x => ids.Contains(x.Id)).ToListAsync(cancellationToken);
        return rows.Select(PersistenceMapping.ToFact).ToArray();
    }

    public async Task<IReadOnlyList<EvidenceRecord>> GetEvidenceByIdsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var rows = await db.Evidence.AsNoTracking().Include(x => x.Source)
            .Where(x => ids.Contains(x.Id)).ToListAsync(cancellationToken);
        return rows.Select(PersistenceMapping.ToEvidence).ToArray();
    }

    public async Task<(IReadOnlyList<Fact> Facts, IReadOnlyList<EvidenceRecord> Evidence, IReadOnlyList<SpatialEntity> Entities, IReadOnlyList<SpatialEntityRelation> Relations, IReadOnlyList<ObservedEvent> ObservedEvents)>
        GetReachableSharedKnowledgeAsync(Guid? subParcelEntityId, Guid? parcelEntityId, CancellationToken cancellationToken)
    {
        var entityIds = new HashSet<Guid>();
        var relations = new List<SpatialEntityRelationRow>();

        if (subParcelEntityId is not null)
        {
            entityIds.Add(subParcelEntityId.Value);
            var fromSub = await db.SpatialEntityRelations.AsNoTracking()
                .Where(x => x.FromEntityId == subParcelEntityId && x.SupersededById == null)
                .ToListAsync(cancellationToken);
            relations.AddRange(fromSub);
            foreach (var rel in fromSub)
            {
                entityIds.Add(rel.ToEntityId);
            }
        }

        var parcelIds = relations
            .Where(r => r.RelationType == SpatialRelationType.IncludedIn.ToString())
            .Select(r => r.ToEntityId)
            .ToHashSet();
        if (parcelEntityId is not null)
        {
            parcelIds.Add(parcelEntityId.Value);
            entityIds.Add(parcelEntityId.Value);
        }

        if (parcelIds.Count > 0)
        {
            var fromParcel = await db.SpatialEntityRelations.AsNoTracking()
                .Where(x => parcelIds.Contains(x.FromEntityId) && x.SupersededById == null)
                .ToListAsync(cancellationToken);
            relations.AddRange(fromParcel);
            foreach (var rel in fromParcel)
            {
                entityIds.Add(rel.ToEntityId);
            }
        }

        var entities = entityIds.Count == 0
            ? []
            : await db.SpatialEntities.AsNoTracking().Where(x => entityIds.Contains(x.Id)).ToListAsync(cancellationToken);
        var facts = entityIds.Count == 0
            ? []
            : await db.Facts.AsNoTracking().Include(x => x.EvidenceLinks)
                .Where(x => x.SpatialEntityId != null && entityIds.Contains(x.SpatialEntityId.Value))
                .ToListAsync(cancellationToken);
        var evidence = entityIds.Count == 0
            ? []
            : await db.Evidence.AsNoTracking().Include(x => x.Source)
                .Where(x => x.SpatialEntityId != null && entityIds.Contains(x.SpatialEntityId.Value))
                .ToListAsync(cancellationToken);

        var events = entityIds.Count == 0
            ? []
            : await db.ObservedEvents.AsNoTracking()
                .Where(x => entityIds.Contains(x.SpatialEntityId))
                .ToListAsync(cancellationToken);

        return (
            facts.Select(PersistenceMapping.ToFact).ToArray(),
            evidence.Select(PersistenceMapping.ToEvidence).ToArray(),
            entities.Select(ToEntity).ToArray(),
            relations.Select(ToRelation).ToArray(),
            events.Select(ToObservedEvent).ToArray());
    }

    public async Task<SpatialEntity> GetOrCreateEntityAsync(
        SpatialEntityKind kind,
        string naturalKey,
        string? displayName,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken)
    {
        var kindName = kind.ToString();
        var existing = await db.SpatialEntities
            .FirstOrDefaultAsync(x => x.Kind == kindName && x.NaturalKey == naturalKey, cancellationToken);
        if (existing is not null)
        {
            return ToEntity(existing);
        }

        var row = new SpatialEntityRow
        {
            Id = Guid.NewGuid(),
            Kind = kindName,
            NaturalKey = naturalKey,
            DisplayName = displayName,
            CreatedAt = createdAt
        };
        db.SpatialEntities.Add(row);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ToEntity(row);
        }
        catch (DbUpdateException ex) when (UniqueConstraint.IsViolation(ex))
        {
            db.ChangeTracker.Clear();
            return await GetEntityByKeyAsync(kind, naturalKey, cancellationToken)
                ?? throw new InvalidOperationException("Spatial entity is missing after a uniqueness conflict.");
        }
    }

    public async Task UpdateGeometryAsync(Guid spatialEntityId, string wkt, int srid, CancellationToken cancellationToken)
    {
        var row = await db.SpatialEntities.FirstAsync(x => x.Id == spatialEntityId, cancellationToken);
        row.Geom = GeometryWkt.ParseMultiPolygon(wkt, srid);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<EvidenceRecord?> FindEvidenceByHashAsync(string contentHash, CancellationToken cancellationToken)
    {
        var row = await db.Evidence.AsNoTracking().Include(x => x.Source)
            .FirstOrDefaultAsync(x => x.ContentHash == contentHash && x.SpatialEntityId != null, cancellationToken);
        return row is null ? null : PersistenceMapping.ToEvidence(row);
    }

    public async Task<EvidenceRecord> AddSharedEvidenceAsync(SourceRecord source, EvidenceRecord evidence, CancellationToken cancellationToken)
    {
        db.Sources.Add(new SourceEntity
        {
            Id = source.Id,
            SpatialEntityId = source.SpatialEntityId,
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
            SpatialEntityId = evidence.SpatialEntityId,
            SourceId = evidence.SourceId,
            ContentType = evidence.ContentType.ToString(),
            ContentHash = evidence.ContentHash.ToString(),
            RawPayload = evidence.RawPayloadJson,
            ParserId = evidence.ParserId,
            ParserVersion = evidence.ParserVersion,
            RetrievedAt = evidence.RetrievedAt
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return evidence;
        }
        catch (DbUpdateException ex) when (UniqueConstraint.IsViolation(ex))
        {
            db.ChangeTracker.Clear();
            return await FindEvidenceByHashAsync(evidence.ContentHash.ToString(), cancellationToken)
                ?? throw new InvalidOperationException("Shared evidence is missing after a uniqueness conflict.");
        }
    }

    public async Task AddSharedFactsAsync(IReadOnlyList<Fact> facts, CancellationToken cancellationToken)
    {
        foreach (var fact in facts)
        {
            db.Facts.Add(new FactEntity
            {
                Id = fact.Id,
                SpatialEntityId = fact.SpatialEntityId,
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

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<SpatialEntityRelation> AddCurrentRelationAsync(SpatialEntityRelation relation, CancellationToken cancellationToken)
    {
        db.SpatialEntityRelations.Add(new SpatialEntityRelationRow
        {
            Id = relation.Id,
            FromEntityId = relation.FromEntityId,
            ToEntityId = relation.ToEntityId,
            RelationType = relation.RelationType.ToString(),
            Method = relation.Method.ToString(),
            SpatialPredicate = relation.SpatialPredicate,
            EvidenceId = relation.EvidenceId,
            AssertedAt = relation.AssertedAt
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return relation;
        }
        catch (DbUpdateException ex) when (UniqueConstraint.IsViolation(ex))
        {
            db.ChangeTracker.Clear();
            var existing = (await GetCurrentRelationsFromAsync(relation.FromEntityId, cancellationToken))
                .FirstOrDefault(r => r.ToEntityId == relation.ToEntityId && r.RelationType == relation.RelationType);
            return existing ?? throw new InvalidOperationException("Current spatial relation is missing after a uniqueness conflict.");
        }
    }

    public async Task<ObservedEvent?> FindObservedEventAsync(
        Guid spatialEntityId,
        Guid evidenceId,
        ObservedMilestone milestone,
        CancellationToken cancellationToken)
    {
        var name = milestone.ToString();
        var row = await db.ObservedEvents.AsNoTracking()
            .FirstOrDefaultAsync(x => x.SpatialEntityId == spatialEntityId && x.EvidenceId == evidenceId && x.Milestone == name, cancellationToken);
        return row is null ? null : ToObservedEvent(row);
    }

    public async Task AddObservedEventAsync(ObservedEvent observedEvent, CancellationToken cancellationToken)
    {
        db.ObservedEvents.Add(new ObservedEventRow
        {
            Id = observedEvent.Id,
            SpatialEntityId = observedEvent.SpatialEntityId,
            EvidenceId = observedEvent.EvidenceId,
            ObservedAt = observedEvent.ObservedAt,
            Milestone = observedEvent.Milestone.ToString(),
            Label = observedEvent.Label
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Fact>> GetCurrentSharedFactsAsync(
        Guid spatialEntityId,
        FactType type,
        CancellationToken cancellationToken)
    {
        var typeName = type.ToString();
        var rows = await db.Facts.AsNoTracking().Include(x => x.EvidenceLinks)
            .Where(x => x.SpatialEntityId == spatialEntityId
                && x.FactType == typeName
                && x.SupersededByFactId == null)
            .ToListAsync(cancellationToken);
        return rows.Select(PersistenceMapping.ToFact).ToArray();
    }

    public async Task SupersedeFactAsync(Guid factId, Guid supersededByFactId, CancellationToken cancellationToken)
    {
        var row = await db.Facts.FirstAsync(x => x.Id == factId, cancellationToken);
        row.SupersededByFactId = supersededByFactId;
        row.VerificationStatus = VerificationStatus.Superseded.ToString();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SupersedeRelationAsync(Guid relationId, Guid supersededById, CancellationToken cancellationToken)
    {
        var row = await db.SpatialEntityRelations.FirstAsync(x => x.Id == relationId, cancellationToken);
        row.SupersededById = supersededById;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Fact>> GetCurrentSharedFactsByEvidenceIdsAsync(
        IReadOnlyList<Guid> evidenceIds,
        CancellationToken cancellationToken)
    {
        if (evidenceIds.Count == 0)
        {
            return [];
        }

        var rows = await db.Facts.AsNoTracking().Include(x => x.EvidenceLinks)
            .Where(x => x.SpatialEntityId != null
                && x.SupersededByFactId == null
                && x.EvidenceLinks.Any(l => evidenceIds.Contains(l.EvidenceId)))
            .ToListAsync(cancellationToken);
        return rows.Select(PersistenceMapping.ToFact).ToArray();
    }

    public async Task<IReadOnlyList<SpatialEntityRelation>> GetCurrentRelationsByEvidenceIdsAsync(
        IReadOnlyList<Guid> evidenceIds,
        CancellationToken cancellationToken)
    {
        if (evidenceIds.Count == 0)
        {
            return [];
        }

        var rows = await db.SpatialEntityRelations.AsNoTracking()
            .Where(x => x.SupersededById == null && evidenceIds.Contains(x.EvidenceId))
            .ToListAsync(cancellationToken);
        return rows.Select(ToRelation).ToArray();
    }

    public async Task<IReadOnlyList<ObservedEvent>> GetObservedEventsByEvidenceIdsAsync(
        IReadOnlyList<Guid> evidenceIds,
        CancellationToken cancellationToken)
    {
        if (evidenceIds.Count == 0)
        {
            return [];
        }

        var rows = await db.ObservedEvents.AsNoTracking()
            .Where(x => evidenceIds.Contains(x.EvidenceId))
            .ToListAsync(cancellationToken);
        return rows.Select(ToObservedEvent).ToArray();
    }

    public async Task<SharedCollectionObservation?> GetCurrentSuccessfulAsync(
        KnowledgeSourceKey sourceKey,
        Guid spatialEntityId,
        CancellationToken cancellationToken)
    {
        var source = sourceKey.ToString();
        var row = await db.SharedCollectionObservations.AsNoTracking()
            .Where(x => x.SourceKey == source
                && x.SpatialEntityId == spatialEntityId
                && x.SupersededById == null
                && (x.Result == CollectionState.MatchFound.ToString()
                    || x.Result == CollectionState.CollectedNoMatch.ToString()))
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : ToObservation(row);
    }

    public async Task<SharedCollectionObservation?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.SharedCollectionObservations.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return row is null ? null : ToObservation(row);
    }

    public async Task<IReadOnlyList<Guid>> GetAttributedEvidenceIdsAsync(Guid observationId, CancellationToken cancellationToken)
    {
        return await db.SharedCollectionObservationEvidence.AsNoTracking()
            .Where(x => x.ObservationId == observationId)
            .Select(x => x.EvidenceId)
            .ToListAsync(cancellationToken);
    }

    public async Task<SharedCollectionObservation> InsertSuccessfulAsync(
        SharedCollectionObservation observation,
        IReadOnlyList<Guid> evidenceIds,
        CancellationToken cancellationToken)
    {
        var source = observation.SourceKey.ToString();
        var previous = await db.SharedCollectionObservations
            .Where(x => x.SourceKey == source
                && x.SpatialEntityId == observation.SpatialEntityId
                && x.SupersededById == null
                && (x.Result == CollectionState.MatchFound.ToString()
                    || x.Result == CollectionState.CollectedNoMatch.ToString()))
            .SingleOrDefaultAsync(cancellationToken);

        if (previous is not null)
        {
            previous.SupersededById = previous.Id;
            await db.SaveChangesAsync(cancellationToken);
        }

        var row = ToRow(observation);
        db.SharedCollectionObservations.Add(row);
        foreach (var evidenceId in evidenceIds.Distinct())
        {
            db.SharedCollectionObservationEvidence.Add(new SharedCollectionObservationEvidenceRow
            {
                ObservationId = observation.Id,
                EvidenceId = evidenceId
            });
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UniqueConstraint.IsViolation(ex))
        {
            db.ChangeTracker.Clear();
            var winner = await GetCurrentSuccessfulAsync(observation.SourceKey, observation.SpatialEntityId, cancellationToken)
                ?? throw new InvalidOperationException("Current successful observation is missing after a uniqueness conflict.");
            return winner;
        }

        if (previous is not null)
        {
            previous.SupersededById = observation.Id;
            await db.SaveChangesAsync(cancellationToken);
        }

        return observation;
    }

    public async Task<SharedCollectionObservation> InsertFailedAttemptAsync(
        SharedCollectionObservation observation,
        CancellationToken cancellationToken)
    {
        db.SharedCollectionObservations.Add(ToRow(observation));
        await db.SaveChangesAsync(cancellationToken);
        return observation;
    }

    public async Task UpsertFlightResultAsync(CollectionFlightResult result, CancellationToken cancellationToken)
    {
        var row = await db.CollectionFlightResults.FirstOrDefaultAsync(
            x => x.CanonicalKey == result.CanonicalKey, cancellationToken);
        if (row is null)
        {
            db.CollectionFlightResults.Add(new CollectionFlightResultRow
            {
                CanonicalKey = result.CanonicalKey,
                Outcome = result.Outcome.ToString(),
                ObservationId = result.ObservationId,
                CompletedAt = result.CompletedAt
            });
        }
        else
        {
            row.Outcome = result.Outcome.ToString();
            row.ObservationId = result.ObservationId;
            row.CompletedAt = result.CompletedAt;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<CollectionFlightResult?> GetFlightResultAsync(string canonicalKey, CancellationToken cancellationToken)
    {
        var row = await db.CollectionFlightResults.AsNoTracking()
            .FirstOrDefaultAsync(x => x.CanonicalKey == canonicalKey, cancellationToken);
        if (row is null)
        {
            return null;
        }

        var outcome = Enum.Parse<CollectionFlightOutcome>(row.Outcome);
        return new CollectionFlightResult(row.CanonicalKey, outcome, row.ObservationId, row.CompletedAt);
    }

    private static SharedCollectionObservationRow ToRow(SharedCollectionObservation observation) =>
        new()
        {
            Id = observation.Id,
            SourceKey = observation.SourceKey.ToString(),
            SpatialEntityId = observation.SpatialEntityId,
            Result = observation.Result.ToString(),
            CollectedAt = observation.CollectedAt,
            CollectorId = observation.CollectorId,
            CollectorVersion = observation.CollectorVersion,
            ParserId = observation.ParserId,
            ParserVersion = observation.ParserVersion,
            PolicyId = observation.PolicyId,
            PolicyVersion = observation.PolicyVersion,
            ResultFingerprint = observation.ResultFingerprint,
            ErrorCode = observation.ErrorCode,
            SupersededById = observation.SupersededById,
            CreatedAt = observation.CreatedAt
        };

    private static SharedCollectionObservation ToObservation(SharedCollectionObservationRow row) =>
        new()
        {
            Id = row.Id,
            SourceKey = Enum.Parse<KnowledgeSourceKey>(row.SourceKey),
            SpatialEntityId = row.SpatialEntityId,
            Result = Enum.Parse<CollectionState>(row.Result),
            CollectedAt = row.CollectedAt,
            CollectorId = row.CollectorId,
            CollectorVersion = row.CollectorVersion,
            ParserId = row.ParserId,
            ParserVersion = row.ParserVersion,
            PolicyId = row.PolicyId,
            PolicyVersion = row.PolicyVersion,
            ResultFingerprint = row.ResultFingerprint,
            ErrorCode = row.ErrorCode,
            SupersededById = row.SupersededById,
            CreatedAt = row.CreatedAt
        };

    private static PropertyIdentity ToProperty(SharedPropertyRow row) =>
        new()
        {
            Id = row.Id,
            SpatialEntityId = row.SpatialEntityId,
            Block = row.Block,
            Parcel = row.Parcel,
            SubParcel = row.SubParcel,
            CreatedAt = row.CreatedAt
        };

    private static SpatialEntity ToEntity(SpatialEntityRow row) =>
        new()
        {
            Id = row.Id,
            Kind = Enum.Parse<SpatialEntityKind>(row.Kind),
            NaturalKey = row.NaturalKey,
            DisplayName = row.DisplayName,
            GeometryWkt = row.Geom is null ? null : GeometryWkt.ToWkt(row.Geom),
            GeometrySrid = row.Geom?.SRID,
            CreatedAt = row.CreatedAt
        };

    private static SpatialEntityRelation ToRelation(SpatialEntityRelationRow row) =>
        new()
        {
            Id = row.Id,
            FromEntityId = row.FromEntityId,
            ToEntityId = row.ToEntityId,
            RelationType = Enum.Parse<SpatialRelationType>(row.RelationType),
            Method = Enum.Parse<SpatialRelationMethod>(row.Method),
            SpatialPredicate = row.SpatialPredicate,
            EvidenceId = row.EvidenceId,
            AssertedAt = row.AssertedAt,
            SupersededById = row.SupersededById
        };

    private static ObservedEvent ToObservedEvent(ObservedEventRow row) =>
        new()
        {
            Id = row.Id,
            SpatialEntityId = row.SpatialEntityId,
            EvidenceId = row.EvidenceId,
            ObservedAt = row.ObservedAt,
            Milestone = Enum.Parse<ObservedMilestone>(row.Milestone),
            Label = row.Label
        };
}

internal static class PersistenceMapping
{
    public static EvidenceRecord ToEvidence(EvidenceEntity x)
    {
        var parts = x.ContentHash.Split(':', 2);
        var hash = parts.Length == 2 ? new ContentHash(parts[0], parts[1]) : ContentHash.Sha256(x.ContentHash);
        return new EvidenceRecord
        {
            Id = x.Id,
            PropertyCaseId = x.PropertyCaseId,
            SpatialEntityId = x.SpatialEntityId,
            SourceId = x.SourceId,
            ContentType = Enum.Parse<EvidenceContentType>(x.ContentType),
            ContentHash = hash,
            RawPayloadJson = x.RawPayload,
            ParserId = x.ParserId,
            ParserVersion = x.ParserVersion,
            RetrievedAt = x.RetrievedAt,
            Source = new SourceRecord
            {
                Id = x.Source.Id,
                PropertyCaseId = x.Source.PropertyCaseId,
                SpatialEntityId = x.Source.SpatialEntityId,
                Kind = Enum.Parse<SourceKind>(x.Source.Kind),
                Channel = Enum.Parse<SourceChannel>(x.Source.Channel),
                AuthorityClass = Enum.Parse<AuthorityClass>(x.Source.AuthorityClass),
                Name = x.Source.Name,
                Locator = new SourceLocator(x.Source.Locator),
                RetrievedAt = x.Source.RetrievedAt
            }
        };
    }

    public static Fact ToFact(FactEntity x) =>
        new()
        {
            Id = x.Id,
            PropertyCaseId = x.PropertyCaseId,
            SpatialEntityId = x.SpatialEntityId,
            Type = Enum.Parse<FactType>(x.FactType),
            Origin = Enum.Parse<FactOrigin>(x.Origin),
            VerificationStatus = Enum.Parse<VerificationStatus>(x.VerificationStatus),
            PayloadJson = x.Payload,
            AssertedAt = x.AssertedAt,
            SupersededByFactId = x.SupersededByFactId,
            EvidenceLinks = x.EvidenceLinks.Select(l => new FactEvidenceLink(l.EvidenceId, Enum.Parse<FactEvidenceRole>(l.Role))).ToArray()
        };
}
