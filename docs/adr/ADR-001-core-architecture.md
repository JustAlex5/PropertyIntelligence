# ADR-001 — Core architecture

**Status:** Proposed (Phase 0)  
**Date:** 2026-09-18

## Context

We are building a property due-diligence platform. The first slice is a .NET service that turns a mock Israeli Land Registry extract into explainable findings and an immutable report. Later we may add collectors, a Python/Vertex service, object storage, and spatial queries.

A Clean Architecture solution was suggested:

```text
Api / Application / Domain / Infrastructure + Unit and Integration tests
```

We need to decide whether to adopt it, what to strip out, and where business rules live.

## Decision

Adopt four .NET projects as suggested. The .NET Domain + Application layer is the **authoritative business core**.

Additional rules:

1. **Domain has no infrastructure references** (no EF Core, ASP.NET, HTTP SDKs, Vertex, Python).
2. **Finding rules are Domain code**, tested as pure functions.
3. **Collectors/parsers are Infrastructure adapters** behind Application ports.
4. **Do not add** MediatR, AutoMapper, a shared kernel project, Kafka, Redis, Elasticsearch, MongoDB, MinIO, or pgvector until a concrete use case requires them.
5. **Do not add** an AI project or Python host in Phase 1.
6. **Api is a thin composition root.** HTTP DTOs are not Domain entities.
7. **PropertyCase** is the investigation aggregate; **Report** is a separate insert-only aggregate. Evidence is owned by the case **in Phase 1**. Long-term public collector output belongs on a `Property` identity with exclusive custody — [ADR-006](ADR-006-shared-property-knowledge.md) (proposed, not implemented).
8. **One core for two products.** Individual buyer and professional experiences share `PropertyCase` and the evidence pipeline. Product mode is capability, authorization, workflow, and presentation — not a case subtype. See [ADR-005](ADR-005-product-modes.md).

## Consequences

Positive:

- Phase 1 can prove the evidence → fact → finding → report path without a distributed system.
- Unit tests of legal-adjacent rules do not need PostgreSQL or network.
- A future Vertex service can sit behind a port without Domain changes.

Negative:

- A large `PropertyCase` aggregate must be loaded in slices (intake / analysis / report) or it will grow heavy.
- Cross-case reuse of evidence will require a later boundary change.

## Alternatives considered

**Modular monolith with extra bounded-context assemblies now** (Planning, Registry, OSINT). Rejected: one scenario, one team, no second writer.

**Separate Evidence microservice.** Rejected: no scale or reuse requirement.

**MediatR for every use case.** Rejected: ceremony without multiple handlers or pipelines.

**Putting finding rules in Application.** Rejected: they are the product's business logic and must stay free of I/O.

## See also

- [ARCHITECTURE.md](../architecture/ARCHITECTURE.md)
- [PRODUCT_MODES.md](../architecture/PRODUCT_MODES.md)
- [ADR-003](ADR-003-ai-boundary.md)
- [ADR-005](ADR-005-product-modes.md)
- [ADR-006](ADR-006-shared-property-knowledge.md)
