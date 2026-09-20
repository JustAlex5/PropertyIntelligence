# ADR-004 — PostgreSQL and PostGIS as system of record

**Status:** Proposed (Phase 0)  
**Date:** 2026-09-18

## Context

The system must persist cases, provenance, facts, findings, and report snapshots. Later it must store coordinates, parcel polygons, planning polygons, and run intersections and proximity searches.

The default stack names PostgreSQL + PostGIS. Other stores (MongoDB, Elasticsearch, Redis) were available as habits, not requirements.

## Decision

1. **PostgreSQL is the only data store in Phase 1.**
2. **Enable PostGIS in the first database** (`CREATE EXTENSION postgis`) so later spatial migrations are not blocked by a non-spatial cluster.
3. **Do not add geometry columns in Phase 1.** Enable the extension; wait for real coordinates.
4. **Prefer relational columns** for identities, enums, and links. Use JSONB for `evidence.raw_payload`, `facts.payload`, `findings.explanation_params`, and `reports.snapshot` only.
5. **Do not introduce** MongoDB, Elasticsearch, Redis, Kafka, or a second system of record.
6. **pgvector** and **MinIO** are deferred until semantic search or large binary storage is an actual requirement. Phase 1 mock JSON fits in `raw_payload`.
7. **SRID for cadastral and planning polygons is EPSG:2039** when those columns appear (Phase 2 design). WGS84 4326 remains optional for geocoded address points later.

## Consequences

Positive:

- One operational database.
- Provenance joins are ordinary foreign keys.
- Spatial later is an additive migration, not a platform change.

Negative:

- JSONB fact payloads need version prefixes and parser discipline.
- Large documents will eventually force object storage; hashes stay in PostgreSQL.

## Alternatives considered

**Document database for the whole case.** Rejected: provenance queries and constraints become optional; the domain is relational.

**Elasticsearch from day one for search.** Rejected: no search product in Phase 1.

**Skip PostGIS until Phase N.** Rejected only at the *extension* level: standing up a later spatial-capable cluster is more expensive than enabling the extension now. Unused columns were also considered and rejected.

**Separate reporting warehouse.** Rejected: one snapshot JSONB column is enough.

## See also

- [DATA_MODEL.md](../architecture/DATA_MODEL.md)
