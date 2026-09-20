# Be'er Sheva real property — first customer report / PDF

**Date:** 2026-09-20  
**Not Phase 6.** Production report/PDF code was **not** changed. This is an observation of the existing pipeline with real SOI + live XPLAN + official Tabu PDF.

Address (intake): **רחבת רד"ק 16, באר שבע** (apartment number was **not** on the case intake)

Independently validated cadastral parcel (SOI `Parcels_ITM`): **38103 / 0 / 20**

Official Tabu registered unit: **38103 / 20 / 8** (SubParcel from Tabu labels only)

Apartment number 8 and SubParcel 8 **happen to match** on this property. They remain independent concepts. The product must not treat them as the same field.

Structural artifact (no private Tabu text, no owner identity): [testdata/live-validation/beer-sheva-real-property-report-e2e.json](../../testdata/live-validation/beer-sheva-real-property-report-e2e.json)

Private generated files stay under gitignored `data/` and are **not** committed.

---

## Git / privacy

| Check | Result |
| --- | --- |
| Input path | `data/נסח.pdf` |
| `.gitignore` | `data/` (line 24) matches input, snapshot, PDF, and local preview renders |
| `git check-ignore -v` | ignored |
| `git ls-files` | not tracked |
| staged | no |
| copied to `testdata/` | **no** (only structural JSON) |
| sent to an external AI/LLM API | **no** (local PdfPig / QuestPDF / SOI WFS / XPLAN only) |
| owner names / IDs / extract numbers / raw Tabu text in this doc | **none** |
| generated ReportSnapshot / PDF committed | **no** |

The private PDF and snapshot contain a registered-owner display name. They must stay local.

---

## Pipeline run (as-is)

Gated: `RUN_REAL_TABU=1`. Host: Testcontainers PostGIS. Cadastre `LiveSoiWfs`. Planning `LiveXplan`. `PersistLiveGovernmentPayloads=true`. Urban-renewal and permit **endpoints were not called** (sources remain NotCollected).

```
SOI cadastral validation 38103/0/20
  → live XPLAN collection
  → POST /land-registry-extracts  (private data/נסח.pdf)
  → Analysis
  → ReportSnapshot
  → PDF
```

| Stage | HTTP / result |
| --- | --- |
| SOI validation | **200** `Validated` — natural key `38103/20` |
| XPLAN | **200** `MatchFound` — 9 intersecting plans |
| Tabu ingestion | **201** `OfficialTabuPdfParser` — identity MATCH `38103/20/8` |
| Analysis | **200** |
| ReportSnapshot | **201** schema **1.1** |
| PDF | **200** generate + **200** download — 167 188 bytes |

**Highest successful stage: PDF.**

Local private path:

`data/reports/beer-sheva-radak-16-unit-8-first-customer.pdf`

Companion private snapshot:

`data/reports/beer-sheva-radak-16-unit-8-snapshot.json`

---

## Data propagation

Parser → Facts → Analysis → ReportSnapshot → PDF.

| Field | Fact | Analysis | Snapshot | PDF | Result |
| --- | --- | --- | --- | --- | --- |
| Cadastral Gush `38103` | `ParcelIdentity` | used (identity already gated) | `propertyIdentification.parcel.block` | cadastral table גוש | **Preserved** |
| Parcel `20` | `ParcelIdentity` | used | `parcel.parcel` | חלקה 20 | **Preserved** |
| SubParcel `8` | `ParcelIdentity` (Tabu only; not inferred from apartment) | not used by seller-match / plan rules | `parcel.subParcel` | תת-חלקה 8 | **Preserved** |
| Unit area `79` | `RegisteredUnitCharacteristics.areaSquareMeters` | not consumed by current rules | **absent** | **absent** | **LostInReportSnapshot** |
| Floor | `RegisteredUnitCharacteristics.floorDescription` present | not consumed | **absent** | **absent** | **LostInReportSnapshot** |
| Unit description | `RegisteredUnitCharacteristics` + `PropertyDescription` (`דירה`) | not consumed | `description.text` = `דירה` | תיאור: דירה | **Preserved** (as description only) |
| Common-property share `8/224` | `RegisteredUnitCharacteristics.commonPropertyShare` | not consumed | **absent** | **absent** | **LostInReportSnapshot** |
| Ownership share `1/1` | `RegisteredOwnership.share` | seller-match uses owner name, not share | `ownership.registered.share` | shown next to registered-owner line | **Preserved** |
| Apartment number | not a Fact; not on intake | — | — | — | **IntentionallyNotPresented** |

`RegisteredUnitCharacteristics` exists as a case-private Fact and is dropped by `ReportSnapshotBuilder` (schema has no unit-characteristics section). Analysis does not lose those values; it simply does not emit Findings from them.

Owner display name is present on the private Fact, snapshot, and PDF. It is **not** copied here.

The registered-owner PDF line concatenates extra land-registry tokens onto the name and share. That is **Distorted** presentation of the ownership Fact (parser/mapping noise reaching the customer line), not a second share field.

---

## Source coverage

| Source | Actual state in this run | How the report presents it |
| --- | --- | --- |
| SOI cadastre | Collected / Validated | Cadastral table + evidence row (`Survey of Israel Parcels_ITM`) |
| XPLAN | Collected / `MatchFound` (9) | Planning section present. Executive line: `תכנון: Present` (section presence, **not** the collection state name) |
| Official Tabu PDF | Collected / Validated (identity MATCH) | Identification, ownership, description, land-registry evidence row |
| MOCH declared complexes | **NotCollected** (endpoint not called; no `CollectionRun`) | Schema 1.1 **omits** `urbanRenewalAndPermits`. No NotCollected line |
| Be'er Sheva / municipal permits | **NotCollected** (endpoint not called; Tel Aviv collector would be the wrong city anyway) | Same omission. PDF does **not** say “no permits were found” |

Tabu section coverage from ingest (unchanged parser):

| Section | Parser | Fact |
| --- | --- | --- |
| Cadastral identity | Parsed | `ParcelIdentity` |
| Unit | Parsed | `RegisteredUnitCharacteristics` (+ `PropertyDescription`) |
| Ownership | Parsed | `RegisteredOwnership` |
| Mortgages | **NotParsed** | no absence Fact |
| Restrictions | **NotParsed** | no absence Fact |
| Orders | **NotParsed** | no absence Fact |
| Easements | **Unsupported** | not mapped |
| Remarks | **Unsupported** | not mapped |

`EncumbranceAbsenceInExtract` count: **0**. Snapshot `encumbrances.items` = `[]` and `absentInThisExtract` = `[]`.

---

## Semantic safety

| Concept | Distinct from absence in Facts? | Snapshot | PDF |
| --- | --- | --- | --- |
| NotParsed (mortgages / restrictions / orders) | Yes — no absence Facts | empty `items` + empty `absentInThisExtract` (no “none found” string) | heading **שעבודים ורישומים** with **no body**, then planning. A buyer can read this as “no encumbrances” |
| Unsupported (easements / remarks) | Yes | not represented | not represented |
| NotCollected (MOCH / permits) | Yes — no Phase 3 collection run, so no `CollectedNoMatch` wording | section omitted (schema 1.1) | no permits / urban-renewal section; executive coverage lists only planning `Present` |

No English phrases `no mortgage` / `no restrictions` / `no easements` / `clean property` / `no issues found` / `There is no permit` were found in the snapshot or PDF bytes.

**Critical semantic issue (do not fix in this task):** empty encumbrance heading plus silent omission of NotCollected sources. The JSON does not claim absence; the customer PDF can still be read as a clean/complete check.

---

## Findings

Analysis produced **12** Findings. Private identity parameters are omitted.

| Type | Count | Severity | Supporting Fact types | Source | Wording vs evidence |
| --- | --- | --- | --- | --- | --- |
| `IntersectingPlanFound` | 9 | Info | `PlanIdentity`, `PlanStatus` | Planning Administration XPLAN layer 1 | Supported as **ST_Intersects** only. Explanation code `PlanSpatiallyIntersectsParcel` includes `statutoryApplicability=notInferredFromGeometry`. Does **not** prove the plan legally applies to the unit |
| `SellerDoesNotMatchRegisteredOwner` | 1 | ReviewRequired | `RegisteredOwnership` | Israel Ministry of Justice land registry extract | Technically supported: intake seller was the **test placeholder** `Report E2E Seller`, not a real seller name. Not a market conclusion about this apartment |
| `XplanCoverageLimitedToOnlinePlans` | 1 | Info | `PlanIdentity` | XPLAN | Supported coverage limitation (online plans from about 2011) |
| `UrbanRenewalPermitCoverageLimitation` | 1 | Info | **none** | **none** | Rule fired because **some** `CollectionRun` exists (Planning). Explanation still talks about MOCH Pinui-Binui and **Tel Aviv** IView2. Those sources were **NotCollected**. Finding is **not** copied into the snapshot/PDF |

`ActivePlanningProcedureFound` did **not** fire. Plan stations included `אישור`, `עריכת תכנית תמ"א`, and `אחר` — none of those strings are on the active-procedure watch list.

Review section in the snapshot/PDF contains only `SellerDoesNotMatchRegisteredOwner`. Info Findings are not listed as “items requiring professional review”.

---

## XPLAN presentation

Nine XPLAN layer-1 records spatially intersect parcel `38103/20`. Snapshot and PDF list all of them with `spatialRelationship=intersects` and `statutoryApplicability=notInferredFromGeometry`. An English/Hebrew disclaimer states that overlap is not statutory applicability.

Plans that reached the customer report (public XPLAN names/numbers only):

| Plan number | Name (XPLAN) | Station | Overstatement risk |
| --- | --- | --- | --- |
| 605-0182014 | ביתני מכירה של מפעל הפיס בבאר שבע | אישור | Lottery kiosks; geometric overlap ≠ this apartment is a kiosk site |
| 605-0365288 | תוכנית מתאר מקומית לשטחים למבנים ומוסדות ציבור ולשטחים פתוחים | אישור | Parcel-scale public-building/open-space plan |
| תמא/ 15/ ג | שדה תעופה משלים בנבטים | עריכת תכנית תמ"א | National airport TAMA; intersecting a Be'er Sheva residential parcel does **not** mean the unit is in the airport plan |
| 605-0145763 | תכנית מתאר מקומית באר שבע 2030 | אישור | City-wide master plan |
| 101-0959734 | בדיקת בלוק העדפות 2-הצגת מפת רקע ושם גיליון 16.1.22 | אחר | Looks like a GIS diagnostic / map-sheet test, not a statutory plan a buyer should treat as “their plan” |
| 605-1160969 | מבנים ומוסדות ציבור באר שבע | אישור | Public buildings plan |
| 605-1059401 | תכנית התחדשות מגרשית באר שבע | אישור | Name says lot-scale urban renewal. That is **not** MOCH participation and not unit-level rights |
| 605-1450758 | תכנית לאחידות וגמישות תכנונית, באר שבע | אישור | City-wide flexibility plan |
| 605-1543776 | הגדלת שטחים ושינוי הוראות בינוי לסגירה חלקית של מרפסות גג | אישור | Roof-balcony enclosure plan; intersection ≠ this unit’s balcony is authorized |

ST_Intersects(Parcel, Plan) is the only relation stored. The PDF repeats `statutoryApplicability=notInferredFromGeometry` on every line, plus raw Evidence GUIDs. A normal buyer still sees a long list of “plans for this property”, including an airport TAMA and a GIS test title.

---

## ReportSnapshot

Schema **1.1** (planning collection exists; no Phase 3 collection run ⇒ not 1.2). Rule set **1.2**. Disclaimer `NotALegalOpinion`.

Sections: `propertyIdentification`, `ownership`, `encumbrances`, `planning`, `itemsRequiringReview`, `sourcesAndEvidence`.

| Represented | Not represented |
| --- | --- |
| Intake address (city/street/house, no apartment) | `RegisteredUnitCharacteristics` (area, floor, common share) |
| ParcelIdentity including SubParcel 8 | Apartment number |
| PropertyDescription `דירה` | Tabu NotParsed / Unsupported section states |
| RegisteredOwnership share 1/1 + owner display name (private) | MOCH / permits NotCollected |
| Seller placeholder + seller-mismatch finding | `UrbanRenewalPermitCoverageLimitation` |
| 9 intersecting plans + XPLAN coverage/applicability notes | Info Findings as a customer-readable list (except via plan lines) |
| 11 evidence rows (1 Tabu, 1 SOI, 9 XPLAN) | Provenance in plain language |

Private/shared boundary: Tabu Facts remain case-private. Planning Facts/evidence are shared XPLAN knowledge. Snapshot `sourcesAndEvidence` mixes both; that is expected. The PDF does not label custody.

---

## PDF observations

5 A4 pages. QuestPDF, `he-IL`, `ContentFromRightToLeft`, Noto Sans Hebrew + Noto Sans. System cover “Property Intelligence” (no organization branding/logo in this run).

**What works**

- Hebrew title **דוח בדיקת נכס מקצועי** is readable and right-aligned.
- Cadastral table: גוש 38103, חלקה 20, תת-חלקה 8.
- Address רחבת רד"ק 16, באר שבע.
- Disclaimer box is present (`NotALegalOpinion`; not a legal opinion / appraisal / purchase recommendation).
- Planning disclaimer that spatial overlap is not statutory applicability is present (English, grey notes).

**Layout / RTL / typography**

- Mixed Hebrew+English lines reverse or pick up a leading period (`.items require professional review 1`, `.not listed here`, `.invalid, and it is not…`).
- Executive status is bilingual but code-heavy (`SellerDoesNotMatchRegisteredOwner`, camelCase section ids).
- Long WFS/XPLAN URLs and SHA-256 hashes wrap across table cells; `Planning Administration` splits as `PlanningAdministr` / `ration`.
- Evidence GUIDs appear in the cadastral table, under the owner line, and after every plan.
- Page 3–4 are almost entirely the evidence table. Page 5 is a nearly empty disclaimer page.
- Footer `עמוד` + page numbers sits on the physical left; branding on the right.

**Missing for a buyer**

- Apartment / unit number.
- Registered area 79 m², floor, common-property share 8/224.
- Explicit “this Tabu section was not parsed / not supported”.
- Explicit “MOCH not collected”, “municipal permits not collected”.
- Hebrew explanation of Findings.

**Confusing / excessive**

- Empty **שעבודים ורישומים** heading.
- Nine unranked XPLAN titles, including airport TAMA and a GIS diagnostic name.
- Finding **codes** instead of sentences.
- Schema version, report/case UUIDs in the header of every page.

Branding is the default system name only. That is expected without an organization revision; it is not a Phase 6 issue.

---

## Customer review (apartment buyer)

Pretend this PDF was sent to a normal buyer. No buy/don’t-buy, score, or price language appears (good).

1. **What property/unit was checked?** Street + house + city + Gush/Parcel/SubParcel. **Not** “דירה 8”. A buyer can confuse תת-חלקה 8 with the apartment number.
2. **What was verified from the official Tabu?** Cadastral identity match is not explained in words. The buyer sees registry-looking owner text, share 1/1, and תיאור דירה. They are not told the PDF was identity-gated against SOI 38103/20.
3. **What is registered for the unit?** Incomplete: missing area, floor, common share. Description is only `דירה`.
4. **What planning information was found?** A list of nine intersecting XPLAN records. The disclaimer is easy to skip; names like התחדשות מגרשית and שדה תעופה משלים בנבטים invite over-reading.
5. **What could NOT be verified?** Not stated. Mortgages/restrictions/orders/easements/remarks are invisible rather than “not parsed / unsupported”.
6. **Which sources were not collected?** MOCH and permits do not appear at all, so “not collected” is indistinguishable from “not relevant”.
7. **What requires professional/legal review?** Only the placeholder seller-name mismatch, shown as an English enum.
8. **What do the important Findings mean?** A buyer cannot tell. Info Findings are not listed. Plan lines are technical.

---

## Problems (classified, not fixed)

| Id | Class | Issue |
| --- | --- | --- |
| A1 | A — Fact → Report mapping | `RegisteredUnitCharacteristics` (area 79, floor, common share 8/224) never enters the snapshot |
| A2 | A | Tabu NotParsed/Unsupported sections have no snapshot fields |
| A3 | A | `UrbanRenewalPermitCoverageLimitation` Finding is dropped (Info, no Phase 3 section) |
| B1 | B — Finding logic | `UrbanRenewalPermitCoverageLimitationRule` fires whenever any collection run exists; explanation still cites MOCH / Tel Aviv GIS after those sources were NotCollected |
| B2 | B | `SellerDoesNotMatchRegisteredOwner` is correct for a placeholder seller and would dominate a real customer PDF if intake seller is dummy text |
| B3 | B | Nine equal `IntersectingPlanFound` Findings; no ranking, including TAMA/GIS-diagnostic titles (logic matches ST_Intersects; product meaning over-reaches) |
| C1 | C — Source coverage semantics | **Critical:** empty encumbrances section can be read as “no mortgages/restrictions” |
| C2 | C | NotCollected MOCH/permits omitted; not shown as NotCollected; not (this run) translated to NoMatch |
| C3 | C | Executive coverage uses `Present` for planning rather than `MatchFound` / collected-at |
| D1 | D — Privacy/custody | Owner display name is in the customer PDF; evidence table is highly identifying of locators/hashes. Correctly case-private on disk; unsafe to email as-is without a redaction policy |
| D2 | D | Snapshot/PDF do not label Tabu rows as case-private vs XPLAN as shared |
| E1 | E — Report schema limitation | Schema 1.1 has no unit-characteristics object and no per-source NotCollected registry (Tabu subsections, MOCH, municipal permits) |
| F1 | F — Presentation/PDF only | Mixed RTL/LTR punctuation and wrapping |
| F2 | F | English Finding codes, GUIDs, SHA-256, raw ArcGIS/WFS URLs in the customer document |
| F3 | F | Long plan names wrap; Evidence GUID after every plan |
| F4 | F | Ownership line concatenates extra registry tokens with name + 1/1 |
| F5 | F | Almost-empty last page; evidence table occupies two pages |

---

## Recommended next changes (do not implement here)

Dependency order:

1. **Snapshot mapping for `RegisteredUnitCharacteristics`** — area, floor, description, common-property share as fields separate from ownership share and from ApartmentNumber/SubParcel.
2. **Explicit coverage registry in the snapshot** — every relevant source and Tabu subsection: Collected/Validated, MatchFound, NotParsed, Unsupported, NotCollected. Never omit NotCollected; never render empty encumbrance headings.
3. **Customer wording for NotParsed / Unsupported / NotCollected** — Hebrew sentences that are extract-scoped and source-scoped; keep the existing prohibition on “no mortgage / no permits / clean property”.
4. **Planning presentation** — keep ST_Intersects honesty; rank or group plans; do not let TAMA/GIS-diagnostic/urban-renewal **names** read as unit rights. Finding rules stay as-is until that copy exists.
5. **PDF typography** — mixed-script RTL, drop GUIDs/hashes from the buyer view (keep them in a professional/debug appendix), translate Finding codes.
6. **Intake seller** — do not use a dummy seller if seller-match is the only ReviewRequired item; that is a run configuration issue, not a new product mode.
7. Only after 1–5: municipal permits for Be'er Sheva, MOCH, transaction history, Discovery Report, Address → Parcel. **Not this slice. Not Phase 6.**

---

## Tests / runs

| Run | Result |
| --- | --- |
| `RUN_REAL_TABU=1` `BeerShevaRealPropertyReportE2ETests.Real_property_runs_existing_report_pipeline_to_pdf` | Passed (live SOI + live XPLAN + real PDF → snapshot + PDF on disk) |
| Privacy `git check-ignore` on `data/נסח.pdf` and generated report files | ignored via `data/` |
| Production ReportSnapshot / PDF code | **unchanged** |

Local visual inspection used PDFKit PNG renders under gitignored `data/reports/preview/`. Those PNGs contain the owner display name and must not be committed.

---

## Out of scope (stopped)

No report redesign. No Finding-rule changes. No transaction history, Discovery Report, Address → Parcel, MOCH live collection, Be'er Sheva permits, OSINT, Vertex, or Phase 6.

Wait for approval before any of the recommended mapping/wording work.
