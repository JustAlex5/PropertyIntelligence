# Architecture

Property Intelligence is a due-diligence system. A user investigates one property before a transaction. The system collects information, records where it came from, derives structured facts, runs deterministic rules, and produces an evidence-backed report.

The same core will serve an **individual buyer** product and a **professional** product. Those are account, workflow, and presentation differences. They are not different investigation types. See [PRODUCT_MODES.md](PRODUCT_MODES.md).

This document is the Phase 0 spine. Detailed models live in sibling documents. Implementation is not authorized by this document.

## Product boundary

The first market is Israel. The first scenario is a Land Registry (Tabu) extract compared with a stated seller.

The core is built once. Buyer and professional UIs (later) both consume `PropertyCase`. Do **not** introduce `IndividualPropertyCase` or `ProfessionalPropertyCase`.

The system does **not**:

- declare a transaction legally valid or invalid
- produce a buy/sell recommendation
- treat AI output as an authoritative fact
- silently drop provenance

Findings identify matters that require professional or legal review. They do not replace that review.

## Conceptual flow

```mermaid
flowchart TD
    SRC[Source] --> EV[Evidence]
    EV --> FACT[Fact]
    EV --> CLAIM[Claim]
    FACT --> FIND[Finding]
    CLAIM --> FIND
    EV --> FIND
    FIND --> REP[Report snapshot]
```

| Concept | Meaning | Example |
| --- | --- | --- |
| **Source** | Where information originated, plus how it was acquired | Israel Land Registry; a user-uploaded extract of that registry |
| **Evidence** | A concrete retrieved artifact, with provenance | The mock Tabu extract retrieved at a timestamp, hashed |
| **Fact** | Structured information supported by evidence of appropriate authority | Registered owner = ישראל ישראלי; first-ranking mortgage |
| **Claim** | A statement that may or may not be verified | "The building is about to undergo urban renewal" |
| **Finding** | A conclusion produced by deterministic logic from facts, claims, and evidence | `RegisteredMortgageFound` |
| **Report** | An immutable snapshot of what was known when it was generated | JSON consumed by API, UI, or a future PDF renderer |

Phase 1 uses Source, Evidence, Fact, Finding, and Report. Claim is designed now and implemented later.

## Technology

| Layer | Choice | Phase 1 |
| --- | --- | --- |
| Authoritative business core | .NET / ASP.NET Core | Yes |
| System of record | PostgreSQL | Yes |
| Spatial | PostGIS enabled; no spatial features used | Extension only |
| Local process hosting | `dotnet run` + a PostGIS database | Yes |
| Containerization | Docker Compose later for development; Swarm later for production | Not in Phase 1 unless a concrete need appears |
| Object storage | MinIO later for source documents | No |
| Vectors | pgvector later | No |
| AI | Separate Python / Vertex service later | No |
| Brokers / extra stores | Kafka, Redis, Elasticsearch, MongoDB | No |

The .NET application remains the source of truth for domain rules. A future Python service may extract candidate claims or summarize; it may not author facts.

Recommended runtime for a new solution on this machine: **.NET 10** (current LTS in this environment). That is an implementation detail, not a domain decision.

## Solution structure

The proposed Clean Architecture split is appropriate, with a few deliberate omissions.

```text
PropertyIntelligence.sln
src/
  PropertyIntelligence.Api
  PropertyIntelligence.Application
  PropertyIntelligence.Domain
  PropertyIntelligence.Infrastructure
tests/
  PropertyIntelligence.UnitTests
  PropertyIntelligence.IntegrationTests
testdata/
  land-registry/
    mock-tabu-ben-gurion-10.json
```

```mermaid
flowchart LR
    API[Api] --> APP[Application]
    APP --> DOM[Domain]
    INFRA[Infrastructure] --> APP
    INFRA --> DOM
    API --> INFRA
```

| Project | Allowed to know | Responsibility |
| --- | --- | --- |
| **Domain** | Nothing outside itself | PropertyCase, evidence/fact/finding types, deterministic finding rules |
| **Application** | Domain | Use cases: create case, ingest evidence, analyze, generate report |
| **Infrastructure** | Application ports + Domain | EF Core, PostgreSQL, the mock Land Registry parser |
| **Api** | Application + Infrastructure (composition root only) | HTTP endpoints, request/response DTOs |

### Adjustments to the suggested structure

1. **Do not add MediatR, AutoMapper, a shared kernel, or an Analysis microservice.** Application services and pure domain rules are enough.
2. **Finding rules live in Domain**, not Application. They must be testable with no I/O.
3. **Collectors are Infrastructure adapters**, behind Application ports. They never leak source DTOs into Domain.
4. **Do not create `PropertyIntelligence.Contracts` or `PropertyIntelligence.AI` in Phase 1.**
5. **Api is the composition root.** Domain and Application have no ASP.NET, EF Core, or HTTP package references.
6. **A future Python/Vertex process is a separate codebase.** Domain must never reference it. See [ADR-003](../adr/ADR-003-ai-boundary.md).

This is ordinary Clean Architecture. It is not a claim that every DDD pattern must be used.

## Request path

```mermaid
sequenceDiagram
    participant Client
    participant Api
    participant App as Application
    participant Domain
    participant Db as PostgreSQL

    Client->>Api: POST /property-cases
    Api->>App: CreatePropertyCase
    App->>Domain: new PropertyCase
    App->>Db: persist case, address, seller
    Client->>Api: POST /property-cases/{id}/evidence
    Api->>App: IngestEvidence
    App->>Domain: record Source + Evidence
    App->>Db: persist evidence
    Client->>Api: POST /property-cases/{id}/analysis
    Api->>App: AnalyzeCase
    App->>Domain: parse evidence to Facts, run finding rules
    App->>Db: persist facts and findings
    Client->>Api: POST /property-cases/{id}/reports
    Api->>App: GenerateReport
    App->>Domain: build snapshot from current case state
    App->>Db: insert immutable report
```

Analysis is an explicit command. `GET` never generates findings or reports.

## Aggregate design

### Decision

**`PropertyCase` is the sole write aggregate in Phase 1**, except for **`Report`**, which is a separate append-only aggregate.

Evidence, facts, and findings are entities owned by `PropertyCase`. They are stored in their own tables and loaded on demand. They are not separate aggregates yet.

### Why PropertyCase owns Evidence

Evidence is collected *for this investigation*. Cross-case reuse of a registry extract is a real future need, but it is not a Phase 1 need. Extracting an Evidence catalog now would add identity, sharing, and consistency rules with no caller.

Persistence already isolates large payloads: `evidence` is its own table. The aggregate boundary is a consistency boundary, not a table boundary.

### Why Report is separate

A report is an immutable snapshot. After it is written it must not change when the case later receives new evidence. That is a different consistency rule from "the case's current findings." `Report` is therefore its own aggregate, keyed by `ReportId`, referencing `PropertyCaseId`.

```mermaid
flowchart TB
    subgraph caseAgg [PropertyCase aggregate]
      PC[PropertyCase]
      PA[PropertyAddress]
      PR[ParcelRef - from evidence]
      PTY[CaseParty]
      SRC[Source]
      EV[Evidence]
      F[Fact]
      C[Claim - later]
      FN[Finding]
      PC --> PA
      PC --> PR
      PC --> PTY
      PC --> SRC
      SRC --> EV
      PC --> F
      PC --> C
      PC --> FN
      F --> EV
      FN --> F
      FN --> EV
    end

    subgraph reportAgg [Report aggregate]
      R[Report]
      R --> SNAP[Immutable snapshot document]
    end

    R -.->|PropertyCaseId| PC
```

Revisit a separate Evidence catalog only for **platform-shared official knowledge**, keyed by `SpatialEntity` ([ADR-007](../adr/ADR-007-spatial-entity-levels.md)) — not by copying another customer’s case, and not by flattening every record onto a unit `Property`. Phase 1 remains case-owned. See [PROPERTY_KNOWLEDGE.md](PROPERTY_KNOWLEDGE.md). Do not implement collectors until [PHASE_2_PLAN.md](PHASE_2_PLAN.md) is approved.

## Analysis is deterministic

Phase 1 analysis is a pure function over already-ingested evidence:

```text
(PropertyCase intake + Evidence) → Facts → Findings
```

The mock Land Registry extract is parsed by a **deterministic parser**, not by AI. The parser is an Infrastructure adapter that returns Domain facts. If the extract cannot be parsed, the system records evidence and does not invent facts.

Finding rules receive an in-memory analysis context (seller, facts, evidence metadata). They return findings with explicit links to the facts and evidence that caused them. No network, no LLM, no database.

## Israel first, municipality not in the generic core

Israeli cadastral identity (`block` / `parcel` / `sub-parcel`, i.e. גוש / חלקה / תת-חלקה) belongs in the generic property identity model. The product is Israel-first; this is not a municipality special case.

Do **not** put Tel Aviv GIS field names, municipal committee codes, or XPLAN DTO shapes in Domain. Those stay in collectors. Domain may store a planning *fact* such as "plan submitted" with a source-neutral payload and a link to evidence.

Legal section numbers (for example Section 126) are recorded as data on an encumbrance fact (`legalBasis`), not as subclasses.

## Urban renewal: observations, not a score

Do not implement urban-renewal logic in Phase 1. Do not model it as a single property-level enum or numeric score.

Later, represent **process observations**:

- a process *family* (for example pinui-binui, TAMA 38, ordinary planning)
- a *milestone* observed from a piece of evidence
- the evidence and its authority

A property may have several families and several observations at once. Different families have different valid paths. Findings will interpret the set of observations. A display score, if ever added, is a view — not the domain model.

```mermaid
flowchart LR
    E1[News article evidence] --> O1[Observation: PublicMention / PinuiBinui]
    E2[XPLAN evidence] --> O2[Observation: PlanSubmitted / PinuiBinui]
    E3[Permit evidence] --> O3[Observation: BuildingPermitIssued / PermitProcess]
    O1 --> RULES[Finding rules]
    O2 --> RULES
    O3 --> RULES
```

## Product modes, tenancy, and identity (later)

Authentication, organizations, subscriptions, and authorization are out of scope for Phase 1. The architecture only reserves seams.

**Shared now and later:** `PropertyCase` and the evidence / fact / claim / finding / report pipeline.

**Added later beside the core, not inside it:**

| Concern | Attachment point |
| --- | --- |
| Individual vs professional | Account kind + subscription capabilities |
| Tenancy | `organization_id` / `account_id` on `property_cases` only (at first) |
| Firm clients | Optional `client_id` on the case — CRM, not a `CaseParty` |
| Team members | Membership in the identity context; authorize Application use cases |
| Notes, manual findings, watches | New entities / finding origin when those features ship |
| Plain language vs dossier | Copy catalog and renderer, same finding codes |
| Firm branding | Renderer + organization assets |

Child evidence/fact/finding rows inherit isolation through `property_case_id`. Do not add `tenant_id` or `product_mode` to those tables in Phase 1. Do not add user, role, or JWT tables now. Do not put `organizationId` or `productMode` on Phase 1 request bodies.

A buyer-opened case must remain the same aggregate if a professional later opens it. Details: [PRODUCT_MODES.md](PRODUCT_MODES.md) and [ADR-005](../adr/ADR-005-product-modes.md).

## External sources later

Collectors normalize into Evidence. They do not become the domain.

| Future collector | Domain sees |
| --- | --- |
| Israel Land Registry / uploaded Tabu | Source + Evidence + official facts (parcel, ownership, encumbrances) |
| XPLAN / Planning Administration | Source + Evidence + plan facts on a `Plan` `SpatialEntity`; relevance via typed relations |
| Municipal GIS | Source + Evidence + spatial artifacts (later PostGIS) |
| Tax Authority transactions | Source + Evidence + transaction facts |
| Government Urban Renewal Authority | Source + Evidence + process observations |
| RMI | Source + Evidence |
| Open web / search | Source + Evidence + **claims**, not official facts |

Ports live in Application (`IEvidenceParser`, later `IEvidenceCollector`). Implementations live in Infrastructure. External JSON/XML types stay in the adapter.

## Explicit non-goals until a later phase

- Authentication, authorization, OAuth, JWT, API keys, users, organizations, subscriptions
- Separate individual vs professional case types, APIs, or finding pipelines
- Vertex / Python / LLMs
- MinIO, pgvector, Kafka, Redis, Elasticsearch, MongoDB
- Spatial queries, geocoding, parcel polygons beyond the Phase 2 vertical slice (fixture cadastre + XPLAN layer 1 intersect; live persist gated)
- Urban renewal scoring or workflow
- Claim ingestion beyond designing the type
- PDF generation
- Multi-tenancy columns
- Legal conclusions ("safe to buy", "title is clean")

## Answers to the Phase 0 questions

### 1. What is the aggregate root?

`PropertyCase` for the live investigation. `Report` for an immutable snapshot. Nothing else is an aggregate in Phase 1.

### 2. Should Evidence belong directly to PropertyCase or use a separate Evidence aggregate?

Directly to `PropertyCase`. Persist in a dedicated `evidence` table. Do not introduce a shared Evidence catalog until two cases need to reuse one artifact.

### 3. How should Facts reference Evidence?

Many-to-many: `fact_evidence (fact_id, evidence_id, role)`. Role is `Primary` or `Supporting`. A fact without evidence is invalid. The fact also stores `origin` and `verification_status` so authority is not inferred only from joins.

### 4. How should Findings reference the Facts/Evidence that caused them?

Each finding stores:

- `rule_id` and `rule_version`
- links to causing facts (`finding_facts`)
- links to causing evidence (`finding_evidence`), copied even when those facts already point at evidence
- a deterministic `explanation_code` plus structured parameters (names, share, legal section) — not free-form model prose

A reader must be able to answer "why this finding?" by walking Finding → Fact → Evidence → Source with no AI.

### 5. How do we distinguish authoritative facts from extracted/unverified information?

By type, not by hope:

- **Fact** is a structured assertion with `origin` and `verification_status`.
- **Claim** is an unverified statement (seller, broker, news, AI extraction).
- AI may create **claims** or **extraction candidates** only. It may not create a fact with `origin = OfficialRecord`.
- Phase 1 has no AI and no Claim table. The Tabu parser writes facts with `origin = OfficialRecord` only because the source authority class is `OfficialRegistry` and the parser is deterministic.

See [ADR-003](../adr/ADR-003-ai-boundary.md).

### 6. How should report snapshots preserve provenance?

A report row is insert-only. Its `snapshot` JSONB contains the findings, facts, evidence metadata, content hashes, source locators, and rule-set version as they were at `generated_at`. Later case changes do not update it. Evidence itself is append-only, so hashes remain meaningful.

### 7. How do we avoid coupling the core to Israeli-specific external APIs?

Collectors and parsers sit in Infrastructure. Domain types are `Source`, `Evidence`, `Fact`, `ParcelRef`, `EncumbranceKind`. Israeli **cadastral** concepts are domain language. Israeli **API DTOs** are not.

### 8. Where will PostGIS enter the model later?

Enable the extension on day one. Phase 1 has no geometry columns.

Phase 2 **implemented** ([PHASE_2_PLAN.md](PHASE_2_PLAN.md)): `spatial_entities.geom` as `geometry(MultiPolygon, 2039)`. PostGIS computes `ST_Intersects` to **materialize** typed `Parcel Intersects Plan` rows. That relation is geometric only; it does not mean the plan legally applies to the property. Analysis and explainability then use ordinary FKs. Address geocode points (4326) remain later.

Do not put Tel Aviv or XPLAN DTO shapes in Domain. See [ADR-004](../adr/ADR-004-postgresql-postgis.md) and [ADR-007](../adr/ADR-007-spatial-entity-levels.md).

### 9. Where would tenant isolation be introduced later?

On `property_cases.organization_id` (or `account_id`). All other tables remain isolated by `property_case_id`. Authn/z and product-mode **capabilities** wrap Application use cases; they do not rewrite facts or finding rules. Individual vs professional is an account concern, not a case subtype. See [PRODUCT_MODES.md](PRODUCT_MODES.md).

### 10. What is the minimum database schema required for Phase 1?

Tables: `property_cases`, `property_addresses`, `parcels`, `parties`, `sources`, `evidence`, `facts`, `fact_evidence`, `findings`, `finding_facts`, `finding_evidence`, `reports`.

No claims, no geometries, no tenants, no users. See [DATA_MODEL.md](DATA_MODEL.md).

### 11. What should NOT be implemented yet?

Claims, urban-renewal observations, building permits, planning facts, transaction history, OSINT, PDF, Docker Swarm, MinIO, pgvector, Vertex, authentication, organizations, product-mode flags, Person/Company class hierarchies, a numeric risk score, absence-as-global-truth findings (`NoAttachmentsAnywhere`), and MediatR.

## Risks and assumptions

Assumptions:

- Phase 1 may use a **fictional mock Tabu JSON fixture**. No live registry connection exists in this workspace today; the fixture is specified in [PHASE_1_PLAN.md](PHASE_1_PLAN.md).
- Address `שדרות בן גוריון 10, תל אביב` is **intake identity**, not proof of which sub-parcel is being bought. The mock extract supplies גוש 6962 / חלקה 123 / תת-חלקה 17. Phase 1 trusts the extract for unit identity.
- Seller matching is **normalized exact name equality**, not national-ID matching. The mock has no ID number.
- "No attachments" / "no court orders" in the extract are facts about **that extract**, not findings that those things do not exist in the world.

Risks:

- Hebrew name variants (ישראל ישראלי vs ישראל ישראלי ז"ל, extra spaces, prefixes) will produce false mismatches if we pretend exact match is legal identity. Phase 1 must label a match as informational, not as "seller is the owner."
- User-uploaded scans of official documents are easy to confuse with official retrieval. Acquisition channel and content authority must stay separate or a forged PDF becomes an official fact.
- A generic `facts.payload` JSONB can rot into a dumping ground. Phase 1 restricts payloads to versioned types listed in the domain model.
- Loading the whole `PropertyCase` aggregate including raw evidence will get expensive. Repositories must support partial load (intake vs evidence vs findings) from the start.
- If product mode later filters findings for consumers, the core becomes dishonest. Buyer UI may simplify wording; it may not drop `ReviewRequired` items.

## Unresolved questions (need product input, not blockers for this design)

These do not block Phase 0 approval. They should be settled before or during Phase 1 implementation:

1. Report language: Hebrew, English, or both?
2. Should Phase 1 create a case and ingest the mock extract in one demo command, or keep ingest explicit (recommended: explicit, with a test helper)?
3. Is normalized exact name match acceptable for v1, or is a national ID required before `SellerMatchesRegisteredOwner`?
4. Should re-analysis delete prior findings or keep analysis-run history? Recommendation: replace current findings; reports already freeze history.
5. Confirm .NET 10 vs .NET 8 for the first `csproj`.
6. When accounts exist, can a buyer share a `PropertyCase` with a professional without copying it? Recommendation: **yes** — that is why the core is shared.

## Stop here

Phase 0 produces documentation only. After review, approve explicitly before any `csproj`, migration, or API code is written. The implementation file list is in [PHASE_1_PLAN.md](PHASE_1_PLAN.md).
