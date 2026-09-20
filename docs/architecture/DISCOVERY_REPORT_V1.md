# Discovery Report V1 — architecture and design

**Status:** design only. Not approved for implementation.  
**DEPLOYMENT TARGET: NOT YET DECIDED.**  
**Does not start Phase 6.** Does not authorize collectors, migrations, or PDF/code changes.

This document answers how the **existing** Property Intelligence core can support a customer-facing **Property / Building Discovery Report** from an address/parcel, without an official Tabu extract. It is based on the implemented Domain/Application/Infrastructure/API and on [PROPERTY_KNOWLEDGE.md](PROPERTY_KNOWLEDGE.md), [ADR-007](../adr/ADR-007-spatial-entity-levels.md), [REPORT_MODEL.md](REPORT_MODEL.md), and [PRODUCT_MODES.md](PRODUCT_MODES.md).

---

## 1. Executive summary

Discovery Report V1 is a **second report projection** of the same investigation core, not a second product architecture.

The system already separates:

| Grain | Existing type | Discovery V1 |
| --- | --- | --- |
| Intake address | `PropertyAddress` on `PropertyCase` | Required |
| Cadastral parcel (גוש/חלקה) | `SpatialEntity` kind `Parcel` + `ResolvedParcelSpatialEntityId` | Primary identity |
| Registered unit (תת-חלקה) | `Property` / `ParcelRef.SubParcel` | **Out of scope** |
| Public planning | Shared `Plan` facts + `Parcel Intersects Plan` | Primary content |
| Official Tabu | Case-private evidence/facts | **Must remain unused** |
| Report | Insert-only `ReportSnapshot` | New `reportType`, additive schema |

The existing pipeline stays:

```text
Source → Evidence → Fact / Claim → deterministic Finding → immutable ReportSnapshot → QuestPDF
```

Discovery V1 **can be supported cleanly**. The blockers today are application guards, not a missing domain. `AnalyzePropertyCase` currently requires case-private land-registry evidence and a `RegisteredOwnership` fact. `CreatePropertyCase` currently requires a seller. Shared cadastral validation, XPLAN collection, coverage wording, planning grouping, authorization, and immutable reports already exist.

**Do not** fork `PropertyCase`, findings, or PDF into a parallel stack.

---

## 2. Existing architecture audit

### Already reusable unchanged

| Component | Why it already fits |
| --- | --- |
| `PropertyCase` | Address-first investigation; optional parcel; `ResolvedParcelSpatialEntityId` without a unit `Property` |
| `SpatialEntity` Parcel / Plan | ADR-007 grain for SOI geometry and XPLAN |
| `ValidateAndBindCadastralParcel` | Binds parcel **without** SubParcel; golden 38103/0/20 already validated |
| `CollectPlanningKnowledge` | Requires only a cadastral-validated parcel (`CollectionPreconditions.RequireResolvedParcelAsync`) |
| `CurrentEligibleSharedKnowledge` | Loads shared facts from `ResolvedParcelSpatialEntityId` **even when `PropertyId` is null** |
| `CollectionState` / `ReportCoverageComposer` | `NotCollected` / `CollectedNoMatch` / `MatchFound` / `Failed` already have customer wording |
| `IntersectingPlanRule` | Severity **Info**; already excluded from customer “items requiring review” |
| `ActivePlanningProcedureRule` | Only watch-list stations → `ReviewRequired` |
| `XplanCoverageLimitationRule` | Coverage limitation, Info, not a risk score |
| `PlanningCustomerPresentation` | Groups many intersects (local / national / renewal-named / diagnostic) so nine plans are not nine equal warnings |
| `ReportSnapshot` insert-only | New Discovery snapshot cannot mutate an existing Specific Unit snapshot |
| QuestPDF `CustomerReportPdfBuilder` / `ReportPdfDocument` | Section composition already skips empty urban sections; can skip Tabu sections by report type |
| `ICaseAccessEvaluator` / Account / Organization / grants | Discovery reports stay case-private |
| Freshness / shared observations | Later Discovery cases on the same parcel reuse eligible XPLAN/SOI rows |

### Application constraints that currently block Discovery

| Constraint | Location | Discovery impact |
| --- | --- | --- |
| Seller name required | `CreatePropertyCase` / API | Discovery has no seller |
| Analysis requires ≥1 **case-private** evidence item | `AnalyzePropertyCase` | Shared SOI/XPLAN evidence is not on the case |
| Analysis requires `RegisteredOwnership` | `AnalyzePropertyCase` | Tabu-only gate |
| Analysis writes `ParcelRef` including SubParcel | `ParcelRef.Create` + `UpdateParcelAndStatusAsync` | Must not invent a SubParcel |
| Report generate requires `CaseStatus.Analyzed` | `GenerateReport` | Needs a Discovery analysis path |
| Customer PDF always renders unit / ownership / registry | `CustomerReportPdfBuilder` | Empty Tabu sections would look like “no mortgage” |

### Intentionally unused in V1

Live MOCH, Be'er Sheva Complot, ITA/Nadlan transactions, CBS, Vertex/OSINT, building media, automated national Address → Parcel.

---

## 3. Product boundary

Two customer journeys, **one core**:

```text
Discovery                         Specific Unit Due Diligence
Address → Parcel                  Registered unit → Tabu
Public / official GIS             Case-private extract
Planning + coverage               Ownership, encumbrances, claims
Discovery ReportSnapshot          Due Diligence ReportSnapshot
```

| | Discovery V1 | Specific Unit (existing) |
| --- | --- | --- |
| Starts from | Address (+ operator cadastral identity) | Same address intake, then Tabu / subparcel |
| Identity grain | Parcel (`38103/20`) | SubParcel when Tabu supplies תת-חלקה |
| Tabu | Coverage `NotCollected` | Case-private OfficialRecord facts |
| Seller | Optional / omitted | Optional placeholder or real name (`SellerIdentity.IsEvaluable`) |
| Output | New immutable snapshot `reportType=Discovery` | Existing schema 1.4 customer report |
| Must not say | Safe / value / in urban renewal / no permits | Safe / clean title / transaction valid |

They share **platform-shared** Parcel/Plan knowledge. They never share another customer’s report, findings, uploads, or Tabu.

---

## 4. Identity model

Preserve three conceptual identities. Only the first two are in Discovery V1.

```text
AddressIdentity     PropertyAddress on the case (intake). Not a SpatialEntity yet.
CadastralParcelIdentity    SpatialEntity kind Parcel, natural key "{gush}/{parcel}" e.g. 38103/20
RegisteredUnitIdentity     Property + ParcelRef.SubParcel — Discovery must not create this
```

### Implemented case fields (do not collapse these)

Inspected in `PropertyCaseIntake` / `PropertyCaseEntity` / `ValidateAndBindCadastralParcel` / `SetCasePropertyAsync`:

| Field | What it is | Discovery V1 |
| --- | --- | --- |
| `PropertyAddress` | Intake street address on the case | Required |
| `ResolvedParcelSpatialEntityId` | FK to **`SpatialEntity` kind `Parcel`** (גוש/חלקה, e.g. `38103/20`). Set by `SetCaseResolvedParcelAsync` after SOI validation. Collection already requires **this** field, not `PropertyId`. | **Authoritative cadastral bind** |
| `PropertyId` | FK to shared **`Property` / `PropertyIdentity`**, which is **unit/SubParcel** grain (`Block`+`Parcel`+`SubParcel`, `SpatialEntity` kind `SubParcel`). Set only by `SetCasePropertyAsync` when Tabu/unit identity is known. | **Must stay null** |
| `Parcel` (`ParcelEntity` / `ParcelRef`) | Case-local copy of block/parcel/**subparcel**, written by Specific Unit `Analyze` via `UpdateParcelAndStatusAsync` from Tabu `ParcelIdentity`. Not the shared Parcel spatial entity. | **Must stay null** (do not store `""`, `"0"`, or an apartment number) |
| `Property` / `PropertyIdentity` | Shared catalog of a **registered unit** | Must not be created |

**`ResolvedParcelSpatialEntityId` is already the Discovery parcel binding.** Future guards must use that field (as `CollectionPreconditions.RequireResolvedParcelAsync` already does). **`PropertyId != null` is not a proxy for “parcel has been resolved.”** Those concepts are different: a Discovery case can have a validated parcel and still have `PropertyId == null`.

**Do not** treat apartment number as SubParcel. **Do not** require SubParcel for Discovery.

`AddressIdentity` as a new entity is **not justified for V1**. Intake already stores city/street/house. Automated address resolution is `Unavailable` in production (`UnavailableAddressResolver`). Operator cadastral bind already exists (`POST .../cadastral-validation`) and records `addressAssociation: NotValidatedInThisSlice`.

`Building` is reserved in `SpatialEntityKind` with no collector. V1 stays at **Parcel**, not Building.

---

## 5. Case model

### Decision

**Use the existing `PropertyCase`.** Do not rename it. Do not add `DiscoveryCase`.

`PropertyCase` in code is “one investigation of a property interest,” not “Specific Unit Due Diligence only.” [PRODUCT_MODES.md](PRODUCT_MODES.md) already requires one case type and an address-first buyer flow. The intake already allows a case **before** `Property` exists (ADR-007 consequence).

### Same case vs new case when the customer later buys unit due diligence

**Default: same `PropertyCase` for Discovery → first unit due diligence.**

```text
Discovery (parcel bound, no Property)
    → ingest official Tabu (case-private)
    → Resolve/bind SubParcel Property
    → Analyze (union: shared Parcel/Plan facts + private Tabu facts)
    → new immutable Specific Unit ReportSnapshot
```

Reasons from the implementation:

1. `AnalyzePropertyCase` **replaces** findings with a full `FindingRuleSet` evaluation over private ∪ shared facts. Re-analysis on the same case is the designed upgrade path.
2. Reports are insert-only. The Discovery snapshot is frozen; due diligence is a **new** row.
3. Shared XPLAN/SOI rows stay on the Parcel `SpatialEntity`; they are not copied.
4. `CurrentEligibleSharedKnowledge` already unions parcel-level shared knowledge into analysis.

**A later second apartment on the same parcel is a new `PropertyCase`.** The case parcel row is one SubParcel. Two units must not share one `Property`. The second case reuses the same Parcel `SpatialEntity` and eligible shared observations. Do not duplicate public evidence.

Do not introduce a case-graph / parent-child aggregate in V1.

---

## 6. Shared knowledge model

Unchanged ADR-006 / ADR-007:

| Custody | Discovery V1 |
| --- | --- |
| PlatformShared | SOI parcel geometry, XPLAN plan identity/status, `Parcel Intersects Plan`, collection observations |
| CasePrivate | Intake address, access/ownership of the case, Discovery findings, Discovery report, later Tabu |

Discovery generation **must not read** land-registry evidence, `RegisteredOwnership`, mortgages, easements, remarks, or seller claims.

Cross-customer: Customer B on 38103/20 may reuse **eligible** shared Parcel/Plan rows. Customer B must never see Customer A’s Discovery PDF, findings, or any Tabu A uploaded.

---

## 7. Evidence / Fact / Finding mapping

### Facts Discovery may consume (existing types)

| FactType | Grain | Discovery |
| --- | --- | --- |
| `ParcelGeometry` | Parcel | Yes (SOI) |
| `PlanIdentity` / `PlanStatus` | Plan | Yes (XPLAN) |
| `ParcelIdentity` (includes SubParcel) | Unit | **No** — Tabu/mock Tabu |
| `RegisteredOwnership` / unit / encumbrance / easement / remark / absence | Case-private | **No** |
| Urban renewal / permit fact types | Shared when collected | Not in V1 collectors (coverage `NotCollected`) |

No new FactType is **required**. Identification of גוש/חלקה is projected from the Parcel `SpatialEntity` natural key and cadastral validation result, not from a fake `ParcelIdentity` with a blank SubParcel.

Optional later: `CadastralParcelIdentity` (gush, suffix, parcel only) if the snapshot builder should not read spatial entities directly. Not required if Application maps entity → snapshot.

### Findings

| Code | Discovery V1 |
| --- | --- |
| `IntersectingPlanFound` | Reuse as **catalog** of intersects (Info). Already omitted from customer review. |
| `ActivePlanningProcedureFound` | Reuse; only watch-list stations become ReviewRequired |
| `XplanCoverageLimitedToOnlinePlans` | Reuse; coverage, not a warning list |
| `AddressResolvedToMultipleParcels` | Reuse if automated resolution is Ambiguous (rare in V1; operator bind is Unique) |
| Seller / mortgage / caution / Phase 3 urban-permit / claim assessments | **Do not emit** (no Tabu, no MOCH/permit collection, no seller) |

Do **not** add RiskScore / PropertyScore / BuyRecommendation. Do **not** add a Finding per intersecting plan as ReviewRequired — the current split already prevents that.

No new FindingCode is required for V1. Optional later: a presentation-only qualifier that a named renewal **plan** is a citywide framework (see 605-1059401), which is **copy**, not a new legal finding.

---

## 8. Coverage model

Keep `ReportCoverageState` and source-scoped absence. Never collapse to “no information.”

| State | Customer meaning (existing copy family) |
| --- | --- |
| Collected / Parsed | נבדק / נמצאו רשומות במקור שאוסף |
| CollectedNoMatch (collection) | נבדק — לא נמצאה התאמה במקור. **לא** “אין תכנית / אין היתר” |
| NotCollected | מקור זה טרם נבדק |
| Failed | הבדיקה לא הושלמה |
| ParsedEmpty / NotParsed / Unsupported | Tabu-section states; unused in Discovery except to show Tabu as NotCollected |

Discovery must show Tabu, MOCH, municipal permits, and transactions as **NotCollected**, not as ParsedEmpty.

---

## 9. Source coverage matrix

| Capability | Implementation today | Grain | Discovery V1 | Collection | Facts | Findings | Report |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Address resolution | `IAddressResolver` default **Unavailable**; fixture-only for demo address | Address → parcel candidates | **Operator-assisted** | Treat automated as NotCollected / Unavailable | None | `AddressResolvedToMultipleParcels` only if Unique fails | “כתובת נמסרה; שיוך לחלקה אושר ידנית. שירות כתובות ארצי אינו מחובר.” |
| SOI cadastral validation | Implemented (WFS / recorded payload) | Parcel | **Yes** | Validated / NotFound / Ambiguous / … | `ParcelGeometry` | None as risk | “החלקה אומתה מול שכבת החלקות של מפ״י. אינה שחזור קדסטרי משפטי.” |
| XPLAN | Implemented (live gated; fixtures/recorded for tests) | Plan ∩ Parcel | **Yes** | MatchFound / CollectedNoMatch / Failed | Plan identity/status | Info intersects + optional active-procedure ReviewRequired + coverage Info | Grouped planning overview; ST_Intersects ≠ applicability |
| Urban renewal (MOCH) | Collector exists; **live legally gated** | Project ∩ Parcel | Coverage only | **NotCollected** | None | None | “מקור מתחמים מוכרזים טרם נבדק (LEGAL REVIEW REQUIRED).” Do not treat 605-1059401 as a MOCH project |
| Municipal permits | TLV collector exists; **Be'er Sheva has no approved API** | Permit ∩ Parcel | Coverage only | **NotCollected** for this golden city | None | None | “היתרי בנייה עירוניים טרם נבדקו.” Not “אין היתר.” |
| Transaction history | Research only; no collector | Parcel (future) | Coverage only | **NotCollected** | None | None | “היסטוריית עסקאות טרם נבדקה.” No valuation |
| Official Tabu | Implemented, case-private | Unit | Must appear as **not collected** | NotCollected | None | None | “נסח רישום טרם נבדק.” Never imply no mortgage |

---

## 10. Report architecture

Do not create a second report aggregate.

```text
ReportSnapshot
  schemaVersion     (contract shape)
  ruleSetVersion    (findings cited)
  reportType        NEW: Discovery | SpecificUnitDueDiligence
  disclaimer        mandatory NotALegalOpinion
  sections[]
```

Existing rows have no `reportType`. **Interpret absence as `SpecificUnitDueDiligence`.** Do not rewrite stored JSON.

`GenerateReport` today always builds the Specific Unit section set (ownership, encumbrances, Tabu coverage). Discovery generation is the same use case with an explicit type (API query/body or dedicated command `GenerateDiscoveryReport` that still inserts into `reports`). Prefer **one** `GenerateReport` with a required `reportType` over two pipelines.

Section strategy:

| Section id | Specific Unit 1.4 | Discovery V1 |
| --- | --- | --- |
| `summary` | Yes | Yes (no landRegistryReviewed unless Tabu exists) |
| `propertyIdentification` | Address + parcel + optional unit | Address + cadastral parcel **without** subparcel/unit |
| `ownership` / `encumbrances` | Yes | **Omit** (not empty tables) |
| `planning` | If planning collection ran | Yes when collected |
| `urbanRenewalAndPermits` | If Phase 3 collection ran | Omit material content; coverage rows still list MOCH/permits as NotCollected |
| `coverage` | Full including Tabu sections | SOI, address, XPLAN, Tabu, MOCH, permits, transactions |
| `itemsRequiringReview` | ReviewRequired subset | Typically active planning stations only |
| `sourcesAndMethodology` | Customer sources | Same, no hashes/URLs on primary pages |
| `sourcesAndEvidence` | Professional/internal | Keep in snapshot; **do not** put GUIDs/hashes/raw WFS URLs on customer PDF |

---

## 11. Snapshot versioning

Independent axes stay as in [REPORT_MODEL.md](REPORT_MODEL.md).

Proposed: **schemaVersion `1.5`** for new Discovery snapshots (and optionally for new Specific Unit snapshots that include `reportType`). Additive:

- envelope `reportType`
- identification without requiring `subParcel`
- coverage items `addressResolution`, `transactions`

Stored **1.0–1.4** snapshots: unchanged; PDF renderer keeps current layout. Rule set can remain **1.3** if no new finding codes ship.

Major bump is **not** required: no section renames/removals of old snapshots.

---

## 12. PDF strategy

Reuse QuestPDF Community renderer ([PDF_RENDERER_DECISION.md](PDF_RENDERER_DECISION.md)).

| Shared | Varies by `reportType` |
| --- | --- |
| Cover chrome, branding, locale, disclaimer | Title (“דוח גילוי נכס” vs existing due-diligence title) |
| Coverage + incomplete-source language | Skip `BuildOwnership` / `BuildRegistry` / unit characteristics for Discovery |
| Planning groups + spatial disclaimer | Same `BuildPlanning` |
| Sources methodology (customer) | Hide `sourcesAndEvidence` internals as today |

Do **not** copy `QuestPdfReportRenderer`. Compose the existing `ReportPdfRenderedSection` list. Implementation is after approval; this phase does not change PDF code.

---

## 13. Authorization / privacy

Unchanged:

- Discovery still requires an authenticated account (or org-owned case).
- `CaseAction.GenerateReport` / `Collect` / `Analyze` via `ICaseAccessEvaluator`.
- Reports and findings stay on `PropertyCaseId`.
- GET remains side-effect free.

Leakage controls:

- Discovery builder **must not** load `SourceKind.LandRegistry` evidence or Tabu-derived facts.
- Hygiene / CI already forbid official Tabu PDFs in git; unchanged.
- Shared Parcel facts contain cadastral geometry and plan overlays, not owner names.

---

## 14. Address resolution gap

There is **no** approved automated national Address → Parcel integration. Production `AddressResolutionSource` is `Unavailable`. Fixture resolver must not be used in Production (`CadastreSourceGuard`).

### V1 MVP workflow (design, not implemented here)

```text
Address supplied on PropertyCase
    → AddressResolutionStatus = Unavailable (automated)
    → operator supplies Gush + Parcel (existing cadastral-validation)
    → SOI validates Parcel SpatialEntity
    → addressAssociation remains NotValidatedInThisSlice
    → planning collection / Discovery analysis
```

Smallest future domain/application change:

1. Allow create **without** seller.
2. Persist nothing new if the report can derive: “parcel bound via operator cadastral validation; automated address service not used.”
3. Optional later: `AddressResolutionStatus` + `AddressResolutionMethod` (`Unavailable` | `OperatorSuppliedCadastralIdentity`) on the case. Not required if coverage copy is derived from `ResolvedParcelSpatialEntityId` + resolver kind.

Do not pretend GovMap `searchAndLocate` is already wired.

Pending operator resolution as a first-class case status is **optional later**. V1 can refuse Discovery analysis until `ResolvedParcelSpatialEntityId` is set (same conflict as collection today: `ParcelIdentityRequired`).

---

## 15. Golden property walkthrough

**Address:** רחבת רד"ק 16, באר שבע  
**Cadastral identity:** Gush 38103, suffix 0, Parcel 20 (`naturalKey` `38103/20`)  
**Not used:** SubParcel, registered owner, mortgages, easements, remarks, any official Tabu PDF.

Truthful Discovery V1 content **from capabilities already demonstrated** (recorded cadastral/XPLAN observation in `testdata/live-validation/radak-16-cadastral-result.json` and urban-renewal research — public planning identifiers only):

| Step | What the system can honestly say |
| --- | --- |
| Address supplied | Intake address as given. Association of that address to the parcel is **not** validated by a national address API in this slice. |
| Operator cadastral identity | 38103 / 0 / 20 |
| SOI | Status **Validated**. Locality name באר שבע. Cadastral status as recorded on the layer (מוסדר). Geometry MultiPolygon EPSG:2039. Informational GIS area is not a legal exhibit (`NotLegalCadastralReconstruction`). |
| XPLAN | Collection **MatchFound**. **Nine** layer-1 records spatially intersect the parcel. Intersection ≠ statutory applicability ≠ unit participation. Coverage limited to online plans from about 2011. |
| Plan 605-1059401 | May appear in the “renewal-named” group because the **plan name** contains התחדשות. It is a **citywide lot/building-scale planning framework**, approved as a plan overlay. It is **not** proof the building is in an active Pinui-Binui project. |
| Urban renewal (MOCH) | **NotCollected.** Live MOCH remains **LEGAL REVIEW REQUIRED**. Do not infer CollectedNoMatch from this report. |
| Municipal permits | **NotCollected.** Be'er Sheva has no approved machine collector. Do not query Complot. |
| Transactions | **NotCollected.** No valuation. |
| Tabu | **NotCollected.** Do not imply absence of mortgage or “clean title.” |
| Review items | Only if an intersecting plan’s `stationDesc` is on the active-procedure watch list. Ordinary intersects stay informational. |
| Snapshot / PDF | New immutable Discovery report for this case. Reproducible from stored JSON. |

`propertyId` on the recorded cadastral result is **null** — that is the correct Discovery grain.

---

## 16. Customer report outline

Proposed customer-visible order (Hebrew copy; no internal IDs):

1. Cover — Discovery title, address line, cadastral line (גוש/חלקה only), date, branding  
2. Disclaimer — not a legal opinion; not a substitute for lawyer / appraiser / engineer / planner  
3. Summary — what was identified; what was checked; count of review items; explicit “no clearance”  
4. Property identity — supplied address; operator vs automated resolution  
5. Cadastral parcel — 38103/20; SOI validation; geometry disclaimer  
6. Planning overview — count of intersects; spatial disclaimer; groups (local / national / renewal-named / diagnostic)  
7. Relevant active procedures — watch-list stations only  
8. Public-source coverage — table of states (not a single “no data”)  
9. Urban renewal coverage — NotCollected (+ do not promote 605-1059401 to a project)  
10. Municipal permit coverage — NotCollected  
11. Transaction-history coverage — NotCollected  
12. Limitations — XPLAN vintage; address not nationally geocoded; Tabu not opened  
13. Recommended next steps — obtain official Tabu for a **specific unit**; professional review of active plans if any  
14. Sources (customer methodology)  
15. Disclaimer repeated in footer  

---

## 17. Required domain changes

### Required for V1

- Envelope concept `reportType` on `ReportSnapshot` (in-memory + JSON; see DB).  
- Report builder branch that **does not** require `ParcelIdentity.SubParcel` or ownership facts.  
- Coverage items for address resolution and transactions (copy only).  
- Finding evaluation for Discovery: run planning/coverage rules; skip Tabu/seller/Phase 3 unless those collections exist.

### Optional later

- `AddressResolutionMethod` on the case.  
- `CadastralParcelIdentity` fact type.  
- `Building` spatial entity.  
- Case-to-case link for “Discovery dossier + many unit files.”  
- Seller patch API when upgrading the same case.

### Not required

- New aggregate, graph DB, plugin bus, AI, second authorization model, `DiscoveryCase`, risk scores, new database engine.  
- Renaming `PropertyCase`.  
- New FindingCodes for “plan exists.”

`ParcelRef` staying SubParcel-mandatory is **correct** for unit identity. Discovery must stop using `ParcelRef` until Tabu/unit bind.

---

## 18. Required application / API changes (design only)

| Area | Smallest change |
| --- | --- |
| Create case | Seller optional. Address still required. |
| Analyze | `AnalyzeDiscovery` **or** `AnalyzePropertyCase` mode that: requires `ResolvedParcelSpatialEntityId`; does **not** require case-private evidence or `RegisteredOwnership`; does **not** call `ParcelRef.Create`; sets `CaseStatus.Analyzed`; evaluates finding rules on **shared** facts + collection runs. |
| Generate report | Pass `reportType=Discovery`; refuse Discovery if land-registry facts are the only content; refuse Specific Unit if ownership still missing (current behavior). |
| PDF | Compose sections from `reportType`. |
| HTTP | Additive: optional seller on `POST /property-cases`; `POST .../reports` body `{ "reportType": "Discovery" }` or `POST .../discovery-reports`. Do not break existing Specific Unit clients. |
| Collectors | No new collectors. Reuse cadastral-validation + planning collection. |

Live XPLAN persistence remains gated (`PersistLiveGovernmentPayloads` / legal review). Tests use recorded payloads.

---

## 19. Required database changes (design only)

**No new tables.** PostgreSQL + PostGIS remains the system of record.

| Change | Needed? |
| --- | --- |
| `reports.Snapshot` jsonb | Stores `reportType` inside JSON; column already opaque |
| `reports.SchemaVersion` | `"1.5"` string; no enum table |
| `property_cases` seller/party | Parties already optional in the model (list). Creating a case with zero parties needs **no** migration if FK is not required |
| `parcels.sub_parcel` | Leave row **absent** for Discovery (parcel table is 1:1 optional today) |
| Spatial / shared evidence | None |

If a check constraint somewhere requires a party row, drop/relax it — inspect at implementation time. No migration in this phase.

---

## 20. Testing strategy

| Layer | What |
| --- | --- |
| Unit | Snapshot builder: Discovery without Tabu facts; no owner/mortgage sections; coverage Tabu=NotCollected; 605-1059401 not treated as participation; `ParcelRef` not invented |
| Deterministic integration | Testcontainers PostGIS; recorded SOI + XPLAN fixtures for 38103/20; create case without seller; cadastral bind; planning collect; discovery analyze; generate snapshot + PDF; assert no Tabu facts |
| LiveExternal | Existing `RUN_LIVE_SOI` / `RUN_LIVE_XPLAN` remain **optional**, never PR CI (`Category!=LiveExternal`) |
| Privacy | Tests must not read `data/נסח.pdf`. No owner names in Discovery expected JSON |
| Compatibility | Existing Specific Unit tests still emit schema 1.4 (or 1.5 with `reportType=SpecificUnitDueDiligence`) and still require current analysis guards |

---

## 21. Migration / compatibility

- Old Specific Unit snapshots remain 1.0–1.4.  
- GET report returns stored JSON forever.  
- Finding rule evaluation on **new** analysis does not rewrite old reports.  
- Adding `reportType` is backward compatible if missing ⇒ Specific Unit.  
- Do not change Phase 1–5 fact schemas or Tabu parsers.

---

## 22. Future extension points

| Capability | How it attaches later | V1 |
| --- | --- | --- |
| Transaction history | New collector → shared facts at Parcel grain → coverage MatchFound/NoMatch → **no** valuation | NotCollected |
| Urban renewal | Unblock MOCH only after legal review; keep 605-1059401 as planning | NotCollected |
| Municipal permits | City-specific documented API only; Be'er Sheva remains operator/archive | NotCollected |
| Building media / OSINT / Vertex | Informal claims or media assets; **never** Facts | Out |
| CBS | Regional context section; not apartment value | Out |

Each extension is a new collection kind + coverage row + optional Info findings — not a new report product.

---

## 23. Risks / open questions

Genuinely unresolved (product, not missing code):

1. **Commercial packaging:** is Discovery a cheaper SKU on the same case, or a distinct product the UI should keep labeled after unit due diligence exists? Architecture allows both; snapshot `reportType` distinguishes artifacts.
2. **Address confidence copy:** how strongly to word “operator assigned 38103/20 to this address” vs “address unverified.” Engineering default: `NotValidatedInThisSlice`.
3. **Live XPLAN persistence** for production Discovery still depends on legal review of caching government GIS (`PersistLiveGovernmentPayloads`). Tests must not require live GovMap.
4. **Whether schema 1.5 is Discovery-only or also stamps Specific Unit with `reportType`.** Recommendation: stamp both new reports so the field is universal going forward.

Not open: parallel case type; inventing SubParcel; treating intersects as applicability; implementing MOCH/Complot/ITA/Vertex in this slice.

---

## 24. Proposed implementation slice (after approval)

Smallest vertical slice:

1. Optional seller on create.  
2. Discovery analysis command (no Tabu, no SubParcel, requires validated parcel).  
3. `reportType` + schema 1.5 snapshot (identification, planning, coverage including NotCollected Tabu/MOCH/permits/transactions).  
4. PDF composition that omits ownership/registry.  
5. Additive API to generate Discovery report.  
6. Unit + Testcontainers tests on **רד"ק 16 / 38103/20** recorded public payloads.  
7. No new collectors, no migrations unless a real constraint appears, no deployment.

STOP after that slice until the next approved phase.

---

## Architectural questions (explicit answers)

| # | Question | Answer |
| --- | --- | --- |
| 1 | Can `PropertyCase` represent Discovery? | **Yes.** |
| 2 | Share the same case? | **Yes** for Discovery → first unit DD. New case for a second unit. |
| 3 | Upgrade without a second property record? | **Yes.** Parcel SpatialEntity already exists; unit `Property` is created only at Tabu bind. |
| 4 | Report type? | Additive `reportType` on `ReportSnapshot`. |
| 5 | Schema/versioning? | Additive **1.5**; 1.0–1.4 frozen. |
| 6 | Reusable facts? | `ParcelGeometry`, `PlanIdentity`, `PlanStatus`, intersect relations. |
| 7 | Reusable findings? | Intersecting plan (Info), active procedure, XPLAN coverage limit, ambiguous address. |
| 8 | New fact types? | **Not required.** |
| 9 | New finding types? | **Not required.** |
| 10 | New domain entity? | **No.** |
| 11 | Missing SubParcel? | Null case `Parcel` row and null `PropertyId`. Bind `ResolvedParcelSpatialEntityId` only. |
| 12 | Unresolved address? | No Discovery analysis until cadastral bind; automated resolver Unavailable. |
| 13 | Coverage in the report? | Existing composer + new address/transaction rows; Tabu NotCollected. |
| 14 | Nine XPLAN plans? | Existing groups + Info vs ReviewRequired split. |
| 15 | QuestPDF reuse? | Same renderer; compose sections. |
| 16 | Shared vs private? | GIS/plans shared; reports/findings/Tabu private. |
| 17 | Generate without Tabu? | **Yes**, after analysis guard is relaxed for Discovery. |
| 18 | Later DD reuse public evidence? | **Yes**, via `CurrentEligibleSharedKnowledge`. |
| 19 | Leakage prevention? | Case custody + Discovery builder ignores LandRegistry + existing ACL. |
| 20 | Minimum slice? | §24. |
