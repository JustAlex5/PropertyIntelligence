# Official Israeli sources — Phase 3 map (urban renewal & permits)

Research for Phase 3 **design**. **Not legal advice.** Uncertain reuse, caching, server-side automated use, or republication is marked **LEGAL REVIEW REQUIRED**.

No collector, schema, or Claim code is authorized by this document.

Evidence-class labels used below:

| Label | Meaning |
| --- | --- |
| **DOCUMENTED** | Publisher describes this interface (CKAN, ArcGIS REST directory, gov.il QGIS note, municipal GIS help) |
| **OBSERVED** | Fetched/inspected 2026-09-18; field names, capabilities, counts |
| **INFERRED** | Reasonable engineering reading; not a publisher contract |
| **UNSUPPORTED / RESEARCH ONLY** | Exists in the wild; must not be a production dependency |

Preference order (same as Phase 2): official structured APIs/downloads → documented GIS REST → documented token APIs → do not scrape HTML.

---

## 1. Ministry of Construction and Housing / Government Authority for Urban Renewal — declared complexes (tabular)

| | |
| --- | --- |
| Authority | משרד הבינוי והשיכון (CKAN org `ministry_of_housing`); dataset notes: מתחמים במסלולי רשויות ומיסוי **אשר עברו הכרזה** |
| Human page | https://data.gov.il/he/datasets/ministry_of_housing/urban_renewal |
| Package | **DOCUMENTED** CKAN `GET https://data.gov.il/api/3/action/package_show?id=urban_renewal` |
| Package UUID | `0bfc2b7f-5ed6-426a-84de-1a6552a5c35f` |
| Resource | CSV datastore `f65a0daf-f737-49c5-9424-d378d52104f5` |
| Download | https://aws-e.data.gov.il/dataset/0bfc2b7f-5ed6-426a-84de-1a6552a5c35f/resource/f65a0daf-f737-49c5-9424-d378d52104f5/download/hng_ur_mitchamimrashut.csv |
| Query | **DOCUMENTED** `GET https://data.gov.il/api/3/action/datastore_search?resource_id=f65a0daf-f737-49c5-9424-d378d52104f5` (`limit`, `offset`, `filters`, `q`) |
| Auth | None on CKAN **OBSERVED** |
| License | CKAN `license_id`: `other-open` / “Other (Open)”. Portal default license: https://data.gov.il/terms-of-use — **LEGAL REVIEW REQUIRED** (attached license vs default; commercial redistribution in paid reports) |
| Frequency | Extra `Frequency=Week`, `Update=Automat` **DOCUMENTED** on package |
| Coverage | National **declared Pinui-Binui / tax-or-authority-track complexes**, not every TAMA-38 building **INFERRED** from notes + fields |
| Count | **OBSERVED** 970 rows (2026-09-18); **55** with `SemelYeshuv=5000` (תל אביב יפו) |
| Geometry | **None in this table** |
| Pagination | CKAN `limit`/`offset` **DOCUMENTED** |
| Rate limits | Not published **DOCUMENTED** gap |
| Server-side use | CKAN API is the documented machine interface **DOCUMENTED** |

### Fields (OBSERVED 2026-09-18)

| Field | Role | What it does **not** prove |
| --- | --- | --- |
| `MisparMitham` | Complex id (natural key) | Unit / building participation |
| `Yeshuv`, `SemelYeshuv` | Settlement | Parcel identity |
| `ShemMitcham` | Display name | |
| `YachadKayam` / `YachadTosafti` / `YachadMutza` | Housing-unit counts (text/number) | That construction will occur |
| `TaarichHachraza` | Declaration date (text; may be empty) | Plan approval or permit |
| `MisparTochnit` | Plan number string | That XPLAN still lists that plan |
| `KishurLatar` | Mavat **human** URL | Do not scrape |
| `SachHeterim` | Permit **count** string (often empty) | List of permits; “permit coming soon” |
| `KishurLaMapa` | GovMap **human** map URL with layer `ADD_PROJECTS_UR_MUCHRAZ` | Not a REST query contract |
| `Maslul` | רשויות / מיסוי (may be empty) | Developer “got approval” |
| `ShnatMatanTokef` | Year string | Current legal validity of a plan |
| `Bebitzua` | כן / לא | Construction on **this** parcel |
| `Status` | Open Hebrew vocabulary (e.g. תכנית מאושרת לפני מימוש) | Statutory applicability to a unit |

**What an entry proves:** an official **declared urban-renewal complex** (Pinui-Binui family) exists in the ministry table, with the attributes above, as of the resource `last_modified`.

**What it does not prove:** TAMA-38 on a single building; that every parcel inside a named neighbourhood is in the complex; that owners signed; that a permit will issue; that construction will start.

---

## 2. Same authority — GIS polygons of declared complexes and master plans

| | |
| --- | --- |
| Package | **DOCUMENTED** `GET https://data.gov.il/api/3/action/package_show?id=gis_urban_renewal` |
| UUID | `1de95a22-576e-4e9c-b7c4-59db01d85290` |
| Title | שכבות מידע גיאוגרפי (GIS) - התחדשות עירונית |
| License | `other-open` **DOCUMENTED** |
| Frequency | Extra `Frequency=Month`, `Update=Automat` **DOCUMENTED** |
| Auth | None **OBSERVED** |
| SRID | Not stated on the CKAN extras (`resource_geodetic_ref_sys` empty) **DOCUMENTED** gap — inspect shapefile PRJ on implementation; Israel GIS of this class is typically **EPSG:2039** **INFERRED** until verified |

Resources **DOCUMENTED**:

| Resource id | Name | URL |
| --- | --- | --- |
| `ceb7bbb0-e2db-4e87-8a6c-0a250f5de001` | מתחמי התחדשות עירונית מוכרזים | https://aws-e.data.gov.il/dataset/1de95a22-576e-4e9c-b7c4-59db01d85290/resource/ceb7bbb0-e2db-4e87-8a6c-0a250f5de001/download/officiallydeclaredprojects.zip |
| `38555a84-8523-4ab1-9fe5-df6b523c15ea` | תוכניות מתאר של התחדשות עירונית | https://aws-e.data.gov.il/dataset/1de95a22-576e-4e9c-b7c4-59db01d85290/resource/38555a84-8523-4ab1-9fe5-df6b523c15ea/download/masterplans.zip |

Notes **DOCUMENTED** on resources: declared complexes are Pinui-Binui complexes that underwent declaration; masterplans are neighbourhood/quarter urban-renewal master plans.

Join path **INFERRED**: shapefile attributes likely include a project/complex number joinable to `MisparMitham` — must be confirmed on unzip, not assumed in Domain.

**LEGAL REVIEW REQUIRED** for caching polygons as platform-shared knowledge and drawing them in paid reports (not a legal cadastral reconstruction; not proof the unit “is in the project”).

---

## 3. GovMap urban-renewal map (human locator only)

Official CSV field `KishurLaMapa` points at:

`https://www.govmap.gov.il/map.html?lay=ADD_PROJECTS_UR_MUCHRAZ&bs=moch_projects|MISPARPROJECT~{MisparMitham}`

| Class | |
| --- | --- |
| **DOCUMENTED** | Human map URL published by MOCH in an official open dataset |
| **UNSUPPORTED / RESEARCH ONLY** | Treating unpublished `www.govmap.gov.il/api/*` REST as a collector (same stance as Phase 2 SOURCE_MAP) |

Phase 3 stores the URL as `SourceLocator`. Does not query GovMap REST. Token/JS API remains Phase 2 status.

---

## 4. XPLAN / Mavat (reuse Phase 2)

Already in [SOURCE_MAP.md](SOURCE_MAP.md).

Phase 3 **does not** add XPLAN layers. Layer 1 remains the plan source. `entity_subtype_desc` / plan name mentioning התחדשות is **INFERRED** display only — not a process-family classifier.

Mavat: human URL from `KishurLatar` / `pl_url`. **Do not scrape. Do not call undocumented `/rest/api/SV4/1`.**

TAMA 38 as a national statutory track: public reporting that new applications under TAMA 38 ceased (e.g. May 2026) is **news/context**, not a collector. Municipal `sw_tama_38*` flags on permits are **historical GIS attributes**, not proof a future TAMA-38 permit will issue.

---

## 5. Tel Aviv-Yafo municipal GIS — building applications and permits

| | |
| --- | --- |
| Authority | עיריית תל אביב-יפו |
| Human GIS | https://gisn.tel-aviv.gov.il/iview2js/index.aspx |
| Human search (HTML) | https://www5.tel-aviv.gov.il/RishuyBniyaToshav/LicensingRequestPages/RequestSearch.aspx |
| Human landing | https://www.tel-aviv.gov.il/Residents/Construction/Pages/LocatingRequest.aspx |
| REST catalog | **DOCUMENTED** ArcGIS REST directory https://gisn.tel-aviv.gov.il/ArcGIS/rest/services |
| Production MapServer | **DOCUMENTED** https://gisn.tel-aviv.gov.il/arcgis/rest/services/IView2/MapServer |
| Layer | **772** `בקשות והיתרי בניה` |
| Query | `GET/POST .../IView2/MapServer/772/query` (capabilities **OBSERVED**: Query, Map, Data) |
| Formats | JSON, geoJSON, PBF **OBSERVED** |
| Auth on IView2 layer 772 | None **OBSERVED** (directory also exposes `/ArcGIS/tokens/` for other services) |
| Geometry | Polygon **OBSERVED** |
| Source SRID | **wkid 2039** **OBSERVED** |
| `maxRecordCount` | **2000**; `supportsPagination`: true **OBSERVED** |
| Rate limits | Not published. Third-party reports of IP throttling are **UNSUPPORTED / RESEARCH ONLY** |
| Freshness | Field `date_import` (string) **OBSERVED**; no SLA |
| GIS on-screen disclaimer **OBSERVED** | Information is for notice only and is not a valid legal exhibit; do not rely on measurements from scanned plans |

Layer description **OBSERVED**: shows applications and permits by process stage, from application-in-permit-process through construction, completion, and occupancy.

Renderer `building_stage` values **OBSERVED**: בתהליך היתר, קיים היתר, בבניה, קיימת לפחות תעודת גמר אחת, קיים אכלוס.

### Fields useful to Domain (OBSERVED)

| Field | Alias | Use |
| --- | --- | --- |
| `request_num` | מספר בקשה | Application identity |
| `open_request` | תאריך פתיחת בקשה | Application date |
| `request_stage` | שלב בקשה | Application station (source string) |
| `permission_num` | מספר היתר | Issued permit number (may be null) |
| `permission_date` | תאריך היתר | Issue date |
| `expiry_date` | תאריך תוקף היתר | Expiry |
| `building_stage` | פעילות רישוי אחרונה בבניין | Coarse municipal stage |
| `sug_bakasha` / `tochen_bakasha` | סוג/תוכן בקשה | Type / description |
| `sw_tama_38`, `sw_tama_38_chadash`, `sw_tama_38_tosefet` | תמא 38 flags | Historical municipal flags — not “TAMA still available” |
| `building_num` | קוד בניין | **Municipal** building code, not national identity |
| `addresses` | כתובות | Address text; not SubParcel |
| `ms_tik_binyan` | מס' תיק בניין | Building file number |
| `tr_hathalat_bniya` | תאריך התחלת בניה | Construction start if populated |
| `occupation` / `finished` | אכלוס / גמר | Occupancy / completion strings |
| `url_hadmaya` | קישור למסמך | Human document locator — do not scrape PDF in Phase 3 |
| `shape` | polygon | Spatial relation only |

**No גוש/חלקה fields on layer 772** **OBSERVED**. Linkage to Parcel is **spatial Intersects** (same pattern as XPLAN), not cadastral key.

**Do not scrape** RequestSearch.aspx (CAPTCHA, HTML).

### Tel Aviv terms — LEGAL REVIEW REQUIRED

Municipal site ToS (https://www.tel-aviv.gov.il/About/Pages/TermsofService.aspx) **DOCUMENTED**: personal/fair use; **no copying to create a database**; **no automated collection / scraping / bots / crawlers**; no competing service from collected site content.

Whether a Query against the **published ArcGIS MapServer** (REST directory, Query capability) is “intended GIS use” or “forbidden automated collection of the website” is **not answered by engineering**. Production persistence stays gated like XPLAN.

Use **IView2/MapServer/772**, not `WM/IView2WM_Test` (test service **OBSERVED**).

---

## 6. Other Tel Aviv GIS layers (mapped, not first-slice collectors)

| Layer | Name | Phase 3 slice |
| --- | --- | --- |
| 528 | תוכניות בניין עיר (`sw_hitchadshut_ironit`, `mp_id`, `url_iplan`) | Out — duplicate/complement of XPLAN; municipal flag only |
| 499 | אתרי בניה | Out — construction-site operational layer |
| 525 | גושים | Out — blocks, not permits |
| 801 | מדיניות תמ"א 38 – מפתח אזורים | Out — policy map, not a permit |

OpenData folder on gisn is traffic segments, not permits **OBSERVED**.

---

## 7. National building-permit API

**Not found.** No data.gov.il national permit datastore located. Licensing remains municipal. Phase 3 permit collector is **Tel Aviv only**.

---

## 8. HTML / undocumented (UNSUPPORTED / RESEARCH ONLY)

| Item | Why unsupported |
| --- | --- |
| Mavat `/rest/api/SV4/1` | Same as Phase 2 |
| GovMap unpublished REST | Same as Phase 2 |
| Tel Aviv RequestSearch.aspx | HTML + CAPTCHA; ToS forbid scraping |
| `services7.arcgis.com/.../מתחמים_תכנית_בניינית` | Third-party ArcGIS Online layer; not MOCH CKAN |
| Apify / commercial permit scrapers | Not official |
| IView2WM_Test | Test MapServer |

---

## 9. Authority FAQ (process, not an API)

https://www.gov.il/he/pages/renewal_faq **DOCUMENTED** government FAQ:

- Pinui-Binui projects: dynamic map + list of complexes (the datasets above).
- TAMA 38: typically building-scale; different conditions (pre-1980 permit, standard 413) — **not** the declared-complex table.
- After planning approval the developer still needs a **building permit** from the local authority.
- Economic viability (שמאי 21) is not a GIS fact.

Law: חוק הרשות הממשלתית להתחדשות עירונית, התשע״ו-2016 (declaration of a Pinui-Binui complex is a distinct legal act from plan approval and from a building permit).
