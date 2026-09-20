# Israel urban-renewal official sources — research

**Status:** Research only. **Not** an implementation plan. **Not legal advice.**  
**Observed:** 2026-09-20.  
**Golden public target:** Gush **38103** / Parcel **20** / address **רחבת רד"ק 16, באר שבע**. No Tabu, owner, or customer data.

This document asks whether Property Intelligence can determine, from **authoritative public sources**, whether this parcel/building is associated with an official urban-renewal project/complex/process, and what **stage** can be stated from that evidence.

It does **not** authorize collectors, new Fact types, Findings, or report integration. Phase 3 already designed a **MOCH declared-complex** slice ([SOURCE_MAP_PHASE_3.md](../architecture/SOURCE_MAP_PHASE_3.md), [PHASE_3_PLAN.md](../architecture/PHASE_3_PLAN.md)). Live MOCH persistence remains **legally gated** (`LiveMoch` throws `LivePayloadPersistenceDisabled`). The golden customer report currently has urban-renewal **NotCollected** because that collector was not called.

Evidence-class labels:

| Label | Meaning |
| --- | --- |
| **DOCUMENTED** | Publisher describes the interface or page |
| **OBSERVED** | Fetched/inspected 2026-09-20 (or cited from the golden XPLAN E2E) |
| **INFERRED** | Reasonable engineering reading |
| **UNSUPPORTED / RESEARCH ONLY** | Must not be a production dependency |

Do **not** treat “urban renewal” as one boolean.

---

## Executive summary

**Modest, source-scoped improvement is possible. A yes/no “יש פינוי-בינוי בבניין” answer is not.**

Official national data **can** say whether a parcel spatially overlaps an **officially declared Pinui-Binui complex** (הרשות הממשלתית להתחדשות עירונית / משרד הבינוי והשיכון). For **38103 / 20** the national **tabular** index contains **no** Be'er Sheva complex keyed to this gush, this street name, or plan `605-1059401`. Municipal complex pages list many named complexes; **none is רד"ק / שכונה י"א**. A GIS polygon join against the official shapefile was **not completed in this session** (download WAF), so spatial `CollectedNoMatch` is **not** yet a live observation — it is the **expected** outcome if the polygons match the table and the municipal address lists.

Plan **605-1059401** (“תכנית התחדשות מגרשית באר שבע”) is a **citywide lot/building-scale planning framework** (municipal TAMA-38 alternative), **approved**, complementary to Pinui-Binui complexes. XPLAN intersection with 38103/20 **does not** mean this building is in an active renewal **project**. The current report treatment — list it as a plan, do **not** treat it as project participation — is **confirmed** by official municipal text.

The customer-facing gap (“is *this building* in a project, and at what stage?”) requires: (1) live MOCH GIS intersect after legal review, (2) optional operator capture of municipal complex pages, (3) never collapsing framework plans into `UrbanRenewal=true`.

---

## Authorities

| Authority | What it is authoritative for | What it is not |
| --- | --- | --- |
| **הרשות הממשלתית להתחדשות עירונית** (under משרד הבינוי והשיכון) | Declaration of Pinui-Binui complexes under **חוק הרשות הממשלתית להתחדשות עירונית, התשע״ו-2016** §14; published complex list/map; tracks רשויות / מיסוי | Building-scale TAMA 38 / municipal lot plan eligibility; that owners signed; that a permit will issue |
| **מינהל התכנון / XPLAN / מבא״ת** | Statutory **plan** identity, station (`אישור`, הפקדה, …), blue-line geometry | That a plan “is a Pinui-Binui project”; unit participation; MOCH declaration |
| **ועדה מקומית / מינהל הנדסה / המינהלת להתחדשות עירונית באר שבע** | Local policy, named municipal complexes, the official description of 605-1059401 | Binding substitute for originals at committee offices (same non-binding site disclaimer as BR7 engineering site) |
| **data.gov.il** (National Digital Agency as portal) | Machine distribution of ministry datasets | A second planning authority |
| Developer / news / portals | **Claims / OSINT later** | Facts |

Law **DOCUMENTED** (government FAQ / SOURCE_MAP_PHASE_3): declaration of a Pinui-Binui complex is a **distinct legal act** from plan approval and from a building permit.

---

## Official sources discovered

### National — declared complexes (tabular)

| | |
| --- | --- |
| Authority | משרד הבינוי והשיכון, CKAN org `ministry_of_housing` |
| Notes | מתחמי התחדשות עירונית במסלולי רשויות ומיסוי **אשר עברו הכרזה** |
| Human | https://data.gov.il/he/datasets/ministry_of_housing/urban_renewal |
| CKAN | `GET https://data.gov.il/api/3/action/package_show?id=urban_renewal` |
| Resource | `f65a0daf-f737-49c5-9424-d378d52104f5` (CSV datastore) |
| last_modified | **2026-08-15** **OBSERVED** |
| Frequency | Week, Automat **DOCUMENTED** |
| License_id | `other-open` **DOCUMENTED** |
| Be'er Sheva rows | **14** with `SemelYeshuv=9000` **OBSERVED** |
| Geometry | **None** in the table |

None of the 14 Be'er Sheva `ShemMitcham` values is רד"ק or שכונה י"א. Full-text `q=38103`, `q=רד"ק`, `q=605-1059401` returned **0** rows **OBSERVED**.

Be'er Sheva table rows **OBSERVED** (name / plan / status / track — public):

| MisparMitham | ShemMitcham | MisparTochnit | Status | Maslul |
| --- | --- | --- | --- | --- |
| 4204 | שכונה ג' | 605-0187609 | תכנית מאושרת - אחרי רישוי | מיסוי |
| 4289 | שמשון המשחררים | 605-0184234 | תכנון סטטוטורי | |
| 4395 | יעקב אבינו - רגר | תמל/2049/א | תכנית מאושרת לפני מימוש | |
| 41539 | אורות | 605-0907691 | תכנית מאושרת לפני מימוש | רשויות |
| 41707 | וינגייט | 605-1004928 | תכנון סטטוטורי | רשויות |
| 100060 | אורן | 605-0881524 | תכנית מאושרת לפני מימוש | רשויות |
| 100061 | העיר העתיקה | 605-0450627 | תכנית מאושרת לפני מימוש | רשויות |
| 100076 | הצדיק מירושלים | 605-0991604 | תכנון סטטוטורי | רשויות |
| 5007425 | מתחם בן גוריון | תמל/2074 | תכנון ראשוני | |
| 5007429 | מתחם טוביהו הצבי | 605-1337302 | תכנון סטטוטורי | |
| 5008808 | מרכז ח"ן | 605-1154186 | תכנון ראשוני | רשויות |
| 5009131 | מרכז גילת | 605-1153691 | תכנון ראשוני | רשויות |
| 8000764 | ביאליק שמעוני | 605-1354968 | תכנון סטטוטורי | |
| 8003285 | קרן היסוד | (empty) | תכנון ראשוני | טרם הוכרז |

`Maslul=טרם הוכרז` on קרן היסוד shows the table is **not** a pure “already declared” set in practice **OBSERVED**. Domain must keep `track` as source text, not coerce every row to “declared.”

Gazette example (not this parcel): צו הכרזה lists **הצדיק מירושלים** parcels in גושים **38080, 38082, 38140** — **not 38103**.

Human map field `KishurLaMapa` → GovMap `lay=ADD_PROJECTS_UR_MUCHRAZ`. **Do not** query unpublished GovMap REST.

### National — GIS polygons

| | |
| --- | --- |
| Package | `gis_urban_renewal` |
| Resources | `officiallydeclaredprojects.zip` (declared Pinui-Binui polygons); `masterplans.zip` (neighbourhood/quarter urban-renewal **master plans**) |
| Frequency | Month, Automat **DOCUMENTED** |
| last_modified | **2026-08-01** **OBSERVED** |
| SRID on CKAN | empty **DOCUMENTED** gap — typically EPSG:2039 **INFERRED** |
| This session | Direct `data.gov.il/dataset/.../download` sometimes 200 ZIP, later **403/empty** (WAF). **Spatial join with 38103/20 not executed.** |

### National — XPLAN / מבא״ת

Already in [SOURCE_MAP.md](../architecture/SOURCE_MAP.md). Golden E2E **OBSERVED** nine layer-1 intersects for parcel 38103/20, including `605-1059401` station **אישור**. Mavat is a **human** locator (`pl_url`). Do **not** scrape; do **not** call undocumented `/rest/api/SV4/1`.

This session’s live XPLAN GET to `ags.iplan.gov.il` returned a gov.il HTML error page from this environment. Treat golden E2E + municipal plan page as the 605-1059401 evidence base.

### Government process FAQ

https://www.gov.il/he/pages/renewal_faq and https://www.gov.il/he/departments/general/mitchamim **DOCUMENTED** (gov.il 403 from this crawler on mitchamim; content previously cited in SOURCE_MAP_PHASE_3):

- Declared complexes ≠ TAMA 38 buildings.
- After plan approval the developer still needs a **building permit**.
- Economic viability is not a GIS fact.

### Be'er Sheva municipality (official engineering site)

| Page | Role |
| --- | --- |
| https://br7.complot.co.il/urbanicrenewal/ | המינהלת להתחדשות עירונית (est. 2017, with the Government Authority) |
| https://br7.complot.co.il/urbanicrenewal/renewalaerea/ | Named municipal complexes **OBSERVED** |
| https://br7.complot.co.il/urbanicrenewal/planningpolicy/תוכנית-בניינית/ | Official page for **605-1059401** |
| https://br7.complot.co.il/cityplanning/planned/ | Points to GIS / national blue lines — not a project API |

Municipal complex names **OBSERVED** on `renewalaerea`: המשחררים, מרכז אורן, אורות, מורדי הגטאות, יעקב אבינו, שז"ר, גן סיאטל, בן גוריון, וינגייט, השלום, טוביהו-הצבי, מרכז חן, הצדיק מירושלים, פסאז' שביט, ביאליק שמעוני.

**No רד"ק, no שכונה י"א.** Owner-info sessions advertised for שכונות **א', ב', ג', ד'** — not י"א.

Municipal pages sometimes name a **developer** (e.g. בן גוריון). That is municipal narrative, not a Domain Fact of “the building is in that project.” Address lists on those pages (e.g. בן גוריון, הצדיק) do **not** include רד"ק 16 **OBSERVED**.

Non-binding engineering-site disclaimer still applies **DOCUMENTED**.

---

## Machine-readable interfaces

| Interface | Protocol | Class | Production stance |
| --- | --- | --- | --- |
| CKAN `package_show` / `datastore_search` `urban_renewal` | HTTP JSON, documented | **A** | Preferred tabular collector (already designed; live persist gated) |
| CSV download of the same resource | HTTP | **A** | Same |
| `gis_urban_renewal` ZIP shapefiles | HTTP download | **A** | Preferred geometry; WAF/403 **OBSERVED** this session — need robust fetch + checksum |
| XPLAN MapServer layer 1 query | ArcGIS REST JSON | **B** | Already in production for **plans**, not as UrbanRenewalProject |
| XPLAN WFS/WMS | OGC | **B** | Available; MapServer query is the chosen contract |
| GovMap `map.html?lay=ADD_PROJECTS_UR_MUCHRAZ` | Human | **D** | Locator only |
| Unpublished `govmap.gov.il/api/*` | — | **C / UNSUPPORTED** | Forbidden (same as Phase 2) |
| Mavat HTML / `/rest/api/SV4/1` | — | **C / D** | Do not scrape |
| BR7 WordPress complex pages | HTML | **D** | Operator-assisted; not a collector |
| BR7 Complot XPA/ASMX | HTML/JSON | **C** | **Out** (accepted BR7 decision) |
| `gis.br7.org.il` | — | **E** | Unreachable in BR7 research |
| News / developer sites | HTML | **D / not official** | Claims only |

---

## Golden property result

Public identifiers only.

| Source | Association with 38103/20 or רד"ק 16 | Grain | Stage that can be stated |
| --- | --- | --- | --- |
| MOCH `urban_renewal` table | **No row** for 38103, רד"ק, or plan 605-1059401 **OBSERVED**. 14 other Be'er Sheva complexes exist. | Settlement / named complex (no parcel column) | **Cannot** say this parcel is in a declared complex from the table alone |
| MOCH GIS shapefile | **Not joined this session** (download blocked). **Expected** no polygon overlap if GIS matches the table + municipal address lists **INFERRED** | Polygon vs Parcel | Pending live intersect |
| Gazette הכרזה (הצדיק) | Other gushim, not 38103 **OBSERVED** | Listed parcels | Not this parcel |
| BR7 מתחמים pages | Named complexes; **no רד"ק**; sampled address lists exclude רד"ק 16 | Building addresses / neighbourhood | Not listed as a municipal complex |
| XPLAN 605-1059401 | **Intersects** parcel; station **אישור** (golden E2E) | Plan polygon vs Parcel | Plan **approved**; citywide framework (below) |
| XPLAN תמא/38 | Typically a national overlay; listed on municipal engineering card | Plan | TAMA 38 **plan exists**; not “this building is in TAMA 38 works” |
| BR7 municipal permits index | 0 tik / 0 bakasha (separate research) | Parcel index | Not a renewal stage |

**Honest statement today (if MOCH were collected as Empty/no spatial match after a successful GIS join):**

> Official declared-complex sources were queried; **no declared Pinui-Binui complex record was found for this parcel in SOURCE X as of T.** A citywide approved lot-renewal **plan** (605-1059401) spatially intersects the parcel; that is a planning framework, not proof this building is in an active project.

Until GIS join runs: coverage for MOCH spatial is **NotCollected** (current production) or **Failed** if download 403 is treated as transport failure — **not** NoMatch.

---

## XPLAN 605-1059401 investigation

**Confirm** the current report stance: intersection ≠ participation.

Official Be'er Sheva page **DOCUMENTED**  
https://br7.complot.co.il/urbanicrenewal/planningpolicy/תוכנית-בניינית/

| Question | Official answer |
| --- | --- |
| What is it? | תכנית התחדשות **בניינית (מגרשית)** מספר **605-1059401** |
| Purpose | How to renew the built fabric **on individual lots**; rights, extra floors, and design rules for existing buildings and for demolition-rebuild; earthquake strengthening at **single-building** scale. Complements **intensive Pinui-Binui complexes** and city-center intensification. |
| Legal hooks cited | TAMA 38 **§23**; Planning and Building Law **§70א**, **§64ב** |
| Geographic scope | **כל העיר** / כל מרחב התכנון של באר שבע **DOCUMENTED** |
| Parcel-specific project? | **No.** Citywide framework. Eligibility depends on **building age and typology** (see tracks), not on being inside a named complex. |
| Tracks | (1) מיגון ותוספות — buildings before **1992**; (2) חיזוק ועיבוי; (3) הריסה ובנייה מחדש — buildings before **1984** |
| Status (municipality) | **תוכנית מאושרת**; מסלול רשויות במימון הרשות הממשלתית להתחדשות עירונית |
| Status (XPLAN E2E) | `station_desc=אישור` |
| XPLAN name | תכנית התחדשות מגרשית באר שבע |
| In MOCH complex table? | **No** (`q=605-1059401` total 0) |

**What intersection with 38103/20 proves:** an official **approved citywide plan** named as lot-scale urban renewal has a blue line that **spatially intersects** this parcel (same as other citywide plans, e.g. 2030).

**What it does not prove:**

- This building is in a Pinui-Binui **project**
- Owners signed
- The three tracks **apply** to this building (need construction year / floors / units — not in XPLAN intersection)
- A permit was issued under the plan
- MOCH declaration

The report’s name-heuristic group `renewal-named` (because the title contains “התחדשות”) is **display only**. Official evidence says: keep it in **planning**, never promote it to `UrbanRenewalProjectIdentity`.

News articles describing the same plan are **not** used as Facts.

---

## Process families

Keep family and milestone **orthogonal**. Do **not** invent one ladder.

| Family (working names, not implemented enums) | Typical official source | Grain |
| --- | --- | --- |
| `PinuiBinuiDeclaredComplex` | MOCH table + declared GIS; 2016 law §14 | Complex polygon / named מתחם |
| `PinuiBinuiMunicipalComplex` | BR7 `renewalaerea` pages (may precede or lag declaration) | Named complex + address lists |
| `LotBuildingScaleRenewalPlan` | XPLAN 605-1059401; municipal בניינית page | Citywide plan |
| `Tama38NationalPlan` | XPLAN תמא/38 | National plan overlay |
| `NeighbourhoodRenewalPolicy` | Municipal policy PDFs / info sessions for שכונות א–ד | Neighbourhood |
| `CityMasterPlan` | e.g. 605-0145763 באר שבע 2030 | City |

`Maslul` רשויות vs מיסוי vs טרם הוכרז is a **track on a complex**, not a separate family.

---

## Status / milestone vocabulary

### MOCH `Status` (open Hebrew strings) **OBSERVED**

Examples: `תכנון ראשוני`, `תכנון סטטוטורי`, `תכנית מאושרת לפני מימוש`, `תכנית מאושרת - אחרי רישוי`.

Also: `TaarichHachraza`, `Bebitzua` כן/לא, `SachHeterim` (count string, often empty), `ShnatMatanTokef`.

Store as **source text**. Do not map onto a universal lifecycle.

### XPLAN `station_desc`

Open vocabulary (אישור, הפקדה, …). Already used for **plans**.

### Municipal complex pages

Different wording **OBSERVED** (e.g. “הומלץ בועדה המקומית להפקדת התכנית בותמל”, “לקראת הפקדת התכנית”). Not the same code list as MOCH `Status`.

### Not observed as official structured fields for this parcel

Permit application / issued permit / construction as **renewal stages** (BR7 permit index empty; TLV GIS is another city).

---

## Spatial semantics

| Relation | Can support | Cannot support |
| --- | --- | --- |
| Parcel **Intersects** declared-complex polygon | Official complex geometry overlaps this cadastral parcel | Statutory “the apartment is in the project”; owner consent; completeness of the polygon |
| Parcel **Within** / fully contained | Stronger geometric inclusion | Same legal over-claims |
| Address string on a municipal complex page | That the municipality **published** that address in that complex’s list | Cadastre identity; SubParcel 8 |
| Parcel **Intersects** citywide plan 605-1059401 | Plan overlay exists | Building eligibility or project participation |
| Parcel **Intersects** TAMA 38 | National plan overlay | That TAMA 38 works are underway |
| Point-in-polygon of a geocoded address | Weaker than cadastral polygon | Do not prefer over SOI parcel |

Golden parcel geometry (SOI `Parcels_ITM`, EPSG:2039) is already validated separately. Use **parcel polygon ∩ complex polygon**, not address geocode, for MOCH GIS.

`ST_Intersects ≠` statutory participation. Existing Finding `OfficiallyDeclaredUrbanRenewalComplexSpatiallyOverlapsParcel` is the correct grain **if** a polygon match exists. Do not add `PropertyIsInUrbanRenewalProject`.

---

## Coverage / absence semantics

| State | MOCH table + GIS (when live) | XPLAN plans | BR7 complex HTML |
| --- | --- | --- | --- |
| **MatchFound** | ≥1 declared (or table) complex whose **polygon** intersects the parcel, or (weaker) table-only if GIS missing — prefer GIS | Plan feature intersects | Operator recorded a page listing this address |
| **CollectedNoMatch** | Successful download + query; **zero** intersecting polygons (and optionally zero table hits for this settlement that GIS confirms miss) | Successful query; plan not in intersect set | Not used as automated NoMatch (HTML not a query contract) |
| **Failed** | HTTP 403/empty ZIP, parse error, missing PRJ | XPLAN transport error | Page fetch error |
| **NotCollected** | Current production (`Empty` / gated `LiveMoch`) | N/A if planning ran | Default |

**Empty table search for 38103 is not enough for NoMatch** because the table has **no parcel column**. NoMatch requires **successful GIS intersect** (or an official parcel list like a gazette צו that enumerates gush/parcel).

Source-scoped absence:

> No official declared Pinui-Binui complex polygon intersecting parcel 38103/20 was found in MOCH GIS as of T.

Not:

> There is no urban renewal.

Citywide plan intersection must **not** be described as a complex match.

---

## Authority hierarchy

1. **Government Urban Renewal Authority / MOCH declared complexes** (table + GIS + gazette צו) — authoritative for **declaration / named מתחם / track**.
2. **מינהל התכנון (XPLAN / מבא״ת)** — authoritative for **plan identity and planning station**.
3. **Local planning committee / Be'er Sheva renewal administration** — authoritative for **local policy and municipal complex pages**; non-binding HTML copy; may list complexes before/without MOCH row.
4. **Developer / marketing / news** — Claims only.

A planning authority can say a **plan is approved** while MOCH says **no declared complex** on this parcel. Both can be true (this golden case).

---

## Potential Facts

Do **not** implement. No `UrbanRenewal = true`.

| Fact | Source fields that exist | Proves | Does not prove |
| --- | --- | --- | --- |
| `UrbanRenewalProjectIdentity` | `MisparMitham`, `ShemMitcham`, `SemelYeshuv`, `Maslul`, locators | A named official complex exists in the ministry table | This unit participates |
| `UrbanRenewalProcessFamily` | Derived **only** from source class (declared GIS vs lot-plan vs TAMA 38), not from the word התחדשות in a plan title | Which **program family** the record belongs to | Milestone |
| `UrbanRenewalOfficialStatus` | MOCH `Status`, `Bebitzua`, `TaarichHachraza` | Ministry-published status **text** as of resource date | “Approved” in the XPLAN sense; permit |
| `UrbanRenewalObservedMilestone` | Only if a **specific** official field maps (e.g. `Bebitzua=כן`, or XPLAN `station_desc` on a **complex’s** plan number `MisparTochnit`) | That field | A universal ladder |
| `UrbanRenewalSpatialAssociation` | GIS intersect method, SRID, predicate | Parcel Intersects / Within complex polygon | Statutory applicability |
| Existing `PlanIdentity` + intersect | XPLAN 605-1059401 | Approved citywide lot-renewal **plan** overlaps parcel | Project participation |

Provenance: resource id, `last_modified`, collector/parser versions, shapefile hash, predicate, coverage state.

---

## Claims vs Facts

Seller Claim: **"הבניין בפינוי-בינוי."**

| Official evidence | Later assessment (not implemented here) |
| --- | --- |
| No MOCH GIS intersect; not on municipal address lists | `NotSupportedByCollectedEvidence` **if** GIS query succeeded |
| GIS intersect with a declared complex | `PartiallySupported` — parcel overlaps a declared complex; **not** “the building is underway” |
| Only 605-1059401 intersect | **Not** support for Pinui-Binui; at most a related **plan framework** — must not verify a פינוי-בינוי claim |
| Municipal page lists this address, MOCH has no row | Related municipal narrative; still not MOCH declaration |
| Plan deposited/approved for a **named complex** that includes the parcel | Supports planning milestone, not “everyone signed” |
| Developer website | Remains a Claim |

Do **not** implement seller-claim findings in this slice. Phase 3 already sketched `UrbanRenewalClaim` assessments as case-private.

---

## Be'er Sheva-specific sources

They **add** named complex pages, address lists, and the official 605-1059401 explanation that national XPLAN names do not spell out.

They do **not** replace MOCH for declaration. They are **not** a documented GIS permit/renewal FeatureServer. GIS city layers remain **E/unreachable**. HTML complex pages are class **D**.

Value beyond XPLAN: distinguish **citywide lot plan** vs **named Pinui-Binui מתחם**. XPLAN alone cannot do that (name heuristic is unsafe).

---

## Licensing / legal

**Not legal advice.**

| Item | Note |
| --- | --- |
| data.gov.il default licence (updated 30/08/2025) | Worldwide, royalty-free, **commercial and non-commercial** copy/adapt; **attribution** of source; no misleading presentation; no official endorsement; data “as is”; official gazettes prevail on conflict **DOCUMENTED** |
| CKAN `license_id=other-open` on MOCH packages | Attached vs default — **LEGAL REVIEW REQUIRED** |
| Paid-report republication / platform-shared cache | **LEGAL REVIEW REQUIRED** (already the LiveMoch gate) |
| Attribution in customer PDF | Required if licence applies; wording **LEGAL REVIEW REQUIRED** |
| BR7 HTML | Personal-use / non-binding (BR7 research) — **LEGAL REVIEW REQUIRED** |
| Crossing MOCH GIS with Tabu owners | Forbidden by data.gov privacy clause **DOCUMENTED** |
| XPLAN ToS | Existing Phase 2 persist gate |

Live MOCH must stay off until that review clears. This research does **not** lift the gate.

---

## Recommended acquisition strategy

| Source | Mode |
| --- | --- |
| MOCH CKAN table + GIS ZIP | **Automated official collector** — **after** legal review (already designed; not live) |
| XPLAN layer 1 | **Already automated** for plans; do not repurpose as project identity |
| GovMap / Mavat | **Manual / locator** |
| BR7 complex pages / 605-1059401 policy page | **Operator-assisted** capture if a case needs municipal address-list evidence |
| BR7 XPA | **Not viable** (accepted) |
| News / developers | **Not viable** as Facts |

Golden parcel: run live MOCH GIS when unblocked; expect **CollectedNoMatch** for declared complexes; keep 605-1059401 as **planning**.

---

## Proposed implementation slice

**Describe only.**

1. Legal review of MOCH `other-open` + data.gov licence vs paid reports (existing gate).
2. If approved: implement `LiveMoch` provider (CKAN + shapefile intersect with SOI parcel), checksum ZIP, map `Status`/`Maslul` as source text, coverage **Failed vs NoMatch**.
3. Golden E2E with LiveMoch: likely zero complex intersects; snapshot states source-scoped NoMatch; **do not** open a customer “התחדשות” project section that implies participation.
4. Do **not** treat `renewal-named` XPLAN titles as `UrbanRenewalProjectIdentity`. Optional later: stop grouping citywide frameworks with project language (report copy only, after approval).
5. Do **not** scrape BR7 complex HTML. Do **not** integrate BR7 permits. Do **not** implement new claim findings.

---

## Open questions

1. Live shapefile SRID and join field to `MisparMitham`.
2. Repeat GIS download from a stable network (WAF).
3. Whether `Maslul=טרם הוכרז` rows should be excluded from “declared” Facts.
4. Whether municipal address lists can ever be operator-ingested without implying PlatformShared HTML.
5. Building-year eligibility for 605-1059401 tracks — no official machine source found for this building.
6. Masterplans ZIP vs declared ZIP: which polygons to intersect first (declared only for Pinui-Binui Facts).
7. XPLAN `ags.iplan.gov.il` HTML error from this research host vs working E2E collector.

---

## Evidence / URLs

| URL | Role | Class |
| --- | --- | --- |
| https://data.gov.il/api/3/action/package_show?id=urban_renewal | Package | A |
| https://data.gov.il/api/3/action/datastore_search?resource_id=f65a0daf-f737-49c5-9424-d378d52104f5 | Table query | A |
| https://data.gov.il/api/3/action/package_show?id=gis_urban_renewal | GIS package | A |
| https://data.gov.il/he/terms-of-use | Licence | A |
| https://ags.iplan.gov.il/arcgisiplan/rest/services/PlanningPublic/Xplan/MapServer/1/query | Plans | B |
| https://mavat.iplan.gov.il/ | Human plan file | D |
| https://www.gov.il/he/pages/renewal_faq | Process FAQ | D |
| https://www.gov.il/he/departments/general/mitchamim | Authority complexes page | D |
| https://br7.complot.co.il/urbanicrenewal/ | Municipal administration | D |
| https://br7.complot.co.il/urbanicrenewal/renewalaerea/ | Municipal complex list | D |
| https://br7.complot.co.il/urbanicrenewal/planningpolicy/תוכנית-בניינית/ | Official 605-1059401 page | D |
| https://data.gov.il/he/datasets/ministry_of_housing/urban_renewal | Human dataset | A/D |

---

## STOP

No collector, UrbanRenewal Facts, Findings, report integration, municipal permit integration, transactions, CBS, valuation, Discovery Report, Building Media, Vertex, OSINT, OCR, or Phase 6 is authorized by this document.
