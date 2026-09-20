# Official Israeli sources — Phase 2 map

Research for Phase 2 design. **Not legal advice.** Uncertain reuse, caching, server-side token use, or republication is marked **LEGAL REVIEW REQUIRED**.

No collector code is authorized by this document.

Preference order used here:

1. Official government / municipal **structured** APIs or downloads
2. Official GIS REST/WFS documented by the publishing ministry
3. Documented token APIs (GovMap)
4. **Do not scrape HTML** when a structured service exists
5. Third-party aggregators are out of scope

---

## Authoritative source per pipeline step

| Step | What we need | Authoritative source | Why | Not authoritative for this step |
| --- | --- | --- | --- | --- |
| 1. Intake address | User-typed city/street/house | Case intake (already Phase 1) | User-provided | GIS |
| 2. Unit / sub-parcel | גוש / חלקה / **תת-חלקה** | Case-private Tabu extract (Phase 1 mock; future registry) | GovMap and SOI cadastral layers **do not include sub-parcel** | Address geocode, XPLAN |
| 3. Address → parcel candidates | Zero or more גוש/חלקה for a street address | **GovMap** documented `searchAndLocate` (`addressToLotParcel`) with a registered token | Official Survey of Israel geoportal API | Undocumented `www.govmap.gov.il/api/*` REST; third-party geocoders |
| 4. Parcel polygon | Geometry of גוש+חלקה | **Survey of Israel** cadastral shapefile on data.gov.il (`חלקות shape`) | Official structured download; ITM; queryable by cadastral key once loaded | XPLAN (plan polygons, not cadastre); address string |
| 4b. Live parcel lookup (operational) | Same polygon without loading the national file | GovMap layer `PARCEL_ALL` via documented API (`searchInLayer` / `getLayerData` / `getLayerFeaturesByLocation`) | Same agency’s live layer; token + ToS | **LEGAL REVIEW REQUIRED** for server-side cache |
| 5. Plans intersecting the parcel | Blue-line polygons + status attributes | **XPLAN** ArcGIS REST `PlanningPublic/Xplan` **layer 1** | Official Planning Administration GIS; documented for QGIS on gov.il | Mavat HTML; `plan_index` (national-plan index, not local תב״ע detail) |
| 6. Statutory plan documents | Instructions, תשריט PDFs | Mavat **human** URL from XPLAN `pl_url` / `mp_id` | Official planning-information site | HTML scrape; undocumented `/rest/api/SV4/1` — **deferred** |
| 7. Municipal permits | Building applications | Tel Aviv `gisn.tel-aviv.gov.il` IView2 (and other cities later) | Official municipal GIS | **Out of Phase 2 slice** |

**Resolution strategy (Phase 2):**

```text
If case has official ParcelIdentity (Tabu):
  SubParcel identity ← Tabu (CasePrivate)
  Parcel identity    ← block+parcel from that fact (public cadastral hierarchy)
  Parcel geometry    ← SOI shapefile or GovMap PARCEL_ALL
  Plans              ← XPLAN layer 1 Intersects parcel geometry
Else (address only):
  Candidates         ← GovMap searchAndLocate (may be many parcels)
  Do not pick a unit. Do not create Property until parcel (and later sub-parcel) is known.
  Optional: still fetch parcel-level shared GIS/plans once a single parcel is confirmed.
```

Never invent תת-חלקה from an address. One building address maps to many units.

---

## 1. GovMap (Survey of Israel / מפ״י)

| | |
| --- | --- |
| Publisher | Survey of Israel (המרכז למיפוי ישראל) |
| Docs | https://api.govmap.gov.il/docs/intro/javascript-functions |
| Script | `https://www.govmap.gov.il/govmap/api/govmap.api.js` |
| Auth | Registered user **token**, bound to a **domain**. Functions without a map still require a valid token from the approved domain. |
| Coordinate examples in docs | Israel TM-style metres (e.g. `POINT(179614.81 663968.73)` → **EPSG:2039**) |

### Documented functions relevant to Phase 2

| Function | Purpose | Contract (from docs) |
| --- | --- | --- |
| `govmap.search(text)` | Autocomplete | Returns candidate list; not the detail record |
| `govmap.getSearchResultData(searchResult)` | Detail for a chosen search hit | Requires a prior `search` result |
| `govmap.searchAndLocate(params)` | Address ↔ גוש/חלקה | `type`: `addressToLotParcel` \| `lotParcelToAddress`; `address` string **or** `lot`+`parcel` numbers. **No sub-parcel parameter.** |
| `govmap.searchInLayer(params)` | Attribute query | `layerName`, `fieldName`, `fieldValues[]` |
| `govmap.getLayerData(params)` | Features near a point | `LayerName`, `Point {x,y}`, `Radius` (metres). Fields = info-bubble fields. |
| `govmap.getLayerFeaturesByLocation(params, apiToken)` | Spatial query (documented standalone) | `geometry` WKT **or** `address`; `radius` ≤ 3000 m; `layers[]` with `name` + `fields` |

Example (docs):

```js
govmap.searchAndLocate({
  type: govmap.locateType.addressToLotParcel,
  address: 'עין גדי 32, אילת'
});
```

```js
govmap.getLayerFeaturesByLocation({
  geometry: 'POINT(179614.81 663968.73)',
  radius: 100,
  layers: [{ name: 'gasstations', fields: ['name', 'company'] }]
}, 'YOUR_API_TOKEN');
```

Cadastral layers used in official examples: `PARCEL_ALL`, `PARCEL_HOKS`. Community inventories also list `SUB_GUSH_ALL` (blocks). Confirm field names for גוש/חלקה against a token-backed response before writing the adapter DTO. **No official sub-parcel layer found.**

### Server-side collector fit

The published API is a **JavaScript** library. Token is **domain-bound**. A .NET process is not a browser origin.

**LEGAL REVIEW REQUIRED:** using the token from a backend, spoofing `Origin`, or calling unpublished HTTP under `https://www.govmap.gov.il/api/` (e.g. `POST /search-service/autocomplete`, `POST /layers-catalog/entitiesByPoint` as used by third-party projects). Those REST paths are **not** the documented contract. Phase 2 must not treat them as official.

**Phase 2 stance:**

- Register a GovMap token as an **implementation prerequisite** if we call documented functions.
- Prefer **data.gov.il cadastral download** for parcel geometry by גוש/חלקה (no token, official ZIP).
- Keep `IAddressResolver` behind a port; production adapter is GovMap **documented** API or a recorded fixture. Do not scrape the GovMap website.

### Rate limits / freshness / license

| Topic | What is known |
| --- | --- |
| Rate limit | **Not published** in the API docs reviewed. Treat as unknown; throttle; cache per source policy only after legal review. |
| Freshness | Live geoportal; no SLA in the public JS docs. |
| License / ToS | GovMap terms restrict copying/publication; media embedding requires credit (“המפה באדיבות המרכז למיפוי ישראל”) and forbids commercial marks on the map. Token terms are those accepted at registration. **LEGAL REVIEW REQUIRED** before caching parcel features across customers or redistributing geometries in reports. |
| Limitation | Address may match **multiple parcels**. Layer is not a legal cadastral reconstruction (same SOI disclaimer as the shapefile). |

---

## 2. Survey of Israel cadastral download (data.gov.il)

Official structured alternative to live GovMap for **parcel polygons**.

| | |
| --- | --- |
| Dataset | https://data.gov.il/dataset/shape (CKAN id `dff8a168-af6c-4e0f-bbe3-c4bd3646084c`) |
| Title | חלקות shape |
| Organization | המרכז למיפוי ישראל |
| CKAN API | `GET https://data.gov.il/api/3/action/package_show?id=dff8a168-af6c-4e0f-bbe3-c4bd3646084c` (standard CKAN) |
| Primary resource | `https://data.gov.il/dataset/dff8a168-af6c-4e0f-bbe3-c4bd3646084c/resource/c68b4df6-c809-4bb5-a546-61fa1528fed5/download/parcel_all.zip` (~667 MB ZIP shapefile, observed 2026-08-16) |
| Other resources | `cancel_parcel.dbf.zip`, `last_parcel.zip`, field-structure ZIP |
| Update | Metadata: Frequency **Month**, Update **Manual**. `last_modified` on the main ZIP: 2026-08-16 |
| CRS | SOI cadastral layers are typically **ITM EPSG:2039**; confirm `.prj` on extract |
| License id | `other-open` → default data.gov.il license (see below) plus **dataset notes** |

Dataset notes (binding operational limits, not just license):

1. Use is the user’s responsibility.
2. Bankal data is **not** a legal instrument to reconstruct גוש/חלקה boundaries; field reconstruction is reserved to licensed surveyors (תקנות המדידות תשע״ו-2016).
3. Data changes over time; freshness is the user’s duty.

Related SOI datasets (not required for the Phase 2 slice): גושים shape; שכבת חלקות שומה (lower-resolution valuation parcels — do not use as cadastre).

### data.gov.il license (default)

https://data.gov.il/terms-of-use (updated 2025-08-30): worldwide, royalty-free, non-exclusive right to copy, distribute, make available, modify, create derived works, **including commercial use**, provided:

- No misleading presentation / distortion / harm to the rights-holder’s name
- No unlawful use
- No privacy harm (including by combining sources)
- No impression of access to identified personal data held by the State
- **Attribution** of source (not required when using extracted facts that do not preserve original selection/arrangement)
- No implication of State endorsement
- Official printed publications prevail on contradiction
- License does **not** cover privacy-law personal data, third-party IP, or site software

**LEGAL REVIEW REQUIRED:** combining cadastral polygons with case-private owner names from Tabu; caching the national file; redistributing polygons inside customer reports; whether attribution in the report `sourcesAndEvidence` section satisfies the license.

**Phase 2 stance:** do **not** load the full 667 MB national shapefile into the product database in the vertical slice. Adapter may (later) extract one parcel, or tests use a **recorded fixture** of גוש 6962 חלקה 123. Production may query a restricted import or GovMap live lookup.

---

## 3. XPLAN / Planning Administration GIS

Official GIS for online statutory plans (קווים כחולים). Documented for QGIS:

https://www.gov.il/BlobFolder/generalpage/symbology_qgis/he/mavat_use_software_qgis.pdf

Catalog: https://ags.iplan.gov.il/services/?f=PlanningPublic&s=null

### Service: `PlanningPublic/Xplan`

| | |
| --- | --- |
| MapServer | `https://ags.iplan.gov.il/arcgisiplan/rest/services/PlanningPublic/Xplan/MapServer` |
| Layer 1 | `קוים כחולים-תכניות מקוונות` — **Phase 2 plan source** |
| Query | `GET/POST .../MapServer/1/query` (ArcGIS REST; `capabilities`: Map, Query, Data) |
| Formats | JSON, geoJSON |
| Also | WFS (`WFSServer`), WMS |
| SRID | **wkid 2039** (Israel TM) |
| `maxRecordCount` | **1000** (paginate with `resultOffset` / `resultRecordCount`; `supportsPagination`: true) |
| Auth | **None observed** on the public MapServer |
| CopyrightText | empty on layer 1; site disclaimer applies |

**Do not scrape the XPLAN web map.** The MapServer query is the structured official service.

#### Layer 1 fields (observed 2026-09-18)

Identity / status (map these; leave the rest in `raw_payload`):

| Field | Alias | Type | Domain use |
| --- | --- | --- | --- |
| `objectid` | OBJECTID | OID | Source feature id |
| `mp_id` | מזהה תכנית ראשי | double | Stable plan entity key (prefer over `pl_number` alone) |
| `pl_id` | מספר מהדורה | double | Revision |
| `pl_number` | מספר תכנית | string(78) | Display / natural key |
| `pl_name` | שם תכנית | string(78) | |
| `station_desc` | תיאור סטטוס | string(26) | Planning station (אישור, הפקדה להתנגדויות/השגות, …) |
| `internet_short_status` | שלב תכנוני רצוי | string(26) | |
| `pl_url` | קישור לאתר מידע תכנוני | string(255) | Mavat locator — **do not fetch HTML in Phase 2** |
| `last_update_date` | תאריך עדכון אחרון | date | Freshness |
| `pl_date_8` | תאריך פרסום ברשומות | date | |
| `entity_subtype_desc` | תת-סוג תכנית | string | |
| `plan_county_name` | שם יישוב | string | |
| `plan_area_name` | מרחב תכנון | string | |
| `district_name` | שם מחוז | string | |
| `pl_objectives` | מטרות | string(250) | Optional; not a finding |
| `shape` | SHAPE | polygon | Relation `Intersects` |
| `shape_area` / `shape_length` | computed | double | |

Other quantity/delta fields stay in the evidence payload until a later fact type needs them.

Observed `station_desc` renderer values include: אישור, בהליך אישור, הפקדה להתנגדויות/השגות, דיון בהתנגדויות ותיקונים, בבדיקה תכנונית, מסמך מדיניות, and others. Treat as an **open source vocabulary** mapped to a small domain status enum; unknown values remain in payload.

#### Query contract (Phase 2 collector)

```http
POST https://ags.iplan.gov.il/arcgisiplan/rest/services/PlanningPublic/Xplan/MapServer/1/query
Content-Type: application/x-www-form-urlencoded
```

| Parameter | Value |
| --- | --- |
| `geometry` | Esri JSON polygon of the **parcel** (wkid 2039) |
| `geometryType` | `esriGeometryPolygon` |
| `inSR` | `2039` |
| `spatialRel` | `esriSpatialRelIntersects` |
| `outFields` | listed identity/status fields (or `*` stored as raw) |
| `returnGeometry` | `true` |
| `outSR` | `2039` |
| `f` | `json` or `geojson` |
| `resultRecordCount` | ≤ 1000 |
| `resultOffset` | page |

Response: ArcGIS `FeatureSet` (`geometry` rings + `attributes`). Adapter maps to Domain; **DTO types stay in Infrastructure**.

#### Other XPLAN layers (not in the slice)

| Id | Name | Phase 2 |
| --- | --- | --- |
| 0 | ישויות נקודתיות | Out |
| 2 | ישויות קוויות | Out |
| 3 | ישויות פוליגונליות | Out |
| 4 | יעודי קרקע | Out (land use — later `PlanningArea`) |

### Service: `PlanningPublic/plan_index`

National-plan **index** (תמ״א / תמ״מ / תת״ל blue lines and sheet frames). Description (service): working aid, digitised, limited accuracy, **not a substitute for statutory files**. Last noted update in documentInfo: **2016-02-14**. Copyright: משרד האוצר.

**Not** the Phase 2 local-plan collector. May later feed `PlanningArea` / national-plan entities without flattening onto units.

### XPLAN site disclaimer (ags.iplan.gov.il)

- Helps the public find **online** plans approved or in process
- Plans submitted **online from ~2011 onward**; **older plans are absent**
- Background layers are non-statutory
- User must check freshness
- Statutory information: אתר מידע תכנוני (Mavat)

Findings and report copy must not imply completeness of the historical plan stack.

### Rate limits / license

| Topic | What is known |
| --- | --- |
| Rate limit | **Not published.** `maxRecordCount` 1000 is a page size, not a quota. Throttle; no bulk national harvest in Phase 2. |
| Freshness | `last_update_date` per feature; no global feed. Collector TTL is configuration (illustrative: 7–30 days) — **LEGAL REVIEW REQUIRED** for cross-customer cache. |
| Terms | Planning Administration site ToS; service description forbids relying on third-party sites built on this GIS; official publications prevail. **LEGAL REVIEW REQUIRED** for storing geometries and attributes as shared platform knowledge and showing them in paid reports. |

---

## 4. Mavat (מידע תכנוני)

| | |
| --- | --- |
| Site | https://mavat.iplan.gov.il/ |
| Plan page | `https://mavat.iplan.gov.il/SV4/1/{mp_id}` (and variants with extra path segments) |
| Role | Statutory documents, meetings, objections — **human** |

The public UI is HTML. Third-party projects call `https://mavat.iplan.gov.il/rest/api/SV4/1?mid={id}`. That REST path is **not documented** as a public API in Planning Administration developer docs reviewed here.

**Phase 2:** store `pl_url` / `mp_id` as `SourceLocator`. **Do not scrape Mavat HTML. Do not call undocumented REST.** Structured extras are a later phase if an official API is published or licensed.

**LEGAL REVIEW REQUIRED** if anyone later uses the undocumented JSON endpoint.

---

## 5. Tel Aviv municipal GIS (out of slice, mapped)

| | |
| --- | --- |
| Catalog | https://gisn.tel-aviv.gov.il/ArcGIS/rest/services |
| Notable | IView2 layers including building applications/permits (בקשות והיתרי בניה) |

Official ArcGIS REST exists → **do not scrape** municipal HTML. Not in the Phase 2 vertical slice. Phase 3 research: [SOURCE_MAP_PHASE_3.md](SOURCE_MAP_PHASE_3.md) (IView2 layer 772). **Do not implement** until [PHASE_3_PLAN.md](PHASE_3_PLAN.md) is approved.

---

## 6. Land Registry (Tabu)

No live official registry API is in this workspace. Phase 1 mock remains **CasePrivate**. A future system-fetched Tabu API is a separate legal decision (ADR-006). **Not Phase 2.**

---

## Provider DTO boundary

Infrastructure may define types named after the source (`XplanLayer1FeatureDto`, `SoiParcelShapeDto`, `GovMapLocateResultDto`). They **must not** appear in Domain or Application except as `byte[]` / `JsonDocument` inside Evidence.

Mapping:

| Provider field | Domain |
| --- | --- |
| `mp_id`, `pl_number`, `pl_name`, `station_desc`, `pl_url` | `SpatialEntity` (Plan) + `Fact` payloads |
| Esri `geometry` | PostGIS `geometry(MultiPolygon, 2039)` on the **Plan** entity |
| SOI parcel polygon | PostGIS on the **Parcel** entity |
| GovMap lot/parcel numbers | Parcel natural key; never SubParcel |

If a field cannot be mapped, it stays in `evidence.raw_payload`.

---

## Caching and reuse (engineering, not counsel)

| Artifact | Default custody | Cross-customer reuse | Flag |
| --- | --- | --- | --- |
| XPLAN FeatureSet JSON + plan polygon | PlatformShared on `Plan` | Eligible only if ToS allow | **LEGAL REVIEW REQUIRED** |
| SOI parcel polygon | PlatformShared on `Parcel` | data.gov.il license is permissive; dataset notes + cadastre disclaimer remain | **LEGAL REVIEW REQUIRED** (reports must not present it as legal boundary) |
| GovMap search payload | PlatformShared on `Parcel` if we persist | Token ToS + domain rules | **LEGAL REVIEW REQUIRED** |
| Mavat HTML | Do not store in Phase 2 | — | — |
| User Tabu | CasePrivate | Never | — |
| Presence of a cached parcel | Inference that someone asked | Privacy | **LEGAL REVIEW REQUIRED** |

Until legal review returns, implementation may still **run collectors in tests against fixtures** and design shared tables; production persistence of live government payloads stays gated.

---

## Known coverage holes

1. **Pre-2011 plans** missing from XPLAN.
2. **No sub-parcel** in GovMap / SOI parcel shapefile.
3. **Address ambiguity** (many parcels / many units).
4. **plan_index** is a 2016 working aid for national plans, not local תב״ע completeness.
5. **Parcel polygons are not legal boundaries.**
6. **No published rate limits or SLA** on XPLAN or GovMap.
7. **GovMap JS token model** is a poor fit for a headless .NET collector.

See [PHASE_2_PLAN.md](PHASE_2_PLAN.md) for how the vertical slice works around (2), (3), and (7).
