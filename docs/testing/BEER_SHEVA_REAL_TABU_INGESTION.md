# Be'er Sheva real Tabu — official PDF ingestion slice

**Date:** 2026-09-19  
**Not Phase 6.** No Address → Parcel, OSINT, Vertex/LLM, Be'er Sheva permits, MOCH live collection, or report redesign.

Address (intake / manual context): **רחבת רד"ק 16, דירה 8, באר שבע**

Independently validated cadastral parcel (SOI `Parcels_ITM`): **38103 / 0 / 20**

Registered unit on the official extract: **SubParcel 8** (from Tabu labels only). Apartment number 8 coinciding with SubParcel 8 is not a rule.

---

## Git / privacy

| Check | Rule |
| --- | --- |
| Path | `data/נסח.pdf` |
| `.gitignore` | `data/` |
| testdata copy | **never** |
| committed raw text / owner names / IDs / extract numbers | **never** |
| external OCR / LLM / AI API | **never** |
| logs | case/evidence ids and cadastral numbers only; no owner names or extracted dumps |

Production custody: uploaded Tabu PDFs are **CasePrivate**. Never PlatformShared. Identical bytes on two authorized cases create two private Evidence rows and two Assets. `FindEvidenceByHashAsync` remains shared-only and is not used for Tabu.

---

## Pipeline

```
Official Tabu PDF
    → POST /api/v1/property-cases/{id}/land-registry-extracts  (multipart file)
    → case-private Asset (purpose LandRegistryExtract)
    → private Evidence (ContentType=Pdf, metadata JSON only — no PDF bytes/text)
    → PdfPigDocumentExtractor (local word boxes: text, x, y, width, height, page)
    → OfficialTabuPdfParser
    → ParsedLandRegistryExtract
    → CadastralIdentityGate vs validated SpatialEntity(Parcel) natural key {gush}/{parcel}
    → MATCH → authoritative case-private Facts
    → MISMATCH → CadastralIdentityMismatch, evidence kept for audit, ZERO Tabu Facts
```

The Phase 1 fixture endpoint `POST /evidence { fixtureId }` is unchanged. `MockTabuParser` still accepts only mock JSON.

---

## Parser architecture

| Component | Location | Role |
| --- | --- | --- |
| `IPdfDocumentExtractor` / `PdfPigDocumentExtractor` | Application port / Infrastructure | Local in-process native text extraction with layout boxes. No OCR. |
| `IOfficialTabuPdfParser` / `OfficialTabuPdfParser` | Application port / Infrastructure | Layout-aware Hebrew SSRS pairing: value immediately **left** of a same-baseline label; unit values **below** column headers. |
| `MockTabuParser` | Infrastructure | Fixture JSON only. Explicit `ParseFailed` on PDFs. |
| `AnalyzePropertyCase` | Application | Dispatches `Json` → mock parser; `Pdf` → reload private Asset + official parser + identity gate. Unknown content types fail. |
| `CadastralIdentityGate` | Application | `Parsed.Gush == Validated.Gush AND Parsed.Parcel == Validated.Parcel`. SubParcel is not part of the gate. Does not rebind the case parcel. |
| `OfficialTabuFactMapper` | Application | Facts only after a match. Unsupported/NotParsed sections do **not** become absence Facts. |

PDF-specific types stay out of Domain. `ParsedLandRegistryExtract` is an Application model.

Evidence `RawPayloadJson` is metadata (`LandRegistryExtractEvidence/v1`: asset id, filename, size, identity-accepted flag, parsed Gush/Parcel/SubParcel). It is not extracted text.

---

## Extraction approach

The official extract is an SSRS PDF with selectable text. Naive whole-document regex pairing is unsafe for RTL label/value order.

`PdfPig` (`UglyToad.PdfPig` API, package `PdfPig`) is used in-process:

- Words with bounding boxes in PDF user space
- Lines clustered by Y
- Identity: numeric token immediately left of `גוש` / `חלקה` / `תת חלקה` (`חלקה` inside `תת חלקה` is ignored)
- Unit row: values under `תיאור דירה`, `תיאור קומה`, `שטח במ"ר`, `החלק ברכוש המשותף` on the unit header band (not the parcel-scale area line)
- Ownership: `בעלויות` / `הבעלים` / `החלק בנכס` / `בשלמות`

Synthetic CI PDFs are generated with QuestPDF, labeled **SYNTHETIC TEST DOCUMENT — NOT AN OFFICIAL EXTRACT**, and use invented owner data. They are not sanitized copies of the real file.

---

## Supported fields (this slice)

| Field | Notes |
| --- | --- |
| Gush / Parcel / SubParcel | Required. SubParcel comes from Tabu only. |
| Unit area | If safely under the unit `שטח במ"ר` column |
| Floor description | If safely under `תיאור קומה` |
| Unit description | If safely under `תיאור דירה` |
| Ownership section | At least one owner entry (name retained only in **case-private** Fact payload) |
| Ownership share / `בשלמות` | Maps to ownership share `1/1`. **Not** the common-property fraction |
| Common-property share | Separate `RegisteredUnitCharacteristics.CommonPropertyShare` |

---

## Unsupported / not parsed

| Section | Status | Fact effect |
| --- | --- | --- |
| Mortgages / pledges | `NotParsed` unless a heading is found; heading found → `Unsupported` | No `EncumbranceAbsenceInExtract`, no `NoMortgage` |
| Restrictions | Same | No false absence |
| Orders | Same | No false absence |
| Easements (`זיקות הנאה`) | `Unsupported` when present | Not forced into `EncumbranceKind` |
| Remarks (including transfer-to-foreigners) | `Unsupported` when present | Not forced into `CautionNote` |
| Bylaws / authorities / other rights | Not mapped | Domain gap |

`Document section not parsed` ≠ `Fact that nothing exists`. Absence Facts are emitted only for `ParsedEmpty` (positively covered empty section). This slice does not claim empty-table coverage on the official SSRS extract.

---

## Identity gate

Validated SOI parcel for the golden case: **38103 / 20**.

Parser identity: **38103 / 20 / 8**.

Match ⇒ accept the document as private Evidence and write supported Facts. SubParcel **8** may later bind `Property` / `SubParcel` through existing resolution (facts-first `ParcelIdentity`). The Tabu does not override the SOI parcel SpatialEntity.

Mismatch (wrong Gush or wrong Parcel) ⇒ HTTP `422 CadastralIdentityMismatch`, upload retained, **zero** ownership/unit/encumbrance Facts, case parcel identity unchanged.

Regression: ApartmentNumber `8` with SubParcel `17` is valid. Neither is derived from the other.

---

## Custody / API

`POST /api/v1/property-cases/{caseId}/land-registry-extracts` — multipart `file`. Requires `Modify`. Viewer → `403`. Unrelated account → `404`.

`GET .../land-registry-extracts/{evidenceId}` — metadata. No storage key, no asset id.

`GET .../land-registry-extracts/{evidenceId}/content` — PDF bytes. `Read` ACL. Unrelated account → `404`.

Source: `LandRegistry` + `UserProvided` + `OfficialRegistry` (Ministry of Justice land registry extract).

---

## Golden structural results (real PDF)

Gated: `RUN_REAL_TABU=1`. Input remains `data/נסח.pdf`.

| Check | Expected |
| --- | --- |
| PDF accepted | yes |
| Gush / Parcel / SubParcel | 38103 / 20 / 8 |
| Identity gate vs SOI 38103/20 | MATCH |
| Private Evidence | ContentType Pdf, case-scoped |
| Facts | ParcelIdentity, RegisteredOwnership (`בשלמות` → 1/1), RegisteredUnitCharacteristics (area, floor, description, common share 8/224) |
| Absence Facts | none for mortgages/restrictions/orders |
| Shared ownership facts on Parcel | none |

Committed tests never assert owner names, IDs, or extract numbers.

---

## Tests

| Test | What it proves |
| --- | --- |
| `CadastralIdentityGateTests` | 38104/20/8 vs 38103/20; parcel mismatch; apartment 8 ≠ subparcel 17 |
| `OfficialTabuPdfParserTests` | Synthetic layout: identity, unit vs common share vs `בשלמות`, apartment decoy, mock parser rejects PDF |
| `OfficialTabuFactMapperTests` | Unsupported/NotParsed ≠ absence; ParsedEmpty may yield absence |
| `OfficialTabuIngestTests` | Match facts; mismatch zero facts; ACL; two-case isolation; analysis dispatch |
| `BeerShevaRealTabuIngestionTests` | Gated real PDF against live SOI 38103/20 |

---

## Remaining gaps

- Full right/encumbrance typology (easements, foreigner-transfer remarks, bylaws, authorities) needs Domain types before Facts.
- Positive empty-section coverage for mortgages/restrictions/orders is not claimed on SSRS extracts.
- Address → Parcel, OSINT, Vertex, municipal permits, MOCH live collection, and report/PDF redesign are out of this slice.
- Analysis/Report/PDF success is **not** required to declare this ingest slice successful.

---

## Analysis

Gated real run (`RUN_REAL_TABU=1`, 2026-09-19): **analysis succeeded** (`200 OK`) after official PDF ingest. Analysis now dispatches by evidence content type and does not decode private PDFs as mock Tabu JSON. Report/PDF generation was not required and was not run.

Further analysis/report work is stopped if it requires a broader redesign.
