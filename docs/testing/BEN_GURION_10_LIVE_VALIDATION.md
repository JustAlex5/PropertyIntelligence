# Ben Gurion 10 — live end-to-end validation

**Date:** 2026-09-19  
**CaseId:** `55b726cc-b5f2-4268-80ee-de17d92d310e`  
**Address:** שדרות בן גוריון 10, תל אביב-יפו  
**Not:** Phase 6. No production-logic changes were made for this run.

The purpose of this run is to record what the product can **actually** establish today. Incomplete truthful output is the result.

Artifacts:

- [testdata/live-validation/ben-gurion-10-live-result.json](../../testdata/live-validation/ben-gurion-10-live-result.json)
- PDF was **not** produced (see Report)

---

## Environment

| Setting | This run | Committed `appsettings.json` default |
| --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | Development | |
| `Authentication:Mode` | Test (`X-Test-User`) | Development also uses Test |
| Database | Docker PostGIS `propertyintelligence_live` (fresh) | `propertyintelligence` |
| `Collectors:PlanningSource` | **LiveXplan** | Fixture |
| `Collectors:PermitSource` | **LiveTelAvivIView2** | Fixture |
| `Collectors:UrbanRenewalSource` | **LiveMoch** | Fixture |
| `Collectors:PersistLiveGovernmentPayloads` | **true** (process env only; not committed) | **false** |
| `KnowledgeFreshness` MaxAgeHours | unset | unset |

`PersistLiveGovernmentPayloads=true` was set **only for this developer process** so the already-implemented `LiveXplanPlanningCollector` and `LiveTelAvivPermitCollector` would register. Production/default remains gated. No code gate was removed.

Default committed config would have used **fixture GIS** (forbidden for this validation) or returned 409 if live source names were set without persist.

---

## Address resolution

**Attempted.** Application returned HTTP 200 Unique.

| Field | Value | Live? |
| --- | --- | --- |
| Resolver | `FixtureAddressResolver` | No |
| Candidate | גוש **6962** חלקה **123** | **No — hardcoded** |
| Locator | `fixture:govmap-searchAndLocate` | Fixture |
| `rawProviderRef` | `mock-unique` | Fixture |
| `propertyId` | null | — |
| `parcelSpatialEntityId` | `b31dd9b1-915d-47f3-9118-5e4b4312f942` | Created from fixture key |
| `subParcelSpatialEntityId` | null | No Tabu |
| Case `parcel` on GET | still null | Case parcel row is filled from Tabu analysis, not address resolve |

**STOP for cadastral truth:** these identifiers are the historical demo values. Live GovMap `searchAndLocate` is not implemented. Survey of Israel parcel shapefile is not loaded. **Do not treat 6962 / 123 / 17 as the real cadastral identity of this address.** Sub-parcel 17 never appeared (it only comes from the mock Tabu fixture, which was not ingested).

Subsequent GIS queries used `FixtureParcelGeometryProvider` (`testdata/cadastre/mock-parcel-6962-123.json`, disclaimer `NotLegalCadastralReconstruction`).

---

## External sources

### Planning — XPLAN layer 1

| | |
| --- | --- |
| Attempted? | Yes |
| Gate | Passed (`LiveXplan` + persist true) |
| Freshness before | **Missing** / `NoObservation` (evaluated twice: check then lock re-check) |
| External call? | **Yes** — `POST https://ags.iplan.gov.il/arcgisiplan/rest/services/PlanningPublic/Xplan/MapServer/1/query` **200** in ~19753 ms |
| Acquisition | `ExternalQuery` |
| Result | `MatchFound` |
| Observation | `8a0ff0f8-793b-4cfc-ad51-50be1ce77ef9` at 2026-09-19T08:16:04Z |
| Single-flight | `collection_flight_results` Success for CollectionKey of this parcel + XplanLayer1 |
| Evidence | 10 new XPLAN JSON evidence rows + 1 fixture geometry evidence |
| Facts | 10× PlanIdentity + 10× PlanStatus + 1× ParcelGeometry |
| Relations | 10× Intersects (parcel → plan) |

Plans returned (spatial Intersects against **fixture** polygon only):

| mp_id (as stored) | Plan number | Name (short) | station_desc | mappedStatus |
| --- | --- | --- | --- | --- |
| 5000289209.0 | 507-0177683 | מסגרות חינוכיות לגיל הרך תא/ 4053 | אישור | Approved |
| 5000337483.0 | 507-0271700 | שטחים למבנים ומוסדות ציבור | אישור | Approved |
| 5000676979.0 | 507-0501155 | תא/מק/4658 משלימה למתע"ן | אישור | Approved |
| 5000877885.0 | 507-0535294 | תא/4241 שירותים ציבוריים ומבנים זמניים | אישור | Approved |
| 5000905181.0 | 507-0584706 | תא/4715 בייארות שימור בתי באר | אישור | Approved |
| 5000940053.0 | 507-0646547 | תא/מק/4800 חניה דו-גלגלית | אישור | Approved |
| 5005159534.0 | 507-1007715 | מדיניות פיתוח בסביבת מתען | מסמך מדיניות | Unknown |
| 5005246532.0 | 507-1123876 | תא/5500 עדכון תכנית המתאר | הכרעה בהתנגדויות / אישור | Unknown |
| 5005421374.0 | 507-1401363 | תא/מק/6060 מיסוד הקלות | בבדיקה תכנונית | PlanningReview |
| 99005182356.0 | תמא/ 60 | משלימה לקווי מטרו | אישור | Approved |

These are **real XPLAN features**. They are **not** proven to apply to שדרות בן גוריון 10, because the query geometry was the demo parcel.

A later collect on the same key, with **no MaxAgeHours**, would be **MissingPolicy → ExternalQuery** (fail-closed reuse). This run did not issue a second live XPLAN call.

### MOCH / urban renewal

| | |
| --- | --- |
| Attempted? | Yes (`POST .../collections/urban-renewal`) |
| Gate | **409** `LivePayloadPersistenceDisabled` |
| Message | Live MOCH urban-renewal persistence is disabled pending legal review. Use fixtures. |
| External call? | **No** |
| State | **NotCollected** |

Exact gate: `CollectUrbanRenewalKnowledge` rejects `UrbanRenewalSource=LiveMoch` before any provider. There is no live MOCH HTTP collector in DI (only fixture / empty). Fixtures were **not** used.

### Tel Aviv municipal permits — IView2 layer 772

| | |
| --- | --- |
| Attempted? | Yes |
| Gate | Passed (`LiveTelAvivIView2` + persist true) |
| Freshness before | **Missing** / `NoObservation` (check + re-check) |
| External call? | **Yes** — `POST https://gisn.tel-aviv.gov.il/arcgis/rest/services/IView2/MapServer/772/query` **200** in ~534 ms |
| Acquisition | `ExternalQuery` |
| Result | **CollectedNoMatch** (0 applications, 0 issued permits, 0 evidence) |
| Observation | `a3eaa30a-08b4-4346-811f-a499a64438d2` |
| Meaning | Successful live query against the **fixture** polygon found no intersecting layer-772 features. This is **not** “there is no permit on Ben Gurion 10”. |

### Tabu / land registry

**NotCollected.** No Ministry of Justice automation. Mock Tabu fixture was not ingested.

### Single-flight

No extra concurrency was created. Confirmed from:

1. Freshness log lines twice per live collect (pre-lock check and post-lock re-check).
2. `collection_flight_results` rows written for both XPLAN and TLV CollectionKeys.

There is no dedicated “acquired advisory lock” log line.

---

## Intelligence result

What the application can truthfully say **after this run**:

- A case exists for the **address string** שדרות בן גוריון 10, תל אביב-יפו.
- Live XPLAN is reachable and persisted 10 intersecting plans for **whatever polygon the fixture cadastre supplied**.
- Live Tel Aviv layer 772 is reachable; that fixture polygon had **no** intersecting permit features in this query.
- Shared observations and CollectionKeys were written; the freshness/single-flight path ran.

What it **cannot** say about the real building:

- The גוש/חלקה/תת-חלקה of this address.
- That any listed plan applies to this unit (or even this parcel).
- Ownership, shares, mortgages, caution notes, or Tabu extract contents.
- Urban-renewal declaration / Pinui-Binui complex membership.
- Permit applications or issued permits **for this address**.
- Seller identity match, signatures, or transaction validity.

---

## Intelligence it cannot currently establish

| Topic | Status |
| --- | --- |
| Ownership | NotCollected (Tabu) |
| Mortgages | NotCollected |
| Caution notes | NotCollected |
| Tabu extract | NotCollected |
| Owner signatures | Out of scope / not collected |
| Permit timing / “there is no permit” | Not established (and CollectedNoMatch is scoped to fixture geometry) |
| Live address geocode | Implementation missing (`FixtureAddressResolver`) |
| Live parcel polygon | Implementation missing (`FixtureParcelGeometryProvider`) |
| Sub-parcel | GovMap/SOI do not provide it; Tabu not collected |
| Declared urban-renewal complex | Legal/config gate; no live adapter |
| Statutory plan applicability | Product explicitly does not conclude this from Intersects |

---

## Findings

**None.** `GET .../findings` → `[]`.

`POST .../analysis` returned **409 `NoEvidence`**: analysis requires at least one **case-private** evidence item and currently parses every such item as a land-registry extract. Shared XPLAN facts are not sufficient to enter `FindingRuleSet`.

Therefore Phase 1 rules (seller match, mortgage, caution) and Phase 2/3 GIS finding rules (intersecting plan, permit overlap, etc.) did **not** run.

---

## Report

| Artifact | Result |
| --- | --- |
| ReportSnapshot | **Not created** — 409 `CaseNotAnalyzed` |
| ReportId | null |
| ReportSchemaVersion | n/a (builder would use 1.2 if urban+planning runs existed after analysis) |
| FindingRuleSetVersion | 1.2 (code constant; not stamped on a snapshot) |
| PDF | **Not created** — no snapshot |
| ReportPdfId | null |
| `testdata/live-validation/ben-gurion-10-live.pdf` | **not written** (no authoritative PDF to copy; no demo PDF invented) |

NotALegalOpinion / limitations text never reached a snapshot.

---

## Problems discovered

1. **Silent fixture cadastral identity.** Unique resolution of this real address always yields 6962/123 from a hardcoded matcher. A user (or this API) can treat that as the property. Locator even looks vaguely GovMap-shaped (`fixture:govmap-searchAndLocate`).
2. **Case GET `parcel` stays null** after address-only resolve; cadastral numbers are easy to miss in the case DTO.
3. **`mp_id` stored with `.0`** (e.g. `5000289209.0`) — JSON number coerced to string via float formatting.
4. **Station mapping gaps:** `מסמך מדיניות` and `הכרעה בהתנגדויות / אישור` → `Unknown`.
5. **XPLAN Intersects over-inclusion:** תמא/60 (metro metropolitan plan) and city-wide public-facility plans appear for a tiny envelope. Product copy already says overlap ≠ applicability, but analysis never ran to emit `XplanCoverageLimitation`.
6. **Analysis cannot run on GIS-only cases.** Shared knowledge is collected but unused for findings until a Tabu-like private JSON exists.
7. **Report/PDF pipeline is unreachable** without that private extract.
8. **Permit CollectedNoMatch is easy to over-read** as “no permit on the property.”
9. **Live MOCH is a dead config switch** (409 + no HTTP adapter). Setting Fixture would have faked complexes — correctly refused here.
10. **Default persist gate vs this run:** committed config cannot persist live XPLAN/TLV; this validation enabled persist only in process env.

---

## Product gaps exposed by this run

### Data-source gap

- No live GovMap address→parcel.
- No live SOI/GovMap parcel polygon.
- No Tabu purchase/ingest of a real extract.
- No national permit API; municipal GIS only, and only Tel Aviv layer 772.
- MOCH declared-complex GIS/CSV not wired as a live collector.

### Implementation gap

- `IAddressResolver` / `IParcelGeometryProvider` are fixture-only.
- Analysis assumes all case-private evidence is mock/real Tabu JSON.
- Report requires Analyzed status.
- `mp_id` stringification; incomplete `station_desc` map.
- No log line for advisory-lock acquire (coordination exists in DB).

### Configuration / legal gate

- `PersistLiveGovernmentPayloads` default false.
- `CollectUrbanRenewalKnowledge` hard-409 on `LiveMoch`.
- Production MaxAgeHours still unapproved → MissingPolicy (fail-closed, would re-query).

### Presentation / UX gap

- Resolved fixture cadastral not labelled “not live” in API JSON.
- Case `parcel` null after resolve.
- Without a snapshot, the professional PDF never states Tabu NotCollected / GIS geometry disclaimer for this investigation.

---

## Stop

No fixes implemented. Phase 6 not started.
