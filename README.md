# Property Intelligence

Evidence-backed property due diligence for the Israeli real-estate market.

This repository is in **Phase 2 (planning GIS vertical slice)**. Phase 0 architecture docs remain the design record. Phase 3 is not started.

The core is one `PropertyCase` pipeline for both a future individual-buyer product and a professional product. Authentication and account types are not in this phase.

## Current status

| Phase | Status |
| --- | --- |
| Phase 0 — Architecture & domain design | Complete |
| Phase 1 — Land Registry vertical slice | Implemented |
| Phase 2 — Spatial entities, XPLAN intersect, report 1.1 | Implemented (accepted) |

## Documentation

Start here:

- [Documentation index](docs/README.md)
- [Architecture](docs/architecture/ARCHITECTURE.md)
- [Product modes](docs/architecture/PRODUCT_MODES.md)
- [Phase 1 plan](docs/architecture/PHASE_1_PLAN.md)
- [Phase 2 plan](docs/architecture/PHASE_2_PLAN.md)

## Non-goals of this repository state

Do not add until a later **approved** phase:

- Docker Compose / Swarm
- Live government payload persistence (legal review still required)
- Municipal permits, urban renewal, additional collectors
- AI / Vertex integration
- Authentication / product-mode APIs
- PDF, comments, graph UI/database, monitoring, subscriptions

## Run tests

```bash
dotnet test
```

Unit tests do not need Docker. Integration tests start PostGIS via Testcontainers (`ghcr.io/baosystems/postgis:16`, arm64-friendly). That uses the Docker daemon; there is no project Dockerfile.
