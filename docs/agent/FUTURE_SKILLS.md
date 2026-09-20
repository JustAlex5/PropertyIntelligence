# Future skill map

Planning only. Do **not** implement these technologies because they appear here.

Agent skills are development aids. Runtime choices stay in `docs/architecture/` and the current approved phase.

## Phase 1 — Core slice (now)

**Runtime:** .NET 10, ASP.NET Core, EF Core, PostgreSQL, PostGIS *extension only*, xUnit, Testcontainers.

**Agent:** `AGENTS.md`, Shell/`dotnet`, explore, ReadLints, WebSearch for library docs. Bugbot on request after code exists.

**Not in this phase:** Docker Compose files, geometry, Vertex, Python service, PDF, OSINT, auth, UI.

## Phase 2 — Address / planning / GIS

**Prerequisite:** [ADR-006](../adr/ADR-006-shared-property-knowledge.md) accepted. Approve [ADR-007](../adr/ADR-007-spatial-entity-levels.md) and [PHASE_2_PLAN.md](../architecture/PHASE_2_PLAN.md) before code. Collectors write **shared** evidence on the correct `SpatialEntity` (Plan/Parcel, not unit flattening). Cases union at analysis. Do not hang XPLAN off Customer A's `PropertyCase`.

**Likely runtime:** `Property` + `SpatialEntity`, PostGIS 2039, XPLAN MapServer adapter, parcel geometry from SOI/GovMap ports, geocoding via GovMap documented API.

**Agent then:** `property-source-integration` (project skill), optional geosql-style PostGIS authoring, browser only if a map UI exists.

**Still not:** Kafka, Elasticsearch, a second database, comments, auth, Mavat scrape, graph DB.

## Phase 3 — Official document ingestion

**Likely runtime:** PDF/scan intake, deterministic parsers first, OCR only if required, object storage (MinIO) when JSONB blobs are too large.

**Agent then:** PDF document skill (dev aid), `property-source-integration`. Not Vertex-as-truth.

## Phase 4 — OSINT / open web

**Likely runtime:** HTTP collectors → Evidence + **Claims**, source authority classes.

**Agent then:** `property-source-integration`, WebFetch for adapter research. Do **not** install person-dossier OSINT skills.

## Phase 5 — Vertex / Python extraction

**Likely runtime:** Separate Python worker, Vertex structured output as **Claim / ExtractionCandidate** only.

**Agent then:** `property-ai-extraction` (must encode ADR-003), `gcloud` docs. Domain still has no Vertex reference.

## Phase 6 — Report rendering

**Likely runtime:** PDF/HTML renderer consuming snapshots; branding for professionals.

**Agent then:** `property-report-section`, PDF layout skill as renderer helper. Domain still does not compute findings in the renderer.

## Phase 7 — Identity and commercial

**Likely runtime:** Authn/z, organizations, subscriptions, clients, capabilities. Same `PropertyCase`.

**Agent then:** `review-security`, capability-aware API rules. No `IndividualPropertyCase`.

## Phase 8 — Delivery

**Likely runtime:** Docker Compose (dev), Swarm or successor (prod), observability.

**Agent then:** Remote Containers optional, `ci-investigator`, compose/swarm runbooks. Adding Compose here does not pull it into Phase 1.

## Cross-cutting (any later phase)

| Need | Tooling |
| --- | --- |
| Architecture / ADR | Existing `docs/adr/`; Plan mode before a new phase |
| API contract | Architecture docs; optional OpenAPI when a client exists |
| Schema review | `dotnet-data` skill if installed; still no extra stores |
| Code review | Bugbot / security-review on request |
| GitHub | `gh`, `split-to-prs` if a change must be split |
