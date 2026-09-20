# ADR-006 — Shared property knowledge vs case-private investigation data

**Status:** Accepted  
**Date:** 2026-09-18  
**Accepted:** 2026-09-18

## Context

Phase 1 is accepted. Evidence, facts, and findings live on `PropertyCase`. That matches a one-off mock Tabu slice.

The next collectors (XPLAN, municipal GIS, public permits, transactions) create a **platform data asset**: official knowledge about a parcel that Customer B should not have to re-fetch tomorrow.

The same platform will hold **professional matter data** (uploads, comments, client identity, manual findings, reports). Reusing a previous customer’s **report** or mixing lawyer notes into “the property” would be a confidentiality failure.

ADR-001 deferred an evidence catalog. We now need a decision **before** the first real collector writes production rows.

## Decision

1. **Introduce a `Property` identity** (cadastral subject), separate from `PropertyCase`. Key by `ParcelRef` when known, not by street address.
2. **Custody is ownership, not an audience enum.** Shared knowledge rows reference `property_id` only. Private investigation rows reference `property_case_id` only. XOR constraint. `OrganizationPrivate` evidence catalog is **deferred**; firm sharing is `CaseAccess`.
3. **Collectors of eligible public/official data write Property-shared evidence/facts.** User uploads, claims, comments, manual findings, system findings, and reports stay on the case.
4. **Never reuse reports or findings across customers.** Analysis always produces case-local findings and a **new** snapshot from (shared current knowledge ∪ private case inputs).
5. **User-uploaded Tabu remains CasePrivate by default.** Official *content type* does not imply platform custody. A future system-fetched registry API is a separate legal decision.
6. **Freshness is source/collector policy** (TTL, refresh, supersede, hash, parser version), not a domain enum `Reusable | ReusableUntilStale | NeverReuse`. Never-reuse is implied by CasePrivate.
7. **Comments** (later) always carry `property_case_id`, even when they point at shared evidence.
8. **No graph database.** Explicit facts/entities; optional relational projection later.
9. **Do not rewrite Phase 1.** Do not implement this schema until Phase 2 is approved. The **first** Phase 2 implementation step is additive tables + analysis union, **then** XPLAN.

This **amends** ADR-001 §7 and ADR-002’s “no evidence catalog in Phase 1” for the **long term**. Phase 1 code and data remain valid.

## Consequences

Positive:

- Second case on the same parcel can reuse fresh official planning/GIS without inheriting Customer A’s matter.
- Query isolation is a foreign key, not a remembered enum.
- Reports stay customer-specific and immutable.

Negative:

- Analysis must union two fact/evidence sets.
- Address-only cases have no `Property` until resolution (Phase 2 pipeline).
- Shared cache can imply “someone asked about this parcel” — privacy/legal review.
- License/ToS may forbid the shared cache we want; then collectors must stay case-scoped or not persist.

## Alternatives considered

**Keep all evidence on the case forever.** Rejected: kills the data asset; duplicates official sources; couples customers operationally.

**Single catalog + `scope` enum as isolation.** Rejected as primary control: easy to leak via `WHERE parcel =`. Enum may exist as a derived column.

**`Property` as one large aggregate including all knowledge.** Rejected as a load/write boundary; tables still hang off `property_id`.

**Promote Phase 1 mock Tabu into shared knowledge.** Rejected: fixture is UserProvided; classification says uploads are private.

**Organization-level property file (all firm Tabus for a building).** Rejected for now: mixes clients of the same firm; use CaseAccess instead.

**Graph DB as source of truth.** Rejected: no requirement; contradicts ADR-004.

## Amendment (same day)

[ADR-007](ADR-007-spatial-entity-levels.md) refines custody: **platform-shared evidence is keyed by `SpatialEntity`, not by unit `Property`.** `Property` remains the case-facing cadastral identity (typically a sub-parcel). Flattening a plan-level record onto a unit-level fact is forbidden.

Phase 1 remains unchanged.

## Phase 2 gate

This ADR is **accepted**. Do not implement collectors until the additive schema in [PHASE_2_PLAN.md](../architecture/PHASE_2_PLAN.md) (including ADR-007 spatial entities) is also approved.

## See also

- [PROPERTY_KNOWLEDGE.md](../architecture/PROPERTY_KNOWLEDGE.md)
- [ADR-007](ADR-007-spatial-entity-levels.md)
- [DATA_CLASSIFICATION.md](../architecture/DATA_CLASSIFICATION.md)
- [ADR-001](ADR-001-core-architecture.md)
- [ADR-002](ADR-002-evidence-provenance.md)
- [ADR-005](ADR-005-product-modes.md)
