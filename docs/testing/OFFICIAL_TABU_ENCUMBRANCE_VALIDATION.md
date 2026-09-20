# Official Tabu — encumbrance / right coverage

**Date:** 2026-09-20  
**Not Phase 6.** No transaction history, CBS, valuation, Discovery Report, Address → Parcel, MOCH, municipal permits, OSINT, Vertex, OCR, legal recommendations, or risk scoring.

Golden private document: `data/נסח.pdf` (gitignored).  
Validated unit: **Gush 38103 / Parcel 20 / SubParcel 8**.

An out-of-band owner statement that a historical mortgage loan was paid off is **not Evidence**. This slice reports only what the official extract structurally supports.

---

## Document-structure observations

Local PdfPig word-box extraction (no OCR, no external API). Hebrew SSRS tokens are visually ordered; the parser already canonicalizes labels.

The condominium-register extract is a **sectioned listing**, not a fixed form that always prints every table.

| Representation | How it appears |
| --- | --- |
| Section with records | Short heading line → column-header row (`מס' שטר`, `תאריך`, `מהות פעולה`, plus section-specific columns) → one or more data rows → optional continuation lines (legal citation / “על פני …”) |
| Section with zero records | **Omitted entirely.** No heading, no empty table, no “אין נתונים” row |
| Section omitted | Same as zero records on this template: the heading is absent |
| Continuation across pages | Page 2 of the golden file repeats chrome (date, office, cadastral line, fee) and does **not** continue a table. Cross-page table continuation is tested only with synthetic PDFs |
| Completeness marker | `סוף נתונים` after the last printed section, then the electronic-signature footer |

Observed headings on the golden extract (privacy-safe labels only):

- Property description / unit table
- `בעלויות` — heading + headers + rows
- `הערות` — heading + headers + rows
- Common property / `רשויות` / `תקנון` / founding-deed notes
- `זיקות הנאה` — heading + headers + rows
- `סוף נתונים`

**Not observed:** `משכנתאות` / `משכנתא` / `שעבודים`, `הגבלות`, `צווים`. Those sections are not printed.

### Safe empty-detection rule

`ParsedEmpty` requires **all** of:

1. The section heading was identified.
2. A table header row for that section was identified.
3. The body until the next section heading or `סוף נתונים` (skipping page chrome) was completely interpreted.
4. Zero data rows remain after that interpretation.

Hard invariant (enforced in parser + tests):

- Heading not found → `NotParsed` (never `ParsedEmpty`)
- Parser failure / missing identity → exception (never `ParsedEmpty`)
- Heading without an interpretable header row → `NotParsed`
- A data-like row that cannot be aligned to headers → `NotParsed` for the whole section
- Regex / search returning zero hits is not absence

`סוף נתונים` proves the listing ended. It does **not** identify a mortgage (or restriction/order) section. Completeness of the extract is not a substitute for an identified empty table.

---

## Capability matrix

| Section | Positive records | Safe empty detection | Result on this template |
| --- | --- | --- | --- |
| Mortgage (`משכנתאות`) | **SUPPORTED NOW** when heading + headers + rows are present | **SUPPORTED** only when heading + headers are present and the body has zero rows | Golden file: **NotParsed** (section omitted) |
| Restrictions | Not implemented | Not implemented (omitted heading ≠ empty) | **NotParsed** |
| Orders | Not implemented | Not implemented | **NotParsed** |
| Easements (`זיקות הנאה`) | Structure is visible (heading + headers + rows) | Empty would require the same table grammar; not implemented | **Unsupported** — no `EncumbranceKind.Easement`; not forced into Mortgage/Restriction |
| Registration remarks (`הערות`) | Structure is visible | Not implemented | **Unsupported** — the observed remark type is not `CautionNote` / הערת אזהרה; not forced into that kind |

Accuracy over feature count: restrictions/orders/easements/remarks are left unmapped rather than guessed.

Mortgage column grammar is taken from **sibling SSRS tables in this extract** (`מס' שטר`, `תאריך`, `מהות פעולה`) plus rank/beneficiary/amount columns used in synthetic fixtures. A live mortgage table was not present on the golden PDF; field names that the real mortgage table does not expose are not invented as required Facts.

---

## Fact mappings

Existing types only. No `RegisteredEasement` / `RegisteredRemark` / generic “issue” object.

| Parser state | Facts |
| --- | --- |
| Mortgage `Parsed` (one or more rows) | Case-private `RegisteredEncumbrance` (`Kind=Mortgage`) with optional rank, nature (`legalBasis`), beneficiary, deed reference, amount text, registration date |
| Mortgage `ParsedEmpty` | Case-private `EncumbranceAbsenceInExtract` (`Kind=Mortgage`) scoped to **this extract** |
| Mortgage `NotParsed` | No encumbrance Fact, no absence Fact |
| Restrictions / Orders `NotParsed` or `Unsupported` | No absence Fact |
| Easements / Remarks `Unsupported` | No absence Fact |

`RegisteredEncumbrancePayload` schema is `v2` with optional beneficiary / deed / amount / date. Missing fields stay null. AI never writes these Facts.

Finding `RegisteredMortgageFound` still fires only from a positive `RegisteredEncumbrance` mortgage Fact. It is `ReviewRequired`, not a danger/risk score, and does not conclude that the transaction is unsafe.

---

## Absence semantics

Customer meaning of mortgage `ParsedEmpty`:

**נבדק — לא נמצאה משכנתא רשומה בנסח שנבדק**

This is not:

- the apartment has no debt
- the mortgage was paid
- the bank has no claim
- the property is debt-free / clean

The Tabu only proves what is registered in that extract at that time.

---

## Synthetic scenarios

QuestPDF fixtures labeled `SYNTHETIC TEST DOCUMENT — NOT AN OFFICIAL EXTRACT`. Invented parties (`BankA` / `BankB`). Not copies of the private file.

| Layout | Expected |
| --- | --- |
| A. Heading + headers + `סוף נתונים`, zero rows | `ParsedEmpty` |
| B. One row | `Parsed` (rank, beneficiary, date, deed, amount, currency, nature) |
| C. Two rows | both records preserved |
| D. Heading only (no headers) | `NotParsed` |
| E. Headers on page 1, row on page 2 | `Parsed` |
| Default / omitted heading | `NotParsed` |
| Identity-less PDF | `ParseFailed` (not `ParsedEmpty`) |

---

## Real golden result

Gated: `RUN_REAL_TABU=1` against `data/נסח.pdf`.

Identity / unit / ownership remain parsed: **38103 / 20 / 8**, unit characteristics, ownership share `1/1` distinct from common-property share.

| Section | Status | Structural evidence |
| --- | --- | --- |
| Mortgage | **NotParsed** | No mortgage heading and no mortgage table. `סוף נתונים` is present, but that is not an identified empty mortgage section |
| Restrictions | **NotParsed** | Heading omitted |
| Orders | **NotParsed** | Heading omitted |
| Easements | **Unsupported** | Heading + headers + rows present; not mapped to Domain |
| Remarks | **Unsupported** | Heading + headers + rows present; not mapped to `CautionNote` |

No `EncumbranceAbsenceInExtract` and no `RegisteredEncumbrance` from this file. The owner’s payoff statement was not used.

That is a valid successful outcome for absence: the extract does **not** currently support “no registered mortgage appears in the checked extract.”

---

## Customer Report

No V1 redesign. Coverage wording is mortgage-specific when that section is supported:

| Mortgage coverage | Customer wording |
| --- | --- |
| `ParsedEmpty` | משכנתאות / שעבודים — נבדק — לא נמצאה משכנתא רשומה בנסח שנבדק |
| `Parsed` | משכנתאות / שעבודים — נמצאה משכנתא רשומה, plus supported registered details (rank / beneficiary / deed / date / amount) |
| `NotParsed` (golden) | לא ניתן היה לקבוע מהמסמך שנקלט |

Restrictions / orders / easements / remarks keep the previous NotParsed / Unsupported wording.

---

## Privacy

| Artifact | Rule |
| --- | --- |
| `data/נסח.pdf` | gitignored (`data/`) |
| Raw extraction / observation dumps | gitignored; not committed |
| Owner name, ID, extract number | not in this document |
| Testdata copy of the real PDF | never |
| External LLM / OCR | never |
| Facts / assets | `CasePrivate`; identical bytes on two cases stay two private Evidence rows; `FindEvidenceByHashAsync` is not used for Tabu |

---

## Remaining gaps

- Mortgage `ParsedEmpty` / positive records work on the **synthetic SSRS table grammar**. A real extract that *prints* a mortgage table has not been seen in this slice; if official mortgage columns differ, that extract must be observed before tightening field mapping.
- Golden official file: mortgages/restrictions/orders remain **NotParsed** because omitted headings are not empty tables.
- Easements and remarks are structurally present and still **Unsupported** pending Domain types that match those registry concepts (not `CautionNote`, not `Mortgage`).
- Bylaws, authorities, founding deed, and transaction history are out of scope.
- OCR was not required: native text extraction is sufficient for this SSRS format.
