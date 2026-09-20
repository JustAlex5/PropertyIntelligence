# Data model

PostgreSQL is the system of record. PostGIS is enabled from the first database. Spatial columns and queries are **not** part of Phase 1.

Relational tables hold identities, classifications, and links. JSONB is used only where the shape is source-specific or snapshot-shaped. See [ADR-004](../adr/ADR-004-postgresql-postgis.md).

## What is persisted

| Domain object | Table | Notes |
| --- | --- | --- |
| PropertyCase | `property_cases` | Aggregate root |
| PropertyAddress | `property_addresses` | 1:1 with case in Phase 1 |
| ParcelRef | `parcels` | 0..1 in Phase 1; filled from facts after parse |
| CaseParty | `parties` | Seller |
| Source | `sources` | |
| Evidence | `evidence` | Append-only |
| Fact | `facts` | Typed + JSONB payload |
| Fact↔Evidence | `fact_evidence` | |
| Finding | `findings` | Current analysis; replaced on re-run |
| Finding↔Fact | `finding_facts` | |
| Finding↔Evidence | `finding_evidence` | |
| Report | `reports` | Insert-only snapshot |

Not persisted in Phase 1: claims, process observations, geometries, tenants, users, accounts, clients, notes, product mode, analysis-run history table.

## ER diagram

```mermaid
erDiagram
    property_cases ||--|| property_addresses : has
    property_cases ||--o| parcels : has
    property_cases ||--|{ parties : has
    property_cases ||--|{ sources : has
    sources ||--|{ evidence : has
    property_cases ||--|{ facts : has
    facts ||--|{ fact_evidence : links
    evidence ||--|{ fact_evidence : links
    property_cases ||--|{ findings : has
    findings ||--|{ finding_facts : links
    facts ||--|{ finding_facts : links
    findings ||--|{ finding_evidence : links
    evidence ||--|{ finding_evidence : links
    property_cases ||--|{ reports : snapshots

    property_cases {
        uuid id PK
        text status
        timestamptz created_at
        timestamptz updated_at
    }
    property_addresses {
        uuid property_case_id PK
        text city
        text street
        text house_number
        text country
        text raw
    }
    parcels {
        uuid property_case_id PK
        text block
        text parcel
        text sub_parcel
    }
    parties {
        uuid id PK
        uuid property_case_id FK
        text role
        text kind
        text display_name
    }
    sources {
        uuid id PK
        uuid property_case_id FK
        text kind
        text channel
        text authority_class
        text name
        text locator
        timestamptz retrieved_at
    }
    evidence {
        uuid id PK
        uuid property_case_id FK
        uuid source_id FK
        text content_type
        text content_hash
        jsonb raw_payload
        text parser_id
        text parser_version
        timestamptz retrieved_at
    }
    facts {
        uuid id PK
        uuid property_case_id FK
        text fact_type
        text origin
        text verification_status
        jsonb payload
        uuid superseded_by_fact_id
        timestamptz asserted_at
    }
    findings {
        uuid id PK
        uuid property_case_id FK
        text code
        text severity
        text rule_id
        text rule_version
        text explanation_code
        jsonb explanation_params
        timestamptz created_at
    }
    reports {
        uuid id PK
        uuid property_case_id FK
        text schema_version
        text rule_set_version
        jsonb snapshot
        timestamptz generated_at
    }
```

## Proposed Phase 1 DDL (design, not a migration)

```sql
CREATE EXTENSION IF NOT EXISTS postgis;

CREATE TABLE property_cases (
    id              uuid PRIMARY KEY,
    status          text NOT NULL,
    created_at      timestamptz NOT NULL,
    updated_at      timestamptz NOT NULL,
    CONSTRAINT property_cases_status_chk
        CHECK (status IN ('Open', 'Analyzed'))
);

CREATE TABLE property_addresses (
    property_case_id uuid PRIMARY KEY
        REFERENCES property_cases (id) ON DELETE CASCADE,
    city            text NOT NULL,
    street          text NOT NULL,
    house_number    text NOT NULL,
    country         text NOT NULL DEFAULT 'IL',
    raw             text NULL
);

CREATE TABLE parcels (
    property_case_id uuid PRIMARY KEY
        REFERENCES property_cases (id) ON DELETE CASCADE,
    block           text NOT NULL,
    parcel          text NOT NULL,
    sub_parcel      text NOT NULL
);

CREATE TABLE parties (
    id               uuid PRIMARY KEY,
    property_case_id uuid NOT NULL
        REFERENCES property_cases (id) ON DELETE CASCADE,
    role             text NOT NULL,
    kind             text NOT NULL,
    display_name     text NOT NULL,
    CONSTRAINT parties_role_chk CHECK (role IN ('Seller')),
    CONSTRAINT parties_kind_chk CHECK (kind IN ('Person', 'Company'))
);

CREATE INDEX parties_case_idx ON parties (property_case_id);

CREATE TABLE sources (
    id               uuid PRIMARY KEY,
    property_case_id uuid NOT NULL
        REFERENCES property_cases (id) ON DELETE CASCADE,
    kind             text NOT NULL,
    channel          text NOT NULL,
    authority_class  text NOT NULL,
    name             text NOT NULL,
    locator          text NULL,
    retrieved_at     timestamptz NOT NULL
);

CREATE INDEX sources_case_idx ON sources (property_case_id);

CREATE TABLE evidence (
    id               uuid PRIMARY KEY,
    property_case_id uuid NOT NULL
        REFERENCES property_cases (id) ON DELETE CASCADE,
    source_id        uuid NOT NULL REFERENCES sources (id),
    content_type     text NOT NULL,
    content_hash     text NOT NULL,
    raw_payload      jsonb NOT NULL,
    parser_id        text NULL,
    parser_version   text NULL,
    retrieved_at     timestamptz NOT NULL
);

CREATE INDEX evidence_case_idx ON evidence (property_case_id);

CREATE TABLE facts (
    id                   uuid PRIMARY KEY,
    property_case_id     uuid NOT NULL
        REFERENCES property_cases (id) ON DELETE CASCADE,
    fact_type            text NOT NULL,
    origin               text NOT NULL,
    verification_status  text NOT NULL,
    payload              jsonb NOT NULL,
    superseded_by_fact_id uuid NULL REFERENCES facts (id),
    asserted_at          timestamptz NOT NULL
);

CREATE INDEX facts_case_type_idx ON facts (property_case_id, fact_type);

CREATE TABLE fact_evidence (
    fact_id     uuid NOT NULL REFERENCES facts (id) ON DELETE CASCADE,
    evidence_id uuid NOT NULL REFERENCES evidence (id),
    role        text NOT NULL,
    PRIMARY KEY (fact_id, evidence_id),
    CONSTRAINT fact_evidence_role_chk CHECK (role IN ('Primary', 'Supporting'))
);

CREATE TABLE findings (
    id                  uuid PRIMARY KEY,
    property_case_id    uuid NOT NULL
        REFERENCES property_cases (id) ON DELETE CASCADE,
    code                text NOT NULL,
    severity            text NOT NULL,
    rule_id             text NOT NULL,
    rule_version        text NOT NULL,
    explanation_code    text NOT NULL,
    explanation_params  jsonb NOT NULL DEFAULT '{}'::jsonb,
    created_at          timestamptz NOT NULL
);

CREATE INDEX findings_case_idx ON findings (property_case_id);

CREATE TABLE finding_facts (
    finding_id uuid NOT NULL REFERENCES findings (id) ON DELETE CASCADE,
    fact_id    uuid NOT NULL REFERENCES facts (id),
    PRIMARY KEY (finding_id, fact_id)
);

CREATE TABLE finding_evidence (
    finding_id  uuid NOT NULL REFERENCES findings (id) ON DELETE CASCADE,
    evidence_id uuid NOT NULL REFERENCES evidence (id),
    PRIMARY KEY (finding_id, evidence_id)
);

CREATE TABLE reports (
    id               uuid PRIMARY KEY,
    property_case_id uuid NOT NULL
        REFERENCES property_cases (id) ON DELETE RESTRICT,
    schema_version   text NOT NULL,
    rule_set_version text NOT NULL,
    snapshot         jsonb NOT NULL,
    generated_at     timestamptz NOT NULL
);

CREATE INDEX reports_case_generated_idx
    ON reports (property_case_id, generated_at DESC);
```

`ON DELETE RESTRICT` on `reports` prevents erasing a case that still has snapshots. If product later wants to delete cases, define an explicit archive policy rather than cascading snapshots away.

## JSONB usage (justified)

| Column | Why JSONB | Why not "the whole domain" |
| --- | --- | --- |
| `evidence.raw_payload` | Source-specific extract; mock Tabu shape will not match XPLAN | Identity, hash, source, timestamps are columns |
| `facts.payload` | Fact types differ (share vs encumbrance vs parcel) | `fact_type`, origin, status, case_id are columns |
| `findings.explanation_params` | Small dictionary of rule parameters | Code, severity, rule id are columns |
| `reports.snapshot` | Immutable document for API/UI/PDF | Report id, case id, versions, time are columns |

Payload schemas are versioned in Domain (e.g. `RegisteredOwnershipPayload` v1). Unknown `fact_type` values are not silently accepted by parsers.

### Example payloads

Registered ownership:

```json
{
  "schema": "RegisteredOwnershipPayload/v1",
  "ownerDisplayName": "ישראל ישראלי",
  "share": { "numerator": 1, "denominator": 1 },
  "propertyDescription": "apartment"
}
```

Encumbrance:

```json
{
  "schema": "RegisteredEncumbrancePayload/v1",
  "kind": "CautionNote",
  "rank": null,
  "legalBasis": "126",
  "notes": null
}
```

Mortgage rank 1 uses `"kind": "Mortgage", "rank": 1`.

## Fact payload vs dedicated ownership tables

Phase 1 could have created `registered_ownerships` and `encumbrances` tables. That duplicates the fact graph and invites drift (row exists, fact missing, or the reverse).

**Decision:** one `facts` table. Report sections and finding rules filter by `fact_type`. If a fact type becomes a heavy query path, a later projection table can be added without changing Domain language.

## PostGIS: enabled, unused

```sql
CREATE EXTENSION IF NOT EXISTS postgis;
```

Phase 1 uses `EnsureCreated` in Development (and thus in Testcontainers tests) rather than checked-in EF migrations. Add a real migration when a standing database exists. Do not add geometry columns.

Later additions (not now):

```text
property_addresses.location geography(Point, 4326)
parcels.boundary            geometry(MultiPolygon, 2039)  -- or 4326; decide with GIS data
planning_features           separate table + GIST indexes
```

SRID choice is deferred until the first real GIS collector. Israel TM Grid (2039) vs WGS84 (4326) is an Infrastructure mapping concern; Domain still stores `ParcelRef` as identifiers.

Do not add empty geometry columns "for later." Migrations are cheap; unused columns are noise.

Phase 2 **implemented** `spatial_entities.geom geometry(MultiPolygon, 2039)` and a filtered GiST index. SRID **2039** (XPLAN and SOI cadastre). Domain still identifies parcels by `ParcelRef` / `SpatialEntity.natural_key`; geometry is Infrastructure + persistence. Deviations: [PHASE_2_PLAN.md](PHASE_2_PLAN.md).

## Future tenancy and product mode

Identity is a **separate table cluster**, not columns on evidence/facts/findings. When accounts exist:

```sql
-- illustrative only; not Phase 1
CREATE TABLE accounts (
    id          uuid PRIMARY KEY,
    kind        text NOT NULL CHECK (kind IN ('Individual', 'Organization'))
);

CREATE TABLE organizations (
    id          uuid PRIMARY KEY,
    account_id  uuid NOT NULL REFERENCES accounts (id),
    name        text NOT NULL
);

ALTER TABLE property_cases
    ADD COLUMN organization_id uuid NULL REFERENCES organizations (id);
CREATE INDEX property_cases_org_idx ON property_cases (organization_id);

-- professional CRM; optional; never a substitute for parties.seller
ALTER TABLE property_cases
    ADD COLUMN client_id uuid NULL;
```

No `organization_id` or `product_mode` on child tables in the first tenancy cut. RLS is optional later; Application filtering is the first control.

Do not add `product_mode` to `facts`, `findings`, or `evidence`. A professional and a buyer reading the same case must see the same hashes and codes. Notes, manual findings, and watches get their **own** tables when those features ship.

See [PRODUCT_MODES.md](PRODUCT_MODES.md).

## Immutability in the database

| Table | Mutation policy |
| --- | --- |
| `evidence` | Insert only |
| `reports` | Insert only |
| `findings` (+ link tables) | Delete-by-case then insert on re-analysis |
| `facts` | Insert; supersede via `superseded_by_fact_id` rather than editing payload |

Enforcing insert-only at the database (REVOKE UPDATE) is optional for Phase 1; the repository must not offer Update on those types. Add REVOKE if a second writer appears.

## Indexes beyond Phase 1

Not required now: full-text on payload, pgvector. Phase 2 added a filtered GiST on `spatial_entities.geom`.

## Mapping notes for EF Core (Phase 1)

- UUID as `uuid`
- Enums as PostgreSQL `text` with checks (readable in SQL; no brittle numeric enums)
- JSONB via EF Core jsonb mapping to typed payload objects or `JsonDocument`
- No lazy loading. Explicit repository methods: `GetIntake`, `GetForAnalysis`, `GetForReport`
- Do not map a giant `PropertyCase` object graph by default

## Out of scope tables

Do not create yet: `users`, `roles`, `tenants`, `accounts`, `organizations`, `clients`, `notes`, `claims`, `process_observations`, `object_blobs`, `outbox`, `jobs`. Phase 2 **implemented** `properties`, `spatial_entities`, `spatial_entity_relations` (and additive columns on cases/sources/evidence/facts). Deviations: [PHASE_2_PLAN.md](PHASE_2_PLAN.md).

## Shared property knowledge (Phase 2 implemented)

ADR-006 is accepted. Shared evidence is keyed by **`spatial_entity_id`**, not unit `property_id` ([ADR-007](../adr/ADR-007-spatial-entity-levels.md)). Do not backfill Phase 1 mock Tabu into shared rows. Implemented schema and deviations: [PHASE_2_PLAN.md](PHASE_2_PLAN.md). Sources: [SOURCE_MAP.md](SOURCE_MAP.md).
