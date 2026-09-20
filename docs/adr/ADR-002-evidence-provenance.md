# ADR-002 — Evidence provenance is mandatory

**Status:** Proposed (Phase 0)  
**Date:** 2026-09-18

## Context

Due diligence is only defensible if a professional can reconstruct why the system said something. Sources vary from the Land Registry to Facebook. User-uploaded documents may look official. AI may later extract text.

If we store "findings" as bare codes, or let parsers drop original payloads, we cannot answer "why?" without re-running opaque logic.

## Decision

1. Persist **Source**, **Evidence**, **Fact**, and **Finding** as distinct records.
2. Every fact references at least one evidence row (`fact_evidence`).
3. Every finding references the facts and evidence that caused it, plus `rule_id` / `rule_version`.
4. Evidence is **append-only**. Content hash, retrieved-at, locator, source kind, **channel**, and **authority class** are required.
5. **Kind, channel, and authority are independent.** A user-uploaded Tabu extract is `LandRegistry` + `UserProvided` + `OfficialRegistry`.
6. Reports **copy** provenance into an immutable snapshot (ids, hashes, locators, fact payloads needed to render). They do not depend on live joins remaining unchanged.
7. Provenance is never discarded to simplify a DTO.

Authority policy (which class is required for which fact type) is **not** frozen as a single hard-coded matrix in Phase 0. Phase 1 finding rules only consume facts the Land Registry parser marked `OfficialRecord`.

## Consequences

Positive:

- `GET findings` can explain itself without AI.
- Re-analysis and new reports do not rewrite history.
- UI can show "user supplied this registry extract" honestly.

Negative:

- More tables and more writes per analysis.
- Snapshot JSON will duplicate some fact data (accepted).

## Alternatives considered

**Findings with a free-text rationale only.** Rejected: untestable, not replayable, invites AI prose as truth.

**Evidence as a global catalog aggregate from day one.** Rejected **for Phase 1**. ADR-006 proposes a **Property-keyed shared catalog for eligible public collector data only**, still not a dump of all evidence.

**Collapsing source kind and authority.** Rejected: that is how an uploaded marketing PDF becomes "official."

**Storing only current findings, no fact graph.** Rejected: cannot distinguish a mortgage fact from the rule that flagged it, or supersede facts independently.

## See also

- [EVIDENCE_MODEL.md](../architecture/EVIDENCE_MODEL.md)
- [ADR-003](ADR-003-ai-boundary.md)
- [ADR-006](ADR-006-shared-property-knowledge.md)
