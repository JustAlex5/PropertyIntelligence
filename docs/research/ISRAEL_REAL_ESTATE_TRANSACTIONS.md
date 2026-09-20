# Israel real-estate transaction history — research

**Status:** Research only. **Not** an implementation plan. **Not legal advice. Not a valuation.**  
**Observed:** 2026-09-20.  
**Golden public target:** Gush **38103** / Parcel **20** / address **רחבת רד"ק 16, באר שבע**. No Tabu, owner, or customer data.

This document asks whether Property Intelligence can provide **authoritative, reproducible historical reported-sale information** for this property/building/parcel from **official Israeli sources**.

It does **not** authorize collectors, new Fact types, Findings, statistics, ReportSnapshot sections, PDF/report wiring, comparable selection, CBS integration, or valuation.

Evidence-class labels (same as [SOURCE_MAP_PHASE_3.md](../architecture/SOURCE_MAP_PHASE_3.md)):

| Label | Meaning |
| --- | --- |
| **DOCUMENTED** | Publisher describes the interface or page |
| **OBSERVED** | Fetched/inspected 2026-09-20 (or cited from a dated official report) |
| **INFERRED** | Reasonable engineering reading |
| **UNSUPPORTED / RESEARCH ONLY** | Must not be a production dependency |

Uncertain commercial reuse, caching, server-side automation, or republication in paid reports is marked **LEGAL REVIEW REQUIRED**.

Do **not** treat “transaction history” as market value.

---

## Executive summary

**Modest, source-scoped improvement is possible. Authoritative unit-level sale history and valuation are not.**

Israel has a **statutory public land-transaction database** (סעיף 105א לחוק מיסוי מקרקעין; תקנות מאגר מידע, תשס"ג-2003). The responsible authority is **רשות המסים**. A record is a **reported sale of a right in land** (מכירה רגילה), typically from a §73 declaration, **without buyer/seller identity**. It proves:

> An official source contains a reported real-estate transaction with reported date T and consideration P (declared, or as later determined by the director/court), for cadastral keys and a sold share as published.

It does **not** prove market value, asking price, investment quality, or that the consideration was paid in full.

Two public websites exist and **do not agree**:

1. **מאגר מידע נדל"ן** (רשות המסים) — the statutory public database, currently reached via `nadlan.taxes.gov.il`. **OBSERVED 2026-09-20:** the live search app returned **“המערכת סגורה עקב תחזוקה”**. No 38103/20 rows were retrieved from ITA this session.
2. **אתר הנדל"ן הממשלתי** (`nadlan.gov.il`, מפ"י) — a **cleaned / standardized / filtered** republication of ITA deals plus other government layers. Homepage and About **DOCUMENTED** gush/parcel search. This session’s free-text search did **not** complete a selectable GovMap hit, so **no deal table was OBSERVED** for 38103/20 here either.

There is **no** data.gov.il / CKAN resource of ITA deals **OBSERVED** (CKAN org `taxes-authority` has customs datasets only). Community REST wrappers around `nadlan.gov.il/Nadlan.REST/...` are **class C / UNSUPPORTED**.

The 2025 State Comptroller report (אוקטובר 2025) found: ~**903,858** Tabu condominium units missing from כרמ"ן; large error rates in area/rooms/floor/year; **no unique national property identifier**; and **materially different search results** between the two public sites. ITA ToS-equivalent regulations reserve all rights and say publication is **not** confirmation of truth. `nadlan.gov.il` terms **DOCUMENTED** forbid scraping, unauthorized APIs, commercial non-personal reuse, building a database, and even screenshots without written permission.

**Automation recommendation:** operator-assisted (manual official search) until legal review. **Not** an official automated collector.

A future product slice, if ever approved, can store **ReportedPropertyTransaction** Facts at **Parcel** grain with provenance, keep nearby market context separate, and never emit MarketValue / “good deal” / CBS-implied appreciation of *this* unit.

---

## Official authority

| | |
| --- | --- |
| Statute | חוק מיסוי מקרקעין (שבח ורכישה), התשכ"ג-1963 **§105א** **DOCUMENTED**: the director *may* keep a public information database of sales of rights in land, **provided it does not include identifying details of the parties**. |
| Regulations (contents) | תקנות מיסוי מקרקעין (שבח, מכירה ורכישה) (מאגר מידע), התשס"ג-2003 **DOCUMENTED** |
| Regulations (access) | תקנות מיסוי מקרקעין (שבח, מכירה ורכישה) (תנאים למסירת מידע), התשס"ג-2003 **DOCUMENTED** |
| Reporting duty | §73: seller and buyer must file a declaration within **30 days** of the sale **DOCUMENTED** (gov.il טופס 7000 page). Secondary 50-day figures are outdated. |
| Internal file | **כרמ"ן** (כרטסת מחירי נדל"ן) + transaction file, together “קובץ הכרמ"ן”, maintained by ITA since ~1991 **DOCUMENTED** (State Comptroller Oct 2025). This is the **internal** tax file. The **public** database is a regulated extract of *regular sales* from 1998 onward. |
| Not an authority for | Cadastre (Tabu / SOI); statutory plans (XPLAN); building permits; appraisal; CBS indices (CBS *uses* ITA deals, it does not publish this parcel’s history). |

**What a public record represents**

תקנה 1 defines **מכירה רגילה**:

- a sale **for consideration** between a willing seller and willing buyer, **or**
- a non-consideration transfer for which the director set a sale value for tax,
- **except** fully tax-exempt transfers under §§60, 61(א), 62, 64–69 (typical family gifts and similar exemptions).

So the public database is **not** “every change of ownership.” Inheritances, many intra-family gifts, some divorce transfers, and parcelation without a taxable sale are **out of scope** **DOCUMENTED** (regulations + Comptroller). Absence from the public site is **not** “this apartment was never sold.”

**Coverage / documented limitations**

| Limitation | Source |
| --- | --- |
| Regular sales from **tax year 1998** onward | תקנה 2(א) |
| No party identifiers | §105א |
| Director may **limit a query to fewer than 150 sales** | תקנה 4(ב) תנאים למסירת מידע; Comptroller **DOCUMENTED** ITA site still caps **150 results per search** |
| Publication is **not** confirmation of truth | תקנה 4(ג) |
| **All rights in the information reserved to the director** | תקנה 4(ד) |
| Original access channel was computer-to-computer query with a **fee** (10 ₪ per 12 sales, CPI-linked) | תקנה 5. The current gov.il service page says the web service is **free**. Whether the fee regulations still constrain bulk/commercial reuse is **LEGAL REVIEW REQUIRED**. |
| Physical attributes (area, rooms, year) are optional director additions, as held in the tax file | תקנה 3 |
| ITA itself says data are **taxpayer-declared** and not fully audited | Comptroller / ITA response **DOCUMENTED** Oct 2025 |

**Update / freshness**

- Legal reporting window: **30 days** after sale **DOCUMENTED**.
- Appearance in the public UI is later: processing, assessment, and (for `nadlan.gov.il`) מפ"י טיוב/סינון. No published SLA **DOCUMENTED** gap.
- Corrections/amended assessments exist inside ITA (תיקון שומה). How/whether they replace a public row vs add a row is **not** a documented public contract **DOCUMENTED** gap.
- `nadlan.gov.il` About **DOCUMENTED**: sources update at **different cadences** and the site **may contain internal contradictions**.

---

## Official sources

### A. מאגר מידע נדל"ן — Israel Tax Authority

| | |
| --- | --- |
| Authority | רשות המסים בישראל |
| Gov.il service | https://www.gov.il/he/service/real_estate_information **DOCUMENTED** (updated 09.06.2024) |
| English twin | https://www.gov.il/en/service/real_estate_information **DOCUMENTED** |
| Stated purpose | “מידע על מכירת זכויות במקרקעין, שבוצעו בארץ על פי פילוחים שונים” |
| Who | Open to the public, free **DOCUMENTED** on the service page |
| Query keys on the service page | Place of the deal **or** gush/parcel; property type (e.g. agricultural land, building) |
| Live app (this session) | https://nadlan.taxes.gov.il/svinfonadlan2010/startpageNadlanNewDesign.aspx **OBSERVED 2026-09-20:** title `רשות המסים`; heading **`המערכת סגורה עקב תחזוקה,עמכם הסליחה`** |
| Class | Human UI: **D**. No documented public JSON/CSV API **OBSERVED**. |

This is the **statutory** public database. It is the first-choice official source for “what did ITA publish about reported sales?”

A **different** ITA service, **בדיקת נכסים במקרקעין** (https://www.gov.il/he/service/testing-real-estate-assets), requires **רב"א 3** login and is an asset-register lookup, not the public deal database. **Do not reverse engineer it.**

### B. אתר הנדל"ן הממשלתי — Survey of Israel (מפ"י)

| | |
| --- | --- |
| Operator | המרכז למיפוי ישראל **DOCUMENTED** (About + terms). Contact `Nadlan@mapi.gov.il` **OBSERVED**. |
| Mandate | Government decision **דר/10** 3/6/2013 “שיפור מסד הנתונים הממשלתי אודות שוק הנדל"ן” **DOCUMENTED** on About. Comptroller also cites decision **374** of 12.6.2013. |
| URL | https://www.nadlan.gov.il/ **OBSERVED** |
| What it is | **Not** a raw dump of ITA. About **DOCUMENTED**: data that underwent **טיוב, תקנון וסינון** from several ministries. Comptroller **DOCUMENTED**: ITA deals + Tabu + חוק המכר (דירות) developer declarations, synced to GovMap. Example of טיוב: building year may be replaced by the **most frequent reasonable year in that building**. |
| Search modes **DOCUMENTED** | Map, free text, **gush/parcel**, neighborhood, address |
| Class | Human UI: **D**. Map SDK: GovMap JS (`govmap.api.js`) **OBSERVED** in page source. Community JSON: **C / UNSUPPORTED**. |

**Do not treat A and B as the same source.** Comptroller sample (22.1.2025): street “היידן” Ashdod — ITA 5 deals vs מפ"י 3; “הרצל אשדוד” — ITA 29 rows vs מפ"י 3. Using B as if it were A silently drops rows.

### C. data.gov.il / CKAN

CKAN org `taxes-authority` **OBSERVED 2026-09-20:** 4 packages, all **customs**, none land deals.  
Queries `עסקאות`, `נדלן`, `מחירי דירות`, `מיסוי מקרקעין`, `כרמן` returned **0** relevant housing-transaction datasets.

**No class A bulk download of ITA deals exists on data.gov.il today.**

### D. CBS (boundary only)

See [CBS boundary](#cbs-boundary). Publications are official **indices / city averages**, not this parcel’s history.

---

## Human search workflow

### ITA מאגר מידע נדל"ן (preferred statutory source)

1. Open https://www.gov.il/he/service/real_estate_information.
2. Follow **לכניסה למערכת** to `nadlan.taxes.gov.il/.../startpageNadlanNewDesign.aspx`.
3. **This session:** stop — maintenance page. Re-try later; do not scrape a substitute.
4. When open (DOCUMENTED by gov.il + Comptroller): search by **settlement / address** or **gush and parcel**, plus property type; optionally date/value/rooms/area/year filters (secondary descriptions; not re-observed this session).
5. Prefer **gush/parcel** over address (corner buildings, alias street names). Comptroller: ITA street search is **order-sensitive** (“אלברט קמי” ≠ “קמי אלברט”).
6. If the result set may exceed **150**, narrow the query (date, type). A 150-row page is **not** proof of completeness.

### מפ"י nadlan.gov.il (filtered republication)

1. Open https://www.nadlan.gov.il/.
2. Search gush/parcel or address via the GovMap-backed box (“הקלד כתובת / שם רחוב / שם ישוב” **OBSERVED**).
3. Select a **suggestion** (free-text Enter without a hit does nothing **OBSERVED** this session).
4. Read the deals table. Documented/secondary column set: serial, address, area m², deal date, deal price, **gush/parcel/sub-parcel**, property type, rooms, floor, “מגמת שינוי”.
5. Treat missing rows vs ITA as **filter/טיוב**, not as “ITA has no such deal.”

**This session OBSERVED:** typing `רחבת רדק 16 באר שבע` and submitting did **not** open a deals view. That is a **Failed/incomplete UI observation**, not CollectedNoMatch.

---

## Golden property result

**Query keys used:** Gush 38103, Parcel 20, public address רחבת רד"ק 16, באר שבע. No owner names, no Tabu PDF, no customer report.

| Attempt | Result 2026-09-20 |
| --- | --- |
| ITA `startpageNadlanNewDesign.aspx` | **Failed:** system closed for maintenance. **No rows.** |
| `nadlan.gov.il/?search=38103%2020` | Homepage only; query string did **not** auto-run a gush/parcel search **OBSERVED**. |
| `nadlan.gov.il` free-text address | No selectable autocomplete hit; no deals table **OBSERVED**. |
| data.gov.il ITA deals | **No dataset.** |

**Therefore this research does not list reported prices, dates, or areas for 38103/20.** Inventing them from commercial portals would violate the official-source rule.

**What can still be said about identity, without a live deal table:**

- 38103/20 is a **multi-unit parcel** (prior golden work established a registered SubParcel on this parcel). A successful **parcel** query, when the sites are up, will almost certainly return **building/parcel-level** sales of many units, not “the history of apartment X.”
- Same address ≠ same unit. Same parcel ≠ comparable apartment. SubParcel ≠ apartment number (even though Comptroller used תת-חלקה ≥ 1 as a *sample filter* for condominiums).
- A later live observation must record **which site**, **exact query**, **timestamp**, and **row grain** (parcel vs subparcel vs address).

Coverage for the golden case **today** in Property Intelligence remains **NotCollected** (no collector). This research session’s live ITA attempt is **Failed** (maintenance), not CollectedNoMatch.

---

## Available fields

Distinguish **statutory public fields**, **optional tax-file fields**, **UI fields**, and **not published**.

### Statutory public database (תקנה 2) — DOCUMENTED

| Field | In public DB? |
| --- | --- |
| Registration details of the land (`פרטי הרישום`) | Yes — gush/parcel; תת-חלקה is part of registration practice but **not named separately** in תקנה 2 |
| Settlement name | Yes |
| Sale day (§19) | Yes |
| Sale value as **declared**, or as **determined by the director or a court** | Yes |
| **Share of the right sold** | Yes |
| Classification: דירת מגורים / בנין / קרקע / משק חקלאי / בנין תעשיה | Yes |
| Buyer / seller identity | **No** (statute) |
| Transaction UUID | **Not in the regulations** |

### Optional (תקנה 3) — director *may* add from the tax file

Area, rooms, “and the like.” These are **not** guaranteed complete or audited.

### ITA declaration form (internal; Comptroller summary of the online form) — DOCUMENTED as *filed*, not as *published*

Gush, parcel, sub-parcel, address; building (floors, unit count, year, elevator, parking); unit (floor, rooms, registered area, actual use, mamad); deal day and value. Party identities are filed and **must not** be stored from this research.

### Public UI fields — ITA site

Not re-observed this session (maintenance). Secondary + Comptroller: search/result surfaces include property type, address parts, gush/parcel/sub-parcel, area, rooms, floor, year, sale day, declared/estimated value, sold share, notes. **Treat as DOCUMENTED-by-Comptroller / secondary until the ITA UI is open.**

### Public UI fields — nadlan.gov.il table (Comptroller screenshots 22.1.2025 + site chrome)

| Column | Status |
| --- | --- |
| Serial number in the result page | UI only; **not** a stable transaction id **INFERRED** |
| Address | Observed in site chrome / Comptroller |
| Area m² | Observed in site chrome / Comptroller |
| Deal date | Observed |
| Deal price | Observed |
| Gush / parcel / **sub-parcel** | Observed in site chrome |
| Property type | Observed |
| Rooms | Observed |
| Floor | Observed |
| “מגמת שינוי” | **INFERRED** site-computed trend; not a statutory field; do not promote to a Fact |

**Inferred / not a source field:** price per m², “same unit as last sale”, neighborhood median, CBS index change, investment yield.

---

## Identity / granularity

| Target | Can a public deal row bind to it? |
| --- | --- |
| **Parcel** (38103/20) | **Best official join.** Gush+parcel is a statutory public field. Still **many units** on one parcel. |
| **SubParcel** | Sometimes present in UI. Comptroller: ITA often lacks תת-חלקה at filing time; there is **no unique national property id**. Never assume SubParcel = apartment door number. Join to Tabu SubParcel only when both sides have a value **and** the Fact payload keeps the uncertainty. |
| **Address** | Building-level at best. Corner buildings, aliases, and ITA street-token order bugs **DOCUMENTED**. Same address ≠ same unit. |
| **Building** | **INFERRED** as the practical grain of most successful gush/parcel queries. |
| **Registered unit (this customer’s SubParcel)** | **Not reliable** from transactions alone. Requires Tabu identity **plus** a matching תת-חלקה on the deal, which is frequently missing or wrong. |

Comptroller **DOCUMENTED** further identity traps:

- **Partial-right sales:** each seller’s share is a **separate row** (date, share, consideration, gush/parcel/sub-parcel). One economic event → many rows. One of those rows may carry the “extended” physical attributes.
- **Parcelation:** gush/parcel/sub-parcel **change**; old ITA rows stay on old keys; מפ"י cannot always link pre/post geometry.
- **Inheritances / some divorce transfers / self-build on own land:** no public deal row, even though Tabu ownership changed.

**Never** roll parcel deals up as “this apartment’s history.”

---

## Machine-readable interfaces

| Candidate | Class | Notes |
| --- | --- | --- |
| חוק + תקנות | A | Legal contract of *what* may be published, not an HTTP API |
| gov.il service pages | A / D | Describe the human service |
| ITA ASPX search UI | D | Official; **OBSERVED** down for maintenance this session |
| `nadlan.gov.il` HTML UI | D | Official filtered view; GovMap geocoder |
| GovMap JS API as used by the site | E / prior UNSUPPORTED | Page loads `https://www.govmap.gov.il/govmap/api/govmap.api.js` **OBSERVED**. Unpublished GovMap `/api/real-estate/*` already marked **UNSUPPORTED** in [REAL_PROPERTY_RESOLUTION_RESEARCH.md](../architecture/REAL_PROPERTY_RESOLUTION_RESEARCH.md). |
| data.gov.il CKAN ITA deals | — | **Not present OBSERVED** |
| CBS Price Statistics Monthly PDFs / tables | A | Indices and averages only — [CBS boundary](#cbs-boundary) |
| Community `Nadlan.REST/Main/GetDataByQuery`, `GetAssestAndDeals` | **C** | Documented only in gists/SO/scrapers. **Do not build on class C.** |
| Authenticated ITA “בדיקת נכסים” (רב"א 3) | D / protected | **Do not reverse engineer** |
| Commercial republishers (Nadlan Center, pynadlan, etc.) | Informal / not official | Out of scope |

**Do not build on class C.** **Do not scrape class D.**

---

## Transaction semantics

Prefer:

> On date *T*, official source *S* (ITA public database **or** מפ"י filtered site — name which), in response to query *Q*, published a **reported sale of a right in land** with consideration *P*, sold share *σ*, cadastral keys *G/P[/SP]*, and optional physical attributes as displayed.

That is a **ReportedPropertyTransaction**, not:

- MarketValue / EstimatedValue / “worth”
- Asking price
- Amount actually paid (declared consideration; director may later substitute a determined value)
- That the contract closed, was registered in Tabu, or is legally valid
- That *this unit* sold (unless subparcel match is explicit)
- Investment quality / “good deal” / under/over-priced
- CBS-quality-adjusted price change of this dwelling

Declared vs determined value: if the UI shows both, store both; do not silently prefer the higher/lower. ITA may assess לפי מיטב השפיטה; the public field is whichever value the regulations say is in the file.

---

## Area / price-per-m² semantics

Area on a deal row is **declared registered/built area from the tax form**, optionally published under תקנה 3. It is **not** a surveyor’s net/gross certificate.

Comptroller **DOCUMENTED** quality:

- **80,556** repeat sales of the “same” asset with **≥20 m²** area difference between reports.
- Hundreds of thousands of rows with **0 floors**, **0 units in building**, unknown/wrong year.
- Area vs rooms often implausible.

**Deterministic `price / area` is allowed only when all of these hold:**

1. Area is present, numeric, and **> 0**.
2. Sold share is **100%** (or the consideration is clearly the full-rights equivalent — the public file usually is share-specific; **do not** inflate).
3. The Fact payload still stores raw price and raw area separately.
4. The statistic is labeled **reported price per declared m²**, not market price per m².

If area is missing, zero, or inconsistent across rows that would otherwise be “the same” unit: **do not compute**; record `areaUnavailable` / `areaInconsistent` as analysis metadata, not by deleting the Evidence.

---

## Deduplication / corrections

| Topic | Finding |
| --- | --- |
| Stable public transaction id | **Not documented.** Result serial numbers are page-local **INFERRED**. |
| Duplicate rows | Partial-right filings **must** remain separate. Date+price match is **not** identity. |
| Corrections | ITA amends assessments internally. Public replace-vs-append semantics **unknown**. Treat later collections as new Evidence; supersede Facts by provenance rules, do not mutate snapshots. |
| Cancellations | Not a documented public flag **DOCUMENTED** gap. |
| One economic event, many rows | Comptroller: multiple sellers → multiple rows; one row may carry extra physical fields. |
| ITA vs מפ"י | Different row sets. Dedup **across sites** is not defined; pick a **primary source** (ITA statutory DB) and treat מפ"י as a **filtered view**, or store both with `sourceSystem`. |

Never deduplicate only because date + price match.

---

## Coverage semantics

| State | Meaning for this source |
| --- | --- |
| **MatchFound** | The chosen official interface returned ≥1 deal row for the **exact query** (gush/parcel and/or address as recorded) at retrieval time. |
| **CollectedNoMatch** | The interface **successfully answered** and returned **zero** rows for that query. Scoped: “ITA public search for gush 38103 parcel 20 on 2026-09-20 returned no rows,” **not** “no apartment here was ever sold.” Exempt transfers and pre-1998 sales will look like NoMatch. |
| **Failed** | Transport/maintenance/WAF/timeout/parse error. **This session’s ITA attempt is Failed.** Do not convert Failed to NoMatch. |
| **NotCollected** | Collector never invoked (current product). Report must omit a transaction section rather than imply emptiness. |

150-row truncation: if the UI hits the cap, coverage is **Failed** or a dedicated `Truncated` — **not** a complete MatchFound. **INFERRED** product rule; confirm when ITA is up.

---

## Descriptive statistics

**Do not implement.** If source semantics later support them, they remain **descriptive** at a declared grain:

Safe *candidates* (Parcel grain, ITA primary, full-rights rows only, valid area where used):

- Transaction **count** (rows, and separately “economic events” only if a documented grouping exists — today it does not)
- **Median** reported consideration
- **Median** reported ₪/declared-m² (only with [area rules](#area--price-per-m²-semantics))
- **Min/max** reported consideration (range), with outliers **kept in Evidence**
- **Most recent** reported sale date in the result set
- Optional: count in a stated window (e.g. last 36 months) vs earlier window — still not “the market went up”

Unsafe / forbidden as product claims:

- Mean without showing skew
- Quality-adjusted hedonic value (that is CBS’s job, at district grain)
- Forecast, AVM, “fair price”, investment yield
- Statistics on a **unit** unless SubParcel match is explicit and complete

---

## Outliers / eligibility

Do **not** drop unusual prices because they differ from the median.

Retain source Evidence. A future statistics layer may mark a row **ineligible** for a *specific* statistic with an explicit reason, for example:

- sold share < 100%
- area missing/zero/inconsistent
- classification is land or commercial while the case is a dwelling
- ITA vs מפ"י filter already removed it (then it was never in that source)

מפ"י טיוב **already** silently drops/alters rows. If we ever use מפ"י, the Fact must say `filteredBySource=true`. Prefer ITA raw public rows for due diligence.

---

## Exact property vs nearby market

Keep two products conceptually separate:

1. **Property / Parcel Transaction History** — rows whose cadastral keys match the case parcel (and, only if justified, SubParcel).
2. **Nearby Market Context** — other published deals in a stated geography (street, neighborhood, settlement). **Do not call them comparables.** Comparable selection is a separate future problem (adjustments, legal appraisal standards).

A citywide or street search that happens to include 38103/20 is **not** “exact-property history.”

---

## CBS boundary

CBS **Index of Prices of Dwellings** **DOCUMENTED**:

- Source: ITA כרמ"ן / capital-gains deal file (plus other files).
- Quality-adjusted (hedonic), new + second-hand.
- Published **nationally** and by **six districts** (Jerusalem, North, Haifa, Center, Tel Aviv, South). Be'er Sheva sits in **South**.
- **Table 2.2** publishes **average** dwelling prices by district, **large cities** (including **באר שבע / סמל 9000**), and room-size groups — **not** this building.
- Methodology PDF: https://www.cbs.gov.il/he/publications/Madad/DocLib/2025/price12aa/aa1_1_e.pdf
- data.gov.il `lamas` packages **OBSERVED** this session: localities, census, accidents — **no** dwelling-price index resource.

**Do not implement CBS.** Never infer this property’s price path from a national, district, or city index. Comptroller: CBS index quality is itself harmed by ITA data defects and unreported contractor financing deals.

CBS is a possible later **market-context** layer with its own Evidence chain. It is not transaction history.

---

## Licensing / legal

**Not legal advice.**

### ITA public database

| Item | Status |
| --- | --- |
| Statutory publication without party identities | DOCUMENTED §105א |
| “Delivery is not confirmation of truth” | DOCUMENTED תקנה 4(ג) |
| All rights reserved to the director | DOCUMENTED תקנה 4(ד) |
| Director may set use conditions and protect the file | DOCUMENTED תקנה 2 תנאים למסירת מידע |
| Fee schedule still in force vs free website | **LEGAL REVIEW REQUIRED** |
| Caching ITA rows as PlatformShared for other customers | **LEGAL REVIEW REQUIRED** ([DATA_CLASSIFICATION.md](../architecture/DATA_CLASSIFICATION.md), [PROPERTY_KNOWLEDGE.md](../architecture/PROPERTY_KNOWLEDGE.md)) |
| Republication in a **paid** due-diligence report | **LEGAL REVIEW REQUIRED** |
| Automated bulk harvest of the ASPX UI | **LEGAL REVIEW REQUIRED**; engineering class **D** — do not scrape |

2010 ITA launch coverage (Calcalist): the authority stated that providing the information is not confirmation of authenticity and that **rights in the information are reserved to the director**.

### nadlan.gov.il terms **OBSERVED** 2026-09-20 (`?view=termsofprivacy`)

Explicit prohibitions include:

- **No commercial and/or non-personal use** of the information without **prior written** consent of מפ"י and/or the owning ministry.
- **No scraping / mining / bots / unauthorized APIs / HTML extraction.**
- **No building a database** or “re-stitching” information with other sources into a new product.
- **No machine-learning** use of the site.
- **No bulk download**; personal non-commercial download only, not repeated.
- **Absolute ban on screenshots** without written permission (even personal/educational).
- Fair-use quotation of protected material only with attribution to the document **and** to אתר הנדל"ן הממשלתי.
- Information is **as is**, may be partial, is **not** a substitute for information a competent authority must give by law, and must **not** be used as a substitute for planning/permitting.

**LEGAL REVIEW REQUIRED** before: any production fetch of `nadlan.gov.il`; storing its JSON; showing its table in a paid PDF; taking operator screenshots; combining ITA + מפ"י rows.

Publicly searchable ≠ approved for automated commercial reuse.

### data.gov.il default licence

Does **not** currently attach to ITA deals (no dataset). Do not assume `other-open`.

---

## Architecture recommendation

Describe only. Existing pipeline:

```text
Source → CollectionRun → Evidence → ReportedPropertyTransaction Facts
  → (optional) deterministic descriptive statistics
  → ReportSnapshot
```

Fits [ARCHITECTURE.md](../architecture/ARCHITECTURE.md) / [EVIDENCE_MODEL.md](../architecture/EVIDENCE_MODEL.md) / [DOMAIN_MODEL.md](../architecture/DOMAIN_MODEL.md) (`tax transaction` is already listed as a later Fact kind). Report placeholder `transactionHistory` already exists in [REPORT_MODEL.md](../architecture/REPORT_MODEL.md). **Do not implement.**

| Topic | Recommendation |
| --- | --- |
| Source kind | `TaxAuthority` (ITA) or `Government` (מפ"י republication). Authority class **Government**, not OfficialRegistry. |
| Channel | Operator/manual: `UserProvided` or a dedicated operator-capture channel. Future documented API: `OfficialApi`. Class C REST: **never**. |
| Evidence | Raw payload (HTML export / official file if ever licensed), content hash, retrievedAt, **exact query**, source URL, parser id. GET remains side-effect free. |
| Fact type | `ReportedPropertyTransaction` (name illustrative). Payload: sourceSystem, saleDate, considerationDeclared, considerationDetermined?, soldShare, gush, parcel, subParcel?, addressText?, areaM2?, rooms?, floor?, propertyClass, queryId. Origin `OfficialRecord` only from a licensed official channel. |
| Grain / custody | Associate to **SpatialEntity Parcel** (38103/20), not flattened onto the unit `Property`. Optional typed link to SubParcel **when present**. Uploads/operator notes stay **CasePrivate**. |
| PlatformShared vs CasePrivate | Default **CasePrivate** until counsel clears ITA caching **and** מפ"י terms. [DATA_CLASSIFICATION.md](../architecture/DATA_CLASSIFICATION.md) already flags public transactions **LEGAL REVIEW REQUIRED**. Shared reuse across customers is the legally harder path. |
| Provenance | Every Fact points at Evidence; statistics point at Fact ids + eligibility rules. |
| Corrections / versioning | Append-only Evidence. New successful collection may supersede current observation for analysis; reports stay immutable snapshots. |
| Freshness | Evaluate `now - retrievedAt` plus source lag (≥30-day reporting). Failed does not wipe last success (same pattern as [PROPERTY_KNOWLEDGE_FRESHNESS_PLAN.md](../architecture/PROPERTY_KNOWLEDGE_FRESHNESS_PLAN.md)). |
| Coverage state | Store per CollectionRun: MatchFound / CollectedNoMatch / Failed / Truncated. |
| AI | Must not mint these Facts. |

Buyer and professional share one `PropertyCase`. No audience-specific “true price.”

---

## Recommended acquisition strategy

| Option | Verdict |
| --- | --- |
| Official automated collector (class A/B) | **Not available.** No CKAN, no documented ITA API. |
| Class C `Nadlan.REST` | **Forbidden** (architecture + מפ"י terms). |
| HTML scrape of ITA or מפ"י | **Forbidden.** |
| **Operator-assisted** official search | **Recommended** until legal review: human uses ITA (when up), records query + timestamp + public fields, stores as CasePrivate Evidence. Prefer ITA over מפ"י. |
| Manual-only (no product storage) | Acceptable interim: professional looks at ITA themselves; report stays NotCollected. |
| Insufficient evidence for live 38103/20 rows | **Yes, this session** (ITA maintenance; מפ"י search not completed). Does **not** mean the parcel has no public deals. |

---

## Proposed implementation slice

**Describe only. Do not implement.**

1. Legal review: ITA תקנות (fee, rights reserved, caching, paid reports); whether operator capture of the **ITA** UI is allowed; **do not** plan on `nadlan.gov.il` given its scrape/screenshot/database clauses unless מפ"י grants written permission.
2. If ITA capture is approved: CasePrivate Evidence pack (query, time, source URL, public fields). No PlatformShared cache in the first slice.
3. Optional later Fact `ReportedPropertyTransaction` at Parcel grain; coverage states; no Findings that say “cheap” / “no sales ever.”
4. ReportSnapshot `transactionHistory` only after Facts exist; copy, do not live-query; omit section when NotCollected.
5. Descriptive statistics only in a later approved slice, with eligibility reasons.
6. **Do not** implement: valuation, comparables, CBS, LiveMoch, municipal permits, Discovery, Building Media, Vertex, OSINT, OCR, Phase 6.

---

## Open questions

1. When will ITA Info Nadlan leave maintenance, and what fields/export (CSV?) does the current UI actually show for 38103/20?
2. Does a successful ITA gush/parcel query for 38103/20 exceed the 150-row cap?
3. Are תת-חלקה values populated for this building, and do they match Tabu SubParcels?
4. How are amended assessments represented publicly (replace vs new row)?
5. Is the תקנה 5 fee still the legal basis for commercial bulk access despite the free website?
6. Would ITA ever publish כרמ"ן extracts on data.gov.il (class A)?
7. Can counsel distinguish quoting a **short** ITA result in a client report from “building a database”?
8. GovMap token/JS: any licensed server-side parcel search that is not class C?
9. CBS Table 2.2 Be'er Sheva averages: useful as a later *labeled* city context, or too easy to misuse as valuation?

---

## Evidence / URLs

| URL | Role | Class |
| --- | --- | --- |
| https://www.gov.il/he/service/real_estate_information | ITA public service page | A/D |
| https://www.gov.il/en/service/real_estate_information | English twin | A/D |
| https://nadlan.taxes.gov.il/svinfonadlan2010/startpageNadlanNewDesign.aspx | ITA search app; **maintenance OBSERVED** | D |
| https://www.nadlan.gov.il/ | מפ"י government Nadlan site | D |
| https://www.nadlan.gov.il/?view=about | About / mandate | D |
| https://www.nadlan.gov.il/?view=termsofprivacy | Terms of use **OBSERVED** | D |
| https://www.nevo.co.il/law_html/law01/999_115.htm | תקנות מאגר מידע תשס"ג-2003 | A |
| https://www.nevo.co.il/law_html/law01/999_116.htm | תקנות תנאים למסירת מידע תשס"ג-2003 | A |
| https://www.gov.il/he/service/real-estate-tax-7000 | §73 / 30-day declaration | A |
| https://library.mevaker.gov.il/sites/DigitalLibrary/Documents/2025/2025-10/2025.10-201-Nadlan.pdf | State Comptroller Oct 2025 | A |
| https://www.mevaker.gov.il/newsroom/2025-10-21-annual-report | Comptroller newsroom | A |
| https://data.gov.il/api/3/action/package_search?fq=organization:taxes-authority | CKAN ITA org — no deals **OBSERVED** | A |
| https://www.cbs.gov.il/he/publications/Madad/DocLib/2025/price12aa/aa1_1_e.pdf | CBS dwellings-index methodology | A |
| https://www.gov.il/he/service/testing-real-estate-assets | Separate authenticated ITA register lookup | D (protected) |

---

## STOP

No transaction collector, ReportedPropertyTransaction Facts, statistics, ReportSnapshot/PDF changes, valuation, comparable selection, CBS, LiveMoch, municipal permits, Discovery Report, Building Media, Vertex, OSINT, OCR, or Phase 6 is authorized by this document.
