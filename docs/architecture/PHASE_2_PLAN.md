# Phase 2 plan

## Status

- Design: Approved
- Implementation: Completed
- ADR-007: Accepted
- Implementation deviations: documented below

This document remains the architecture record for the Phase 2 vertical slice. Sections after this status block are the **approved design** (written as “design only” before implementation) and are preserved. Do not relitigate them in code. Where the running system differs, see [Implementation deviations](#implementation-deviations).

**Independent version axes** (do not assume they match): `schemaVersion` is the serialized report contract; `ruleSetVersion` is the deterministic finding-rule set. Valid combinations include report schema **1.0** + rule set **1.1**, and schema **1.1** + rule set **1.1**. See [REPORT_MODEL.md](REPORT_MODEL.md).

ADR-006 is **accepted**. Phase 1 code and mock Tabu stay as they are. The text below was the implementation plan for Phase 2. Collector and application code were gated on approval of this plan; that approval is done and the vertical slice is implemented.

Pipeline:

```text
Address
  → Property resolution
  → Parcel (identity + geometry)
  → XPLAN / GIS
  → Shared Evidence (on the correct SpatialEntity)
  → Shared Facts
  → union with CasePrivate Evidence/Facts
  → deterministic Findings
  → new Report
```

Prerequisite reading: [ADR-006](../adr/ADR-006-shared-property-knowledge.md), [ADR-007](../adr/ADR-007-spatial-entity-levels.md), [SOURCE_MAP.md](SOURCE_MAP.md), [PROPERTY_KNOWLEDGE.md](PROPERTY_KNOWLEDGE.md).

---

## Out of scope (still)

- Rewriting Phase 1 or promoting mock Tabu to shared knowledge
- Auth, organizations, comments, manual findings, PDF, Vertex, OSINT
- Graph database / generic edge store
- Mavat HTML scrape or undocumented Mavat REST
- Undocumented GovMap `www.govmap.gov.il/api/*` as a production adapter
- Loading the full national cadastral shapefile into the app database
- Tel Aviv (or any municipal) permit collector
- XPLAN layers other than layer 1
- Building / PlanningArea / UrbanRenewalProject collectors (enums reserved only)
- Docker Swarm, MinIO, Kafka

---

## Implementation order (when approved)

1. **Additive schema** (ADR-006 + ADR-007) + EF mapping. Phase 1 columns remain valid (`property_case_id` still set on existing rows; `spatial_entity_id` null).
2. **Analysis union** of case-private facts with shared facts reachable from the case’s `Property` (empty shared set still produces Phase 1 findings).
3. **Application ports** + Infrastructure DTOs + **fixtures** (no live network required for tests).
4. **Live XPLAN adapter** (official MapServer query) behind the port.
5. **Parcel geometry adapter** (fixture first; SOI extract or GovMap documented API later).
6. **Address resolver port** (fixture / GovMap documented API). Not the identity source when Tabu already supplied `ParcelIdentity`.
7. **Finding rules + report `planning` section**.
8. **Acceptance tests** below.

Do not start step 4 before steps 1–3 exist.

---

## Collector / provider ports

Ports live in **Application**. Implementations and source DTOs live in **Infrastructure**. Domain sees `SpatialEntity`, `Evidence`, `Fact`, `SpatialEntityRelation` only.

```text
Application/
  Ports/
    IAddressResolver
    IParcelGeometryProvider
    IPlanningFeatureCollector
    ISharedKnowledgeWriter   // persists shared evidence/facts/relations; not a source DTO leak
```

### `IAddressResolver`

```text
Resolve(PropertyAddress) → AddressResolution
```

`AddressResolution`:

- `Candidates[]`: `{ Block, Parcel, Locator, RawProviderRef }`
- `Status`: `Unique` | `Ambiguous` | `NotFound` | `Unavailable`
- Never includes `SubParcel`

Production: GovMap documented `searchAndLocate` (`addressToLotParcel`) with token. Tests: fixture for בן גוריון 10 → גוש 6962 חלקה 123 (and an ambiguous fixture).

**LEGAL REVIEW REQUIRED** for persisting live GovMap payloads.

### `IParcelGeometryProvider`

```text
GetParcelPolygon(block, parcel) → ParcelGeometry
```

`ParcelGeometry`: WKT or GeoJSON in **EPSG:2039**, `retrievedAt`, `locator`, `contentHash` of canonical bytes, provider name.

Production preference: Survey of Israel parcel shapefile (query by cadastral key), or GovMap `PARCEL_ALL` via documented API. Tests: `testdata/cadastre/mock-parcel-6962-123.json`.

Disclaimer must travel with the source: **not a legal boundary reconstruction**.

### `IPlanningFeatureCollector`

```text
FindPlansIntersecting(parcelPolygon2039) → IReadOnlyList<PlanningFeature>
```

`PlanningFeature` is still an Infrastructure DTO mapped at the adapter edge to Domain. Application receives Domain drafts from a parser (`IXplanFeatureParser`), same pattern as `IEvidenceParser` for Tabu.

Parser writes:

- `SpatialEntity` kind `Plan` keyed by `mp_id` (fallback `pl_number`)
- Evidence: FeatureSet feature JSON + geometry, hash, locator = MapServer query URL + `objectid`/`mp_id`
- Facts: `PlanIdentity`, `PlanStatus` (see domain delta)
- Relation draft: `Parcel Intersects Plan`, method `SpatialPredicate`, predicate name `ST_Intersects`

Pagination: `resultOffset` until a short page; cap pages in configuration to avoid accidental national harvest.

### Collector run policy

- Trigger: explicit command (`POST .../collections/planning` or analysis option). **GET never collects.**
- If shared plan facts for this **parcel** are fresh per source TTL, reuse; else append new evidence and supersede facts.
- TTL is collector configuration, not a domain enum. Illustrative only: XPLAN 7–30 days. **LEGAL REVIEW REQUIRED** before production cache.

---

## Database delta (additive)

Phase 1 tables stay. Mock Tabu rows keep `property_case_id` and null `spatial_entity_id`.

SRID for new geometry columns: **2039** (ITM), matching XPLAN and typical SOI cadastre.

```sql
-- ADR-006 identity (case-facing unit)
CREATE TABLE properties (
    id               uuid PRIMARY KEY,
    spatial_entity_id uuid NOT NULL UNIQUE,
    block            text NOT NULL,
    parcel           text NOT NULL,
    sub_parcel       text NOT NULL,
    created_at       timestamptz NOT NULL,
    UNIQUE (block, parcel, sub_parcel)
);

CREATE TABLE property_address_aliases (
    id           uuid PRIMARY KEY,
    property_id  uuid NOT NULL REFERENCES properties (id),
    city         text NOT NULL,
    street       text NOT NULL,
    house_number text NOT NULL,
    country      text NOT NULL DEFAULT 'IL',
    raw          text NULL,
    UNIQUE (property_id, city, street, house_number)
);

-- ADR-007 subjects
CREATE TABLE spatial_entities (
    id           uuid PRIMARY KEY,
    kind         text NOT NULL,
    natural_key  text NOT NULL,
    display_name text NULL,
    geom         geometry(MultiPolygon, 2039) NULL,
    created_at   timestamptz NOT NULL,
    UNIQUE (kind, natural_key),
    CONSTRAINT spatial_entities_kind_chk CHECK (kind IN (
        'SubParcel', 'Building', 'Parcel',
        'PlanningArea', 'UrbanRenewalProject', 'Plan'
    ))
);

CREATE INDEX spatial_entities_geom_gix
    ON spatial_entities USING GIST (geom)
    WHERE geom IS NOT NULL;

-- natural_key conventions (not enforced as parsed columns):
--   SubParcel: "{block}/{parcel}/{sub_parcel}"
--   Parcel:    "{block}/{parcel}"
--   Plan:      "xplan:mp_id:{mp_id}"  -- pl_number is a fact, not the unique key

CREATE TABLE spatial_entity_relations (
    id                   uuid PRIMARY KEY,
    from_entity_id       uuid NOT NULL REFERENCES spatial_entities (id),
    to_entity_id         uuid NOT NULL REFERENCES spatial_entities (id),
    relation_type        text NOT NULL,
    method               text NOT NULL,
    spatial_predicate    text NULL,
    evidence_id          uuid NOT NULL REFERENCES evidence (id),
    asserted_at          timestamptz NOT NULL,
    superseded_by_id     uuid NULL REFERENCES spatial_entity_relations (id),
    CONSTRAINT spatial_rel_type_chk CHECK (relation_type IN (
        'Contains', 'Within', 'Intersects', 'IncludedIn', 'Covers'
    )),
    CONSTRAINT spatial_rel_method_chk CHECK (method IN (
        'CadastralHierarchy', 'SpatialPredicate', 'OfficialAttribute'
    )),
    CONSTRAINT spatial_rel_not_self CHECK (from_entity_id <> to_entity_id)
);

CREATE UNIQUE INDEX spatial_rel_current_ux
    ON spatial_entity_relations (from_entity_id, to_entity_id, relation_type)
    WHERE superseded_by_id IS NULL;

ALTER TABLE properties
    ADD CONSTRAINT properties_spatial_entity_fk
    FOREIGN KEY (spatial_entity_id) REFERENCES spatial_entities (id);

ALTER TABLE property_cases
    ADD COLUMN property_id uuid NULL REFERENCES properties (id);

-- Custody XOR: shared → spatial_entity_id; private → property_case_id
ALTER TABLE sources
    ALTER COLUMN property_case_id DROP NOT NULL,
    ADD COLUMN spatial_entity_id uuid NULL REFERENCES spatial_entities (id);

ALTER TABLE evidence
    ALTER COLUMN property_case_id DROP NOT NULL,
    ADD COLUMN spatial_entity_id uuid NULL REFERENCES spatial_entities (id);

ALTER TABLE facts
    ALTER COLUMN property_case_id DROP NOT NULL,
    ADD COLUMN spatial_entity_id uuid NULL REFERENCES spatial_entities (id);

-- Exactly one owner
ALTER TABLE evidence ADD CONSTRAINT evidence_custody_xor CHECK (
    (property_case_id IS NOT NULL AND spatial_entity_id IS NULL)
    OR (property_case_id IS NULL AND spatial_entity_id IS NOT NULL)
);

ALTER TABLE facts ADD CONSTRAINT facts_custody_xor CHECK (
    (property_case_id IS NOT NULL AND spatial_entity_id IS NULL)
    OR (property_case_id IS NULL AND spatial_entity_id IS NOT NULL)
);

ALTER TABLE sources ADD CONSTRAINT sources_custody_xor CHECK (
    (property_case_id IS NOT NULL AND spatial_entity_id IS NULL)
    OR (property_case_id IS NULL AND spatial_entity_id IS NOT NULL)
);

CREATE INDEX evidence_spatial_entity_idx ON evidence (spatial_entity_id);
CREATE INDEX facts_spatial_entity_type_idx ON facts (spatial_entity_id, fact_type);
```

`parcels` on the case (Phase 1 convenience copy of `ParcelRef`) remains. It is **not** the shared `SpatialEntity`. After analysis, `property_cases.property_id` is set when SubParcel identity is known.

Optional later: `fresh_until` on shared evidence — not required for the slice (compute from `retrieved_at` + collector policy).

**Do not** add `property_id` on evidence/facts. That would reintroduce unit flattening.

---

## PostGIS vs ordinary joins

| Need | Mechanism |
| --- | --- |
| Case → Property → SubParcel | UUID FK |
| SubParcel `IncludedIn` Parcel | **Relational insert** from cadastral keys (`6962/123/17` implies `6962/123`). No GIS. Evidence: the Tabu `ParcelIdentity` fact’s evidence is CasePrivate, so **do not** use it as the only provenance for a **shared** relation. Shared relation evidence: a system `CadastralHierarchy` source (“sub-parcel identifier includes parcel identifier”) with locator = natural keys, **or** wait until parcel geometry evidence exists and only store `Parcel Intersects Plan` as shared. **Decision:** materialize `IncludedIn` as shared with method `CadastralHierarchy` and a platform source `CadastralKeyHierarchy` (no government bytes). The Tabu remains private. |
| Parcel `Intersects` Plan | **PostGIS required:** `ST_Intersects(parcel.geom, plan.geom)` (or Intersects in the XPLAN query, then **verify** on insert). Store the relation row. |
| Analysis “facts relevant to this case” | **Joins** on current (non-superseded) relations from the case’s SubParcel, depth 2 in Phase 2: SubParcel → Parcel → Plan. No recursive graph query required. |
| Finding explainability | Join relation rows + their `evidence_id` |
| Address point in polygon | Not in slice |
| Nearest-neighbour / routing | No |

Enablement: PostGIS is already created in Phase 1. Phase 2 is the first use of **geometry columns and spatial predicates**.

---

## Domain delta (no code yet)

### Types

| Name | Kind | Notes |
| --- | --- | --- |
| `Property` | Entity | ADR-006; `ParcelRef` + `SpatialEntityId` (SubParcel) |
| `SpatialEntity` | Entity | ADR-007 |
| `SpatialEntityRelation` | Entity | Typed; append-only; supersede |

### Fact types (add)

| Type | Subject kind | Payload |
| --- | --- | --- |
| `PlanIdentity` | Plan | `mpId`, `planNumber`, `planName`, `mavatLocator` |
| `PlanStatus` | Plan | `stationDesc` (source string), `mappedStatus` (closed enum or `Unknown`), `lastUpdateDate`, `publicationDate` |
| `ParcelGeometry` | Parcel | CRS 2039, hash of WKT, disclaimer code `NotLegalCadastralReconstruction` |

Do not add `PlanAppliesToUnit`. Relevance is the relation walk.

`FactOrigin` for collector-normalized GIS attributes that are official government GIS: `OfficialRecord` when authority is `Government` and the parser is deterministic (same bar as Tabu). Geometry facts may use `CollectorNormalized` if we want to stress they are operational GIS, not the register. **Recommendation:** `OfficialRecord` for XPLAN attributes; `CollectorNormalized` for SOI/GovMap **geometry** so findings do not call a shapefile “the legal parcel boundary.”

### Finding codes (add)

| Code | Severity | When |
| --- | --- | --- |
| `IntersectingPlanFound` | `Info` | At least one current `Parcel Intersects Plan` with a `PlanIdentity` fact |
| `ActivePlanningProcedureFound` | `ReviewRequired` | Plan `station_desc` in a **closed** watch set: `הפקדה להתנגדויות/השגות`, `דיון בהתנגדויות ותיקונים`, `בהליך אישור`, `בבדיקה תכנונית` (exact strings from XPLAN; unknown stations do not trigger this code) |
| `AddressResolvedToMultipleParcels` | `ReviewRequired` | Resolver `Ambiguous` and no unique Tabu parcel to disambiguate |
| `XplanCoverageLimitedToOnlinePlans` | `Info` | Always when XPLAN was queried (disclaimer finding, not a legal conclusion) |

Each planning finding’s `explanation_params` **must** include the relevance chain:

```json
{
  "planNumber": "…",
  "mpId": "…",
  "stationDesc": "אישור",
  "relevance": [
    {
      "from": { "kind": "SubParcel", "key": "6962/123/17" },
      "relation": "IncludedIn",
      "to": { "kind": "Parcel", "key": "6962/123" },
      "method": "CadastralHierarchy"
    },
    {
      "from": { "kind": "Parcel", "key": "6962/123" },
      "relation": "Intersects",
      "to": { "kind": "Plan", "key": "xplan:mp_id:…" },
      "method": "SpatialPredicate",
      "predicate": "ST_Intersects"
    }
  ]
}
```

That is the answer to “why is this planning record relevant to this property?”

Rules stay in Domain: no HTTP, no NetTopologySuite required in Domain (relation rows are already facts of geometry work done in Infrastructure).

### Analysis composition

```text
case-private evidence/facts
∪ shared evidence/facts on SpatialEntities reachable by
     current relations from Property.SubParcel
     (Phase 2: IncludedIn Parcel, Intersects Plan)
∪ case claims (none)
→ finding rules
→ replace case findings
→ new report snapshot
```

Customer B on the same parcel: reuse fresh shared Plan/Parcel rows; **new** findings; **new** report. Customer A’s Tabu never loads into B’s context.

---

## HTTP delta

Keep `/api/v1`. Additive endpoints; GET remains side-effect free.

| Method | Path | Purpose |
| --- | --- | --- |
| `POST` | `/api/v1/property-cases/{id}/resolution` | Resolve address and/or bind `Property` from existing `ParcelIdentity`. Idempotent create of Property + SubParcel + Parcel entities. |
| `POST` | `/api/v1/property-cases/{id}/collections/planning` | Load parcel geometry if needed; XPLAN intersect; write **shared** rows; does not replace findings. |
| `POST` | `/api/v1/property-cases/{id}/analysis` | Existing; now unions shared reachable facts. |
| `GET` | `/api/v1/property-cases/{id}` | Add `propertyId`, parcel spatial status; still no raw payloads. |
| `GET` | `/api/v1/properties/{id}` | Optional later; **not required** in the slice. |

`POST analysis` may call collection if a flag is set. Default for the slice: **explicit collect then analyze** so tests see the write boundary.

`409` if collect is requested before parcel identity exists (no Tabu and no unique address resolution).

Report `schemaVersion`: **1.1** (additive `planning` section). Phase 1 snapshots remain `1.0`. Omitting `planning` on schema 1.0 means collection was not performed; it must never be read as “no plans found”. `ruleSetVersion` is independent of `schemaVersion`.

---

## Report section `planning` (schema 1.1)

```json
{
  "id": "planning",
  "coverageNote": {
    "code": "XplanOnlinePlansFromAbout2011",
    "text": "Planning GIS coverage is limited to plans submitted online from about 2011. Older plans may exist and are not listed here."
  },
  "relevanceModel": "SpatialEntityRelations",
  "plans": [
    {
      "mpId": "…",
      "planNumber": "…",
      "planName": "…",
      "stationDesc": "אישור",
      "mavatLocator": "https://mavat.iplan.gov.il/SV4/1/…",
      "evidenceId": "…",
      "factIds": ["…"],
      "relevance": [ ],
      "findingCodes": ["IntersectingPlanFound"]
    }
  ]
}
```

Disclaimer envelope unchanged (`NotALegalOpinion`). Geometry is **not** required in the snapshot; hashes and locators are. Do not draw a legal boundary.

`sourcesAndEvidence` lists XPLAN + cadastre sources with channel `OfficialApi` and authority `Government`.

---

## Vertical slice (exact)

Same intake as Phase 1:

- Address: שדרות בן גוריון 10, תל אביב-יפו
- Seller: ישראל ישראלי
- Fixture Tabu: `testdata/land-registry/mock-tabu-ben-gurion-10.json` → 6962 / 123 / **17**

New fixtures (create in implementation, not now):

| Path | Role |
| --- | --- |
| `testdata/cadastre/mock-parcel-6962-123.json` | Parcel polygon 2039 + hash (synthetic or recorded; labeled mock if synthetic) |
| `testdata/planning/mock-xplan-intersects-6962-123.json` | ArcGIS FeatureSet: **at least two** plans, one `station_desc` = `אישור`, one = `הפקדה להתנגדויות/השגות` |

Happy-path command chain:

1. Create case (Phase 1)
2. Ingest mock Tabu (Phase 1)
3. `POST resolution` → `Property` 6962/123/17; SubParcel + Parcel entities; `IncludedIn` relation
4. `POST collections/planning` → parcel geom evidence on **Parcel**; XPLAN evidence/facts on **Plan**; `Intersects` relations
5. `POST analysis` → Phase 1 findings **plus** planning findings
6. `POST reports` → schema 1.1 with `planning`

Live optional path (manual/dev only): same chain with `IPlanningFeatureCollector` hitting XPLAN MapServer using the fixture polygon. Not required for CI.

---

## Acceptance tests

### Unit

1. Planning rules emit `IntersectingPlanFound` with a **full relevance chain**; they do not invent a unit-level plan fact.
2. Watch-list station emits `ActivePlanningProcedureFound`.
3. Unknown `station_desc` → intersecting Info finding only, no active-procedure finding.
4. `SellerMatchRule` / mortgage / caution still pass on Phase 1 facts with empty shared set.
5. Analysis context builder **excludes** another case’s private Tabu when only `spatial_entity_id` matches the parcel.

### Integration (Testcontainers)

1. **Slice chain** on case A: all Phase 1 findings present; planning section present; XPLAN evidence `spatial_entity_id` points at a `Plan`, not at the SubParcel; `facts.property_case_id` is null for plan facts.
2. **Case B** (same address + same mock Tabu fixture as private ingest): `POST collections/planning` does **not** duplicate plan evidence if hash matches; analysis still produces B’s **own** findings and B’s **own** report; B’s findings do not cite A’s evidence ids for Tabu; B’s report does not contain A’s report id.
3. **No flattening:** SQL assertion: no `facts` row with `fact_type` like plan identity and `spatial_entities.kind = 'SubParcel'`.
4. **GET collect is impossible:** no GET handler inserts evidence.
5. **Ambiguous address** (fixture): without Tabu, resolution is `Ambiguous`, `property_id` stays null, collect returns `409`.
6. Phase 1-only case (no collect): report schema 1.0 behavior preserved (no planning section or empty planning with coverage note — pick **omit section if never collected**; do not imply “no plans”).

---

## Test data vs live calls

CI uses fixtures (like Phase 1). A recorded XPLAN response may be captured once during implementation and checked in as mock JSON. Live GovMap is **not** a CI dependency (token/domain). Live XPLAN may be a gated integration test (`[Trait("Category","LiveExternal")]`) off by default.

---

## LEGAL REVIEW REQUIRED (gate list)

Do not enable production persistence of live payloads until counsel answers:

1. Caching XPLAN features/geometries as platform-shared knowledge sold to other customers
2. Caching SOI cadastral polygons and showing them in reports (license vs “not a legal boundary” vs endorsement clause)
3. GovMap token use from a server; domain binding; persisting locate/layer responses
4. Any use of undocumented GovMap or Mavat REST
5. Cache-inference privacy (parcel present ⇒ someone investigated it)
6. Combining GIS with Tabu owner names in one report (privacy license clause on data.gov.il)

Implementation after approval may land schema + fixtures + adapters **writing to shared tables in Development/Test**. Production collector flags stay off until (1)–(6) are cleared.

---

## Files to add when implementation is approved (preview)

Historical preview (pre-implementation). The vertical-slice files now exist. GovMap and SOI cadastre adapters were **not** added (fixture-only; see deviations).

```text
testdata/cadastre/mock-parcel-6962-123.json
testdata/planning/mock-xplan-intersects-6962-123.json
src/.../Domain/Spatial/*.cs
src/.../Application/Ports/IAddressResolver.cs
src/.../Application/Ports/IParcelGeometryProvider.cs
src/.../Application/Ports/IPlanningFeatureCollector.cs
src/.../Infrastructure/Collectors/Xplan/*
src/.../Infrastructure/Collectors/GovMap/*    (only if token path approved)
src/.../Infrastructure/Collectors/SoiCadastre/*
```

Phase 1 projects remain; no new solution folders for MediatR, GIS microservices, or graph stores.

---

## Implementation deviations

Recorded as implemented. Do not “fix” these unless explicitly requested.

- EF Core maps tables with **PascalCase quoted** column names (`"PropertyCaseId"`, `"SpatialEntityId"`, …), matching Phase 1. The SQL sketch in this document used snake_case as design notation only.
- `property_address_aliases` was **not** created.
- `property_cases.ResolvedParcelSpatialEntityId` was **added** so a unique address can bind a Parcel (and collect GIS) without a unit `Property` / SubParcel.
- GovMap and Survey of Israel cadastre remain **fixture-only**. No live GovMap token adapter and no national SOI shapefile load.
- An XPLAN live adapter exists (`LiveXplanPlanningCollector` against MapServer layer 1). It is DI-registered only when `Collectors:PlanningSource=LiveXplan` **and** `Collectors:PersistLiveGovernmentPayloads=true`. Default: fixture collector; live government payload persistence **disabled** pending legal review.
- Development/Test still use `EnsureCreated`. **No EF migration files** exist yet.

Accepted runtime behavior (not a defect): a Phase 1-only report may be schema **1.0** while `ruleSetVersion` is **1.1**.

---

## Stop

Phase 2 vertical slice is **complete**. Do not start Phase 3 until a Phase 3 scope is approved. Do not add authentication, organizations, subscriptions, professional templates, PDF, comments, municipal or urban-renewal collectors, Vertex, monitoring, or a graph store/UI.
