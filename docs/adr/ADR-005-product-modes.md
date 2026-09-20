# ADR-005 — One core, two product modes

**Status:** Proposed (Phase 0)  
**Date:** 2026-09-18

## Context

The same company will sell:

- an **individual buyer** experience (one-time, address-first, plain language)
- a **professional** experience (firms, clients, notes, manual findings, branding, portfolio, monitoring)

It is tempting to model these as two investigation types. That would duplicate the evidence pipeline and make sharing a case between a buyer and a lawyer a migration.

Authentication, organizations, and subscriptions are not in Phase 1. We still need a rule so Phase 1 code does not block those products — and does not pretend they already exist.

## Decision

1. **One `PropertyCase`.** No `IndividualPropertyCase` / `ProfessionalPropertyCase`.
2. **One pipeline:** Source → Evidence → Fact / Claim → Finding → Report.
3. **Account type is not property truth.** It later gates Application capabilities, authorization, workflow, and presentation.
4. **Finding codes and fact payloads are audience-agnostic.** Plain language is a copy catalog / renderer concern.
5. **Professional extras attach beside the core:** `Client`, `CaseNote`, manual finding origin, `Watch`, branding assets — added when those features are built, not as speculative columns on every Phase 1 table.
6. **Tenancy later:** `organization_id` / `account_id` on `property_cases` only (at first). Child rows inherit via `property_case_id`.
7. **Phase 1 API stays unauthenticated and untyped by product.** No `productMode` or `organizationId` in request bodies.

## Consequences

Positive:

- A case opened by a buyer can later be viewed by a professional without converting types.
- Finding rules stay testable and honest: a caution note is a caution note.
- Phase 1 remains small.

Negative:

- Buyer UX simplicity is not encoded in Domain; the UI must do that work later.
- Capability matrix and copy catalogs are extra work when auth ships.

## Alternatives considered

**Two aggregates / two schemas.** Rejected: duplicates provenance; splits the product’s only asset (the investigation).

**`product_mode` on every finding.** Rejected: invites filtering out encumbrances for consumers; authority would depend on who is logged in.

**Separate public APIs now (`/individual`, `/professional`).** Rejected: no auth yet, and the resource is the same. Additive routes later are enough.

**Put `organization_id` on Phase 1 tables “for later.”** Rejected: unused nullable FKs without an organizations table. Add the column when Account exists.

## See also

- [PRODUCT_MODES.md](../architecture/PRODUCT_MODES.md)
- [ADR-001](ADR-001-core-architecture.md)
