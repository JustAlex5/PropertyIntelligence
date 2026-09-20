# Property Intelligence documentation

Phase 0 design is complete. Phases 1–5 vertical slices are implemented under `src/` and `tests/`. Phase 6 is not approved.

## Architecture

| Document | Purpose |
| --- | --- |
| [ARCHITECTURE.md](architecture/ARCHITECTURE.md) | System shape, constraints, aggregate decisions, and answers to the Phase 0 design questions |
| [PRODUCT_MODES.md](architecture/PRODUCT_MODES.md) | Individual buyer vs professional: shared core, different capabilities |
| [DOMAIN_MODEL.md](architecture/DOMAIN_MODEL.md) | Entities, value objects, enums, relationships, and lifecycle |
| [EVIDENCE_MODEL.md](architecture/EVIDENCE_MODEL.md) | Source / Evidence / Fact / Claim / Finding provenance and authority |
| [DATA_MODEL.md](architecture/DATA_MODEL.md) | PostgreSQL / PostGIS persistence for Phase 1 and later |
| [API_CONTRACTS.md](architecture/API_CONTRACTS.md) | HTTP contracts (Phase 1 + Phase 2 additive endpoints) |
| [REPORT_MODEL.md](architecture/REPORT_MODEL.md) | Immutable structured report, independent of PDF |
| [DISCOVERY_REPORT_V1.md](architecture/DISCOVERY_REPORT_V1.md) | Property/building Discovery Report — **design only** |
| [PHASE_1_PLAN.md](architecture/PHASE_1_PLAN.md) | Vertical slice, test plan, and exact files to create |
| [PROPERTY_KNOWLEDGE.md](architecture/PROPERTY_KNOWLEDGE.md) | Shared catalog vs private case data (ADR-006 accepted; ADR-007 spatial levels) |
| [PROPERTY_KNOWLEDGE_FRESHNESS_REVIEW.md](architecture/PROPERTY_KNOWLEDGE_FRESHNESS_REVIEW.md) | Freshness vs report reuse — **verification only**, not implemented |
| [PROPERTY_KNOWLEDGE_FRESHNESS_PLAN.md](architecture/PROPERTY_KNOWLEDGE_FRESHNESS_PLAN.md) | Freshness-aware shared knowledge — **implemented** |
| [SOURCE_MAP.md](architecture/SOURCE_MAP.md) | Official Israeli APIs/services for Phase 2 |
| [SOURCE_MAP_PHASE_3.md](architecture/SOURCE_MAP_PHASE_3.md) | Official urban-renewal and permit sources (Phase 3 research) |
| [PHASE_2_PLAN.md](architecture/PHASE_2_PLAN.md) | Phase 2 design record: approved, implemented, deviations documented |
| [PHASE_3_PLAN.md](architecture/PHASE_3_PLAN.md) | Phase 3 urban renewal & permits — implemented |  
| [PHASE_4_PLAN.md](architecture/PHASE_4_PLAN.md) | Phase 4 identity, orgs, case authorization — implemented |
| [PHASE_5_PLAN.md](architecture/PHASE_5_PLAN.md) | Phase 5 professional reports / branding / PDF — **implemented** (approved slice) |
| [PDF_RENDERER_DECISION.md](architecture/PDF_RENDERER_DECISION.md) | QuestPDF Community license record (not legal advice) |
| [PHASE_5_STORAGE.md](architecture/PHASE_5_STORAGE.md) | Local object storage + write/cleanup consistency |
| [CLERK_SMOKE_TEST.md](testing/CLERK_SMOKE_TEST.md) | Local Clerk Development JWT smoke test (not CI) |
| [BEER_SHEVA_REAL_TABU_INGESTION.md](testing/BEER_SHEVA_REAL_TABU_INGESTION.md) | Official Tabu PDF ingest / identity gate (not Phase 6) |
| [BEER_SHEVA_REAL_PROPERTY_REPORT_E2E.md](testing/BEER_SHEVA_REAL_PROPERTY_REPORT_E2E.md) | First real-property customer ReportSnapshot / PDF observation (not Phase 6) |
| [CUSTOMER_REPORT_V1.md](testing/CUSTOMER_REPORT_V1.md) | Customer Report V1 mapping / PDF (schema 1.3; not Phase 6) |
| [DATA_CLASSIFICATION.md](architecture/DATA_CLASSIFICATION.md) | Sensitivity, custody, reuse — not legal advice |
| [CI_CD.md](architecture/CI_CD.md) | GitHub CI foundation, test classification, deployment-agnostic CD boundary |
| [AGENT_SKILLS.md](agent/AGENT_SKILLS.md) | Discovered agent/dev tooling vs runtime architecture |
| [FUTURE_SKILLS.md](agent/FUTURE_SKILLS.md) | Phase-to-skill map (planning only) |

## Architecture decision records

| ADR | Decision |
| --- | --- |
| [ADR-001](adr/ADR-001-core-architecture.md) | Clean Architecture, solution shape, and what not to add |
| [ADR-002](adr/ADR-002-evidence-provenance.md) | Evidence provenance is mandatory and append-only |
| [ADR-003](adr/ADR-003-ai-boundary.md) | AI is never the source of truth |
| [ADR-004](adr/ADR-004-postgresql-postgis.md) | PostgreSQL + PostGIS as the system of record |
| [ADR-005](adr/ADR-005-product-modes.md) | One PropertyCase core; product mode is capability and presentation |
| [ADR-006](adr/ADR-006-shared-property-knowledge.md) | **Accepted.** Shared knowledge vs case-private investigation data |
| [ADR-007](adr/ADR-007-spatial-entity-levels.md) | **Accepted.** Shared evidence is keyed by `SpatialEntity` grain, not unit `Property` |

Read [ARCHITECTURE.md](architecture/ARCHITECTURE.md) first. Phases 1–5 approved slices are implemented. Do not begin Phase 6 without explicit approval.
