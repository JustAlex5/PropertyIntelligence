# Be'er Sheva real Tabu — observation run

**Date:** 2026-09-19  
**Not Phase 6.** Parser was **not** changed. No facts were hand-created to make the E2E pass.

Address (intake / manual context): **רחבת רד"ק 16, דירה 8, באר שבע**

Independently validated cadastral parcel (previous slice, SOI `Parcels_ITM`): **38103 / 0 / 20**

Registered unit on the real extract (offline observation of labels): **SubParcel 8**

Apartment number 8 and SubParcel 8 **happen to match** on this property. That is **not** a general rule. The product must not infer תת-חלקה from דירה.

Artifact (no private Tabu text): [testdata/live-validation/beer-sheva-real-tabu-observation.json](../../testdata/live-validation/beer-sheva-real-tabu-observation.json)

---

## Git / privacy

| Check | Result |
| --- | --- |
| Path | `data/נסח.pdf` |
| `.gitignore` | `data/` (line 24) matches |
| `git check-ignore -v` | ignored |
| `git ls-files` | not tracked |
| staged | no |
| copied to `testdata/` | **no** |
| sent to an external AI/LLM API | **no** |
| owner names / IDs / extract numbers / mortgage ids in this doc | **none** |

Local extraction used for the coverage matrix only (`pypdf` / `pdfminer.six` in a gitignored `data/.obs-venv`). Extract dumps stay under ignored `data/`. They are not the production ingest path.

---

## Highest E2E stage reached

**SOI cadastral validation + live XPLAN collection.**

Stopped before private Tabu evidence, facts, findings, ReportSnapshot, and PDF.

```
38103/0/20  →  SpatialEntity(Parcel) 38103/20  →  XPLAN MatchFound (9 plans)
     ↓
existing POST /evidence (fixtureId only)  →  404 FixtureNotFound
     ↓
Analyze  →  409 NoEvidence
     ↓
Report  →  409 CaseNotAnalyzed
     ↓
PDF  →  not generated
```

This run's parcel SpatialEntity id (ephemeral Testcontainers DB): `91c6775a-6cd2-4cf0-9302-e630d58012f7`.

---

## Document type / layout detected

| | |
| --- | --- |
| File | Official PDF, 2 pages, ~248 KB, PDF 1.7, not encrypted |
| Producer | Microsoft Reporting Services PDF Rendering Extension 2022 (typical land-registry extract rendering) |
| Language | Hebrew |
| Office | לשכת רישום מקרקעין באר שבע |
| Register flavour | Condominium / `בית משותף` extract (פנקס הבתים המשותפים style sections) |
| Production parser input | **Not this file.** `MockTabuParser` accepts only the Phase 1 mock **JSON** shape |

The existing ingest path is `IngestFixtureEvidence`: `POST /api/v1/property-cases/{id}/evidence` with `{ "fixtureId": "mock-tabu-ben-gurion-10" }`. There is no PDF upload. `EvidenceContentType.Pdf` exists on the enum and is unused by ingest/analysis.

User-uploaded Tabu PDFs are explicitly out of Phases 1–5 / before Phase 6 in `AGENTS.md`.

---

## Cadastral identity in the source document

Offline text extraction (not product code) shows the three labels **גוש / חלקה / תת חלקה** with values **38103 / 20 / 8** (RTL reading order in the extract is scrambled; all three numbers sit next to those labels).

`MockTabuParser` never produced a `ParcelRef`.

---

## Identity comparison against SOI

| | SOI validated parcel | Real Tabu (offline observation) | Product identity gate |
| --- | --- | --- | --- |
| Gush | 38103 | 38103 | **Not reached** |
| Gush suffix | 0 | not a Tabu field on this extract | — |
| Parcel | 20 | 20 | **Not reached** |
| SubParcel | not in `Parcels_ITM` | 8 | **Not reached** |

Gush/Parcel **would match** 38103/20 if a parser emitted them. The required gate (“stop and write no ownership facts on mismatch”) **does not exist** in `AnalyzePropertyCase` today. Analysis writes `ParcelIdentity` / ownership / encumbrance facts from whatever `MockTabuParser` returns, with **no** comparison to `ResolvedParcelSpatialEntityId`.

The mock fixture `6962/123/17` was **not** ingested (wrong parcel; would have violated the gate if one existed).

---

## Parser coverage matrix

Legend for missing results:

- **A** — not present in the source document (as far as extracted text shows)
- **B** — present visually / likely present, but text extraction failed or RTL pairing is unreliable
- **C** — extraction (offline) succeeded enough to see it; `MockTabuParser` failed / never ran on this document
- **D** — parser succeeded but domain mapping failed *(not reached)*
- **E** — domain mapping succeeded but analysis/report lost it *(not reached)*

`Parsed` / `Correct` refer to **`MockTabuParser` on this official PDF** (production-intended parser, as-is).

| Field | Present in real document | Parsed | Correct | Notes |
| --- | --- | --- | --- | --- |
| Gush | Yes (38103) | No | — | **C**. Offline labels. Parser requires JSON `property.block`. |
| Parcel | Yes (20) | No | — | **C**. Same. |
| SubParcel | Yes (8) | No | — | **C**. Unit key. **Do not** treat as apartment number. |
| Unit area | Likely yes (`שטח במ"ר` in the unit header; a unit-scale number appears in that block) | No | — | **B/C**. RTL; parcel-scale **927** also appears (matches SOI `LEGAL_AREA`, informational). Parser has no area field. |
| Floor | Yes (header `תיאור קומה`; a floor-word token appears) | No | — | **B/C**. Parser has no floor field. |
| Unit description | Yes (`תיאור דירה`, `דירה`) | No | — | **C**. Parser only has optional JSON `description` (mock uses `"apartment"`). |
| Ownership | Yes (`בעלויות`, `הבעלים`, ID-type fields present) | No | — | **C**. Names/IDs observed only locally; **not recorded here**. Parser requires JSON `ownership.registeredOwnerName`. |
| Ownership shares | Yes (`החלק בנכס` = **בשלמות**; common-property share **8/224** is a **different** field) | No | — | **C**. Parser only maps a single JSON fraction. **8/224 numerator coinciding with SubParcel 8 is not a rule.** |
| Mortgages | No `משכנתא` / `שעבוד` heading in extracted text | No | — | **A** (or **B** if a non-text table exists; other tables did extract). Parser only reads JSON `encumbrances.mortgages[].rank`. |
| Caution notes | Yes: `הערות` block and a registered remark typed **הערה בדבר העברה לזרים** | No | — | **C**. Parser only reads JSON `cautionNotes[].legalBasis` (mock uses `"126"`). |
| Restrictions | No `הגבלה` heading in extracted text | No | — | **A** or **B**. Domain has `EncumbranceKind.Restriction`; mock JSON has no such array. |
| Easements | Yes (`זיקות הנאה`, multiple instruments) | No | — | **C** now; would be **D** even with JSON because `EncumbranceKind` has **no Easement**. |
| Orders | No `צו` / `עיקול` heading in extracted text | No | — | **A** or **B**. Parser maps empty JSON `courtOrders` / `attachments` to **extract-scoped absence** facts — which must not be emitted from an unparsed PDF. |
| Other registered rights | Condominium file / bylaws (`תיק בית משותף`, `תקנון`); `רשויות` (municipality mentioned) | No | — | **C**. No domain types for bylaws or municipal notices. |

---

## Evidence created

| Custody | What | Count / result |
| --- | --- | --- |
| Shared | SOI parcel validation evidence on `SpatialEntity` 38103/20 | ≥ 1 |
| Shared | XPLAN plan evidence (live, 9 new) | 9 |
| Private | Tabu / land-registry evidence on the case | **0** |
| Private | Fixture mock Tabu | **not attached** |

---

## Facts created

| Scope | Result |
| --- | --- |
| Case-private Tabu facts | **0** (`ParcelIdentity`, `RegisteredOwnership`, `RegisteredEncumbrance`, … not written) |
| Shared parcel geometry / planning facts | from the cadastral + XPLAN collectors only |

---

## Findings / analysis

| Step | HTTP | Code |
| --- | --- | --- |
| `POST .../analysis` | 409 | `NoEvidence` |

No findings. Seller-match / mortgage / caution rules never ran.

---

## ReportSnapshot / PDF

| Step | Result |
| --- | --- |
| `POST .../reports` | 409 `CaseNotAnalyzed` |
| PDF | not generated |

---

## Source coverage (unchanged, truthful)

| Source | Coverage |
| --- | --- |
| SOI `Parcels_ITM` | Validated / collected |
| XPLAN | Collected (`MatchFound`, 9 plans, live) |
| MOCH | **NotCollected** (no live adapter; not translated to “no complex”) |
| Be'er Sheva permits | **NotCollected** (Tel Aviv collector not used; not translated to “no permits”) |
| Tabu | **Not ingested** (no production PDF path) |

---

## Private / shared custody

| Shared (parcel / plans) | Private (must never reuse) |
| --- | --- |
| SOI cadastral identity + geometry | Raw Tabu PDF — **never entered the database** |
| Eligible XPLAN knowledge | Tabu-derived ownership / encumbrance evidence — **none** |
| | Case findings / ReportSnapshot / PDF — **none** |

Had ingest succeeded, XOR custody already keeps user Tabu `PropertyCaseId`-scoped and hash lookup ignores private rows. That code was not exercised by this PDF.

---

## Gaps (observation only — not fixed)

1. **No user-upload / PDF ingest.** Only `fixtureId` → embedded mock JSON.
2. **`MockTabuParser` is a mock JSON decoder**, not an official נסח parser. Real PDF bytes and extracted text both throw `ParseFailed`.
3. **Analysis treats every case-private evidence row as Tabu JSON.** Shared GIS evidence is correctly *not* in that list; an unparsed PDF would still be fatal if it were attached as JSON.
4. **No identity gate** against the validated `SpatialEntity(Parcel)` before writing ownership/encumbrance facts.
5. **RTL / SSRS layout** makes naive extraction label-value pairing unsafe (Gush/Parcel/SubParcel numbers are present; pairing must be layout-aware).
6. **Domain holes:** easements, foreigner-transfer remarks, condominium bylaws, unit area, floor, common-property share vs ownership entirety.
7. **Intake has no apartment/unit field.** Must not back-fill SubParcel from דירה.
8. **Extract-scoped absence** (`EncumbranceAbsenceInExtract` for empty attachments/courtOrders) must not be inferred from a document that was never parsed.

---

## Recommended fixes (dependency order — do not implement in this run)

1. Private official-PDF ingest (`EvidenceContentType.Pdf`, case-scoped, no fixture catalog, never hash-promoted to shared).
2. Stop assuming all case evidence is mock Tabu JSON; branch on content type / source kind.
3. Identity gate: parsed Gush+Parcel must equal the cadastral-validated parcel (`38103` / `20` here) **before** any ownership/encumbrance facts. Mismatch → stop.
4. Layout-aware extraction for Survey/Land Registry SSRS נסח PDFs (Hebrew RTL).
5. Real Tabu parser producing `ParsedLandRegistry` (or a successor) from that extract — still no apartment→sub-parcel inference.
6. Extend mapping: easements, registered remarks (including הערה בדבר העברה לזרים), unit area/floor/description, בשלמות vs רכוש משותף fraction.
7. Only after 1–6: analysis, ReportSnapshot, PDF on real facts. Keep MOCH/permits **NotCollected** wording.

---

## Tests

| Suite | Result |
| --- | --- |
| Unit | **88 passed** / 0 failed |
| Integration (flag off; includes 2 no-op gated tests) | **58 passed** / 0 failed |
| Gated `RUN_REAL_TABU=1` `BeerShevaRealTabuObservationTests` | **2 passed** (parser reject + ingest/analyze/report stop) |

---

## What this run does not claim

- That the address was registry-verified (address → parcel still manual / previous slice).
- That 927 m² is a legal area.
- That there are no mortgages or no permits — only that they were **not parsed** / **NotCollected**.
- That apartment 8 **is** sub-parcel 8 as a product rule.
