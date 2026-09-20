# Product modes

The same Property Intelligence **core** serves two commercial experiences. They share one investigation model. They do not share the same workflow, authorization, or UI.

Authentication, organizations, subscriptions, and authorization are **not** implemented. The Phase 4 design (Clerk identity vs application authorization) is [PHASE_4_PLAN.md](PHASE_4_PLAN.md). This document only reserves the seams so those can be added without forking the domain.

## Decision

There is one `PropertyCase`. There is one evidence → fact → claim → finding → report pipeline.

**Do not** create `IndividualPropertyCase`, `ProfessionalPropertyCase`, parallel APIs, or audience-specific finding codes for the same rule.

Customer / account type later affects:

- which application commands are allowed
- how many cases a user may open
- workflow and navigation
- presentation (copy, density, branding)
- optional professional tools (notes, manual findings, clients, monitoring)

It does **not** affect the underlying truth about a property. A mortgage on the register is a mortgage whether a buyer or a lawyer is looking. That **truth** will live on a shared `Property` catalog for eligible official collector data; each customer's **investigation** (uploads, claims, comments, findings, reports) stays on `PropertyCase`. See [PROPERTY_KNOWLEDGE.md](PROPERTY_KNOWLEDGE.md).

```mermaid
flowchart TB
    subgraph identity [Identity and commercial - later]
      ACC[Account: Individual or Organization]
      SUB[Subscription / capabilities]
      MEM[Team members]
      CLI[Clients / matters - professional]
      ACC --> SUB
      ACC --> MEM
      ACC --> CLI
    end

    subgraph core [Property Intelligence core - shared]
      PC[PropertyCase]
      EV[Evidence]
      F[Fact / Claim]
      FN[Finding]
      R[Report snapshot]
      PC --> EV --> F --> FN --> R
    end

    subgraph present [Presentation - later]
      BUY[Buyer UI: address-first, plain language]
      PRO[Professional UI: dossier, notes, portfolio]
    end

    ACC -->|owns / is granted access to| PC
    R --> BUY
    R --> PRO
    FN --> BUY
    FN --> PRO
```

## Two experiences

### Individual buyer

A consumer investigating one property before a purchase.

| Characteristic | How it maps to the core |
| --- | --- |
| Simple workflow | UI guides address → optional seller → report. Application commands stay explicit; the UI may chain them. |
| Address-first | Intake is `PropertyAddress`. Same as Phase 1. |
| Plain-language findings | Same `Finding.Code` + `explanation_code`. A **copy catalog** (UI or renderer) maps codes to consumer wording. Domain does not store a second narrative. |
| One-time reports | Same immutable `Report`. No portfolio required. |
| Evidence / source visibility | Same provenance graph. The buyer UI must still show source, channel, and authority — not a score with the evidence stripped. |
| Optional seller claims | Later: `Claim` on the same case, origin seller/user. Not a different case type. |

The buyer product is allowed to **hide professional tools**. It is not allowed to **hide ReviewRequired findings** or to relabel `RegisteredMortgageFound` as “all clear.”

### Professional

Lawyer, law firm, developer, acquisition team.

| Future capability | Where it lives | Core impact |
| --- | --- | --- |
| Multiple PropertyCases | Queries by account / organization | `organization_id` (or `account_id`) on the case, not a new case class |
| Clients | CRM `Client` linked to a case | Optional `client_id` on the case. **Not** a `CaseParty`. The seller is a party to the property; the client is the firm’s customer |
| Organizations and team members | Identity bounded context | Membership + authorization around existing use cases |
| Professional evidence view | Presentation over the same evidence API | More columns / raw locator visible; same rows |
| Notes | `CaseNote` (later), owned by the case | Not a Fact, not a Finding |
| Manual findings | Finding with origin `Analyst` (later) | Still requires explanation; should link evidence when it exists. Does not replace system rules |
| Report customization | Template / section inclusion at generate time | Snapshot records `templateId` / included sections. Findings remain the same set unless the template *omits a section from display* — omitted `ReviewRequired` items still exist on the case |
| Firm branding | Renderer + organization assets | Not Domain |
| Monitoring | Later `Watch` on parcel/address | New evidence still flows into a `PropertyCase` |
| Portfolio view | Application query / projection | List of cases, not a new aggregate |
| Audit history | Actor + timestamp on writes; immutable reports already exist | Do not event-source Phase 1. Add `actor_id` when auth exists |

Professionals get more **verbs**. They do not get a different **register**.

## What is shared vs what varies

| Shared (core) | Varies by product mode |
| --- | --- |
| `PropertyCase`, parcel, parties | Who may create/list/share the case |
| Source, Evidence, hashes, authority | How densely the UI shows them |
| Fact types and payloads | Whether the user can add notes or manual findings |
| Finding codes, severity, rules | Plain-language vs legal-dossier copy |
| Report snapshot schema | Branding, locale, which sections are *rendered* |
| Disclaimer: not a legal opinion | Tone of surrounding UX copy |

## Identity later — not on the property graph

When accounts exist, introduce them **beside** the core, not inside every evidence row.

```text
Account
  kind: Individual | Organization
  capabilities: from subscription

Organization  (when kind = Organization)
  members, branding assets

Client        (professional CRM)
  belongs to Organization
  optional link from PropertyCase

PropertyCase
  account_id / organization_id     -- tenancy
  client_id                        -- optional, professional only
  -- NO productMode on facts, evidence, or findings
```

Product mode is a property of the **account (and its subscription)**, or of the **current session’s capabilities**. It is not a subtype of the investigation.

If a buyer later shares a case with a lawyer, both look at the same `PropertyCase`. The lawyer’s UI may show notes and a denser evidence table. The mortgage fact does not change.

## Authorization later — capabilities, not subtypes

Examples of capability flags (names indicative only):

```text
Case.Create
Case.ListPortfolio
Evidence.Upload
Analysis.Run
Report.Generate
Note.Write
Finding.AddManual
Report.CustomizeTemplate
Watch.Create
```

Individual subscriptions grant a small set. Professional subscriptions grant more. Finding **rules** do not read these flags. A rule that suppressed `CautionNoteFound` for consumers would be a product defect.

Phase 1 has no flags, no users, and no `Authorization` header. Do not add unused `productMode` or `organizationId` fields to the public API — clients would send them, and they would be a future IDOR hole.

## Presentation later — copy catalogs and renderers

```mermaid
flowchart LR
    CODE[Finding code + params] --> CAT{Copy catalog}
    CAT --> HEB_BUY[Consumer Hebrew]
    CAT --> HEB_PRO[Professional Hebrew]
    CAT --> EN[English]
    SNAP[Report snapshot] --> PDF_BUY[Buyer PDF]
    SNAP --> PDF_FIRM[Firm-branded PDF]
```

Domain and snapshots store **codes and structured parameters** (already planned). Renderers choose catalog + branding.

When a PDF must freeze the exact wording the user saw, add to the snapshot envelope later: `locale`, `copyCatalogVersion`, optional `templateId`. Do not duplicate the finding graph per audience.

## Workflow later — UI choreography, same commands

Buyer UI may look like one “Investigate” button. Professional UI may look like a matter file with explicit Analyze / Add evidence / Generate report.

Both call the same Application services. Do not create `CreateIndividualCase` vs `CreateProfessionalCase` use cases unless authorization wrapping is the only difference — in which case one `CreatePropertyCase` plus a capability check is enough.

Phase 1 keeps the explicit HTTP commands. That is the professional-shaped API and is also testable. A future buyer BFF may sequence them.

## Seams that must stay open

1. **Repositories already filter by `property_case_id`.** Adding `organization_id` on the case later does not rewrite child tables.
2. **Findings have `rule_id`.** Manual findings can use `rule_id = Manual` / origin `Analyst` without a second findings table.
3. **Reports are snapshots.** Branding and templates are render-time; historical PDFs stay reproducible.
4. **Claims are already in the language.** Seller-claim verification does not need a consumer-only model.
5. **API is `/api/v1/property-cases`, not `/api/v1/individual/...`.** Additional professional routes (`/notes`, `/clients`) are additive.

## Seams we refuse

- Subclassing `PropertyCase` by customer type
- Audience-specific parsers or fact types for the same Tabu extract
- Storing “consumer-safe” findings that omit encumbrances
- Putting `tenant_id` / `product_mode` on `evidence`, `facts`, and `findings` in Phase 1
- Building auth, orgs, or billing now

## Phase 1

Implement the shared core only. The vertical slice (address + seller + mock Tabu + report) is valid for **both** future products. Do not label the case, API, or database as Individual or Professional.

See [ADR-005](../adr/ADR-005-product-modes.md).
