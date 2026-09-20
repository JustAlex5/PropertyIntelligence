# Be'er Sheva municipal permits — source research

**Status:** Research only. **Not** an implementation plan. **Not legal advice.**  
**Observed:** 2026-09-20.  
**Golden search target:** Gush **38103** / Parcel **20** / public address **רחבת רד"ק 16, באר שבע**. SubParcel 8 exists in the land registry and is **not** assumed to be a municipal grain.

This document answers whether Property Intelligence can reliably collect municipal permit / building-file information for this parcel/building from an **official Be'er Sheva** source. It does **not** authorize a collector, Fact types, Findings, or report integration.

Evidence-class labels (same as [SOURCE_MAP_PHASE_3.md](../architecture/SOURCE_MAP_PHASE_3.md)):

| Label | Meaning |
| --- | --- |
| **DOCUMENTED** | Publisher describes this interface or page |
| **OBSERVED** | Fetched/inspected 2026-09-20 |
| **INFERRED** | Reasonable engineering reading; not a publisher contract |
| **UNSUPPORTED / RESEARCH ONLY** | Exists in the wild; must not be a production dependency |

Preference order remains: official structured APIs/downloads → documented GIS REST → documented token APIs → do **not** scrape HTML. Phase 3 already forbids municipal HTML scraping for Tel Aviv RequestSearch.aspx; Be'er Sheva XPA HTML is the same class unless architecture later approves a different acquisition mode.

Uncertain commercial reuse, caching, server-side automation, or republication in paid reports is marked **LEGAL REVIEW REQUIRED**.

---

## Source identity

| | |
| --- | --- |
| Human engineering site | https://br7.complot.co.il/ **OBSERVED** title: `דף הבית - אתר הנדסי - באר שבע` |
| Permit / archive search | https://br7.complot.co.il/iturbakashot/ **DOCUMENTED** on the municipal engineering site |
| Planning-info search (gush/parcel) | https://br7.complot.co.il/gush2/ **DOCUMENTED** |
| Vendor runtime host | https://handasi.complot.co.il/ **OBSERVED** (`siteBaseURL`) |
| Complot site id for Be'er Sheva | **105** **OBSERVED** (`var site_id = 105` on the WordPress page; `getSiteId()` returns 105) |
| UI version | **1.32.0** **OBSERVED** (`siteVersion` in `globals.js`) |
| Software | Complot / **ONE City** “handasi2016” engineering-website product, embedded in a WordPress/Elementor municipal site **OBSERVED** |
| Related municipal GIS locator (from parcel page) | `https://gis.br7.org.il/apps/br7search/?find=BS38103 20` **OBSERVED** in HTML; **unreachable** from this research environment (browser `chrome-error`, curl connection refused) |
| Municipal open-data GIS hub | https://gis-beer-sheva.opendata.arcgis.com/ **DOCUMENTED** by the engineering-site FAQ as the city’s open GIS downloads. **Not** a building-permit register **OBSERVED** (hub categories include roads, zoning, buildings footprints, accessibility — not an applications/permits layer comparable to Tel Aviv IView2/772) |

The previously identified URL `https://br7.complot.co.il/` is the current official engineering website. It is not a rumor: the live homepage, FAQ, licensing department page, and privacy statement all present it as מינהל הנדסה / הוועדה המקומית לתכנון ובניה באר שבע.

---

## Official authority

**Operator (authority), not the software vendor**

Privacy / terms popup on the site **DOCUMENTED**:

> מינהל הנדסה – הוועדה המקומית לתכנון ובניה באר שבע (להלן: "הרשות") … מנהלת ומפעילה (להלן "האתר").

Staff contact emails on department pages are `@br7.org.il` **DOCUMENTED** (for example רישוי בנייה: `ronb@br7.org.il`).

**Vendor / maintainer**

Same privacy text **DOCUMENTED**: the site is maintained for the authority by **ONECity**. Footer **OBSERVED**: `הוקם בשיתוף onecity וקומפלוט ©`. Runtime JS/CSS/XPA live on `handasi.complot.co.il` with a numeric `siteid` (Be'er Sheva = 105). Complot is therefore the **software vendor / multi-tenant engineering-website platform**, not the records authority.

**What the displayed information represents**

Homepage / guidelines disclaimer **DOCUMENTED**:

> אתר זה נועד להיות כלי עזר למשתמש והחומר המופיע בו אינו מחייב את הועדה המקומית, ואינו בא במקום עיון בנוסח המקורי במשרדי הועדה המקומית.

So the public site is an **aid / informational copy** of municipal engineering information. It is **not** presented as a binding substitute for the original file at the local planning committee offices. **LEGAL REVIEW REQUIRED** before treating any row as an “official permit instrument” in a paid report.

FAQ **DOCUMENTED**: copies of a building file are obtained by emailing the archive team; expected wait **up to 14 working days**. That is a separate acquisition path from on-screen search.

---

## Human search workflow

Observed path for permit applications / archive search:

1. Open https://br7.complot.co.il/ (אתר הנדסי - באר שבע).
2. Accept / dismiss the privacy-and-terms lightbox (`הצהרת מדיניות פרטיות ותנאי שימוש באתר`).
3. Click **איתור ארכיב / תיקי בניין / בקשות להיתר** → https://br7.complot.co.il/iturbakashot/.
4. Choose a search mode. Modes **OBSERVED** on the form:
   - מספר בקשה
   - גוש וחלקה
   - תיק בניין
   - כתובת
   - בעל עניין (name or **national ID** — not used in this research)
   - מספר היתר
   - תב"ע ומגרש
5. Optional filter **סוג בקשה** (הכל, בקשה להיתר, רישוי זמין, שימוש חורג, …).
6. Click **הצג**.

For this golden parcel, the path that was executed:

```text
אתר הנדסי באר שבע
  → איתור ארכיב / תיקי בניין / בקשות להיתר
  → גוש וחלקה
  → גוש 38103 / חלקה 20 / סוג בקשה = הכל
  → הצג
```

Result page hash **OBSERVED**:

`https://br7.complot.co.il/iturbakashot/#search/GetBakashotByGush&siteid=105&grp=0&t=0&g=38103&h=20&l=true&arguments=siteId,grp,t,g,h,l`

On-screen copy **OBSERVED**: `לא אותרו תוצאות התואמות את מאפייני החיפוש שהוגדרו.` Hidden marker `ERR_NO_RESULTS`.

**Related human path (parcel engineering file, not the permit-application table):**

```text
אתר הנדסי
  → מידע תכנוני (gush2) / or parcel “צפייה” from a gush result
  → גוש 38103 / חלקה 20
  → פרטי חלקה (GetGushFile)
  → optional “מידע רוחבי” (GetUnifiedFile)
```

FAQ **DOCUMENTED** extra path for **multi-building lots**: locate the lot in GIS using the **main building-file address** (often the first building number in the series), read gush/parcel and **building-file number**, then search `iturbakashot` by תיק בניין. This parcel’s municipal address table showed **one** street/house row (רד"ק 16), so that multi-building caveat was **not** triggered **OBSERVED**.

**Not executed (PII):** בעל עניין / מספר זהות.

**Not confirmed live:** address-mode search (`GetBakashotByAddress` with city `9000`, street code `350` = רד"ק, house `16`) — URL family is known from JS; a later probe received **HTTP 429**. Unified parcel view already reported 0 applications (below).

**GIS human path:** parcel page link `gis.br7.org.il/apps/br7search/?find=BS38103 20`. Could not be opened in this session.

**Archive copies:** FAQ → online request to archive team → files emailed (~14 working days). Not a self-serve PDF dump for this parcel.

---

## Golden property observation

Safe public metadata only. No owner names, no Tabu parties, no SubParcel-8 private extract.

### Permit-application search (`GetBakashotByGush`)

| Query | Result **OBSERVED** |
| --- | --- |
| siteid=105, g=38103, h=20, type=הכל | **Zero rows.** `ERR_NO_RESULTS`. UI: no matching applications |

### Parcel engineering file (`GetGushFile`)

HTML fragment **OBSERVED** for 38103 / 20:

| Field (source labels) | Value shown |
| --- | --- |
| גוש | 38103 |
| חלקה | 20 |
| מגרש | **10** (from plan `27/117/03/5`) |
| יעוד | מגורים מיוחד (from the same plan) |
| שטח | 1000 מ"ר from that plan; note that parcel area is taken from Survey of Israel gush map |
| כתובות | **1 row:** ישוב באר שבע, רחוב **רד"ק**, מספר בית **16**, כניסה empty, רוחב דרך 21.00 |
| התראות לחלקה | לא נמצאו נתונים |
| הערות לחלקה | לא נמצאו נתונים |
| תוכניות למידע תכנוני | **16** plan rows (statutory / policy overlay — not permits) |
| זכויות בתוקף לחלקה | **21** right-rows compiled from plans (FAR, units/lot, setbacks, TAMA 38 heading, lot-based urban renewal, …) |
| GIS link | `https://gis.br7.org.il/apps/br7search/?find=BS38103 20` |
| תת-חלקה / דירה | **Not a field** on this page |

Plans listed include (non-exhaustive, public plan names/numbers only): `27/117/03/5`, `605-1059401` תכנית התחדשות מגרשית באר שבע (בתוקף 12/12/2025), `605-0145763` באר שבע 2030, `605-1450758`, תמא/38, and older local/national plans. These are **planning overlays**, already in the same family as XPLAN. They are **not** issued building permits.

### Unified engineering file (`GetUnifiedFile`) — same gush/parcel

**OBSERVED** headings:

| Section | Count shown |
| --- | --- |
| חלקות סופיות | 1 (38103 / 20, יעוד מגורים מיוחד) |
| תוכניות בנין עיר | 23 |
| תיקי בניין | **(0)** copy: `לא נמצאו תיקי בניין בתחום` |
| בקשות | **(0)** copy: `לא נמצאו בקשות בתחום` |

Unified page disclaimer **OBSERVED**: information is subject to the committee website terms.

### What was **not** found for 38103 / 20

- Issued permit numbers
- Permit applications / רישוי זמין rows
- Building-file numbers
- Permit or application dates/status
- Committee decisions attached to a request
- Downloadable permit PDFs / טופס 4 from this index
- Any unit / apartment / SubParcel identifier

This is **not** a finding that “the building is illegal” or “no permit was ever issued.” It is an observation about **this public index, on this date, at this grain**.

---

## Record types discovered

| Record type in the UI | Where seen | Grain | Notes |
| --- | --- | --- | --- |
| Permit **application** row | `iturbakashot` result table (columns in `request-list.js`: request number, building-file number, date, requester, address, gush, parcel, archive) | Application / building file, plus gush+parcel attributes | Empty for the golden parcel **OBSERVED** |
| Issued **permit number** search | Form mode מספר היתר → `GetBakashotByHeter` | Permit number, not unit | Not exercised (no number to query) |
| **Building file** (תיק בניין) | Unified section; search mode `GetBakashotByTik` | Building file | Count 0 on this parcel **OBSERVED** |
| Parcel **engineering card** | `GetGushFile` | Gush + parcel | Present |
| Municipal **address** on parcel | Address table | Street + house; optional entrance | One house number **OBSERVED** |
| Municipal **lot** (מגרש) | Engineering card | Plan-lot, not cadastral parcel number | Lot **10** vs parcel **20** |
| Plan / rights compilation | Gush + unified | Parcel ∩ plans | Overlaps XPLAN; municipal compilation |
| Alerts / remarks on parcel | Gush card | Parcel | Empty **OBSERVED** |
| Committee meetings | Separate site module (איתור ישיבות ועדה) | Meeting / request | Not queried for this parcel |
| Inspection file (פיקוח) | Separate module `pikuach2.aspx`; FAQ mentions pre-sale inspection-file check | Inspection file | Not queried |
| Archive **documents** | `GetBakashaDocs` / `GetTikDocs` / email archive | Documents | On-screen open buttons are **disabled for site_id 105** in `request-list.js` **OBSERVED** (`disableDocButton`) |
| Open GIS layers | ArcGIS Hub | City GIS | Not a permit register **OBSERVED** |

---

## Identifier/granularity model

What the municipal system actually operates on **OBSERVED**:

| Identifier | Used? | Golden-property note |
| --- | --- | --- |
| Address (street code + house) | Yes (search + parcel address table) | Street **רד"ק** code **350**, house **16**, city **9000** (באר שבע) |
| Gush + Parcel | Yes (primary cadastral key in engineering file and application search) | 38103 / 20 **exists** in the municipal system |
| Municipal lot (מגרש) | Yes, as an attribute of a plan | Lot **10** from `27/117/03/5` — **not** equal to parcel 20 |
| Building file number | Yes, as a search key and as a unified section | **None listed** for this parcel in the public index |
| Permit / application number | Yes, as search keys | **None listed** |
| Plan number + lot | Yes (`GetBakashotByTabaMigrash`) | Not required once gush/parcel matched |
| Unit / apartment / SubParcel | **No field OBSERVED** | Do not bind SubParcel 8 to a municipal row |
| Interested-party ID | Search exists | **Do not use** in collectors (PII) |

Critical non-identities (do **not** collapse in Domain):

- Parcel record ≠ building file (here: parcel exists, building-file count = 0).
- Building permit ≠ SubParcel 8.
- Address רד"ק 16 ≠ proof of a single building file (FAQ explicitly warns about multi-building lots; this parcel showed one address row, which still does not mint a Building entity).
- Permit (or application) on a parcel ≠ permit covering a specific apartment.
- Municipal lot 10 ≠ cadastral parcel 20.
- Plan rights / “תנאים למתן היתר בניה” on the engineering card ≠ an issued permit.

If a future collector is approved, the natural shared key is **`SpatialEntity` kind `Parcel`** keyed `{38103}/{20}` (ADR-007). Building-file and permit numbers, when present, are **separate identities** that may later justify a `Building` spatial entity — only when the source actually supplies a building-file number. SubParcel remains Tabu/case identity.

---

## Machine-readable interfaces

### 1. Complot XPA HTML programs (Magic `mgrqispi.dll`)

| | |
| --- | --- |
| Base | `https://handasi.complot.co.il/magicscripts/mgrqispi.dll?appname=cixpa&prgname=` **OBSERVED** (`xpaBaseURL`) |
| Method | **GET** **OBSERVED** (UI loads fragments via `doHttpRequest` / hash routing) |
| Format | **HTML fragments**, not JSON **OBSERVED** |
| Auth | None **OBSERVED** on GetGushFile / GetBakashotByGush / GetUnifiedFile |
| Cookies / session | Not required for those GETs **OBSERVED** |
| CAPTCHA | Not shown on permit search **OBSERVED** |
| Rate limiting | **HTTP 429 Too Many Requests** **OBSERVED** after a short burst of sequential program calls |
| Tokens | No JS-generated query token **OBSERVED**; `siteid` is the tenant key |

Programs **OBSERVED** in client JS / live calls:

| prgname | Role | Golden-parcel probe |
| --- | --- | --- |
| `GetBakashotByGush` | Application search by gush/parcel | Empty `ERR_NO_RESULTS` |
| `GetGushFile` | Parcel engineering card | HTML 200, parcel found |
| `GetUnifiedFile` | Cross-module engineering file | HTML 200, 0 tik / 0 bakashot |
| `GetBakashotByAddress` | Application search by city/street/house | URL family in JS; live call **429** |
| `GetBakashotByNumber` / `ByTik` / `ByHeter` / `ByTabaMigrash` / `ByInterestedParty` / `ByPortfolioID` | Other search keys | JS only |
| `GetBakashaFile` / `GetBakasha` / `GetTikFile` / `GetBakashaDocs` / `GetTikDocs` / `GetMeetingDocs` / `GetInfoPage` | Detail / documents / info page | Not fully exercised; GetInfoPage **429** |

Documented public API for these programs: **not found**. They are the **internal UI contract** of handasi2016.

### 2. Complot ASMX `ComplotPublicData`

| | |
| --- | --- |
| URL | `https://handasi.complot.co.il/wsComplotPublicData/ComplotPublicData.asmx` **OBSERVED** |
| WSDL | `...?WSDL` **OBSERVED** (HTTP 200, ~48 KB) |
| Protocol | SOAP 1.1/1.2 **and** HTTP POST JSON (`application/json; charset=utf-8`) **OBSERVED** |
| Auth | None **OBSERVED** on `GetStreets` / `GetYeshuvim` |
| Purpose | **Autocomplete / lookup lists**, not parcel permit query **OBSERVED** |

Operations include: `GetStreets`, `GetYeshuvim`, `GetGushim`, `GetHelkot`, `GetBakashot` (prefix), `GetHeterNumbers` (prefix), `GetBuildingNumbers` (prefix), `GetTabaNumbers`, `GetMigrashimForGush`, meeting helpers, etc.

`GetYeshuvim(site_id=105)` **OBSERVED**: one settlement `{label: באר שבע, v: 9000}`.  
`GetStreets(site_id=105)` **OBSERVED**: 1297 streets including `{label: רד"ק, v: 350, k: 9000}`.  
`GetBakashot` WSDL input is `site_id`, `key`, `prefix` — typeahead, **not** a gush/parcel search.

### 3. WordPress municipal site

https://br7.complot.co.il/ is the chrome (nav, FAQ, legal text). The search widget is injected Complot JS. `robots.txt` **DOCUMENTED**: `User-agent: *` allow-all except `/wp-content/uploads/wpforms/`; sitemap present.

### 4. Municipal GIS (`gis.br7.org.il`)

Linked from the engineering card. Browser navigation failed; curl could not connect. ArcGIS REST directory was **not** retrieved. Classify as **unknown / currently inaccessible** from this environment. FAQ points GIS viewers at `opendatagis.br7.org.il` apps as well; those were not usable here (timeout / WAF history).

### 5. Open Data GIS Hub

https://gis-beer-sheva.opendata.arcgis.com/ **DOCUMENTED** municipal ArcGIS Hub (“SMART7”). Suitable for **some** city layers and downloads. No building-permit / application dataset comparable to Tel Aviv layer 772 was identified in this pass. **INFERRED**: Hub is not the licensing archive.

### 6. National permit API

Still **not found** (same conclusion as SOURCE_MAP_PHASE_3 §7). Licensing remains municipal.

---

## Interface classification

| Interface | Class | Why |
| --- | --- | --- |
| WordPress engineering site + `iturbakashot` / `gush2` human UI | **D** Browser-only/manual workflow | Official pages for people |
| XPA `mgrqispi.dll?prgname=Get…` HTML | **C** Undocumented endpoint used by public UI | No publisher API docs; HTML Magic programs |
| ASMX `ComplotPublicData` | **C** Undocumented endpoint used by public UI | WSDL exists, but it is vendor autocomplete, not a documented open-data permit API |
| `gis-beer-sheva.opendata.arcgis.com` (non-permit layers) | **B** Public GIS/service interface | ArcGIS Hub; **not** the permit register |
| `gis.br7.org.il` / `opendatagis.br7.org.il` engineering GIS | **E** Unknown | Linked officially; unreachable here; no REST catalog captured |
| Email archive / 14-day building-file copy | **D** | Official human process |
| Documented public **permit** REST (JSON/GeoJSON query by geometry or gush) | **Not found** | Contrast: Tel Aviv IView2/772 is class B/documented directory |

Discovering C does **not** authorize production use.

---

## Coverage / absence semantics

| Outcome | What it can mean | What it must not mean |
| --- | --- | --- |
| Successful application/building-file rows | The public Complot index contains those records for the query grain, as of collection time | That SubParcel 8 was built under that permit; that the file is complete; that the HTML is legally binding |
| `ERR_NO_RESULTS` / unified “0 תיקי בניין” / “0 בקשות” | **This public index** returned no applications/building files for **this gush+parcel query** | **“No permits exist.”** **“The apartment is illegal.”** **“No violations.”** |
| Empty alerts/remarks | No alerts were published on that card | No problems exist |
| HTTP 429 / transport failure | Query **failed**; retry/backoff | Absence of permits |
| GIS unreachable | GIS coverage unknown | Anything about permits |
| Parcel card found, applications empty | Municipal system **knows the parcel** and still lists no tik/bakasha in the unified view | Historical paper archive is empty; digitization is complete |

Reasons an empty permit index can occur even when a building exists **DOCUMENTED/INFERRED** from FAQ + site disclaimer + empty unified sections:

- Wrong grain (need building-file number from GIS; multi-building lots).
- Archive not fully digitized.
- Historical permits exist only in the physical/email archive (14-day copy).
- Application types filtered out (we used סוג=הכל).
- Address spelling / street-code mismatch (less likely here: municipal card already maps רד"ק 16 ↔ 38103/20).
- Index lag vs committee offices (site is explicitly non-binding).
- Query failure (429) mistaken for emptiness.

`CollectedNoMatch` would be defensible **only** as:

> Official Be'er Sheva engineering public index (`siteid=105`, program `GetBakashotByGush` / unified file) returned zero application and zero building-file records for gush 38103 parcel 20 at time T.

It is **not** defensible as `CollectedNoMatch` for “no municipal permit has ever been issued.” Do **not** design a Finding “No permits exist.”

Coverage statement for reports should stay source-scoped, same philosophy as NotCollected vs CollectedNoMatch on Tel Aviv IView2.

---

## Terms / legal considerations

**Not legal advice.**

| Item | Observation | Classification |
| --- | --- | --- |
| Bindingness | Site is an aid; not a substitute for originals at committee offices **DOCUMENTED** | Reports must not present HTML rows as certified copies. **LEGAL REVIEW REQUIRED** |
| User declaration | User must use the site only for **legal and personal** purposes; must not harm the site or collect others’ personal information **DOCUMENTED** | Commercial SaaS automation / republication **LEGAL REVIEW REQUIRED**. Publicly viewable ≠ clearly reusable in a paid product |
| Privacy / cookies / Amendment 13 | Privacy statement updated for תקנות הגנת הפרטיות תשפ"ה-2025 **DOCUMENTED** | Interested-party ID search is PII. Do not collect. **LEGAL REVIEW REQUIRED** if any personal fields appear on application rows (requester name is a table column) |
| Copyright | Footer Complot/ONE City; Hub “Copyright 2017. באר שבע.” | **LEGAL REVIEW REQUIRED** for caching HTML/PDF in platform-shared knowledge |
| robots.txt (`br7.complot.co.il`) | Allows crawling except wpforms uploads **DOCUMENTED** | Crawl-allow is **not** a license for commercial database-building |
| robots.txt (`handasi.complot.co.il`) | Returned an error HTML page in this session | Unknown |
| Vendor ToS vs municipal ToS | Municipal statement governs the engineering site; Complot is the processor/vendor **INFERRED** | **LEGAL REVIEW REQUIRED** |
| Rate limiting | 429 **OBSERVED** | Automated polling can look like abuse; **LEGAL REVIEW REQUIRED** plus technical backoff |
| Document buttons disabled for site 105 | JS explicitly disables archive-open for Be'er Sheva **OBSERVED** | Even UI users may not download request documents; operators still use the 14-day archive path |

Especially distinguish:

- **Publicly viewable** in a browser after accepting terms.
- **Clearly reusable automatically** in a commercial SaaS product.

They are not the same. The Tel Aviv municipal ToS problem (no bots / no database) is already **LEGAL REVIEW REQUIRED** in SOURCE_MAP_PHASE_3; Be'er Sheva’s “personal use” language is at least as restrictive on its face.

---

## Technical stability

Concrete properties, no fake score.

| Property | Observation |
| --- | --- |
| Stable identifiers | `siteid=105` appears stable. Gush/parcel integers are the query keys. Street codes (`350`) and yeshuv `9000` look like municipal dictionaries. Application/building-file numbers would be stable **if present**. |
| Predictable query model | Yes for hash/XPA parameter names (`g`, `h`, `s`, `c`, …) **OBSERVED** in JS. Not a documented contract. |
| Structured response | **No.** HTML + DataTables. Parsing would be brittle. |
| Pagination | DataTables client-side when rows exist **INFERRED** from `request-list.js`. Empty result has no table. |
| Document links | Detail programs exist; **disabled for BR7 (105)** in list UI. |
| Session dependency | Not observed for the GETs we issued. |
| Anti-bot | 429 after burst **OBSERVED**. GIS WAF historically “Request Rejected.” No CAPTCHA on search **OBSERVED**. |
| JS tokens | None **OBSERVED** beyond `siteid`. |
| HTML scraping brittleness | High: Magic XPA, WordPress wrap, translator attributes, sessionStorage caching of HTML, vendor version `1.32.0`. |
| Vendor-specific | Entire stack is Complot handasi2016 shared across municipalities. A BR7 collector would not port to Tel Aviv IView2, and vice versa. |
| Comparison to Tel Aviv | TLV Phase 3 collector uses documented ArcGIS MapServer layer 772, JSON, spatial intersect, pagination. Be'er Sheva has **no equivalent OBSERVED**. |

---

## Potential Property Intelligence Facts

Do **not** implement these types in this slice. Sketch only.

### MunicipalPermitApplication (if a non-empty `GetBakashot*` row exists)

- **Proves:** the public municipal index contains an application record with the fields shown (number, date, address, gush/parcel, building-file number if populated).
- **Does not prove:** approval; that construction matched the application; relevance to SubParcel 8; legal occupancy.
- **Grain:** application; optional building-file; parcel attributes.
- **Provenance:** source system `br7-complot` / `handasi siteid=105`, program name, full query URL, collected-at, HTML hash, parser version, `ERR_NO_RESULTS` vs row count.

### MunicipalPermit (issued)

- **Proves:** an issued-permit **number** appears in the index (search-by-heter or a row field — the empty golden case did not show the issued-permit column set).
- **Does not prove:** the permit covers this apartment; current validity; no deviations.
- **Grain:** permit number / building file, not unit.

### BuildingFileReference

- **Proves:** the municipal system assigns (or, here, **does not list**) a תיק בניין for the parcel domain.
- **Does not prove:** a complete digital archive; that no paper file exists.
- **Grain:** building file. Zero count is coverage of the **index**, not of reality.

### MunicipalParcelEngineeringCard / MunicipalPlanCompilation

- **Proves:** the local committee’s public engineering card lists this gush/parcel, one mapped address, a municipal lot number, and a compilation of plans/rights.
- **Does not prove:** statutory applicability beyond what XPLAN already models; that rights figures are the current binding envelope for a unit.
- **Grain:** Parcel. Overlaps Phase 2 XPLAN; adding it as a second planning source needs an explicit product decision (complement vs ignore).

### MunicipalCommitteeDecision

- Not observed on this parcel. Would live on the meetings module. Same non-binding disclaimer.

### What we must not mint

- “Building is legal.”
- “Apartment is legal.”
- “Permit covers SubParcel 8.”
- “No violations.”
- “No permits exist.”

Useful provenance fields for any future fact: `KnowledgeSourceKey`, collector/parser versions, XPA `prgname`, `siteid`, gush, parcel, street code, house number, building-file number, application number, result class (`Rows` / `IndexEmpty` / `TransportFailed`), raw HTML storage locator, retrieved-at.

---

## Acquisition options

### Official automated collection

**Not suitable now** for permits.

A production collector comparable to `LiveTelAvivPermitCollector` would need a documented, stable, structured public interface. Be'er Sheva’s live permit index is **HTML XPA (class C)** plus autocomplete ASMX. That is the same bucket Phase 3 already marked unsupported for Tel Aviv HTML search. Open GIS Hub is class B but **not the permit register**. Municipal GIS REST was not obtained.

### Browser-assisted / operator collection

**Feasible and honest.**

An operator can: open `iturbakashot` and `gush2` / unified file; search 38103/20 and רד"ק 16; save the official HTML/PDF print; screenshot GIS **if** the municipal GIS is reachable from their network; attach the FAQ archive-request confirmation if they order a תיק בניין copy.

That evidence can enter the pipeline as **operator-uploaded official-page captures** with provenance (URL, datetime, query). It is not a silent background collector.

### Manual evidence upload

**Feasible** for documents the archive emails (14 days) or that a professional already holds. Custody: **CasePrivate** unless a later legal decision says municipal PDFs are platform-shared. Same rule as user Tabu: official *content type* does not imply platform custody (ADR-006).

### Not currently viable

Automated harvesting of XPA HTML into shared knowledge, and any conclusion about issued permits for this apartment, are **not currently viable**. GIS-based permit collection is **not currently viable** because GIS was unreachable and no permit layer was documented.

---

## Recommended MVP approach

**Operator-assisted collection** of the official engineering index (parcel card + unified file + application search result), plus optional customer/operator upload of archive copies.

Do **not** implement a Be'er Sheva HTML collector in the next slice.

Do **not** treat the golden property’s empty index as a customer-facing “no permits” section.

If architecture later wants automation, the bar is: a documented GIS/JSON interface **or** an explicit legal+product exception for XPA — neither exists today.

---

## Open questions

1. **LEGAL REVIEW REQUIRED:** personal-use ToS vs commercial report reuse of HTML/printouts.
2. **LEGAL REVIEW REQUIRED:** persisting GetGushFile/GetUnifiedFile as ADR-006 platform-shared knowledge vs case-private operator evidence.
3. Why `disableDocButton` includes `site_id == 105` — local policy that documents are not online?
4. Is the 14-day archive email the only way to obtain historic permits for older Be'er Sheva buildings?
5. Does `gis.br7.org.il` expose an ArcGIS REST permit layer from an Israeli residential network (this environment could not connect)?
6. Does open-data Hub contain any licensing/permit layer under a Hebrew name not searched here?
7. Address-mode `GetBakashotByAddress` for city 9000 / street 350 / house 16 — blocked here by 429; confirm it matches the gush search (expected: also empty).
8. Committee-meeting search for this parcel — not run.
9. Inspection-file (פיקוח) search — not run; FAQ says a pre-sale online check exists.
10. `GetInfoPage` planning printout — 429; unknown whether it is signed/official.
11. How municipal lot 10 should relate to SpatialEntity (parcel vs planning-area) if we ever ingest the engineering card.
12. Whether XPLAN already contains the same 16–23 plans, making the municipal compilation redundant for the report.
13. Complot `siteid` stability and whether other cities’ HTML can ever share a collector (probably vendor-specific per tenant).
14. Rate-limit policy / blocked ASNs for `handasi.complot.co.il`.

---

## Evidence / URLs

| URL | Role | Class |
| --- | --- | --- |
| https://br7.complot.co.il/ | Engineering homepage | D |
| https://br7.complot.co.il/iturbakashot/ | Application / archive search | D (UI) / C (XPA behind it) |
| https://br7.complot.co.il/gush2/ | Planning / parcel search | D |
| https://br7.complot.co.il/questionsanswers/ | FAQ (search keys, GIS, 14-day archive) | D |
| https://br7.complot.co.il/guidelines/ | Site purpose + non-binding disclaimer | D |
| https://br7.complot.co.il/buildlicensing/ | רישוי בנייה department | D |
| https://br7.complot.co.il/robots.txt | Crawl rules | D |
| https://handasi.complot.co.il/handasi2016/Scripts/globals.js | `siteBaseURL`, `xpaBaseURL`, `wsBaseURL`, version | C |
| https://handasi.complot.co.il/handasi2016/Scripts/Complot/request/min/_routes.min.js | Hash routes / XPA program names | C |
| https://handasi.complot.co.il/handasi2016/Scripts/Complot/Request/min/request-index.min.js | Search URL templates | C |
| https://handasi.complot.co.il/magicscripts/mgrqispi.dll?appname=cixpa&prgname=GetBakashotByGush&siteid=105&grp=0&t=0&g=38103&h=20&l=true&arguments=siteId,grp,t,g,h,l | Golden application search | C |
| https://handasi.complot.co.il/magicscripts/mgrqispi.dll?appname=cixpa&prgname=GetGushFile&siteid=105&g=38103&h=20&arguments=siteid,g,h | Golden parcel card | C |
| https://handasi.complot.co.il/magicscripts/mgrqispi.dll?appname=cixpa&prgname=GetUnifiedFile&siteid=105&g=38103&h=20&arguments=siteid,g,h | Golden unified file | C |
| https://handasi.complot.co.il/wsComplotPublicData/ComplotPublicData.asmx?WSDL | Autocomplete service | C |
| https://gis-beer-sheva.opendata.arcgis.com/ | Municipal open GIS hub | B |
| https://gis.br7.org.il/apps/br7search/?find=BS38103%2020 | Linked GIS focus | E (unreachable here) |

Live UI result for applications (browser):  
`https://br7.complot.co.il/iturbakashot/#search/GetBakashotByGush&siteid=105&grp=0&t=0&g=38103&h=20&l=true&arguments=siteId,grp,t,g,h,l`

---

## Architecture fit (design discussion only)

Pipeline if this source is later approved:

```text
Source (Be'er Sheva engineering index)
  → CollectionRun
  → Evidence (raw HTML/print + locator)
  → Facts at Parcel grain (and Building/Permit grains only when identifiers exist)
  → deterministic Findings only if a rule can cite those facts without over-claiming
  → ReportSnapshot (new snapshot; never reuse another case’s report)
```

| Topic | Recommendation |
| --- | --- |
| Shared vs case-private | Public municipal **index HTML** is a *candidate* for `SpatialEntity` Parcel shared knowledge (ADR-006/007), **but** ToS “personal use” + non-binding disclaimer mean **LEGAL REVIEW REQUIRED** before PlatformShared persist. Operator/customer PDFs from the archive stay **CasePrivate** by default (same as Tabu uploads). |
| Property key | Parcel `{38103}/{20}`. Do not key by address. Do not flatten onto SubParcel 8. |
| Freshness | Source-specific TTL (PROPERTY_KNOWLEDGE_FRESHNESS_PLAN). Empty index must be stored as a **successful empty observation**, distinct from transport failure. 429 is failure, not NoMatch. |
| Provenance | Mandatory: program, siteid, query params, retrieved-at, content hash, parser version. GET remains side-effect free (XPA GET is read-only **OBSERVED**). |
| Raw storage | If persisted: original HTML/PDF bytes, not a reconstructed table as the authority. |
| Coverage | Report must say which municipal programs were queried and that the site is non-binding. Do not imply Tel Aviv IView2 coverage. |
| Retry | Honor 429; do not busy-loop. Failed runs must not mint empty-index facts. |
| Findings | No “safe to buy” / “illegal building.” Possible future info finding: municipal index queried, zero tik/bakasha **in this system**. Only after product+legal approval of wording. |
| Overlap with XPLAN | Municipal plan list is a compilation; XPLAN remains the national plan geometry source unless research shows unique municipal-only plans. |

Phase 3 already implemented Tel Aviv permits only. Be'er Sheva is a **different municipality, different interface class**. It does not inherit the TLV collector.

---

## STOP

No collector, municipal Facts, Findings, report integration, MOCH live work, transactions, CBS, valuation, Discovery Report, Building Media, Vertex, OSINT, OCR, or Phase 6 is authorized by this document.
