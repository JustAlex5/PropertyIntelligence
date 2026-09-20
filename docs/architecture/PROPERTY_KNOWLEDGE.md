# Shared property knowledge vs private investigation data

ADR-006 is **accepted**. Phase 1 stays as implemented. This document is the long-term ownership model, including [ADR-007](../adr/ADR-007-spatial-entity-levels.md) spatial/entity levels. Do not implement collectors until [PHASE_2_PLAN.md](PHASE_2_PLAN.md) is approved.

The product’s data asset is **what is true about a property** (public/official intelligence). The product’s confidential work product is **what a customer investigated, claimed, uploaded, and concluded**. Those must not share an ownership root.

Reports are never reused. Findings are never reused. Eligible public evidence/facts may be.

```mermaid
flowchart TD
    PK[Reusable property knowledge]
    PE[Private case evidence]
    CL[Case claims]
    PK --> AN[Deterministic analysis]
    PE --> AN
    CL --> AN
    AN --> FN[Case findings]
    FN --> RP[New report snapshot]
```

## Why Phase 1 is not the long-term ownership model

Phase 1 puts Source, Evidence, and Facts on `PropertyCase`. That is correct for a **single mock extract on a single case**. It is the wrong default the moment a collector fetches XPLAN, GIS, or public permits: the second customer on בן גוריון 10 / גוש 6962 would either re-fetch everything or inherit Customer A’s investigation graph.

ADR-001 already flagged this: *“Cross-case reuse of evidence will require a later boundary change.”* That change is this document. It does **not** invalidate Phase 1.

## Alternatives (and why most are rejected)

| Option | Idea | Verdict |
| --- | --- | --- |
| A. Keep everything on `PropertyCase` | Copy or re-collect per case | Rejected for collectors. No data asset; duplicates official payloads; couples customers |
| B. Global evidence catalog + `scope` enum | One `evidence` table, `Shared` / `CasePrivate` / `OrgPrivate` | Rejected as the **only** isolation mechanism. Enums are forgotten in queries. Useful as a **derived** label, not the owner |
| C. Mega-`Property` aggregate owning all knowledge | User sketch taken literally as one DDD aggregate | Rejected as a load/consistency boundary. Same problem as a fat case |
| D. Separate databases / graph DB for knowledge | Physical split or Neo4j | Rejected. No demonstrated need; PostgreSQL remains the system of record ([ADR-004](../adr/ADR-004-postgresql-postgis.md)) |
| E. **Property identity + custody-exclusive records** (recommended) | Small `Property` identity; shared vs private rows distinguished by **which FK is set**, not by audience | **Accepted** |

The user sketch is directionally right (Property vs Case) and wrong if taken as two giant aggregates or if Plans/Permits become case children.

## Recommended ownership boundaries

### 1. `Property` — identity, not an investigation

A **subject of knowledge**: cadastral identity (and later geometry), plus address aliases that resolved to it.

- Key when known: `ParcelRef` (block / parcel / sub-parcel). **Not** street address.
- One building address can map to many properties (units). Do not merge knowledge on `שדרות בן גוריון 10` alone.
- Holds **no** comments, clients, uploads, findings, or reports.
- Small aggregate: id, parcel, optional location, timestamps. Knowledge rows reference it; they are not loaded as one graph.

A case may exist **before** a `Property` exists (address-first intake). Linking happens when parcel (or a confident spatial identity) is known.

### 2. Shared knowledge records — platform custody

Collectors that fetch **eligible public/official** data write here, keyed by **`SpatialEntityId`** (ADR-007), not by unit `PropertyId`:

- Evidence (XPLAN payload on a `Plan`, cadastral polygon on a `Parcel`, later a permit on a `Building`, …)
- Facts derived from that evidence, asserted at the **same** entity grain
- Typed relations (`IncludedIn`, `Intersects`, …) that explain why a plan (or other record) is relevant to a unit

`Property` (ADR-006) is the case-facing cadastral identity (typically a `SubParcel`). It is **not** the owner of plan-level rows. Do not flatten a parcel- or plan-level record into a unit-level fact.

**No `organization_id`. No `property_case_id` on shared rows.** The writer is the system collector, not Customer A.

### 3. `PropertyCase` — investigation custody

Owns everything that is about **this customer’s matter**:

- Intake address, seller, later client link
- **Private** evidence (uploads, correspondence, private Tabu PDF)
- Claims (seller, broker, AI extraction)
- Comments, manual findings (later)
- **System findings** for this analysis
- **Reports**

May **reference** `PropertyId` once resolved. Analysis **reads** shared facts/evidence for that property; it **writes** findings and reports only on the case.

### 4. Identity / access (later, not Phase 2 required)

`Organization` → `PropertyCase.organization_id`. `CaseAccess` for team members. `Client` is CRM, not a `CaseParty`. Shared `Property` knowledge is readable by all authorized product users; it is not tenant-owned.

```mermaid
flowchart TB
    subgraph identity [Case-facing identity]
      P[Property]
      AL[Address aliases]
      SP[SpatialEntity SubParcel]
      P --- AL
      P --> SP
    end

    subgraph spatial [Spatial entities — not a graph DB]
      PAR[SpatialEntity Parcel]
      PLN[SpatialEntity Plan]
      SP -->|IncludedIn cadastral| PAR
      PAR -->|Intersects PostGIS| PLN
    end

    subgraph shared [Platform-shared knowledge]
      SE[Evidence]
      SF[Facts]
      PLN --> SE
      PAR --> SE
      SE --> SF
    end

    subgraph investigation [PropertyCase]
      PC[PropertyCase]
      PE[Private evidence]
      CL[Claims]
      CM[Comments later]
      MF[Manual findings later]
      FN[System findings]
      RP[Reports]
      PC --> PE
      PC --> CL
      PC --> CM
      PC --> MF
      PC --> FN
      PC --> RP
    end

    PC -.->|resolved PropertyId| P
    FN --> SF
    FN --> SE
    FN --> PE
    FN --> CL
```

## Shared vs private — hard rules

**May be reused** (if source policy and legal review allow):

- Collector-retrieved official planning, municipal GIS, public permits, public transaction feeds, public company registry extracts, other **system-fetched** public web artifacts that we classified as platform-shared

**Never automatically shared or reused across cases/customers:**

- Lawyer comments, internal notes
- Client identity, matter metadata
- Uploaded contracts, correspondence, private seller documents
- Private seller claims
- Manual professional findings
- Organization-specific investigation material
- **Another customer’s report**
- **Another customer’s system findings**
- User-uploaded Tabu (or any user upload) — **private by default**, even when the *content type* is an official register extract

Channel `UserProvided` is not the same as authority `OfficialRegistry`. Upload custody is **case-private** unless a later explicit product+legal decision promotes a **system-fetched** registry pull into shared knowledge.

## Evidence custody (not a loose scope enum)

Do **not** make `Shared | CasePrivate | OrganizationPrivate` the primary key of isolation.

**Custody is ownership:**

| Custody | Owner FK | Who writes | Who reads |
| --- | --- | --- | --- |
| `PlatformShared` | `spatial_entity_id` NOT NULL, `property_case_id` NULL | Collectors | Cases whose `Property` reaches that entity via **current typed relations** (plus future product authz) |
| `CasePrivate` | `property_case_id` NOT NULL, `spatial_entity_id` NULL | Case ingest/upload | Only that case (and later CaseAccess) |
| `OrganizationPrivate` | **Deferred** | — | — |

`OrganizationPrivate` as a third evidence catalog is not justified yet. Intra-firm sharing is **`CaseAccess` on the case**, not a firm-wide pile of contracts keyed by parcel (that would leak matters across clients of the same firm).

A **derived** `custody` value (or check constraint) may be stored for indexing. Application policy must still filter by FK. Never `SELECT * FROM evidence WHERE parcel = …` without custody.

**Prefer one physical `evidence` table** with an XOR constraint on owner FKs (uniform hash, provenance, `fact_evidence` links) over two nearly identical schemas. Isolation is the constraint + query discipline, not a second database.

Same pattern for `facts`: a fact is shared iff it is owned by a `SpatialEntity`. Do not create a shared fact from private evidence. Do not assert a plan fact on a `SubParcel`.

## Reuse and freshness

Do **not** add domain enum `Reusable | ReusableUntilStale | NeverReuse` as the source of truth on every row.

| Concern | Where it lives |
| --- | --- |
| Never reuse | Implied by `CasePrivate` custody |
| May reuse | Implied by `PlatformShared` + legal/source eligibility |
| How long | **Source/collector policy** (configuration), not a frozen product enum |
| Is this row stale **now** | Computed: `retrieved_at` vs policy TTL (optional denormalized `fresh_until`) |
| Refresh | Application: if stale or missing, collector runs; new append-only evidence; facts superseded |
| Identity of bytes | `content_hash` (already Phase 1) |
| Identity of parser/source revision | `parser_id` / `parser_version` / source locator |

Example policies (TTL numbers are **illustrative**, not approved):

| Source | Default custody | Freshness | Notes |
| --- | --- | --- | --- |
| XPLAN / Planning Administration | PlatformShared | TTL / on-demand refresh | **LEGAL REVIEW REQUIRED** (ToS, caching) |
| Municipal GIS | PlatformShared | TTL; spatial layers change | **LEGAL REVIEW REQUIRED** |
| Public permits / committees | PlatformShared | Source-specific | |
| Tax Authority transactions | PlatformShared only if we are allowed to cache | Often stricter | **LEGAL REVIEW REQUIRED** |
| Public company registry | PlatformShared | TTL | **LEGAL REVIEW REQUIRED** |
| Open web | Usually **claims**, not shared official facts; reuse of raw HTML is a licensing question | Short TTL if stored at all | **LEGAL REVIEW REQUIRED** |
| User-uploaded Tabu | CasePrivate | N/A (never cross-case) | Same file hash must not promote it to the property catalog |
| Lawyer contract | CasePrivate | Never | |

Stale shared evidence remains in the database (append-only provenance). Analysis uses the **current non-superseded, non-stale** shared facts unless the case pins a snapshot (reports already pin). Re-analysis is explicit (`POST analysis`), same as Phase 1.

A **Watch** (later monitoring) refreshes shared knowledge for a `Property`; it does not rewrite other customers’ reports.

## Analysis composition (long-term)

```text
resolved Property (SubParcel)?
  + shared current facts/evidence on SpatialEntities reachable by typed relations
  + case-private evidence/facts
  + case claims
  + rule set version
→ case findings (relevance chain in explanation_params)
→ new report snapshot
```

Customer B tomorrow: reuse eligible fresh shared XPLAN facts; **new** findings; **new** report. Customer A’s seller, uploads, comments, and PDF never enter B’s analysis context.

If shared planning facts change after A’s report, A’s snapshot is unchanged. A can re-analyze to get a new snapshot.

## Comments (Professional, not implemented)

`CaseComment` later:

- Attach to `PropertyCase`, `Finding`, `Evidence`, or `Claim` via (`target_type`, `target_id`) **plus `property_case_id` always**
- If the evidence is shared, the comment still belongs to the **case**, not to the property catalog
- Visibility later: `Internal` \| `ClientVisible`
- Author is a user (when auth exists)
- **Never** a Fact, never official Evidence, never a system Finding

## Graph / relationships (no graph database)

The domain is relationship-**aware** through **closed** `SpatialEntity` kinds and **closed** relation types, not a generic `EntityRelationship` table or graph database. See [ADR-007](../adr/ADR-007-spatial-entity-levels.md).

| Relationship | Phase 1 | Phase 2+ |
| --- | --- | --- |
| Case investigates address | Intake VO | Same |
| Case investigates property | Parcel copied on case | `PropertyCase.property_id` → `Property` → `SubParcel` |
| Sub-parcel is in parcel | Implied by `ParcelRef` | `IncludedIn` (`CadastralHierarchy`) |
| Parcel intersects plan | — | `Intersects` (`SpatialPredicate` / PostGIS) |
| Plan / permit / tx records | — | Evidence/facts on the **Plan** (or later Building/Project) entity |
| Person/company as owner | Name on ownership fact | `Party` identity only when we have a stable id (ח.פ. / ID) — **LEGAL REVIEW** |
| Developer of a project | — | Process observation / fact on `UrbanRenewalProject` when that kind is collected |
| Project covers parcels | — | Typed `Covers` / `Intersects` rows, still not a graph DB |

A **graph projection** (UI) is a read model over `spatial_entities` + `spatial_entity_relations`. PostgreSQL remains the source of truth. No Neo4j, no generic triple store.

Walk for explainability (Phase 2):

```text
PropertyCase → Property / SubParcel → IncludedIn → Parcel → Intersects → Plan → Evidence
```

## Professional isolation (future)

| Boundary | Role |
| --- | --- |
| Organization | Tenant of **cases**, not of public property knowledge |
| Account / members | Authn; capabilities |
| PropertyCase | Isolation root for private rows (`organization_id` later) |
| CaseAccess | Who in the firm may open the matter |
| Comments, uploads, manual findings | Always under the case |
| Shared `Property` | Global catalog; collectors only |

Logical isolation: Application filters private tables by `organization_id`/`case_id`. Shared tables have no customer FK. Do not put `tenant_id` on shared evidence.

Residual risk: **cache inference** (we already have XPLAN for a parcel because someone else asked). Document for privacy/legal review; do not “solve” it by copying official layers per tenant (that destroys the data asset and still reveals that *we* collect those layers).

## Impact on Phase 1 schema

**No migration of existing rows is required to keep Phase 1 correct.** Mock Tabu evidence stays `CasePrivate`.

Additive in Phase 2 (see [PHASE_2_PLAN.md](PHASE_2_PLAN.md) for DDL):

```text
properties, property_address_aliases
spatial_entities, spatial_entity_relations
property_cases.property_id
evidence/facts/sources: nullable property_case_id XOR spatial_entity_id
geometry(MultiPolygon, 2039) on spatial_entities
```

Check: exactly one of (`spatial_entity_id`, `property_case_id`) on evidence/facts/sources.

Phase 1 rows keep `property_case_id` set and `spatial_entity_id` null.

### Before / after

**Before (Phase 1, as implemented):**

```text
PropertyCase 1──* Evidence (all)
PropertyCase 1──* Fact (all)
PropertyCase 1──* Finding
PropertyCase 1──* Report
```

**After (approved long-term, not implemented):**

```text
Property ──1 SpatialEntity (SubParcel)
SpatialEntity 1──* Evidence (shared)
SpatialEntity 1──* Fact (shared)
SpatialEntity *──* SpatialEntity   -- typed relations only
PropertyCase *──0..1 Property
PropertyCase 1──* Evidence (private)
PropertyCase 1──* Fact (private)
PropertyCase 1──* Finding          -- always case
PropertyCase 1──* Report           -- always new snapshot
Finding *──* Fact                  -- shared and/or private ids
Finding *──* Evidence
```

**Migration impact if we applied it today:** nullable columns + `properties` table; backfill **nothing** from mock Tabu; analysis union is a Phase 2 code change. No data rewrite.

## Should Phase 1 be refactored before real collectors?

**Do not rewrite Phase 1** (do not move the mock extract into shared knowledge).

Phase 2 collectors write **shared** rows keyed by the **Plan** (or Parcel) `SpatialEntity`, not as children of Customer A’s case, and not as unit-level facts. See [PHASE_2_PLAN.md](PHASE_2_PLAN.md).

## Phase 2 boundary

**In:** Address → `Property` / SubParcel resolution → Parcel → XPLAN/GIS into **shared** Plan/Parcel knowledge → union with CasePrivate Tabu → deterministic findings (including a stored relevance chain) → **new** report. Details: [PHASE_2_PLAN.md](PHASE_2_PLAN.md), [SOURCE_MAP.md](SOURCE_MAP.md).

**Out:** Auth, organizations, comments, manual findings, PDF, Vertex, OSINT productization, graph DB, promoting user Tabu to shared, Docker Swarm, Mavat scrape.

**LEGAL REVIEW REQUIRED** before caching/redistributing any live government dataset across customers.

See [ADR-006](../adr/ADR-006-shared-property-knowledge.md), [ADR-007](../adr/ADR-007-spatial-entity-levels.md), and [DATA_CLASSIFICATION.md](DATA_CLASSIFICATION.md).
