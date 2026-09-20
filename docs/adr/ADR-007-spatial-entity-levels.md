# ADR-007 — Spatial / entity levels for shared evidence

**Status:** Accepted  
**Date:** 2026-09-18  
**Accepted:** 2026-09-18

## Context

ADR-006 (accepted) splits platform-shared knowledge from case-private investigation data. Its first sketch hung shared evidence on `PropertyId`, with `Property` keyed by `ParcelRef` (block / parcel / sub-parcel).

That is the right **case-facing identity** (the unit someone is buying). It is the wrong **evidence subject**. Official records are not all unit-scoped:

| Level | Typical record |
| --- | --- |
| Property / unit (sub-parcel) | Tabu extract, unit-specific permit |
| Building | Building file, some municipal permits |
| Parcel (גוש/חלקה, no תת-חלקה) | Cadastral polygon, many planning overlays |
| Planning area / polygon | Designation, compilation layer |
| Urban-renewal project | Project covering many parcels |
| Plan (תב״ע / תמ״א / …) | XPLAN blue-line, Mavat statutory file |

If a collector writes “plan X applies to apartment 17” as a unit fact, the system cannot later answer **why** it applies. The real chain is:

```text
PropertyCase
  → Property / SubParcel
  → Parcel
  → Intersects / IncludedIn
  → Plan
  → Evidence
```

GovMap and Survey of Israel cadastral layers stop at parcel. They do not identify תת-חלקה. XPLAN blue lines are plan polygons, not apartments.

## Decision

1. **Introduce `SpatialEntity` as the subject of platform-shared evidence and facts.** Closed `kind` enum (additive later): `SubParcel`, `Building`, `Parcel`, `PlanningArea`, `UrbanRenewalProject`, `Plan`.
2. **`Property` (ADR-006) stays.** It is the cadastral identity the case investigates. It points at a `SpatialEntity` of kind `SubParcel` when that identity is known. It is not the owner of plan-level rows.
3. **Typed relevance relations**, not a generic graph. Table `spatial_entity_relations` with a **closed** relation enum: `Contains`, `Within`, `Intersects`, `IncludedIn`, `Covers`. Each row records `method` (`CadastralHierarchy` | `SpatialPredicate` | `OfficialAttribute`), the evidence that justified it, and timestamps.
4. **Do not flatten.** A fact about a plan is asserted on the `Plan` entity. Relevance to a unit is a walk of typed relations. Analysis may *cite* that walk; it may not copy plan attributes onto a `SubParcel` fact as if they were unit-native.
5. **No graph database. No generic `EntityRelationship` / triple store.** PostgreSQL + PostGIS. Relation types and entity kinds are domain enums. A UI graph is a read model over these tables.
6. **PostGIS computes spatial predicates; it does not replace identity FKs.** After `ST_Intersects` materializes `Parcel Intersects Plan`, analysis uses ordinary joins.
7. **Phase 1 unchanged.** Mock Tabu remains case-private evidence on `PropertyCase`.
8. **Intersection is not statutory applicability.** `Parcel Intersects Plan` is only the spatial fact demonstrated by geometries. Findings and reports must say the record spatially overlaps / is potentially relevant. They must not say the plan applies to or governs the property unless a later authoritative source supports that.

This **amends** ADR-006’s “shared rows reference `property_id` only”: shared rows reference **`spatial_entity_id` only**. `property_id` is not the custody FK on evidence.

## Consequences

Positive:

- “Why is this planning record relevant to this property?” is a deterministic path with provenance.
- Parcel-level GIS and plan-level XPLAN stay at the correct grain.
- Future building / project / planning-area collectors do not require a remodel.

Negative:

- Analysis must resolve relevant shared facts by walking relations from the case’s `Property` spatial entity (bounded: closed kinds, closed relations, explicit depth).
- Address-only cases still have no `Property` until cadastral identity exists; they also have no `SubParcel` entity.

## Alternatives considered

**Hang all shared evidence on unit `PropertyId`.** Rejected: flattens plan/parcel records; loses explainability.

**Generic graph DB (Neo4j) or unbounded edge table.** Rejected: contradicts ADR-004 and ADR-006; no requirement.

**Store only geometries and compute relevance at query time with no relation rows.** Rejected as the *only* mechanism: findings and reports need a frozen, evidence-backed relation, not a live spatial guess. Spatial predicates *create* relation rows.

**Treat “plan applies to property” as a unit-level `CollectorNormalized` fact.** Rejected: that *is* flattening. The plan fact stays on the plan; a finding may explain the chain.

## Phase 2 scope of this model

Must exist in the first Phase 2 schema:

- Kinds actually used in the vertical slice: `SubParcel`, `Parcel`, `Plan`
- Relations: `IncludedIn` (sub-parcel → parcel, cadastral), `Intersects` (parcel → plan, PostGIS)

Reserved in the enum, **no collectors yet:** `Building`, `PlanningArea`, `UrbanRenewalProject`, `Contains`, `Within`, `Covers`.

## See also

- [ADR-006](ADR-006-shared-property-knowledge.md)
- [PROPERTY_KNOWLEDGE.md](../architecture/PROPERTY_KNOWLEDGE.md)
- [SOURCE_MAP.md](../architecture/SOURCE_MAP.md)
- [PHASE_2_PLAN.md](../architecture/PHASE_2_PLAN.md)
- [ADR-004](ADR-004-postgresql-postgis.md)
