# Phase 3 plan — Urban renewal and permit intelligence

## Status

- Design: **Approved**
- Implementation: **Completed** (smallest vertical slice)
- ADR-006 / ADR-007: **Accepted** (unchanged)
- Phase 2: **Complete**

This document remains the design record. Implementation deviations are listed at the end.

Source research: [SOURCE_MAP_PHASE_3.md](SOURCE_MAP_PHASE_3.md). Prerequisite: [PHASE_2_PLAN.md](PHASE_2_PLAN.md), [ADR-007](../adr/ADR-007-spatial-entity-levels.md), [PROPERTY_KNOWLEDGE.md](PROPERTY_KNOWLEDGE.md).

`schemaVersion` and `ruleSetVersion` remain **independent** ([REPORT_MODEL.md](REPORT_MODEL.md)). Report **1.2** is an additive contract bump; rule set would become **1.2** only when Phase 3 rules ship. A case with no Phase 3 collection stays report **1.1** or **1.0** and must not imply “no urban renewal / no permits.”

---

## 1. Executive summary

The seller/broker questions (“יש פינוי בינוי”, “הפרויקט אושר”, “היתר צפוי בקרוב”, “כולם חתמו”) are **not one fact**. Official systems today can support a **small, honest** slice:

1. **Declared Pinui-Binui complex** from MOCH open data (table + GIS polygons) — spatial overlap with the **Parcel**, not “the apartment is in the project.”
2. **Planning activity already in Phase 2** — XPLAN `Parcel Intersects Plan` + `station_desc` (still not statutory applicability).
3. **Tel Aviv municipal permit GIS** (IView2 layer 772) — applications and issued permits as polygons intersecting the parcel, with explicit coverage and ToS gates.
4. **Case-private Claims** recorded from the seller/user — never auto-promoted to Facts.
5. **Deterministic claim assessments** with statuses that preserve extract-scoped absence.

What cannot be verified from supported interfaces: owner-signing majorities, “permit coming soon,” “construction starts next month,” developer-internal approvals, or building-scale TAMA-38 *as a declared complex*.

**Smallest implementation slice (recommendation, §20):** Claims intake + MOCH declared-complex spatial overlay + reuse Phase 2 plans + Tel Aviv permit intersect **behind the same persist gate as XPLAN**, fixtures for CI. Do not invent Building identity. Do not scrape Mavat or municipal HTML.

---

## 2. Source research table

| Need | Authoritative source | Interface class | Grain |
| --- | --- | --- | --- |
| Declared Pinui-Binui complex identity/status | MOCH `urban_renewal` CKAN | **DOCUMENTED** datastore + CSV | Complex (not unit) |
| Complex geometry | MOCH `gis_urban_renewal` ZIP | **DOCUMENTED** download | Complex polygon |
| Human map of complex | `KishurLaMapa` GovMap URL | **DOCUMENTED** locator; REST **UNSUPPORTED** | Complex |
| Statutory plan status | XPLAN layer 1 (Phase 2) | **DOCUMENTED** | Plan |
| Statutory documents | Mavat URL | Human only | Plan |
| Building permit / application (TLV) | IView2 MapServer **772** | ArcGIS REST **DOCUMENTED** directory; ToS **LEGAL REVIEW REQUIRED** | Permit polygon ≈ building file, not SubParcel |
| “Everyone signed” | None official | — | — |
| National permits | **Not found** | — | — |

Full field/ToS notes: [SOURCE_MAP_PHASE_3.md](SOURCE_MAP_PHASE_3.md).

---

## 3. Exact supported endpoints discovered

```http
GET https://data.gov.il/api/3/action/package_show?id=urban_renewal
GET https://data.gov.il/api/3/action/datastore_search?resource_id=f65a0daf-f737-49c5-9424-d378d52104f5
  (filters, q, limit, offset)
GET https://aws-e.data.gov.il/dataset/0bfc2b7f-5ed6-426a-84de-1a6552a5c35f/resource/f65a0daf-f737-49c5-9424-d378d52104f5/download/hng_ur_mitchamimrashut.csv

GET https://data.gov.il/api/3/action/package_show?id=gis_urban_renewal
GET https://aws-e.data.gov.il/dataset/1de95a22-576e-4e9c-b7c4-59db01d85290/resource/ceb7bbb0-e2db-4e87-8a6c-0a250f5de001/download/officiallydeclaredprojects.zip
GET https://aws-e.data.gov.il/dataset/1de95a22-576e-4e9c-b7c4-59db01d85290/resource/38555a84-8523-4ab1-9fe5-df6b523c15ea/download/masterplans.zip

POST https://ags.iplan.gov.il/arcgisiplan/rest/services/PlanningPublic/Xplan/MapServer/1/query
  (Phase 2; unchanged)

GET|POST https://gisn.tel-aviv.gov.il/arcgis/rest/services/IView2/MapServer/772/query
  geometryType=esriGeometryPolygon
  inSR=2039 outSR=2039
  spatialRel=esriSpatialRelIntersects
  returnGeometry=true
  f=json
  resultRecordCount≤2000
  resultOffset
```

XPLAN and TLV MapServer: **no token OBSERVED** on these public query endpoints.

---

## 4. Unsupported / undocumented (production-forbidden)

- Mavat HTML and `https://mavat.iplan.gov.il/rest/api/SV4/1`
- GovMap unpublished `www.govmap.gov.il/api/*`
- Tel Aviv RequestSearch.aspx HTML
- `IView2WM_Test` MapServer
- Third-party ArcGIS Online “מתחמים תכנית בניינית”
- Commercial scrapers

GovMap `map.html?lay=ADD_PROJECTS_UR_MUCHRAZ` is a **human locator** from the official CSV, not a query API.

---

## 5. Urban-renewal process observations

**Process family ≠ observed milestone.** Families are closed and **not** a universal workflow.

| ProcessFamily | What official evidence can show | Typical false marketing merge |
| --- | --- | --- |
| `PinuiBinuiDeclaredComplex` | MOCH declaration row + polygon | “יש פינוי בינוי” about a TAMA-38 building |
| `BuildingScaleRenewal` | TLV permit `sw_tama_38*` or a local replacement **plan** on XPLAN | “TAMA 38 still applies nationwide” |
| `StatutoryPlanOnly` | XPLAN intersect | “The project is approved” without saying *which* plan |
| `Unknown` | Claim only | — |

Do **not** adopt a single ladder (NoEvidence → … → ConstructionStarted) as Domain truth.

### Observable vs not

| Observation | Observable? | Source | Applies to |
| --- | --- | --- | --- |
| Official declared complex | Yes | MOCH table + GIS | PinuiBinui family |
| Spatial overlap parcel↔complex | Yes | PostGIS | Geometry only |
| Plan exists / station | Yes | XPLAN (Phase 2) | Plan |
| Plan approved station `אישור` | Yes as **XPLAN station string** | XPLAN | Not “project approved” in all families |
| Permit application in TLV GIS | Yes if polygon intersects | IView2/772 | TLV only |
| Issued permit number/date | Yes if `permission_num`/`permission_date` set | IView2/772 | TLV only |
| Construction start date | Sometimes | `tr_hathalat_bniya` | If populated |
| Occupancy / completion | Sometimes | `occupation` / `finished` / `building_stage` | Municipal GIS, not Tabu |
| Committee discussion | Not as structured permit GIS | Would be Mavat scrape — **out** | |
| Developer identified | Not in MOCH table fields **OBSERVED** | — | |
| “All owners signed” | **No** | — | |
| Next milestone = permit | **No** unless a permit row exists | — | |

Suggested **ObservedMilestone** enum (closed, additive later) — only emit when evidence exists:

`DeclaredComplexRecorded` | `PlanStationRecorded` | `PermitApplicationRecorded` | `BuildingPermitIssuedRecorded` | `ConstructionStartDateRecorded` | `OccupancyRecorded`

Not in enum: `PublicMention`, `DeveloperIdentified`, `CommitteeDiscussion`, `PermitComingSoon`.

---

## 6. Permit-source feasibility

**Tel Aviv:** feasible **as GIS**, not as a complete licensing file.

- Machine-readable: IView2 layer 772 **DOCUMENTED** REST query.
- Identifiers: `request_num`, optional `permission_num`, municipal `building_num`, `ms_tik_binyan`.
- Dates: open, permit, expiry, construction start (nullable).
- Status: `request_stage`, `building_stage` — open vocabularies.
- Address: text `addresses`.
- Parcel: **no cadastral fields** — Intersects only.
- Building: municipal code + permit polygon; **not** a national Building SpatialEntity.
- Linked plan: **not** a first-class field **OBSERVED**.
- Linked MOCH complex: **not** on the permit layer.

**National / other cities:** no supported collector. Do not design a fake national permit port.

**HTML licensing search:** not a production adapter.

**Feasibility verdict:** implement TLV 772 **fixture-first**, live persist **gated**, coverage finding always: municipal GIS is “for notice only” and Tel Aviv ToS may forbid database-building — **LEGAL REVIEW REQUIRED**. If counsel forbids persistence, the slice still ships with **fixtures + claim wording that names the coverage hole**, not a silent empty “no permit.”

---

## 7. Proposed SpatialEntity changes

| Kind | Phase 3 first slice | Why / why not |
| --- | --- | --- |
| `UrbanRenewalProject` | **Materialize** | MOCH `MisparMitham` is a real identity; geometry exists; cannot be a Plan (declaration ≠ תב״ע) or a Parcel |
| `Building` | **Do not materialize** | No stable national key; TLV `building_num` is municipal and permit-scoped; one parcel many buildings — inventing identity would flatten |
| `PlanningArea` | **Do not materialize** | `masterplans.zip` is a later overlay; not required to answer the seller question |

Natural key: `moch:mitham:{MisparMitham}`.

Display name: `ShemMitcham`.

---

## 8. Proposed typed relations

Closed types stay. **No new generic edge table.** Possible additive relation names only if evidence requires them; first slice uses existing `Intersects` + existing `IncludedIn`.

| From | Relation | To | Method | Evidence | Semantics | Must **not** infer |
| --- | --- | --- | --- | --- | --- | --- |
| Parcel | `Intersects` | UrbanRenewalProject | `SpatialPredicate` `ST_Intersects` | MOCH GIS polygon + parcel geom | Geometries overlap | Unit participates; owners signed; construction will happen |
| Parcel | `Intersects` | Plan | (Phase 2) | XPLAN | Spatial overlap | Plan legally applies |
| Parcel | `Intersects` | *(permit is not a SpatialEntity kind)* | — | Permit facts hang on **Parcel** *or* a future Building | See facts | Permit is for this **SubParcel** |

Do **not** add `Parcel IncludedIn UrbanRenewalProject` from geometry — that would over-claim containment/participation.

Do **not** add `UrbanRenewalProject AssociatedWith Plan` in the first slice unless `MisparTochnit` / Mavat `mp_id` is parsed **and** an existing Plan entity matches — even then method `OfficialAttribute` means “ministry table cited this plan number,” not “this is the governing plan for the unit.”

**Do not** add `Building LocatedOn Parcel` until Building identity exists.

---

## 9. Building identity limitation

```text
Address  ≠  Building  ≠  Parcel  ≠  SubParcel
```

Phase 3 explainability path:

```text
PropertyCase → Property/SubParcel → IncludedIn → Parcel
  → Intersects → Plan                    (Phase 2)
  → Intersects → UrbanRenewalProject     (MOCH GIS)
  → PermitApplication/IssuedPermit facts on Parcel (TLV polygon ∩ parcel)
```

Report copy: permit/complex evidence is **parcel-level (or coarser)**. It does **not** automatically apply to every unit in the building or parcel.

If later a municipal `building_num` is stored, it is a **payload field**, not a SpatialEntity, until an official building register exists.

---

## 10. Evidence / Fact additions

All new official facts: `SpatialEntityId` set, `PropertyCaseId` null (ADR-006 XOR). Geometry facts `CollectorNormalized`; ministry/municipal **attributes** `OfficialRecord` when the parser is deterministic (same bar as XPLAN).

| FactType | Owner kind | Source | Payload (min) | Reuse | Historical |
| --- | --- | --- | --- | --- | --- |
| `UrbanRenewalComplexIdentity` | UrbanRenewalProject | MOCH CSV | `mithamId`, `name`, `settlementCode`, `track` (`Maslul`), `mavatLocator`, `govmapLocator` | Yes if legal | Keep superseded rows |
| `UrbanRenewalComplexStatus` | UrbanRenewalProject | MOCH CSV | `statusText`, `inExecution` (`Bebitzua`), `declarationDate`, `permitCountText` | Yes | Yes — status changes |
| `UrbanRenewalComplexGeometry` | UrbanRenewalProject | GIS ZIP | SRID, WKT hash, disclaimer `NotLegalProjectBoundary` | Yes | Hash reuse |
| `PermitApplicationIdentity` | Parcel (not Building) | TLV 772 | `requestNum`, `municipalBuildingCode?`, `addressesText`, `applicationTypeText` | Yes (TLV public GIS) **LEGAL REVIEW REQUIRED** | Yes |
| `PermitApplicationStatus` | Parcel | TLV 772 | `requestStage`, `buildingStage`, `openRequestAt` | Yes | Yes |
| `BuildingPermitIdentity` | Parcel | TLV 772 | `permissionNum`, `issuedAt`, `expiresAt` — **only if permission_num present** | Yes | Yes |
| `ConstructionStartObserved` | Parcel | TLV 772 | `startedAt` from `tr_hathalat_bniya` if not null | Yes | Yes |

**Not facts:** seller quotes, “permit soon”, signing percentages, committee gossip.

Freshness: configuration TTL (illustrative: MOCH weekly resource; TLV `date_import`). Not a domain enum.

---

## 11. Claim model (design; implement only after approval)

Case-private. Never becomes Fact/Evidence/system truth by storage.

```text
Claim
  Id
  PropertyCaseId                 -- required; SpatialEntityId null
  ClaimType                      -- closed enum
  Statement                      -- original language, as recorded
  SubjectHint                    -- optional: UrbanRenewal | Permit | Signing | Timing
  AssertedBy                     -- Seller | Broker | Developer | MarketingSite | User | AiExtraction
  RecordedAt
  SourceEvidenceId?              -- optional private upload; not official
  StructuredParameters?          -- JSON, no authority
```

Closed `ClaimType` for the product sentences:

| ClaimType | Example |
| --- | --- |
| `PinuiBinuiUnderway` | "יש כבר פינוי בינוי" |
| `ProjectAlreadyApproved` | "הפרויקט כבר אושר" |
| `DeveloperReceivedApproval` | "היזם כבר קיבל אישור" |
| `PermitExpectedSoon` | "היתר בנייה צפוי בקרוב" |
| `ConstructionStartingSoon` | "עוד מעט מתחילים לבנות" |
| `AllOwnersSigned` | "כל הבניין כבר חתם" |
| `Other` | free text only |

AI: `AssertedBy=AiExtraction` yields **CandidateClaim** (same table, origin field). Vertex never writes Facts (ADR-003).

---

## 12. Deterministic claim-verification model

Separate aggregate **or** finding-only: `ClaimAssessment` is **case-private**, keyed by `ClaimId`. **Do not reuse assessments** across cases. Shared Facts may be **cited**.

Statuses (closed; **no numeric score**; **no LLM**):

| Status | When |
| --- | --- |
| `Verified` | Official facts **match the specific claim type** (narrow) |
| `PartiallySupported` | Related official activity exists but does not establish the claim as stated |
| `NotSupportedByCollectedEvidence` | Queries succeeded; nothing matching the claim type; coverage is stated |
| `ContradictedByOfficialEvidence` | Official fact **negates** the claim (rare; e.g. claim “no approved plan” vs XPLAN `station_desc=אישור` on an intersecting plan — still not “the plan applies to the unit”) |
| `UnableToVerify` | No supporting interface for that claim type, or collection skipped/failed/coverage hole |

`Verified` for `PinuiBinuiUnderway` **only if** a current `Parcel Intersects UrbanRenewalProject` exists — and the finding text still says **spatially overlaps a declared complex**, not “the property is undergoing Pinui-Binui.” If that wording is too strong, prefer `PartiallySupported` even when a complex overlaps. **Recommendation:** first slice **never** emits `Verified` for marketing verbs (`underway`, `soon`, `all signed`). Strongest positive: `PartiallySupported` + overlapping declared complex / intersecting plan / intersecting permit.

`PermitExpectedSoon` and `ConstructionStartingSoon`: **UnableToVerify** (timing is not in the sources) even if a permit application exists (`PartiallySupported` only if the claim is reclassified as “an application exists”).

`AllOwnersSigned` / `DeveloperReceivedApproval`: **UnableToVerify**.

---

## 13. Proposed findings (with what they do **not** mean)

Rules in Domain. Inputs are Facts + Claims + relations. No HTTP.

| Code | Inputs | Does **not** mean |
| --- | --- | --- |
| `DeclaredUrbanRenewalComplexSpatiallyOverlapsParcel` | Intersects Parcel→UrbanRenewalProject + identity fact | Property participates; Pinui-Binui is happening to this unit |
| `PermitApplicationSpatiallyOverlapsParcel` | PermitApplication* on parcel from Intersects | Application is for this SubParcel; permit will issue |
| `IssuedBuildingPermitSpatiallyOverlapsParcel` | BuildingPermitIdentity | Permit authorizes **this** apartment’s works |
| `ConstructionStartDateObserved` | ConstructionStartObserved | Works started on this unit |
| `Tama38FlagOnMunicipalPermit` | `sw_tama_38*` populated | TAMA 38 is still an available track |
| `SellerPinuiBinuiClaimPartiallySupported` | Claim `PinuiBinuiUnderway` + overlapping complex | “Yes there is Pinui-Binui” as legal conclusion |
| `SellerPinuiBinuiClaimNotSupportedByCollectedEvidence` | Claim + successful complex query + no Intersects | There is no Pinui-Binui in Israel |
| `SellerPermitTimingClaimUnableToVerify` | Claim `PermitExpectedSoon` | There is no permit |
| `SellerSigningClaimUnableToVerify` | Claim `AllOwnersSigned` | Signing did not happen |
| `SellerProjectApprovedClaimPartiallySupported` | Claim `ProjectAlreadyApproved` + intersecting plan with station אישור **or** complex status containing מאושרת | The **project** (ambiguous) is approved; plan applies to the unit |
| `OfficialPermitGisContradictsNoPermitClaim` | Claim that no permit exists + issued permit fact | Global contradiction beyond queried GIS |
| `UrbanRenewalPermitCoverageLimitation` | Whenever Phase 3 collect ran | Completeness of history / other cities / pre-2011 plans |

Phase 2 planning findings remain. Empty Phase 3 set must not invent “no complex / no permit.”

---

## 14. Timeline model

Not a separate graph. **ObservedEvent** (name TBD) on a SpatialEntity:

```text
ObservedEvent
  SpatialEntityId
  EvidenceId
  ObservedAt          -- from source date field, else retrievedAt
  Milestone           -- ObservedMilestone
  Label               -- source string
```

Custody: shared when evidence is shared. Case timeline in the report is a **projection** of shared events ∪ case claim recorded-at.

Do not synthesize missing steps. Chronology does not imply completion.

Prefer attaching events to **UrbanRenewalProject**, **Plan**, or **Parcel** (permit), not PropertyCase — except “claim recorded.”

---

## 15. Report schema 1.2 example

Additive section `urbanRenewalAndPermits`. Omit entire section if Phase 3 collection **never ran** (same rule as planning on 1.0). Omission ≠ “none found.”

```json
{
  "schemaVersion": "1.2",
  "ruleSetVersion": "1.2",
  "disclaimer": { "code": "NotALegalOpinion", "text": "…" },
  "sections": [
    {
      "id": "urbanRenewalAndPermits",
      "applicabilityNote": {
        "code": "SpatialIntersectionIsNotParticipationOrStatutoryApplicability",
        "text": "A recorded Intersects relationship means geometries overlap. It does not mean the unit participates in a project, that a plan legally applies, or that a permit authorizes works in this apartment."
      },
      "coverageNote": {
        "declaredComplexes": "MOCH declared Pinui-Binui complexes in the successfully queried open dataset as of retrievedAt. Building-scale TAMA-38 is not this table.",
        "permits": "Tel Aviv IView2 layer 772 polygons intersecting the parcel. Municipal GIS is for notice only. Other cities were not queried.",
        "plans": "XPLAN online plans from about 2011 (Phase 2 coverage)."
      },
      "declaredComplexes": [
        {
          "mithamId": "4017",
          "name": "רקאנטי",
          "spatialRelationship": "intersects",
          "statutoryApplicability": "notInferredFromGeometry",
          "participation": "notInferredFromGeometry",
          "statusText": "תכנית מאושרת - אחרי רישוי",
          "relevance": ["SubParcel IncludedIn Parcel", "Parcel Intersects UrbanRenewalProject"],
          "findingCodes": ["DeclaredUrbanRenewalComplexSpatiallyOverlapsParcel"]
        }
      ],
      "planning": { "ref": "planning section schema 1.1 or inline summary of intersecting plans" },
      "permits": {
        "applications": [],
        "issued": [],
        "noneFoundWording": "No permit application or issued permit was found in Tel Aviv IView2 layer 772 intersecting this parcel as of 2026-09-18T19:00:00Z. This is not a determination that no permit exists."
      },
      "claimsChecked": [
        {
          "claimType": "PermitExpectedSoon",
          "statement": "היתר צפוי בחודשים הקרובים",
          "status": "UnableToVerify",
          "why": "Official sources do not state future permit timing.",
          "nextReview": "Municipal engineering / licensing authority; do not rely on this report as absence of a permit."
        }
      ]
    }
  ]
}
```

No logos, firms, typography, PDF, or subscriptions on the snapshot. Consumer vs professional is a later **projection** of the same JSON (ADR-005).

---

## 16. Database delta proposal

Additive. No migrations until implementation approval. Still PascalCase quoted columns if EF continues Phase 1/2 convention.

- Materialize `spatial_entities` kind `UrbanRenewalProject` (enum already reserved).
- Reuse `spatial_entity_relations` for Parcel `Intersects` Project.
- New fact types as strings in existing `facts`.
- New tables (case-private):

```text
claims (
  id uuid PK,
  property_case_id uuid NOT NULL REFERENCES property_cases,
  claim_type text NOT NULL,
  statement text NOT NULL,
  subject_hint text NULL,
  asserted_by text NOT NULL,
  recorded_at timestamptz NOT NULL,
  source_evidence_id uuid NULL REFERENCES evidence,
  structured_parameters jsonb NOT NULL DEFAULT '{}'
)

claim_assessments (
  id uuid PK,
  property_case_id uuid NOT NULL,
  claim_id uuid NOT NULL REFERENCES claims,
  status text NOT NULL,
  rule_id text NOT NULL,
  rule_version text NOT NULL,
  explanation_params jsonb NOT NULL,
  created_at timestamptz NOT NULL
)
```

Optional `observed_events` on `spatial_entity_id` + `evidence_id` if timeline is persisted rather than projected from facts.

XOR: claims always `property_case_id`; never `spatial_entity_id`.

---

## 17. Collector ports / adapters proposal

```text
IUrbanRenewalComplexProvider
  FindDeclaredComplexesIntersecting(parcelWkt2039)
    → drafts: mithamId, attributes, geometryWkt

IMunicipalPermitCollector   // TLV-only adapter in Infrastructure
  FindPermitsIntersecting(parcelWkt2039)
    → drafts from layer 772
```

Application maps drafts → SpatialEntity/Evidence/Fact/Relation. DTOs stay in Infrastructure.

Runtime flags (same pattern as Phase 2):

- `Collectors:UrbanRenewalSource=Fixture|LiveMoch`
- `Collectors:PermitSource=Fixture|LiveTelAvivIView2`
- `PersistLiveGovernmentPayloads=false` default
- Tel Aviv live additionally **LEGAL REVIEW REQUIRED** vs municipal ToS

CI: `testdata/urban-renewal/mock-moch-complexes-6962.json` + `testdata/permits/mock-tlv-772-intersects-6962-123.json`.

---

## 18. API delta proposal

Keep `/api/v1`. GET remains side-effect free.

| Method | Path | Purpose |
| --- | --- | --- |
| `POST` | `/property-cases/{id}/claims` | Record case-private claim |
| `GET` | `/property-cases/{id}/claims` | List claims (no assessment side effect) |
| `POST` | `/property-cases/{id}/collections/urban-renewal` | MOCH complexes → shared rows |
| `POST` | `/property-cases/{id}/collections/permits` | TLV 772 → shared facts on Parcel |
| `POST` | `/property-cases/{id}/analysis` | Union + claim assessments + replace findings |
| `POST` | `/property-cases/{id}/reports` | Schema 1.2 if Phase 3 collected |

Default: explicit collect then analyze. `409` if collect before resolved parcel (same as planning).

No professional template APIs.

---

## 19. Freshness / reuse

| Artifact | Custody | Cross-case reuse |
| --- | --- | --- |
| MOCH complex row + polygon | Shared on UrbanRenewalProject | Eligible after legal review |
| TLV permit feature JSON | Shared on Parcel | **LEGAL REVIEW REQUIRED** |
| XPLAN | Shared on Plan | Phase 2 gate unchanged |
| Claims, assessments, findings, reports, Tabu | CasePrivate | **Never** |
| Shared Fact in two cases’ assessments | Allowed | Assessment rows stay private |

TTL: MOCH weekly resource; do not harvest nationally on every case — query by bbox/intersect only.

---

## 20. Legal-review matrix

| Topic | Flag |
| --- | --- |
| Cache MOCH CSV/GIS as platform knowledge sold to other customers | **LEGAL REVIEW REQUIRED** (`other-open` vs default data.gov.il license; attribution) |
| Redistribute complex polygons in reports | **LEGAL REVIEW REQUIRED** + not a legal boundary |
| TLV IView2 query + persist + paid report | **LEGAL REVIEW REQUIRED** (ToS: no database, no bots; GIS “not an exhibit”) |
| Server-side automated access / rate limits | Unpublished; throttle; **LEGAL REVIEW REQUIRED** |
| Combine GIS with Tabu owner names | **LEGAL REVIEW REQUIRED** (privacy) |
| Long-term storage / change monitoring / subscriptions | Out of Phase 3 |
| HTML scrape | Forbidden by design |

Until review: fixtures + persist flag false (Phase 2 precedent).

---

## 21. Exact Phase 3 implementation vertical slice (recommendation)

Same intake: בן גוריון 10 / 6962 / 123 / 17.

Command chain after Phase 2 resolution + optional planning collect:

1. `POST claims` with `PermitExpectedSoon` and `PinuiBinuiUnderway` (Hebrew statements).
2. `POST collections/urban-renewal` (fixture: zero or more complexes overlapping synthetic parcel).
3. `POST collections/permits` (fixture: one application **without** permission_num **or** empty set).
4. `POST analysis` → Phase 1+2 findings **plus** coverage + claim assessments (`PartiallySupported` / `NotSupportedByCollectedEvidence` / `UnableToVerify` as rules dictate).
5. `POST reports` → schema **1.2** with `urbanRenewalAndPermits`; wording **never** “there is no permit.”

**Optimize for truth, not feature count:** skip Building, PlanningArea, masterplans.zip, committee protocols, Vertex, PDF, comments, other cities, live persist.

---

## 22. Acceptance tests (when implementation is approved)

### Unit

- Claim of `PermitExpectedSoon` never becomes `Verified`.
- Overlapping declared complex emits spatial finding with relevance chain and `participation=notInferredFromGeometry`.
- Empty permit fixture + successful collect → `noneFoundWording` uses “not found in queried source as of T,” not “no permit.”
- `AllOwnersSigned` → `UnableToVerify`.
- Phase 2 rules still run with empty Phase 3 set.
- Assessments do not copy another case’s claim ids.

### Integration

- Case A / Case B: shared complex evidence reused by hash; claims and reports remain distinct.
- No `UrbanRenewalComplexIdentity` fact with `spatial_entities.kind=SubParcel`.
- GET never collects.
- Phase 2-only case: report stays 1.1/1.0, **no** urbanRenewal section.
- Live MOCH/TLV tests: `Trait(LiveExternal)`, persist off, off by default.

---

## Out of scope

Clerk/auth, organizations, subscriptions, professional templates, PDF, comments, municipal collectors beyond TLV 772, urban-renewal HTML, Vertex/AI runtime, monitoring, graph DB/UI, Building/PlanningArea collectors, Mavat scrape, GovMap unpublished REST, national permit feed, change subscriptions, “safe to buy” / “project will happen.”

---

## Critical design question

**Smallest truthful slice:** record the seller’s sentences as Claims; overlay **MOCH declared-complex GIS** on the Parcel; keep **XPLAN** planning; overlay **Tel Aviv permit polygons** if counsel allows GIS query (else fixtures + coverage honesty); assess claims deterministically without turning marketing into Facts.

That answers “what can we actually verify?” with explainable Intersects paths. It does not answer “is the deal going through?”

---

## Stop

Phase 3 design is **approved**. Implementation of the smallest vertical slice is **complete**. Do not begin Phase 4 without explicit approval.

### Implementation deviations

- No EF migrations; Development/Test still use `EnsureCreated` (PascalCase quoted columns).
- Added `collection_runs` (case-private) to represent NotCollected / CollectedNoMatch / MatchFound / Failed structurally.
- Added `observed_events` (shared, spatial-entity-scoped) rather than projecting timeline only from facts.
- Added `finding_claims` and claim-assessment fact/evidence link tables.
- Claim type `UrbanRenewalClaim` is the product name for the Pinui-Binui seller sentence; `PinuiBinuiUnderway` remains an alias.
- `Verified` and `ContradictedByOfficialEvidence` are not implemented; no official source in this slice can prove those statuses for the approved claim types.
- Live MOCH shapefile/datastore adapter is not implemented. `Collectors:UrbanRenewalSource=LiveMoch` remains 409 pending legal review.
- Live Tel Aviv IView2 adapter is compiled behind `PermitSource=LiveTelAvivIView2` **and** `PersistLiveGovernmentPayloads=true` (default false).
- Finding code `OfficiallyDeclaredUrbanRenewalComplexSpatiallyOverlapsParcel` is used instead of `PropertyIsInUrbanRenewalProject`.
- Report 1.2 is emitted only when this case has a Phase 3 collection run, not merely because shared facts exist.
