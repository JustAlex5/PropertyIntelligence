# Report model

The report is a product artifact. It is not a PDF class in Domain.

```text
Evidence → Facts / Claims → Findings → Structured report model
                                         ├── JSON API
                                         ├── Web UI (later)
                                         └── PDF renderer (later)
```

PDF layout, HTML, and React views consume the snapshot. They do not compute findings.

Two future UIs (buyer and professional) consume **the same snapshot schema**. Plain language vs dossier copy, and firm branding, are renderer/catalog concerns. See [PRODUCT_MODES.md](PRODUCT_MODES.md).

## Immutability

A report is inserted once. The `snapshot` JSONB is the document. Case evolution (new evidence, re-analysis) does not mutate old reports.

Reproducibility means: given the stored snapshot, the same JSON is returned forever. It does not mean the live case will hash to the same snapshot later.

The snapshot includes content hashes of evidence used, so a future auditor can detect whether stored evidence still matches what the report cited.

## Envelope

```json
{
  "id": "…",
  "propertyCaseId": "…",
  "generatedAt": "2026-09-18T18:22:00Z",
  "schemaVersion": "1.0",
  "ruleSetVersion": "1.1",
  "disclaimer": {
    "code": "NotALegalOpinion",
    "text": "This report identifies matters for professional review. It does not state that a transaction is legally valid or invalid, and it is not a substitute for legal advice."
  },
  "sections": []
}
```

`disclaimer` is mandatory on every snapshot. Renderers must not drop it.

## Phase 1 sections

Only sections the mock Tabu scenario can honestly fill:

| Id | Title (en) | Content |
| --- | --- | --- |
| `propertyIdentification` | Property identification | Intake address; parcel from official evidence; apartment description |
| `ownership` | Ownership | Registered owner, share, seller comparison finding |
| `encumbrances` | Encumbrances | Mortgage, caution note; extract-scoped absence of attachments and court orders |
| `itemsRequiringReview` | Items requiring review | Findings with severity `ReviewRequired` |
| `sourcesAndEvidence` | Sources & evidence | Source, channel, authority, locator, hash, retrievedAt |

Not in Phase 1: Executive Summary as a separate AI/prose block, Planning, Urban Renewal, Building Permits, Transaction History, OSINT, Claim Verification.

A short **status header** may sit above sections (case id, generatedAt, finding counts). That is envelope metadata, not an "executive conclusion."

Do not add an overall traffic-light or score.

```mermaid
flowchart TB
    subgraph snapshot [Report snapshot]
      D[Disclaimer: not a legal opinion]
      I[Property identification]
      O[Ownership]
      E[Encumbrances]
      R[Items requiring review]
      S[Sources and evidence]
    end
    D --- I --- O --- E --- R --- S
```

## Section payloads

### propertyIdentification

```json
{
  "id": "propertyIdentification",
  "intakeAddress": {
    "city": "תל אביב-יפו",
    "street": "שדרות בן גוריון",
    "houseNumber": "10",
    "country": "IL"
  },
  "parcel": {
    "block": "6962",
    "parcel": "123",
    "subParcel": "17",
    "origin": "OfficialRecord",
    "evidenceId": "…"
  },
  "description": {
    "text": "apartment",
    "evidenceId": "…"
  }
}
```

If analysis ran but parcel is missing, `parcel` is `null` and the section still renders the intake address. Missing information is explicit.

### ownership

```json
{
  "id": "ownership",
  "registered": {
    "ownerDisplayName": "ישראל ישראלי",
    "share": { "numerator": 1, "denominator": 1 },
    "evidenceId": "…",
    "factId": "…"
  },
  "seller": {
    "name": "ישראל ישראלי"
  },
  "findings": [
    { "code": "SellerMatchesRegisteredOwner", "severity": "Info" }
  ]
}
```

The section may say the names match. It may not say the seller is the lawful owner or that title is marketable.

### encumbrances

```json
{
  "id": "encumbrances",
  "items": [
    {
      "kind": "Mortgage",
      "rank": 1,
      "factId": "…",
      "evidenceId": "…",
      "findingCodes": ["RegisteredMortgageFound"]
    },
    {
      "kind": "CautionNote",
      "legalBasis": "126",
      "factId": "…",
      "evidenceId": "…",
      "findingCodes": ["CautionNoteFound"]
    }
  ],
  "absentInThisExtract": [
    { "kind": "Attachment", "factId": "…" },
    { "kind": "CourtOrder", "factId": "…" }
  ]
}
```

`absentInThisExtract` is labeled as such in any UI copy. It is not "clear of attachments."

### itemsRequiringReview

```json
{
  "id": "itemsRequiringReview",
  "items": [
    {
      "code": "RegisteredMortgageFound",
      "severity": "ReviewRequired",
      "ruleId": "RegisteredMortgageRule",
      "ruleVersion": "1.0",
      "explanation": { "code": "MortgageInOfficialExtract", "parameters": { "rank": 1 } },
      "factIds": ["…"],
      "evidenceIds": ["…"]
    },
    {
      "code": "CautionNoteFound",
      "severity": "ReviewRequired",
      "ruleId": "CautionNoteRule",
      "ruleVersion": "1.0",
      "explanation": { "code": "CautionNoteInOfficialExtract", "parameters": { "legalBasis": "126" } },
      "factIds": ["…"],
      "evidenceIds": ["…"]
    }
  ]
}
```

`SellerMatchesRegisteredOwner` is `Info` and does not appear here. It remains in the ownership section.

### sourcesAndEvidence

```json
{
  "id": "sourcesAndEvidence",
  "items": [
    {
      "evidenceId": "…",
      "sourceName": "Israel Land Registry extract",
      "kind": "LandRegistry",
      "channel": "UserProvided",
      "authorityClass": "OfficialRegistry",
      "locator": "testdata/land-registry/mock-tabu-ben-gurion-10.json",
      "retrievedAt": "…",
      "contentHash": "sha256:…",
      "parserId": "MockTabuParser",
      "parserVersion": "1.0"
    }
  ]
}
```

Channel `UserProvided` remains visible even though content authority is `OfficialRegistry`.

## Provenance inside the snapshot

The snapshot **copies** finding codes, fact payloads needed by sections, evidence metadata, and hashes. It does not store only foreign keys into live tables.

Live tables may gain new findings; this document must still render the old ones.

Full raw extract JSON may be omitted from the snapshot if metadata + hash + locator are present. Phase 1 may include a compact structured digest of the mock (block/parcel/owner/encumbrances) to make the snapshot self-contained for tests. Prefer that digest over embedding the entire fixture twice.

## Later sections

`planning` is implemented in Phase 2 (schema 1.1). The other ids remain placeholders.

| Id | Depends on |
| --- | --- |
| `executiveSummary` | Templated counts + later optional AI draft clearly marked as draft |
| `planning` | Implemented in Phase 2. Present only on schema **1.1** after planning collection. Omitted on schema **1.0** if collection was never performed (not “no plans found”). See [PHASE_2_PLAN.md](PHASE_2_PLAN.md). |
| `urbanRenewal` | [PHASE_3_PLAN.md](PHASE_3_PLAN.md) Report **1.2** design (`urbanRenewalAndPermits`). Not implemented. |
| `buildingPermits` | Permit evidence |
| `transactionHistory` | Tax Authority |
| `openSourceIntelligence` | Claims from the open web |
| `claimVerification` | Claims + supporting/refuting facts |

When AI drafts prose for `executiveSummary`, the snapshot must tag that block `origin: AiDraft` and still include the deterministic finding list. The draft is not a finding.

## Renderer boundary

```mermaid
flowchart LR
    Domain[Domain snapshot builder] --> JSON[reports.snapshot]
    JSON --> API[GET report]
    JSON --> BUY[Buyer UI / PDF later]
    JSON --> PRO[Professional UI / branded PDF later]
```

No iText/QuestPDF/Playwright in Domain. A future `PropertyIntelligence.ReportRender` or a separate worker may appear when PDF is actually requested.

Branding, locale, and copy catalog version may be stored on the snapshot envelope later so a generated PDF is reproducible. They do not fork the finding graph. A professional template may omit a *section from display*; it must not delete `ReviewRequired` findings from the case.

## Version axes (independent)

`schemaVersion` and `ruleSetVersion` are **independent**. Code and clients must not assume they are equal.

| Axis | Snapshot field | Meaning |
| --- | --- | --- |
| Report schema | `schemaVersion` (`ReportSchemaVersion`) | Version of the **serialized report contract / shape** (which sections exist, section payload layout). |
| Finding rule set | `ruleSetVersion` (`FindingRuleSetVersion`) | Version of the **deterministic analysis rules** used to generate the findings cited by this snapshot. |

Valid combinations include:

- Report schema **1.0** + rule set **1.1** — Phase 1 section set (no `planning` section) produced after planning rules exist. Omitting `planning` means collection was not performed; it is not “no plans found”.
- Report schema **1.1** + rule set **1.1** — additive `planning` section after planning collection.

A future rule-set bump without a contract change may keep schema 1.1. A future additive section bumps schema without requiring a rule-set bump.

`schemaVersion` **1.0** is the Phase 1 section set. Additive sections bump minor. Renames/removals bump major. Old snapshots keep their original `schemaVersion` and `ruleSetVersion` and must still deserialize in the API.

## Schema 1.3 — Customer Report V1

New reports are emitted as schema **1.3** (Customer Specific Unit Due Diligence V1). This is additive:

| Previous | New reports |
| --- | --- |
| 1.0 Phase 1 sections | 1.3 with the same core sections plus `summary`, `coverage`, `sourcesAndMethodology`, optional `registeredUnit` |
| 1.1 + `planning` | 1.3 still includes `planning` when a Planning collection run exists, plus `customerSummary` / `groups` (the `plans` array is kept in full) |
| 1.2 + `urbanRenewalAndPermits` | 1.3 still includes that section when a Phase 3 collection run exists |

Rule set **1.3** changes only `SellerMatchRule`: a missing or placeholder seller name does not emit `SellerDoesNotMatchRegisteredOwner`. Genuine names still match/mismatch.

**Compatibility:** snapshots stored as 1.0 / 1.1 / 1.2 are never mutated. The PDF renderer keeps the previous layout for those versions. Schema 1.3 uses the customer Hebrew layout and does not put GUIDs, hashes, or raw query URLs in the primary pages.

`coverage` states are first-class and are not collapsed: `Collected`, `Parsed`, `ParsedEmpty`, `NotParsed`, `Unsupported`, `NotCollected`, `Failed`. Empty encumbrance headings are forbidden: the section always carries coverage wording.

## Schema 1.4 — registered easements and remarks

New reports are emitted as schema **1.4**. This is additive on the existing `encumbrances` section:

- `easements[]` — case-private `RegisteredEasement` records (deed, date, natures, registered description, referenced location text)
- `remarks[]` — case-private `RegisteredRemark` records (deed, date, official nature, registered beneficiary, registered description)

Snapshots stored as **1.3** are not mutated. The customer PDF layout is used for both 1.3 and 1.4. Rule set remains **1.3** (no new legal-risk findings).

Missing easement/remark headings stay `NotParsed`; they are not `ParsedEmpty`.

## Discovery Report V1 (design only)

A second customer report type (address/parcel, no Tabu) is specified in [DISCOVERY_REPORT_V1.md](DISCOVERY_REPORT_V1.md). It reuses this snapshot aggregate. It is **not implemented**. Stored 1.0–1.4 snapshots stay Specific Unit due diligence. **DEPLOYMENT TARGET: NOT YET DECIDED.**

