# ADR-003 — AI is never the source of truth

**Status:** Proposed (Phase 0)  
**Date:** 2026-09-18

## Context

The long-term product will use AI (likely Python + Google Vertex AI) to extract text from documents, classify content, summarize, and draft report language. Those capabilities are valuable and dangerous in a legal-adjacent workflow: a fluent sentence can be mistaken for a registry fact.

Phase 0 and Phase 1 must not implement Vertex. They must still make the boundary explicit so Phase 2 cannot "just write facts from the model."

## Decision

1. **AI must not create an authoritative fact.** Authoritative means `FactOrigin.OfficialRecord` (or any future origin that finding rules treat as registry/government truth).
2. AI output is a **Claim** or **ExtractionCandidate**, with origin `AiExtraction`, model identity, and a link to the evidence it read.
3. **Finding rules are deterministic .NET code.** They do not call models. They do not accept an AI-only fact as proof of ownership, mortgage, or parcel identity.
4. **Domain and Application never reference Vertex or Python packages.** A future AI service is a separate process. .NET may call it through an Application port that returns claims/candidates, not facts.
5. Report prose drafted by AI, if added later, is tagged `origin: AiDraft` inside the snapshot and cannot replace the finding list or disclaimer.
6. Promotion of a candidate to a fact is an **explicit deterministic policy or human confirmation**, not an implicit side effect of extraction confidence.

Phase 1 uses a **deterministic mock Tabu parser** in Infrastructure. That parser is allowed to write `OfficialRecord` facts because it maps a known fixture from a source classified `OfficialRegistry`. That is not an AI exception; it is code.

## Consequences

Positive:

- The core remains testable and explainable.
- Adding Vertex later cannot silently poison ownership facts unless someone violates this ADR.
- Product language stays honest: match of names is informational, not "the model verified title."

Negative:

- Unstructured PDFs will not yield facts until a parser or a promotion workflow exists.
- Some stakeholders may want "just extract the owner with GPT" in Phase 2; that must land as claims first.

## Alternatives considered

**AI writes facts with a confidence score.** Rejected: confidence is not authority; a high-confidence hallucination is still a hallucination.

**Hybrid: AI extraction becomes a fact if source is official.** Rejected for v1 of AI: extraction errors on official PDFs would still mint false mortgages. Require a deterministic parser or human promotion.

**Put prompts in Domain as "business rules."** Rejected: prompts are not reproducible in the same way as `SellerMatchRule`.

## See also

- [EVIDENCE_MODEL.md](../architecture/EVIDENCE_MODEL.md)
- [ADR-001](ADR-001-core-architecture.md)
