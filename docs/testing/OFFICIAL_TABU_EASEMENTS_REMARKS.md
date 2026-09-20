# Official Tabu — easements and registration remarks

**Date:** 2026-09-20  
**Not Phase 6.** No transactions, CBS, valuation, Discovery Report, Address → Parcel, MOCH, permits, OSINT, Vertex, OCR, legal interpretation, or risk scoring.

Golden private document: `data/נסח.pdf` (gitignored).  
Unit: **38103 / 20 / 8**.

Mortgage behavior from the previous slice is unchanged: golden mortgages remain **NotParsed**. Restrictions and orders remain **NotParsed**. Empty-section inference is not expanded.

---

## Observed structure

Local PdfPig layout (no OCR, no external API). Same SSRS grammar as ownership/mortgage tables: heading → column headers → data rows → optional continuation. Page 2 of this extract does not continue these tables.

### Easements (`זיקות הנאה`)

| Piece | Observation |
| --- | --- |
| Heading | Short line `זיקות הנאה` |
| Headers | `מס' שטר`, `תאריך`, `מהות פעולה`, `מהות הזיקה`, `תיאור הזיקה` |
| Data row | Deed/date on the right; nature/description to the left |
| Continuation | Lines without a new deed/date, including `על פני גוש/ספר חלקה/דף` plus cadastral tokens |
| Page boundary | Not observed for this section on the golden file |

### Registration remarks (`הערות`)

| Piece | Observation |
| --- | --- |
| Heading | Short line `הערות` (not a long continuation that merely contains the word) |
| Headers | `מס' שטר`, `תאריך`, `מהות פעולה`, `שם המוטב` |
| Data row | Official remark nature + registered beneficiary + deed/date |
| Continuation | Legal-citation line (many tokens). Token-count stop rule prevents treating it as a new heading |
| Page boundary | Not observed |

Missing heading ⇒ `NotParsed`, never `ParsedEmpty`. Heading without headers ⇒ `NotParsed`. A date/deed-like line that cannot be aligned ⇒ section `NotParsed` (no invented Fact).

---

## Supported fields

Captured only when column-aligned (plus continuation text appended to description).

**Easement:** deed reference, registration date, action/nature (`מהות פעולה`), easement nature (`מהות הזיקה`), registered description (`תיאור הזיקה` + continuation), referenced-location text when the continuation is an `על פני גוש/ספר` line.

**Remark:** deed reference, registration date, official nature (`מהות פעולה`), registered beneficiary (`שם המוטב`), continuation text as description.

Not invented: legal effect, who is burdened, whether a sale is blocked, whether a buyer needs approval.

---

## Domain mapping

New Fact types (case-private, `OfficialRecord`):

| Fact type | Payload |
| --- | --- |
| `RegisteredEasement` | `RegisteredEasementPayload/v1` |
| `RegisteredRemark` | `RegisteredRemarkPayload/v1` |

Not mapped to `Mortgage`, `Restriction`, or `CautionNote`.

No `EncumbranceAbsenceInExtract` for these sections. No new Finding codes: a registered easement/remark is presented as a Fact. Putting it in `פריטים לבדיקה נוספת` as `ReviewRequired` would look like a defect. Customer copy may still say professional review may be required.

---

## Coverage semantics

| Parser state | Coverage | Facts |
| --- | --- | --- |
| Heading + headers + ≥1 complete row | `Parsed` | one Fact per record |
| Heading missing | `NotParsed` | none |
| Heading without headers / malformed row | `NotParsed` | none |
| `ParsedEmpty` | not used for easements/remarks in this slice | none |

Report schema **1.4** (additive `encumbrances.easements[]` and `encumbrances.remarks[]`). Stored 1.3 snapshots are not mutated. Rule set remains **1.3**. Parser **OfficialTabuPdfParser 1.2**.

---

## Customer wording

Section heading: **שעבודים, זכויות והערות**

זיקות הנאה  
נמצאה זיקת הנאה רשומה  
[registered details]  
הרישום אינו קובע כשלעצמו למי הזכות חלה או שהעסקה נחסמת.

הערות רישום  
נמצאה הערה רשומה בנסח.  
[official nature / registered beneficiary / registered description]  
משמעות ההערה עשויה לדרוש בדיקה מקצועית.

משכנתאות / שעבודים (golden): לא ניתן היה לקבוע מהמסמך שנקלט

---

## Unsupported semantics

The system does **not** conclude:

- the easement is a problem, prevents a sale, or reduces value
- the easement benefits or burdens this exact apartment unless that is the registered text itself
- a remark about transfer to foreigners applies to a particular buyer, requires approval, or prohibits transfer
- the property is clean / the mortgage was paid (mortgage remains NotParsed)

---

## Golden result

Gated `RUN_REAL_TABU=1`. Identity/unit/ownership unchanged. Mortgages **NotParsed**.

| Section | Status | Records | Fields (presence only) |
| --- | --- | --- | --- |
| Easements | **Parsed** | ≥1 | deed and/or date, registered nature/description; location continuation when present |
| Remarks | **Parsed** | ≥1 | official nature, registered beneficiary, deed and/or date, citation continuation when present |

Semantic type of the golden remark (not committed as raw text): a **registration remark concerning transfer to foreigners**, with a registered beneficiary. Stored as `RegisteredRemark`, not `CautionNote`.

Semantic type of the golden easement: a **registered easement (`זיקת הנאה`)** whose description refers to another cadastral location. Stored as `RegisteredEasement`. No conclusion that it encumbers this unit beyond the registered wording.

---

## Synthetic scenarios

Invented parties (`RashutA`, `חלקה`, `לפי שטר`). Not copies of the private extract.

1. One easement → Parsed  
2. Multiple easements preserved  
3. One remark → Parsed  
4. Multiple remarks preserved  
5. Easement continuation appended  
6. Remark continuation appended  
7. Malformed date/deed line → NotParsed  
8. Missing section → NotParsed, not ParsedEmpty  
9–10. Positive records create no absence Facts  
11. Mortgage golden/synthetic behavior unchanged  
12. Ownership/unit parsing unchanged  

---

## Privacy

`data/` gitignored. No testdata copy of the PDF. No owner name, ID, or extract number in this document. Facts remain CasePrivate (`SpatialEntityId` null). Shared hash lookup is not used for Tabu.
