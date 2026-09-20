# Property Intelligence — agent instructions

Read `docs/architecture/` for design. This file is the non-negotiable subset. Keep Phase 0 docs authoritative; do not relitigate them in code.

## Scope

- Document before a new major phase. Implement only the **approved** phase.
- Phases 1–5 approved slices are **complete** (Phase 5 professional reports / branding / local assets / PDF; [PHASE_5_PLAN.md](docs/architecture/PHASE_5_PLAN.md), [PDF_RENDERER_DECISION.md](docs/architecture/PDF_RENDERER_DECISION.md)). **STOP** before Phase 6: billing/entitlements, Clerk Organizations as ACL, comments, Vertex, graph DB/UI, monitoring, subscriptions, enterprise RBAC, SSO/SAML/SCIM, SeaweedFS/MinIO/S3, signed URLs, user-uploaded Tabu PDFs/contracts/photos/signatures.
- Agent skills are development tools. They do not add runtime infrastructure.

## Core

- .NET is the authoritative business core. Domain references **no** Infrastructure, HTTP, EF, Python, or Vertex.
- Pipeline: **Source → Evidence → Fact/Claim → Finding → Report**.
- Eligible public collector data belongs on shared **`SpatialEntity` knowledge** (Plan/Parcel/etc., not flattened onto a unit); uploads, claims, comments, findings, and reports stay on **`PropertyCase`**. Do not reuse another customer's report.
- Buyer and Professional share one `PropertyCase`. Do not create audience-specific truth, finding codes, or case subtypes.
- External provider DTOs stay in Infrastructure. Provenance is never discarded.
- AI must never silently create an authoritative Fact. Findings are deterministic and explainable (rule id + evidence/fact links).
- Reports are immutable snapshots. **GET never mutates**. Prefer deterministic logic.
- Do not introduce stores, brokers, or services without a demonstrated need.
- No legal conclusions (“safe to buy”, “title is clean”, transaction valid/invalid). Preserve uncertainty and extract-scoped absence.
- Do not commit secrets. Do not push unless asked.
