# Real property resolution — Address → Parcel → Official geometry

Research for production-grade Israeli property resolution. **Not legal advice.** Uncertain reuse, caching, server-side token use, automated municipal GIS, or republication is marked **LEGAL REVIEW REQUIRED**.

No collector, schema change, or configuration change is authorized by this document.

Do **not** start Phase 6. Do **not** treat this as an implementation plan until the decisions at the end are approved.

Evidence-class labels:

| Label | Meaning |
| --- | --- |
| **DOCUMENTED** | Publisher describes this interface (CKAN, GovMap JS docs, ArcGIS REST directory, OGC GetCapabilities) |
| **OBSERVED** | Fetched/inspected 2026-09-19 |
| **INFERRED** | Reasonable engineering reading; not a publisher contract |
| **UNSUPPORTED / RESEARCH ONLY** | Exists in the wild; must not be a production dependency |

Preference order (same as [SOURCE_MAP.md](SOURCE_MAP.md)):

1. Official government structured APIs or downloads
2. Official GIS REST/WFS documented by the publishing agency
3. Documented token APIs (GovMap JavaScript)
4. Do not scrape HTML when a structured service exists
5. Third-party aggregators, Nominatim/OSM, and unpublished GovMap REST are out of scope

---

## 1. Current fixture-only behavior

**Implementation update (2026-09-19 cadastral-validation slice):** runtime no longer always registers fixtures. `Collectors:CadastreSource` and `Collectors:AddressResolutionSource` default to `Unavailable`. `FixtureAddressResolver` / `FixtureCadastralParcelProvider` are registered only when those settings are explicitly `Fixture`, and `CadastreSourceGuard` throws if Fixture is combined with Production or live GIS. See [REAL_CADASTRAL_PARCEL_VALIDATION.md](../testing/REAL_CADASTRAL_PARCEL_VALIDATION.md). The production hazard below remains for any environment that still opts into Fixture.

Previously committed runtime always registered:

- `IAddressResolver` → `FixtureAddressResolver`
- `IParcelGeometryProvider` → `FixtureParcelGeometryProvider`

Live GIS switches exist for XPLAN and Tel Aviv permits. Address → Gush/Parcel automation is still not implemented.

`FixtureAddressResolver` **DOCUMENTED** in code:

| Intake | Status | Result |
| --- | --- | --- |
| תל אביב-יפו / שדרות בן גוריון / 10 | Unique | גוש **6962** חלקה **123**, locator `fixture:govmap-searchAndLocate`, ref `mock-unique` |
| תל אביב-יפו / רחוב רב חלקות / 1 | Ambiguous | two fake parcels |
| anything else | NotFound | empty |

`FixtureParcelGeometryProvider` returns a **synthetic** EPSG:2039 square from `testdata/cadastre/mock-parcel-6962-123.json` only for 6962/123. Disclaimer code `NotLegalCadastralReconstruction`. The locator still says “Survey of Israel cadastral fixture.”

`ResolvePropertyCase` then get-or-creates `SpatialEntity` kind `Parcel` and binds the case. Collectors query XPLAN/MOCH/permits against that polygon. The 2026-09-19 live E2E therefore ran **real** XPLAN and Tel Aviv permit queries against a **fake** parcel. See [BEN_GURION_10_LIVE_VALIDATION.md](../testing/BEN_GURION_10_LIVE_VALIDATION.md).

Sub-parcel is correctly omitted from address resolution. `Property` is created only from Tabu `ParcelIdentity`. That part should stay.

`AddressResolutionStatus.Unavailable` already exists in Domain and is unused by the fixture resolver.

**Production hazard:** a real user address that happens to match the demo string is silently bound to a non-existent cadastral identity (see §14). Fixture locators look vaguely like GovMap.

---

## 2. Official sources investigated

### 2.1 Survey of Israel / GovMap (המרכז למיפוי ישראל)

| | |
| --- | --- |
| Role | National mapping and cadastral geoportal |
| Human map | https://www.govmap.gov.il |
| JS API docs | https://api.govmap.gov.il/docs/intro/javascript-functions **DOCUMENTED** |
| Script | `https://www.govmap.gov.il/govmap/api/govmap.api.js` **DOCUMENTED** |
| Auth | Registered-user **token**, bound to an **approved domain**. Functions without a visible map still require a valid token from that domain **DOCUMENTED** |
| Registration | Free GovMap account, then API permission for a domain (user guide: https://www.gov.il/BlobFolder/generalpage/govmap_guide/he/group1_govmap_user_guide.pdf) **DOCUMENTED** |
| Rate limits | Not published **DOCUMENTED** gap |
| SLA | Not published |

Documented functions relevant to resolution:

| Function | What it can do | Cadastre? | Geometry? |
| --- | --- | --- | --- |
| `govmap.search` / `getSearchResultData` | Autocomplete + detail | Maybe in the chosen hit | Unknown until a token-backed response is recorded |
| `govmap.geocode({keyword, type})` | Address → X/Y; ResultCode 1 unique / 2 partial unique / 3 many or none | No | Point only. Examples are ITM-style metres **INFERRED** EPSG:2039 |
| `govmap.searchAndLocate` | `addressToLotParcel` and `lotParcelToAddress` | **Yes** (גוש/חלקה). **No sub-parcel** | Locate/highlight; not a parcel polygon contract |
| `govmap.intersectFeatures` | Address or geometry vs a named layer; example uses `PARCEL_ALL` fields `GUSH_NUM`, `PARCEL` | Yes if `PARCEL_ALL` | Feature objects; confirm geometry in a token-backed response |
| `govmap.getLayerFeaturesByLocation` | WKT or address + radius ≤ 3000 m vs layers | Yes if layers include `PARCEL_ALL` | Yes **DOCUMENTED** standalone |
| `govmap.getLayerData` / `searchInLayer` | Point/radius or attribute query | Yes | Partial |

Cadastral layer aliases **DOCUMENTED** (GovMap appendix A): `PARCEL_ALL` (חלקות), `SUB_GUSH_ALL` (גושים). No official sub-parcel layer.

**Server-side fit:** the published contract is a **browser JavaScript** library. A .NET collector is not a browser origin.

**UNSUPPORTED / RESEARCH ONLY:** `https://www.govmap.gov.il/api/*` (autocomplete, `entitiesByPoint`, real-estate deals). Third-party wrappers document these. They are **not** the GovMap developer contract. Do not call them from production. Do not spoof `Origin`.

Human “מחשבון גוש/חלקה” on the map UI is the same product as `searchAndLocate`, not a separate API.

### 2.2 Survey of Israel open GeoServer (OGC)

| | |
| --- | --- |
| WFS | `https://open.govmap.gov.il/geoserver/opendata/wfs` **OBSERVED** 2026-09-19 |
| Provider | Survey of Israel; contact `govmap@mapi.gov.il` **OBSERVED** in GetCapabilities |
| Fees / AccessConstraints | `NONE` / `NONE` **OBSERVED** on the WFS capabilities document |
| Feature types | `opendata:PARCEL_ALL` (default CRS EPSG:**3857**), `opendata:Parcels_ITM` (EPSG:**2039**), `opendata:SUB_GUSH_ALL`, `opendata:SUB_GUSH_ALL_ITM`, plus drainage/municipality layers **OBSERVED** |
| Formats | GML, GeoJSON `application/json`, shapefile zip, CSV, KML **OBSERVED** |
| Count | `Parcels_ITM` **numberMatched = 1,097,502** **OBSERVED** (one-feature sample) |
| Address layer | **Not present** in this WFS feature-type list **OBSERVED** |
| Default maxFeatures | 1,000,000 **OBSERVED** — an unfiltered GetFeature can pull almost the national set |

`Parcels_ITM` attributes **OBSERVED** (sample + Ben Gurion lookup):

`PARCEL_ID`, `GUSH_NUM`, `GUSH_SUFFI`, `PARCEL`, `LEGAL_AREA`, `STATUS` / `STATUS_TEX`, `LOCALITY_I` / `LOCALITY_N`, `COUNTY_*`, `REGION_*`, `SYS_DATE`, `ID` (`{gush}--{parcel}`), `NOTE`, `SHAPE_AREA`, `SHAPE_LEN`, `the_geom`.

No street or house-number fields **OBSERVED**. This service is **parcel polygons + cadastral keys**, not an address geocoder.

`NOTE` **OBSERVED**: registered area is not a legal exhibit; legal area is at the Ministry of Justice registry offices.

GetCapabilities `AccessConstraints=NONE` is **not** a commercial-redistribution license. **LEGAL REVIEW REQUIRED** before treating WFS as permission to cache or republish in paid reports (see §3).

### 2.3 data.gov.il cadastral downloads (Survey of Israel)

| Dataset | CKAN id | Resource | Size **OBSERVED** | last_modified **OBSERVED** |
| --- | --- | --- | --- | --- |
| חלקות shape | `dff8a168-af6c-4e0f-bbe3-c4bd3646084c` | `parcel_all.zip` | **667,139,414** bytes | 2026-08-16 |
| cancel parcels | same package | `cancel_parcel.dbf.zip` | ~4.9 MB | 2026-08-16 |
| last parcels | same package | `last_parcel.zip` | ~128 KB | 2026-08-16 |
| מבנה החלקות | same package | field-structure zip | 18,220 bytes | 2026-08-16 |
| גושים shape | `1d2d0ec1-bcdb-41dd-a8bc-0d1189cbcf78` | `sub_gush_all.zip` | ~64.7 MB | 2026-08-16 |
| מפתחות גושים shape | `cf44567a-16aa-4f79-ac3c-527de2338b09` | `sheet_k.zip` | ~2.2 MB | 2026-08-25 |

CKAN extras: `Frequency=Month`, `Update=Manual`. `datastore_active=false` — no tabular query; GIS file only.

Package notes (binding operational limits, Hebrew, **DOCUMENTED**):

1. Use is the user’s responsibility.
2. Bankal data is **not** a legal instrument to reconstruct גוש/חלקה boundaries; field reconstruction is reserved to licensed surveyors (תקנות המדידות תשע״ו-2016).
3. Data changes over time; freshness is the user’s duty.

Related: do **not** use valuation-parcel layers (חלקות שומה) as cadastre.

CKAN API: `GET https://data.gov.il/api/3/action/package_show?id=dff8a168-af6c-4e0f-bbe3-c4bd3646084c` **DOCUMENTED**. No API key **OBSERVED**.

### 2.4 Population and Immigration Authority — settlements and streets

Official **name normalization**, not geocoding.

| | |
| --- | --- |
| Streets datastore | `resource_id=9ad3862c-8391-4b2f-84a4-2d4c68625f4b` **DOCUMENTED** CKAN |
| Query | `GET https://data.gov.il/api/3/action/datastore_search` **DOCUMENTED** |
| Fields | `סמל_ישוב`, `שם_ישוב`, `סמל_רחוב`, `שם_רחוב` **OBSERVED** |
| Coordinates | **None** |
| גוש/חלקה | **None** |
| License | portal default `other-open` **DOCUMENTED** on typical PIA datasets; confirm on the specific package at implementation |

**OBSERVED** 2026-09-19 for this research address: settlement code **5000**, `תל אביב - יפו`, street code **537**, official street name **שדרות בן גוריון** (one row).

### 2.5 Tel Aviv municipal GIS (fallback only — not national architecture)

| | |
| --- | --- |
| REST catalog | https://gisn.tel-aviv.gov.il/ArcGIS/rest/services **DOCUMENTED** |
| Production MapServer | `IView2` **DOCUMENTED** |
| Layer 527 | `כתובות` — address **points**, Query+Map+Data **OBSERVED** |
| Layer 524 | `חלקות` — parcel **polygons** **OBSERVED** |
| Layer 525 | `גושים` — blocks **OBSERVED** |
| SRID | wkid **2039** **OBSERVED** |
| Auth on these layers | None **OBSERVED** |
| `maxRecordCount` | 2000 **OBSERVED** |

Layer 527 fields **OBSERVED**: `t_rechov`, `ms_bayit`, `knisa`, `k_rechov`, `t_ktovet_melea`, `x`, `y`, **`ms_gush`**, **`ms_chelka`**, `lon`, `lat`. This is an address → point **and** municipal cadastral key in one row.

Human HTML “איתור גוש חלקה” (https://www5.tel-aviv.gov.il/TlvForms/Infrastructures/tlvIturGushHelka/Search.aspx) is **not** an API. **Do not scrape.**

Coverage: Tel Aviv-Yafo only. Other municipalities have their own GIS (Intertown and similar). Those are not a national resolver.

### 2.6 Israel Tax Authority / nadlan.gov.il

Human deal search can show גוש/חלקה. No documented national machine API for address → parcel was found in this research. Unpublished GovMap `/api/real-estate/*` is **UNSUPPORTED**. Not a cadastral authority.

### 2.7 Israel Post, CBS, OSM, Google

- Israel Post: zip / delivery, not cadastre. Programmatic mikud access is **LEGAL REVIEW REQUIRED** / often key-gated.
- CBS / PIA files: administrative codes, not polygons of parcels.
- Nominatim / Google Geocoding: **not official** cadastral sources. Do not use them to mint `SpatialEntity` Parcel keys.

### 2.8 Tabu / Ministry of Justice

Still no approved automatic extract purchase. Sub-parcel remains Tabu. Out of this slice.

---

## 3. Licensing / legal considerations

**Not legal advice.**

### data.gov.il default license (updated 2025-08-30)

https://data.gov.il/terms-of-use **DOCUMENTED**: worldwide, royalty-free, non-exclusive right to copy, distribute, make available, modify, create derived works, **including commercial use**, with:

- no misleading presentation / distortion
- no unlawful use
- no privacy harm (including by combining sources)
- no impression of access to identified personal data held by the State
- **attribution** of source (not required when using extracted facts that do not preserve original selection/arrangement)
- no implication of State endorsement
- official printed publications prevail on contradiction
- license does **not** cover privacy-law personal data, third-party IP, or site software

Attached dataset notes on cadastral shapefiles still forbid treating the layer as legal boundary reconstruction.

**LEGAL REVIEW REQUIRED:** local PostGIS copy of the national shapefile; drawing polygons in paid reports; combining parcel geometry with case-private owner names from Tabu; whether report `sourcesAndEvidence` attribution satisfies the license.

### GovMap website / JS API

Token terms are those accepted at registration (not fully extracted here; JS docs do not publish a commercial SaaS schedule).

Public map terms (historical copies and Waze discussions citing the site) restrict copying, publishing, and **commercial use** of map-server content without written Survey of Israel permission. Media embedding of the **map image** is a separate, credit-required concession.

A reachable JS function is not permission to run it from a headless backend, cache `PARCEL_ALL` features across customers, or print geometries in PDFs.

**LEGAL REVIEW REQUIRED:** server-side use of a domain-bound token; persisting searchAndLocate / geocode / PARCEL_ALL payloads; redistributing GovMap geometries.

### Open GeoServer WFS

GetCapabilities says Fees/AccessConstraints NONE. That is service metadata, not the data.gov.il license and not a waiver of GovMap website terms. Same cadastral content is also published as the data.gov.il shapefile under `other-open` plus Bankal notes.

**LEGAL REVIEW REQUIRED:** whether production should ingest **only** the CKAN zip (clearer license text) and treat WFS as an operational refresh/query channel for the same SOI cadastre.

### Tel Aviv municipal site

Municipal ToS (recorded in [SOURCE_MAP_PHASE_3.md](SOURCE_MAP_PHASE_3.md)): personal/fair use; **no copying to create a database**; **no automated collection / scraping / bots / crawlers**. Whether a Query against the published ArcGIS MapServer is “intended GIS use” remains unanswered by engineering.

This research issued **one** documented IView2/527 query and **one** IView2/524 query to validate Ben Gurion 10 (§14). That does **not** authorize a production collector.

**LEGAL REVIEW REQUIRED** before any automated TLV 527/524 use, including as a city fallback. Same persist gate pattern as layer 772 (`PersistLiveGovernmentPayloads`).

Do not infer permission merely because an endpoint returned HTTP 200.

---

## 4. Address-geocoding options

| Option | Official? | Machine access | Returns coordinates | Returns גוש/חלקה | National? | SaaS fit |
| --- | --- | --- | --- | --- | --- | --- |
| GovMap `geocode` | Yes (SOI) | Documented JS + token | Yes | No | Yes | Poor for headless .NET; **LEGAL REVIEW REQUIRED** |
| GovMap `search` + `getSearchResultData` | Yes | Same | Likely | Maybe | Yes | Same |
| GovMap `searchAndLocate` addressToLotParcel | Yes | Same | Locate, not a geocode contract | **Yes** | Yes | Same; best official **key** API |
| PIA streets CKAN | Yes | Documented CKAN, no key | No | No | Yes | Good for **normalization only** |
| SOI WFS / shapefile | Yes | OGC / zip | Parcel centroid **INFERRED** if computed locally; not an address | Keys on polygon | Yes | Geometry store, not a geocoder |
| TLV IView2/527 | Municipal | Documented ArcGIS Query | Yes (ITM + lon/lat) | Yes (`ms_gush`/`ms_chelka`) | **No** | City fallback only; **LEGAL REVIEW REQUIRED** |
| Unpublished GovMap REST autocomplete | SOI infra | **UNSUPPORTED** | Often EPSG:3857 in third-party notes | Via a second undocumented call | n/a | **Forbidden** |
| OSM / Google | No | Their ToS | Yes | No | n/a | Must not author cadastral identity |

**Conclusion:** there is no keyless official national “address in, ITM point out” HTTP API in the GovMap **documented** contract. Normalization (PIA) and geometry (SOI parcels) are available without a GovMap token. The missing national piece is a **licensed geocoder or searchAndLocate**.

---

## 5. Cadastral lookup options

| Approach | Input | Output | Method to record |
| --- | --- | --- | --- |
| A. GovMap `searchAndLocate` | Address string | Zero or more גוש/חלקה | `OfficialAttribute` |
| B. GovMap `intersectFeatures` / `getLayerFeaturesByLocation` on `PARCEL_ALL` | Address or point | Parcel features | `OfficialAttribute` or `SpatialPredicate` |
| C. Point `ST_Contains` / `ST_Intersects` against local `Parcels_ITM` | ITM point | Parcel row(s) | `SpatialPredicate` |
| D. Attribute query `GUSH_NUM`+`PARCEL` on local table or WFS CQL | Already-known keys | Polygon | Lookup, not resolution |
| E. TLV 527 attributes `ms_gush`/`ms_chelka` | Municipal address point | Keys | `OfficialAttribute` (municipality), city-scoped |
| F. TLV 524 polygon by keys | Keys | Municipal polygon | Do not prefer over SOI |

A and C can disagree (geocoder on a boundary, building spanning parcels, outdated address point). Product must surface disagreement, not pick silently.

Sub-parcel: none of A–F provide תת-חלקה.

`GUSH_SUFFI` exists on SOI parcels **OBSERVED**. Current `SpatialEntity.ParcelKey` is `{block}/{parcel}` only. Non-zero suffix is a real cadastral variant **INFERRED** from the field existing; Ben Gurion 10 had suffix `0`.

---

## 6. Parcel geometry options

| Source | SRID | Query by key | Query by point | Update | Notes |
| --- | --- | --- | --- | --- | --- |
| data.gov.il `parcel_all.zip` in PostGIS | Confirm `.prj`; typically **2039** **INFERRED** | Yes | Yes | Monthly file | Clearest open-license path |
| WFS `opendata:Parcels_ITM` | **2039** **OBSERVED** | Yes (`CQL_FILTER`) | Yes (`CONTAINS` / `DWITHIN`) | Live layer; `SYS_DATE` per feature | Operational; do not GetFeature the nation |
| WFS `opendata:PARCEL_ALL` | **3857** **OBSERVED** | Yes | Yes | Live | Avoid as primary; extra reprojection |
| GovMap `PARCEL_ALL` via JS | ITM examples | Token | Token | Live | **LEGAL REVIEW REQUIRED** |
| TLV IView2/524 | **2039** **OBSERVED** | Yes | Yes | `date_import` **OBSERVED** | Municipal copy; not national authority |
| Fixture JSON | 2039 | Only 6962/123 | No | Never | Tests only |

Always persist `NotLegalCadastralReconstruction` (or SOI `NOTE`) with `FactType.ParcelGeometry`. Reports must not present the polygon as a legal boundary.

---

## 7. Local PostGIS cadastral dataset feasibility

**Technically yes. Legally: data.gov.il license is permissive; still LEGAL REVIEW REQUIRED for SaaS cache and report drawings.**

| Topic | Finding |
| --- | --- |
| Dataset size | ~667 MB zip **OBSERVED**; ~1.10 million `Parcels_ITM` features **OBSERVED** |
| Ingestion format | Shapefile from CKAN, or WFS GeoJSON **by filter** for incremental repair — not a full WFS dump |
| SRID | Store **EPSG:2039**. Reject/reproject 3857 `PARCEL_ALL` |
| Provenance | CKAN package id, resource id, `last_modified`, ingest job time, per-feature `SYS_DATE` / `PARCEL_ID` |
| Version/date | File dated 2026-08-16 on the current zip; WFS feature `SYS_DATE` for 6968/40 was 2024-02-20 **OBSERVED** (file date ≠ feature date) |
| Refresh cadence | Metadata says **monthly / manual**. Job should fail closed if the zip does not change and also if it disappears |
| Update process | Download zip → ogr2ogr/PostGIS → swap table or partition → keep previous generation until checksum OK |
| Indexes | GIST on geometry; unique `(gush_num, gush_suffi, parcel)` |
| Query path | `ST_Contains(geom, point)` first; if 0, `ST_DWithin` with a small configured tolerance and treat 2+ as Ambiguous |
| Redistribution | Open license allows derived works; dataset notes + privacy combination with Tabu remain **LEGAL REVIEW REQUIRED** |
| Why local | Avoid repeating national WFS for every case; single-flight/freshness already exist for collectors; cadastre is a **platform spatial base**, not case-private |

Phase 2 explicitly deferred loading the national shapefile. That deferral is no longer compatible with truthful live GIS.

Do **not** implement ingestion until this research is approved.

---

## 8. Recommended production resolution pipeline

Resolution should **not** assume one API returns block, parcel, and polygon.

Recommended national flow:

```text
User address (case-private intake)
    → normalize (PIA settlement + official street name/code)
         [status: Normalized | UnrecognizedStreet | UnrecognizedSettlement]
    → official address → cadastral candidates
         preferred: GovMap searchAndLocate addressToLotParcel (token; OfficialAttribute)
         fallback if token/ToS block server-side: GovMap geocode point
              → ST_Contains against local SOI Parcels_ITM (SpatialPredicate)
         city fallback (optional, gated): municipal address layer
              — never the default national architecture
    → if Unique: load polygon from local SOI (or WFS by GUSH_NUM+PARCEL+GUSH_SUFFI)
    → SpatialEntity(Parcel) get-or-create
    → existing parcel-grain collectors (XPLAN, MOCH, municipal permits)
```

Compare:

| | Direct address→lot/parcel API | Geocode point → local polygons |
| --- | --- | --- |
| Officialness | GovMap searchAndLocate is the SOI-documented tool for this | Point must come from an official geocoder; polygons from SOI cadastre |
| Geometry | Separate fetch still required | Geometry is the lookup |
| Ambiguity | API can return many lots | Boundary points and large buildings produce many contains/intersects |
| Headless SaaS | JS token / domain problem | Local polygons are fine; **geocode** is still the hard part |
| Explainability | “SOI locate said these lots” | “This point is inside this Bankal polygon as of file date D” |
| Failure | Token/ToS | Missing geocode **or** missing cadastre file |

**Recommendation:** implement **both** methods when legally available, require agreement when both ran, and store both provenances. If only one method is licensed, use it and label the other `NotCollected`.

Do not create `Property` / `SubParcel` from this pipeline. Do not invent תת-חלקה.

If normalization fails, do not geocode a raw string that PIA does not recognize — unless the user explicitly confirms an alias. Alias handling: PIA synonym street file exists as a separate dataset; out of the minimal slice except as a later matcher.

---

## 9. Provenance model

Do **not** add new aggregates named `AddressResolution` / `CadastralResolution` / `ParcelGeometry` beside `Source` / `Evidence` / `Fact` / `SpatialEntity`. Fit the existing pipeline.

| Conceptual record | Existing home | Proposed facts / evidence |
| --- | --- | --- |
| Normalized address | Case `PropertyAddress` plus optional shared alias evidence on the **Parcel** once unique | Keep intake on the case. After Unique, shared evidence on Parcel: payload `{ city, street, house, settlementCode, streetCode, source }` |
| Address geocode | New shared evidence on Parcel (or case-private if Unique is not yet known) | New `FactType` **or** evidence-only until a fact type is approved: coordinates EPSG:2039, `retrievedAt`, provider, ResultCode/confidence |
| Cadastral candidates | Today: ephemeral `AddressParcelCandidate` DTO | Persist provider payload as Evidence. Unique → `SpatialEntity` Parcel. Ambiguous → finding only, **no** Parcel bind |
| Parcel geometry | Already `FactType.ParcelGeometry` on Parcel | Keep. Source = SOI shapefile or WFS. Disclaimer mandatory |
| Method | `SpatialRelationMethod` already has `CadastralHierarchy`, `SpatialPredicate`, `OfficialAttribute` | searchAndLocate → `OfficialAttribute`. ST_Contains → `SpatialPredicate` |

Custody (ADR-006):

- Eligible official geocode/cadastre bytes: **PlatformShared** on `SpatialEntity` Parcel after a unique bind.
- Failed/ambiguous lookups for **this typed address**: stay **CasePrivate** (the address string is the user’s intake).
- Cross-customer reuse of “this street address maps to this parcel” is a cache-inference issue already flagged in freshness review. **LEGAL REVIEW REQUIRED.**

Freshness: add `KnowledgeFreshness:Sources` entries (e.g. `SoiParcelsItm`, `GovMapAddressToParcel`) with MaxAgeHours only after legal review. MissingPolicy remains fail-closed ExternalQuery. Cadastre **file** freshness is the ingest `last_modified`, not per-case TTL.

Do not put GovMap/TLV DTOs in Domain.

---

## 10. Ambiguity handling

Keep `FindingCode.AddressResolvedToMultipleParcels`. Do not auto-pick.

| Situation | Required behavior |
| --- | --- |
| One parcel | Unique. Bind Parcel SpatialEntity only. `propertyId` remains null |
| Several parcels (locate or ST_Intersects) | Ambiguous. List candidates with locators. No bind. Finding |
| Building spans parcels | Same as several — even if “most of the building” is in one polygon. No silent majority pick |
| No parcel | NotFound. Do not fall back to fixture |
| Geocoder ResultCode 3 / many hits | Ambiguous or Unavailable; do not take the first hit |
| Entrance / house variants | Treat distinct `knisa` / address points as separate evidence. If they agree on גוש/חלקה, Unique with note; if they disagree, Ambiguous |
| Point on a boundary | 0 contains + 2 intersects within tolerance → Ambiguous |
| PIA name ≠ municipal name | Record both strings. Do not join PIA `סמל_רחוב` to a municipal `k_rechov` (see §14) |
| searchAndLocate vs ST_Contains disagree | ReviewRequired finding; do not bind |
| Tabu later supplies sub-parcel | Existing Tabu path wins for `Property`; parcel keys must match or a contradiction finding is required |

Never resolve Unique from a single unofficial geocoder.

---

## 11. Freshness / update strategy

| Layer | Suggested engineering policy | Legal |
| --- | --- | --- |
| PIA streets/settlements | Refresh weekly from CKAN; hash the resource | Open license |
| SOI parcel polygons | Replace from monthly zip; keep `last_modified` on the ingest observation | **LEGAL REVIEW REQUIRED** for retention |
| Live WFS by-key | Use when local row missing or ingest stale; throttle; never national harvest | **LEGAL REVIEW REQUIRED** |
| GovMap locate/geocode | Per-address observation; MissingPolicy → ExternalQuery until MaxAgeHours approved | Token ToS |
| Municipal address points | Only if a city fallback is approved; same persist gate as permits | **LEGAL REVIEW REQUIRED** |

`SYS_DATE` on a WFS feature is not the layer publication date. Store both.

Single-flight: parcel-geometry fetch should go through `PropertyKnowledgeCollectionGateway` once a Parcel SpatialEntity exists. Address locate happens **before** that entity exists; it needs its own lock key on canonical address (not `SpatialEntityId`). Do not invent Redis. PostgreSQL advisory locks remain the pattern.

---

## 12. Failure behavior

| Failure | HTTP / domain | User-visible meaning |
| --- | --- | --- |
| Fixture selected in Production | **Startup throw** (see §13) | Process never serves fake cadastre |
| No licensed geocoder and no municipal fallback | `AddressResolutionStatus.Unavailable` | Address recorded; cadastral identity unknown; GIS collectors must not run |
| PIA unknown street | Unrecognized / NotFound — product copy, not Unique | |
| Provider 5xx / timeout | Unavailable (retryable), not NotFound | |
| Local cadastre file missing | ParcelGeometryUnavailable (already exists) | Do not use fixture |
| Live persist gate off | 409 existing pattern | Honest NotCollected |
| Ambiguous | 200 + finding | Candidates only |

GET remains side-effect free. Resolve and collect stay explicit commands.

---

## 13. Configuration / fixture isolation

Mirror `Authentication:Mode=Test` which **already throws in Production**.

Proposed configuration (research only — do not implement yet):

```text
Collectors:AddressResolutionSource = Fixture | LiveGovMap | Unavailable
Collectors:ParcelGeometrySource    = Fixture | LocalSoiCadastre | LiveSoiWfs | Unavailable
Collectors:MunicipalAddressFallback = None | TelAvivIView2527   # never default
Collectors:PersistLiveGovernmentPayloads     # existing gate; apply to new live adapters
```

Fail-closed rules **INFERRED** from existing auth/collector gates:

1. `ASPNETCORE_ENVIRONMENT=Production` (and Staging, if used) **must not** start if either resolution source is `Fixture`.
2. Integration Test / Development may use Fixture.
3. If `PlanningSource=LiveXplan` (or any live GIS) and address/geometry is still Fixture → **startup throw**. This is the live-E2E footgun.
4. `Unavailable` is a valid production mode when legal review has not cleared GovMap/WFS: the API creates cases and refuses Unique cadastral bind.
5. Tokens stay in secrets, never committed. Domain-bound GovMap token cannot be “fixed” by sending it from Azure without MAPI approving that origin — **LEGAL REVIEW REQUIRED**.

Do not keep `FixtureAddressResolver` registered as the unconditioned singleton in `AddInfrastructure`.

---

## 14. Ben Gurion 10 research result

Target: **שדרות בן גוריון 10, תל אביב-יפו**  
Research date: **2026-09-19**  
Fixture values **6962 / 123 were not assumed** and are **not** the result.

### What was queried

| Step | Source | Terms basis | Result |
| --- | --- | --- | --- |
| Street existence | PIA CKAN datastore (keyless, documented) | data.gov.il license | Official street **שדרות בן גוריון**, settlement **5000** `תל אביב - יפו`, street code **537** |
| GovMap `searchAndLocate` / `geocode` | Documented JS API | Token required; we have none | **Not queried** |
| Unpublished GovMap REST | — | Unsupported | **Not queried** |
| HTML GovMap / TLV forms | — | scrape risk | **Not queried** |
| Municipal address points | IView2 layer 527 Query **OBSERVED** | ArcGIS directory documented; **municipal ToS LEGAL REVIEW REQUIRED** for production | See below |
| Municipal parcel polygons | IView2 layer 524 Query **OBSERVED** | Same | Corroborated keys/area |
| National parcel polygons | SOI WFS `Parcels_ITM` GetFeature **OBSERVED** | OGC GetCapabilities Fees/AccessConstraints NONE; still **LEGAL REVIEW REQUIRED** for SaaS | See below |

### Municipal layer 527 (not national architecture)

Exact `t_rechov = 'שדרות בן גוריון' AND ms_bayit=10` → **0 features**.

`t_rechov LIKE '%בן גוריון%' AND ms_bayit=10` → **1 feature**:

| Field | Value |
| --- | --- |
| `t_rechov` | בן גוריון |
| `t_rechov_eng` | BEN GURION |
| `ms_bayit` | 10 |
| `knisa` | blank |
| `k_rechov` | **204** (not PIA 537) |
| `ms_gush` | **6968** |
| `ms_chelka` | **40** |
| ITM | x **178535.67**, y **665834.84** (EPSG:2039) |
| `oid_ktovet` | 15107 |

**Joining PIA street code 537 to `k_rechov` is wrong.** That predicate returned `המעפילים 10`, גוש 6978 חלקה 2. A production resolver that naively joins national street codes to municipal codes would bind the wrong parcel.

### Survey of Israel WFS (national cadastre)

`CQL_FILTER=GUSH_NUM=6968 AND PARCEL=40` → **1** `Parcels_ITM` feature:

| Field | Value |
| --- | --- |
| `ID` | 6968--40 |
| `GUSH_SUFFI` | 0 |
| `LOCALITY_N` | תל אביב -יפו |
| `LOCALITY_I` | 5000 |
| `STATUS_TEX` | מוסדר |
| `LEGAL_AREA` | 409 |
| `SHAPE_AREA` | 419.31 m² |
| `SYS_DATE` | 2024-02-20 |
| CRS | EPSG:2039 |
| `NOTE` | registered area is not a legal exhibit |

`CONTAINS(the_geom, POINT(178535.67 665834.84))` → the **same** feature.  
`DWITHIN(..., 2 metres)` → still **only** 6968/40.

TLV layer 524 for 6968/40 **OBSERVED**: graphic area 419.95, registered 409, `date_import` 18/09/2026. Consistent with SOI area; municipal copy is not the preferred geometry authority.

### Fixture 6962 / 123

`GUSH_NUM=6962 AND PARCEL=123` on `Parcels_ITM` → **0 features**.

Gush **6962** itself exists (152 parcels in Tel Aviv-Yafo **OBSERVED**; samples 24, 49, 50, 51, 170). The demo pair **123 is not in the current SOI layer**.

The fixture polygon `MULTIPOLYGON(((178400 665400, ...)))` is a synthetic square. Real 6968/40 sits around 178519–178545 / 665819–665845.

**Independently resolved cadastral identity for this research (municipal address point + SOI polygon corroboration): גוש 6968 חלקה 40.**  
**Not** 6962/123. **Not** sub-parcel 17.

### What this still does not prove

- GovMap `searchAndLocate` for this address (no token).
- That every entrance/unit at the building is on 6968/40 (only one address point, blank כניסה).
- Ownership, mortgages, caution notes, Tabu, signatures.
- That 6968/40 is a legal reconstructed boundary.
- Production permission to repeat the TLV query.

---

## 15. Minimal implementation slice

Smallest truthful slice after approval — still **not** Phase 6, still **not** authorized by this document:

1. **Fail-closed configuration** for fixture address/geometry (startup throw in Production; live GIS cannot pair with Fixture).
2. **Local SOI `Parcels_ITM` ingest** (CKAN zip) behind `IParcelGeometryProvider`, query by `GUSH_NUM`+`PARCEL` (+ suffix if approved), persist `ParcelGeometry` with Bankal disclaimer and file `last_modified`.
3. **Address resolver that can return Unavailable** instead of Unique-from-fixture.
4. **One licensed locate path**, whichever legal review clears first:
   - GovMap documented `searchAndLocate` (browser-assisted or approved server token), **or**
   - official geocode + `ST_Contains` on the local cadastre.
5. Recorded HTTP/WFS **fixtures for tests**; no live GovMap in CI.
6. Ambiguous / NotFound / Unavailable wired through existing `ResolvePropertyResult` and `AddressResolvedToMultipleParcels`.
7. Apply `PersistLiveGovernmentPayloads` (or a sibling gate) to new live adapters.
8. Optional **TLV 527** only as an explicitly named municipal fallback, never as default, never without the legal gate.

Out of the minimal slice: national address-point database (does not exist on the open WFS), other cities’ GIS, GovMap unpublished REST, Tabu, GUSH_SUFFI remodel unless a real non-zero suffix blocks Unique, analysis/PDF changes.

---

## 16. Sources / URLs / research date

Research performed **2026-09-19**.

| Source | URL |
| --- | --- |
| GovMap JS functions | https://api.govmap.gov.il/docs/intro/javascript-functions |
| searchAndLocate | https://api.govmap.gov.il/docs/javascript-functions/search-and-locate |
| geocode | https://api.govmap.gov.il/docs/javascript-functions/geocode |
| getLayerFeaturesByLocation | https://api.govmap.gov.il/docs/standalone/get-layer-features-by-location |
| intersectFeatures | https://api.govmap.gov.il/docs/javascript-functions/intersect-features |
| Layer aliases | https://api.govmap.gov.il/docs/intro/attache-a |
| GovMap user guide (PDF) | https://www.gov.il/BlobFolder/generalpage/govmap_guide/he/group1_govmap_user_guide.pdf |
| SOI landing | https://www.gov.il/he/Departments/survey_of_israel/govil-landing-page |
| Open GeoServer WFS | https://open.govmap.gov.il/geoserver/opendata/wfs |
| data.gov.il terms | https://data.gov.il/terms-of-use |
| חלקות shape CKAN | https://data.gov.il/api/3/action/package_show?id=dff8a168-af6c-4e0f-bbe3-c4bd3646084c |
| parcel zip | https://aws-e.data.gov.il/dataset/dff8a168-af6c-4e0f-bbe3-c4bd3646084c/resource/c68b4df6-c809-4bb5-a546-61fa1528fed5/download/parcel_all.zip |
| גושים shape | package `1d2d0ec1-bcdb-41dd-a8bc-0d1189cbcf78` |
| PIA streets datastore | https://data.gov.il/api/3/action/datastore_search?resource_id=9ad3862c-8391-4b2f-84a4-2d4c68625f4b |
| TLV IView2 | https://gisn.tel-aviv.gov.il/arcgis/rest/services/IView2/MapServer |
| TLV layer 527 | …/IView2/MapServer/527 |
| TLV layer 524 | …/IView2/MapServer/524 |
| Existing Phase 2 map | [SOURCE_MAP.md](SOURCE_MAP.md) |
| Live E2E | [BEN_GURION_10_LIVE_VALIDATION.md](../testing/BEN_GURION_10_LIVE_VALIDATION.md) |
| ADR-007 | [ADR-007-spatial-entity-levels.md](../adr/ADR-007-spatial-entity-levels.md) |

---

## Architecture Decisions Requiring Approval

1. **National pipeline:** address normalize (PIA) → official locate and/or geocode → SOI parcel polygon (`Parcels_ITM` / CKAN shapefile) → `SpatialEntity(Parcel)` → existing collectors. Tel Aviv GIS is not the architecture.

2. **Local PostGIS copy** of the official cadastral parcel dataset as the geometry system of record, refreshed from the monthly data.gov.il zip, with WFS used only for keyed/point repair — **LEGAL REVIEW REQUIRED**.

3. **GovMap documented JS API** (token, domain) as the preferred national address→גוש/חלקה channel (`searchAndLocate`), vs treating server-side token use as forbidden and shipping `Unavailable` until MAPI grants a backend/license. **LEGAL REVIEW REQUIRED**.

4. **Ban unpublished** `www.govmap.gov.il/api/*` as a production dependency (confirm).

5. **Municipal address fallback** (TLV 527/524): never / gated optional / out of scope. **LEGAL REVIEW REQUIRED** if not “never.”

6. **Fixture isolation:** Production/Staging startup throw if address or parcel-geometry source is Fixture; live GIS cannot combine with Fixture.

7. **Persist gate** for live geocode/cadastre payloads, same family as `PersistLiveGovernmentPayloads`.

8. **Whether address→parcel mappings are PlatformShared** on Parcel (reuse + inference) or CasePrivate until Unique bind of geometry only.

9. **`GUSH_SUFFI` in `SpatialEntity.ParcelKey`** vs ignore when suffix is 0.

10. **New FactTypes** for geocode / address-alias vs evidence-only payloads on existing `ParcelGeometry`.

11. **Minimal slice** in §15 as the next approved implementation (or a narrower subset).

12. **Ben Gurion 10:** treat **6968/40** as the independently observed research identity for docs/tests going forward, and retire **6962/123** as if it were this address. Test fixtures may keep 6962/123 only if labeled synthetic and not this street address.

Then STOP. No production code. No Phase 6.

---

## Implementation note (cadastral-validation slice, 2026-09-19)

Approved narrower slice (not §15 in full, not Phase 6, not address automation):

- Known Gush/Parcel is validated against live SOI WFS `opendata:Parcels_ITM` (`ICadastralParcelProvider`).
- `SpatialEntity(Parcel)` is created only after `CadastralValidationStatus.Validated`.
- Address → Gush/Parcel is still candidate-only / Unavailable unless an explicit fixture/demo resolver is configured.
- Local CKAN shapefile ingest, GovMap `searchAndLocate`, and Tel Aviv GIS as a national resolver were **not** implemented.

Natural key remains `{gush}/{parcel}` when `GUSH_SUFFI=0`. Suffix is stored on validation evidence only.
