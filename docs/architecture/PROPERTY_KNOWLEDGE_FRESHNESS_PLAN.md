# Property knowledge freshness — implementation plan

**Status:** Implemented (approved freshness slice + required single-flight concurrency fix)  
**Date:** 2026-09-19  
**Prerequisite:** [PROPERTY_KNOWLEDGE_FRESHNESS_REVIEW.md](PROPERTY_KNOWLEDGE_FRESHNESS_REVIEW.md) accepted  
**Not:** Phase 6, Redis, jobs, PDF changes, billing, AI, new collectors, deployment

**RESEARCH + DESIGN ONLY.** Do not implement until this plan is explicitly approved.

Reports and PDFs stay case-specific and immutable. This slice makes **shared Property Knowledge** freshness-aware so a later case can reuse **eligible official collection results** without inheriting another customer’s investigation, and without calling the external source when the result is still Fresh.

```text
New PropertyCase
  → resolve Property
  → POST collect per required source (GET never collects)
  → evaluate SharedCollectionObservation + policy (IClock)
       Missing / Stale successful → external collect → persist observation + knowledge
       Fresh successful          → skip provider; case run points at observation
       Failed (previous)         → not Fresh; retry per failure policy
  → analyze using CurrentEligibleSharedKnowledge ∪ case-private inputs
  → NEW ReportSnapshot (and NEW PDF if requested)
```

Old snapshots and PDFs are not rewritten.

---

## 1. Proposed domain / application model

Keep three layers distinct:

| Layer | Owner | Role |
| --- | --- | --- |
| **Shared knowledge** | `SpatialEntity` (ADR-006/007) | Evidence, Facts, Relations, ObservedEvents |
| **Shared collection observation** | `SpatialEntity` + `KnowledgeSourceKey` | “This source was successfully (or unsuccessfully) queried for this parcel at T with result R and collector/parser versions V” |
| **Case collection run** | `PropertyCase` | “This investigation used that observation, by querying now or by reuse” |

Domain remains free of HTTP, Redis, and filesystem. Application owns policy evaluation and the collect/analyze orchestration. Infrastructure stores rows and calls providers.

Reuse existing `IClock`. Do not call `DateTime.UtcNow` in freshness or collect/analyze paths.

Suggested Domain types (names illustrative, closed vocabularies):

```text
KnowledgeSourceKey     -- XplanLayer1 | MochDeclaredComplexes | TelAvivIView2Layer772
KnowledgeFreshness     -- Missing | Fresh | Stale
CollectionResult       -- MatchFound | CollectedNoMatch | Failed
                       -- (reuse existing CollectionState values except NotCollected)
CollectionAcquisition  -- ExternalQuery | ReusedSharedObservation
```

`NotCollected` remains **case-only**: this case never ran that collector.

Do not add a domain enum `Reusable | CacheHit`. Custody still implies may-reuse vs never-reuse.

### Collect command (all three sources)

```text
1. Authorize CaseAction.Collect; require resolved parcel SpatialEntity.
2. Load current SharedCollectionObservation for (sourceKey, parcelEntityId).
3. policy.Evaluate(...) → Missing | Fresh | Stale
4. If Fresh and result is MatchFound | CollectedNoMatch:
     skip provider
     write/update case CollectionRun (ReusedSharedObservation, same CollectionResult)
     return metadata (externalCall=false)
5. If Missing, Stale, or previous Failed (see §6):
     call provider
     persist knowledge (append + supersede, §8)
     insert new SharedCollectionObservation (current)
     write case CollectionRun (ExternalQuery)
     return metadata (externalCall=true)
```

Hash dedup of Evidence **remains** after an external call (identical bytes → same Evidence row). It is not the freshness decision.

---

## 2. Shared collection observation model

**New shared record.** Do not promote `CollectionRun` to shared custody.

Reason: `CollectionRun` is execution history of **one matter** (who asked, this case’s wording, 404 isolation). The observation is **platform knowledge that a source was checked for a parcel**, including successful zero-match. Mixing them would leak “Firm A collected” into Firm B’s case row or force B to inherit A’s run id.

### `SharedCollectionObservation`

| Field | Purpose |
| --- | --- |
| `Id` | Stable id for case runs and snapshots to cite |
| `SourceKey` | Logical source (`XplanLayer1`, …) |
| `SpatialEntityId` | **Parcel** grain (collectors today query by parcel geometry) |
| `Result` | `MatchFound` \| `CollectedNoMatch` \| `Failed` |
| `CollectedAt` | `IClock` at successful or failed attempt |
| `CollectorId` / `CollectorVersion` | Semantic collector identity (not assembly version) |
| `ParserId` / `ParserVersion` | Semantic parser identity |
| `PolicyId` / `PolicyVersion` | Which policy produced freshness at write time (audit) |
| `ResultFingerprint` | Optional: hash of sorted current evidence hashes, or a fixed empty-result token |
| `ErrorCode` | Failed only |
| `SupersededById` | Null = **current** observation for `(SourceKey, SpatialEntityId)` |
| `CreatedAt` | Insert time |

No `PropertyCaseId`. No `OrganizationId`. No `AccountId`.

**Current** observation: `SupersededById IS NULL`, unique per `(SourceKey, SpatialEntityId)`.

Insert-only history: a refresh inserts a new row and points the previous current row at it. Never UPDATE `Result` / `CollectedAt` in place.

`CollectedNoMatch` **is** reusable shared knowledge (this is the point of the table). Evidence/Facts of matches stay on Plan/Project/permit entities; the observation records that the **parcel query** completed.

Fingerprint for no-match: e.g. `sha256:empty-result:{sourceKey}` or hash of canonical empty set. For MatchFound: hash of sorted current shared evidence ids/hashes attributed to that observation (or of feature ids returned). Used for audit and “source unchanged” detection, not as TTL.

---

## 3. Freshness policy abstraction

Application port. Not a generic cache. PostgreSQL is the only store.

```text
IPropertyKnowledgeFreshnessPolicy
  Evaluate(FreshnessEvaluationInput, now) → KnowledgeFreshnessDecision
```

`FreshnessEvaluationInput`:

- `SourceKey`
- `ParcelSpatialEntityId`
- Current `SharedCollectionObservation?` (latest current row, if any)
- Current collector/parser semantic versions (from the collector type, constants as today: `XplanParserVersion = "1.0"`)

`KnowledgeFreshnessDecision` (explainable; do not hide reason):

| Field | Role |
| --- | --- |
| `State` | Missing / Fresh / Stale |
| `LastSuccessfulCollectedAt` | From observation when Result ≠ Failed |
| `ExpiresAt` | `CollectedAt + maxAge` when Fresh/Stale is age-based; null if Missing or Failed-driven |
| `PolicyId` / `PolicyVersion` | e.g. `SourceAgeAndVersionPolicy` / `1.0` |
| `ReasonCode` | Closed: `NoObservation`, `SuccessfulResultWithinMaxAge`, `SuccessfulResultExpired`, `CollectorVersionChanged`, `ParserVersionChanged`, `PreviousFailed`, `PersistDisabled` |

Failed observations are **never** `Fresh` (see §6).

No Redis. No `IMemoryCache` as source of truth.

---

## 4. Source-specific policy configuration

One policy **class**; **parameters per source** in configuration (not scattered C# literals).

```text
KnowledgeFreshness:PolicyId = SourceAgeAndVersionPolicy
KnowledgeFreshness:PolicyVersion = 1.0
KnowledgeFreshness:Sources:XplanLayer1:MaxAgeHours = <unapproved>
KnowledgeFreshness:Sources:MochDeclaredComplexes:MaxAgeHours = <unapproved>
KnowledgeFreshness:Sources:TelAvivIView2Layer772:MaxAgeHours = <unapproved>
KnowledgeFreshness:Sources:XplanLayer1:CollectorId = XplanLayer1Collector
KnowledgeFreshness:Sources:XplanLayer1:CollectorVersion = 1.0
...
```

**TTL numbers are not approved in this plan.** Production configuration omits `MaxAgeHours`. Missing max-age is **MissingPolicy**: do not reuse; perform ExternalQuery; log the reason; do not fail the customer request. Tests supply explicit `MaxAgeHours`.

Legal persist flags already exist (`Collectors:PersistLiveGovernmentPayloads`). If persist is disabled, Evaluate returns Missing/`PersistDisabled` and collect must not write shared observations from live payloads (today’s conflict). Fixtures remain the Development path.

Parcel geometry provider is **not** a separate customer-facing source in the first slice. It runs only when Planning performs an ExternalQuery (bundled). Fresh Planning reuse skips both XPLAN and geometry HTTP/fixture calls.

---

## 5. Missing / Fresh / Stale algorithm

Deterministic. `now = IClock.UtcNow`.

```text
obs = current observation for (sourceKey, parcelId)

if persist disabled for live and this would be a live write:
    return Missing (PersistDisabled)   -- do not reuse a cache we are not allowed to keep

if obs is null:
    return Missing (NoObservation)

if obs.Result == Failed:
    return Missing (PreviousFailed)    -- not Stale-of-success; see §6

if obs.CollectorVersion != currentCollectorVersion
   or obs.ParserVersion != currentParserVersion:
    return Stale (CollectorVersionChanged | ParserVersionChanged)

maxAge = config[sourceKey].MaxAge
if now >= obs.CollectedAt + maxAge:
    return Stale (SuccessfulResultExpired)

return Fresh (SuccessfulResultWithinMaxAge)
  LastSuccessfulCollectedAt = obs.CollectedAt
  ExpiresAt = obs.CollectedAt + maxAge
```

`MatchFound` and `CollectedNoMatch` use the **same** age/version clock. Fresh no-match is Fresh.

Optional explicit invalidation (later, not first slice): admin/support sets `SupersededById` to a sentinel or inserts a Failed/forced-stale observation. First slice: version bump or TTL only.

---

## 6. MatchFound / CollectedNoMatch / Failed semantics

| Observation Result | Reusable as Fresh? | Meaning |
| --- | --- | --- |
| `MatchFound` | Yes, if policy Fresh | Current non-superseded facts/relations from that source for the parcel |
| `CollectedNoMatch` | **Yes, if policy Fresh** | Successful query; zero matches; **not** “permits do not exist in the world” |
| `Failed` | **No** | Transport/provider error; absence is not determined |

### Failed (decision)

**Failed is not reusable positive or negative knowledge.** It must not evaluate as Fresh.

A later case **retries the external source** unless a **separate** failure backoff says otherwise.

First-slice failure policy:

- Do not apply success TTL to Failed.
- Default: `PreviousFailed` → behave like Missing (call provider again on next collect).
- Optional later: `RetryNotBefore = Failed.CollectedAt + FailedRetryDelay` to avoid stampeding a down API. **Not required** for the smallest slice; if omitted, every collect retries immediately.

Store Failed observations for audit and to distinguish “never tried” vs “last try failed.” Current Failed row is superseded by the next attempt (success or another failure).

Customer wording for Failed stays extract-scoped: “query failed; absence is not determined.” Never “no permit.”

### CollectedNoMatch (decision)

**Fresh no-match is real shared knowledge.** Day 1 successful empty permit query is reusable on Day 3 without calling the API. Coverage must cite Day 1 `CollectedAt` and the source name, and must not imply Case B queried the GIS.

---

## 7. Collector / parser version invalidation

Store on **every** `SharedCollectionObservation`:

- `CollectorId` / `CollectorVersion` — identity of the Application collect use case / adapter contract (existing constants such as `XplanLayer1Parser` stay parser-side).
- `ParserId` / `ParserVersion` — already on Evidence; copy the **current** collector constants onto the observation at write time.

Do **not** use `Assembly.GetName().Version`.

If either version string on the current observation ≠ the running collector’s constants → `Stale` even if TTL remains. Next ExternalQuery writes a new observation with the new versions and may re-parse/re-assert facts (supersede).

Bump versions only when interpretation or query shape changes, not on every deploy.

---

## 8. Supersession / current-fact model

Evidence remains **append-only**. Never delete historical Evidence.

When ExternalQuery returns a **new** hash for a plan/complex/permit:

1. Insert new Evidence + Facts.
2. Set previous **current** facts of the same `(SpatialEntityId, FactType)` (or tighter natural key) `SupersededByFactId` → new fact.
3. Insert new `Intersects` (etc.); set previous current relation `SupersededById`.
4. Do not rewrite old fact payloads.

When ExternalQuery returns the **same** hashes (source unchanged, we only reconfirmed):

- Reuse Evidence rows (existing hash lookup).
- Insert a new observation (`CollectedAt = now`, same fingerprint). Supersede previous observation.
- Facts/relations stay current unless the result set **shrank** (a plan disappeared): then supersede facts/relations that are no longer in the result, even if their bytes still exist. Current eligibility is “in the latest successful MatchFound set,” not “bytes still in the table.”

**Current eligible facts** for a source after MatchFound:

```text
Facts/relations whose Evidence is in the latest successful observation’s
attributed set (or still current and linked by current Intersects from this parcel
created/confirmed by that observation)
AND SupersededByFactId / SupersededById IS NULL
```

Smallest implementation that is correct:

- Persist `shared_collection_observation_evidence (ObservationId, EvidenceId)` for MatchFound (the evidence rows this query produced or reused).
- CollectedNoMatch: no evidence links.
- CurrentEligible: for Fresh/used observation with MatchFound, load those evidence ids → facts/relations that cite them and are not superseded; plus entities those facts sit on.

`GetReachableSharedKnowledgeAsync` **must not** remain the analysis entry point. Replace its use in Analyze/GenerateReport with `ICurrentEligibleSharedKnowledge` (§11).

`spatial_entities.geom` may still be updated in place as a **current** display cache; snapshots must not depend on it (they already cite evidence ids / JSON). No change required for PDF.

Old ReportSnapshot A keeps copied JSON and old evidence ids. GET does not re-query eligibility.

---

## 9. Case CollectionRun integration

Keep `collection_runs` case-private. Extend, do not share.

Additive fields:

| Field | Purpose |
| --- | --- |
| `Acquisition` | `ExternalQuery` \| `ReusedSharedObservation` |
| `SharedCollectionObservationId` | FK, required when this kind ran |
| `CollectorId` / `CollectorVersion` | Copy from running collector or from observation on reuse |
| `ParserId` / `ParserVersion` | Same |

`Kind` adds `Planning`. `State` stays `MatchFound` | `CollectedNoMatch` | `Failed` (and absence of a row = `NotCollected` for that case).

Upsert-per-(case, kind) may remain for “latest run on this case.” Do not copy another case’s run. On reuse, `RetrievedAt` / coverage time **must be observation.CollectedAt**, not `clock.UtcNow`.

Customer-facing snapshot language (not “cache”):

| Acquisition | Coverage phrasing |
| --- | --- |
| `ExternalQuery` | Collection performed for this investigation at `CollectedAt` |
| `ReusedSharedObservation` | Result reused from a successful collection of this source on `CollectedAt` (not queried again for this investigation) |

Authorize as today (`Collect`). Response metadata may include `freshness`, `acquisition`, `externalCall`, `observationId`, `collectedAt` — no `StorageKey`, no “cache hit.”

---

## 10. Planning integration

Smallest alignment with Phase 2:

1. Add `CollectionKind.Planning`.
2. `CollectPlanningKnowledge` uses the same evaluate → skip-or-fetch → observation → case run path as permits/MOCH.
3. `HasPlanningCollection` for **new** snapshots: Planning `CollectionRun` exists on the case (not inferred from leftover shared facts).
4. `HasPhase3Collection` unchanged in spirit: UrbanRenewal or Permits **runs on this case** (now including reuse runs).

Existing stored snapshots (schema 1.1/1.2) are immutable; do not rewrite them. New generates after this slice use the run-based inclusion rule so B cannot get a planning section solely because A collected last year and B never POSTed planning.

Parcel geometry fetch is internal to Planning ExternalQuery (see §4).

No new public collector. Same `POST .../collections/planning`.

---

## 11. CurrentEligibleSharedKnowledge design

One Application service, used by **Analyze** and **GenerateReport** (and only those for intelligence). Finding rules keep receiving `AnalysisContext`; they do **not** call policies.

```text
ICurrentEligibleSharedKnowledge
  GetAsync(propertyCaseId, now, ct)
    → facts, evidence, entities, current relations, observed events
    → plus the case CollectionRuns (already case-private)
```

Algorithm:

1. Load case CollectionRuns (Planning, UrbanRenewal, Permits).
2. For each run with `State` in {MatchFound, CollectedNoMatch} and a linked observation:
   - If observation is **current** and policy.Evaluate is **Fresh** (or the run’s Acquisition is ExternalQuery **from this same analysis clock tick** — i.e. collected in this session before analyze): include that source’s knowledge.
   - If the observation has since become Stale (clock advanced between collect and analyze): **do not** include that source’s GIS facts; treat as if that source were NotCollected for eligibility (force the professional to collect again). Do not silently use stale rows.
3. MatchFound: load evidence attributed to that observation (and current non-superseded facts/relations derived from them, plus the parcel entity).
4. CollectedNoMatch: include **no** match facts for that source; coverage still comes from the run/observation.
5. Failed run: no match facts; coverage Failed.
6. Kind with no run: NotCollected; **exclude** that source’s shared facts even if they exist on the parcel.

Private case evidence/facts are loaded separately (existing repository) and unioned **after** this filter. Never include another case’s private rows.

This stops “all reachable shared facts” from entering analysis.

Walk of spatial relations remains for explainability **within** the eligible set (SubParcel → Parcel → Intersects → Plan), but Intersects not attributed to a used observation are dropped.

---

## 12. Report / source-coverage implications

No Report schema 1.3 required if coverage objects gain additive JSON fields (same 1.1/1.2 section ids). Prefer additive fields on existing coverage objects; old readers ignore unknowns. Do **not** bump schema solely for acquisition.

Planning section: include iff Planning CollectionRun exists.

`urbanRenewalAndPermits`: include iff UrbanRenewal or Permits run exists (reuse counts).

Coverage object (illustrative):

```text
state            -- MatchFound | CollectedNoMatch | Failed | NotCollected
collectedAt      -- observation.CollectedAt
acquisition      -- queriedForThisInvestigation | reusedPriorSuccessfulCollection
sourceName
collectorVersion / parserVersion
observationId    -- optional internal; omit if we do not want ids in the customer JSON
                   (prefer include: snapshot must cite the observation for audit)
noneFoundWording -- only when CollectedNoMatch; cite date + source; never “there is no permit”
failedWording    -- only when Failed
```

Reuse CollectedNoMatch example (professional, honest):

> No matching permit was found in Tel Aviv IView2 layer 772 in a successful collection performed on {collectedAt:O}. This investigation reused that result; the source was not queried again. This is not a determination that no permit exists.

Never: “queried just now,” “cache,” “there is no permit,” “the plan applies.”

PDF: no renderer change required if snapshot wording is correct; GET still does not collect. Out of this slice to restyle PDF.

Disclaimer `NotALegalOpinion` unchanged.

---

## 13. DB delta (additive)

```text
knowledge_source_keys check: 'XplanLayer1' | 'MochDeclaredComplexes' | 'TelAvivIView2Layer772'

shared_collection_observations
  Id uuid PK
  SourceKey text NOT NULL
  SpatialEntityId uuid NOT NULL  -- parcel
  Result text NOT NULL           -- MatchFound | CollectedNoMatch | Failed
  CollectedAt timestamptz NOT NULL
  CollectorId text NOT NULL
  CollectorVersion text NOT NULL
  ParserId text NOT NULL
  ParserVersion text NOT NULL
  PolicyId text NOT NULL
  PolicyVersion text NOT NULL
  ResultFingerprint text NULL
  ErrorCode text NULL
  SupersededById uuid NULL REFERENCES shared_collection_observations(Id)
  CreatedAt timestamptz NOT NULL

UNIQUE (SourceKey, SpatialEntityId) WHERE SupersededById IS NULL
INDEX (SpatialEntityId, SourceKey, CollectedAt)

shared_collection_observation_evidence
  ObservationId uuid NOT NULL
  EvidenceId uuid NOT NULL
  PRIMARY KEY (ObservationId, EvidenceId)
  -- Evidence must be shared (SpatialEntityId NOT NULL)

collection_runs additive:
  Acquisition text NULL          -- ExternalQuery | ReusedSharedObservation
  SharedCollectionObservationId uuid NULL FK
  CollectorId text NULL
  CollectorVersion text NULL
  ParserId text NULL
  ParserVersion text NULL
  Kind check adds 'Planning'
```

XOR: observations have `SpatialEntityId` only.

Do not add tenant ids. Do not modify `reports.snapshot`. Facts/relations already have supersession columns; **start writing them**.

---

## 14. API impact

No new resource family required.

| Endpoint | Change |
| --- | --- |
| `POST .../collections/planning` | Same authz; may skip provider; return freshness + acquisition + `externalCall`; always writes Planning CollectionRun |
| `POST .../collections/urban-renewal` | Same |
| `POST .../collections/permits` | Same |
| `POST .../analysis` | Uses CurrentEligibleSharedKnowledge; 409 still if no private evidence |
| `POST/GET .../reports` | New snapshots include coverage acquisition; GET unchanged |
| PDF routes | **No change** |

GET still never collects. Collect still requires resolved parcel.

Optional: `GET .../collections` summarizing this case’s runs — **not** in the smallest slice.

---

## 15. Migration / backward compatibility

Existing shared Evidence/Facts/Relations **stay**. They have no observation rows.

**Fail closed:** `obs is null` → Missing → next collect **does** call the provider (fixtures in tests: one extra fixture call, then hash-reuse of evidence). Then an observation exists.

Do **not** silently treat pre-slice GIS rows as Fresh (unknown collection time vs policy, no no-match record).

Optional one-time backfill is **out of the smallest slice** (would invent CollectedAt from `MAX(evidence.RetrievedAt)` and could not reconstruct CollectedNoMatch).

Old ReportSnapshots: untouched. `HasPlanningCollection` change applies only to **new** builds.

Cases already `Analyzed` without Planning runs: re-analyze after this slice would drop un-run sources from eligibility until collect is POSTed — correct per §11. Document in release notes if anyone relies on “analyze after A collected, B skipped collect.”

Phase 1–5 tests that POST collect then analyze remain valid; they will create observations. Tests that analyze after **another case’s** collect **without** B collecting planning may lose inherited planning findings — **update those tests** to POST collect on B (expected product). Phase 4 `reusedEvidenceCount` must be reinterpreted: reuse may mean skipped HTTP (`externalCall=false`) rather than hash-after-fetch.

---

## 16. Failure behavior

| Failure | Behavior |
| --- | --- |
| Provider throws | Observation Result=Failed; case run Failed; no match facts from this attempt; do not supersede successful current observation **or** do supersede current with Failed so Fresh success is not still “current”? **Decision:** Failed insert becomes current, superseding previous success. Then Evaluate(Failed)=Missing-like retry. Downside: a blip hides last success from Fresh reuse until the next success. **Alternative (preferred):** Failed is stored but **does not** supersede a current **successful** observation. Current success remains for Fresh evaluation; Failed is last-attempt audit with `SupersededById` unused / separate “last failure” or a non-current row. **Preferred:** keep current successful observation; append Failed with `SupersededById` already set to null **violates uniqueness**. So: store Failed as **non-current** (`SupersededById` = current success id, i.e. “not the eligible current”) **or** a sibling table. Simplest unique-current rule: **only successful observations are current.** Failed rows always have `SupersededById` = self-sentinel or a dedicated `IsCurrent` only for success. |
| Persist disabled live | Existing 409; no observation from live |
| Analyze with stale observation after collect | Exclude that source (NotCollected for eligibility) |
| Partial feature persist | Same transaction as today (SaveChanges); fail the collect |

**Approved starting assumption for Failed vs current success:** Failed never becomes the **current eligible** observation. Unique current row is **successful only** (`Result IN (MatchFound, CollectedNoMatch)`). Failed rows are insert-only history without taking the unique current slot (partial unique index `WHERE SupersededById IS NULL AND Result IN ('MatchFound','CollectedNoMatch')`). Next success supersedes the previous success. Retry does not require wiping last MatchFound/NoMatch until a **successful** refresh replaces it.

If we Stale-refresh and the new call **Fails**, keep previous successful current observation (still Stale by TTL, not Fresh). Case run is Failed. Analysis for **this** case uses Failed coverage for that source (this investigation did not obtain a result), and **does not** fall back to the stale success for **this case’s** eligible facts (honest: we tried, failed, absence not determined). Other cases still see Stale on the old success and will also retry.

---

## 17. Concurrency

Two cases collect Missing the same parcel/source:

- Both may call the provider (acceptable; no distributed lock).
- Evidence hash unique/get-or-create (on conflict, reload existing row).
- Spatial entity natural-key insert reloads on unique conflict.
- Current Intersects insert reloads on unique conflict.
- Successful observation insert: the previous current success is self-superseded first so the unique current-success index is free, then the new row is inserted. On unique violation, reload the winner and treat this case as reuse of that observation.

Do not introduce Redis locks. Correctness is one current successful observation per `(SourceKey, SpatialEntityId)`. Duplicate provider calls during a race are acceptable.

---

## 18. Required tests

Use `IClock` test double. **No `Thread.Sleep`.**

| Id | Scenario |
| --- | --- |
| T1 | Day 1 A: all three Missing → three external calls (fixtures count); observations MatchFound / MatchFound / CollectedNoMatch; Report A |
| T2 | Day 3 B (clock +48h, TTLs still covering): three collects, **zero** provider calls; runs Acquisition=ReusedSharedObservation; Report B ≠ A; B GET A report 404 |
| T3 | Permit coverage on B cites Day 1 CollectedAt; wording no “queried now”; no “there is no permit” |
| T4 | Day 10 C, permit max-age elapsed: XPLAN+MOCH skip; permits ExternalQuery once; new match appended; old evidence remains; Report C new; GET A and B snapshots byte-identical to original |
| T5 | ParserVersion bump: otherwise-unexpired observation → Stale → external call |
| T6 | Failed then retry: Failed not Fresh; second collect calls provider |
| T7 | Private Tabu same hash still two rows; observation hash lookup never sees them |
| T8 | Analyze without B posting planning: no planning findings/section from A’s facts |
| T9 | Supersession: P1 then P1+P2; new analysis sees both current; old snapshot still lists only P1’s copied ids |
| T10 | Concurrent double Missing collect: one or two provider calls; one current successful observation; both cases can complete |
| T11 | Phase 1–5 regression (authz, PDF IDOR, wording) |

Fixture collectors should be wrapped or counted (`CallCount`) in tests.

---

## 19. Ben Gurion Day 1 / Day 3 / Day 10 walkthrough

Address: שדרות בן גוריון 10, תל אביב-יפו. Parcel **6962 / 123 / 17**.

Assume (illustrative only, **not approved TTLs**): XPLAN and MOCH max-age > 10 days; permits max-age between 3 and 10 days.

**Day 1 — Client A**

- Resolve → Property 6962/123/17.
- Planning Missing → fixture/live XPLAN → MatchFound (intersecting plans) + geometry evidence. Observation O_plan_1. Case run ExternalQuery.
- MOCH Missing → MatchFound. Observation O_moch_1.
- Permits Missing → CollectedNoMatch. Observation O_perm_1. No permit evidence rows.
- Analyze: eligible = O_plan_1 + O_moch_1 + empty permits. Private Tabu facts. New findings.
- ReportSnapshot A (and optional PDF A). Coverage permits: CollectedNoMatch at Day 1, queried for this investigation.

**Day 3 — Client B**

- Resolve → **same** Property. New private Tabu ingest (new evidence id, same hash).
- Planning Fresh → **no XPLAN call**. Run ReusedSharedObservation → O_plan_1.
- MOCH Fresh → no call. Reuse O_moch_1.
- Permits Fresh CollectedNoMatch → **no TLV call**. Reuse O_perm_1.
- External calls: **zero**.
- Analyze: same eligible shared ids as A’s GIS, plus B’s private facts/claims.
- **New** ReportSnapshot B. Permits wording: successful collection on Day 1, **not queried again**. PDF B if requested. A unchanged. B cannot GET A.

**Day 10 — Client C**

- Planning/MOCH still Fresh → no calls.
- Permits Stale → TLV (or fixture) **once** → e.g. MatchFound P2. New evidence, new observation O_perm_2 supersedes O_perm_1 as current success. Case run ExternalQuery.
- External calls: **one**.
- Report C uses P2 + current plans/complexes. GET A still has empty permit list / Day 1 noneFound wording. GET B still Day 1 reuse wording.

---

## 20. Minimal implementation slice

When approved, implement **only**:

1. `SharedCollectionObservation` + evidence link table + unique current successful observation.
2. `IPropertyKnowledgeFreshnessPolicy` + config keys (TTLs supplied in test appsettings; production values wait for approval).
3. Collect use cases: evaluate first; skip provider on Fresh success; Failed retry; write observations; extend CollectionRun; `CollectionKind.Planning`.
4. Fact/relation supersession on refresh when the result set changes.
5. `ICurrentEligibleSharedKnowledge` replacing `GetReachableSharedKnowledgeAsync` in Analyze + GenerateReport.
6. Snapshot coverage acquisition + honest no-match reuse wording; planning inclusion from CollectionRun.
7. Tests T1–T11 with clock offsets.
8. Docs: this plan marked implemented; no Phase 6.
9. PostgreSQL advisory-lock single-flight per CollectionKey (check → lock → re-check); coalesced Failed via `collection_flight_results`.

**Out:** Redis, jobs, PDF restyle, shared coverage for Failed-as-fresh, backfill of historical GIS, SeaweedFS, billing, AI, Docker, new sources.

---

## 21. Cross-process single-flight (PostgreSQL advisory locks)

**Status:** Required concurrency fix for the freshness slice. Not Phase 6. No Redis.

Duplicate provider calls during a Missing/Stale race are forbidden. The unique current-success observation index protects persistence, not external providers.

### CollectionKey

Logical collection identity:

```text
SpatialEntityId | KnowledgeSourceKey | CollectorId | CollectorVersion | ParserId | ParserVersion
```

Canonical string (UTF-8, ordinal):

```text
pi-collection-flight|{spatialEntityId:D}|{sourceKey}|{collectorId}|{collectorVersion}|{parserId}|{parserVersion}
```

Advisory lock keys: SHA-256(canonical), first 8 bytes as two big-endian `int32` arguments to `pg_advisory_lock(k1, k2)`. Different parcels and sources hash independently. Collisions in a 2^64 space are accepted for this slice.

### Coordination mechanism

Session-level PostgreSQL advisory locks on a **dedicated unpooled** `NpgsqlConnection` (`Pooling=false`). An EF transaction / row lock is never held across the provider HTTP call.

- `SET lock_timeout` plus Npgsql command timeout; waiting is never indefinite.
- Wait uses the caller’s `CancellationToken`.
- Explicit `pg_advisory_unlock` in `Dispose`; connection disposal is additional safety. A lock is never returned to the pool while held (`Pooling=false`).
- Connection loss drops the backend session and releases the lock.
- Waiters each occupy one unpooled session while blocked in `pg_advisory_lock`. `collection_flight_results` has no FK onto observations so supersession and test cleanup are unconstrained.

`collection_flight_results` is a short-lived PostgreSQL-authoritative row keyed by Canonical CollectionKey (`Success` | `Failed` + observation id). It exists so coalesced waiters can observe a **Failed** outcome (Failed never occupies the current-success slot, so re-evaluate alone would retry).

### Check → lock → re-check

```text
1. Evaluate freshness.
2. If Fresh: reuse immediately. No lock. No provider.
3. If Missing/Stale: Acquire leadership for CollectionKey
     pg_try_advisory_lock; if false, waiters block in pg_advisory_lock until they acquire or time out.
4. Re-read current SharedCollectionObservation. Re-evaluate.
5. If now Fresh: reuse (ReusedSharedObservation). Do not call provider.
6. Else if this request waited (try_lock was false) and collection_flight_results
   is Success: reuse that observation (covers MissingPolicy, where TTL Fresh is false).
7. Else if this request waited and collection_flight_results is Failed:
   apply the same Failed observation to this case. Do not call provider.
8. Else this request is leader: exactly one ExternalQuery, persist observation,
   upsert collection_flight_results, then unlock.
```

Immediate `try_lock` success after a prior Failed flight is a **new** attempt (Failed is not Fresh). Sequential retry still queries once more. Coalesced waiters do not.

### Failure

- Leader provider failure: no Fresh/current-success observation; leader CollectionRun is Failed / ExternalQuery; flight result is Failed; lock released.
- Waiters that queued on the advisory lock terminate with the same Failed observation (CollectionRun Failed / ReusedSharedObservation) and HTTP `CollectionFailed`.
- They do not stampede into simultaneous retries.
- A later request that acquires the lock without waiting may retry (Failed is never Fresh). That is sequential recovery, not a waiter storm.
- Leader crash before writing a flight result: lock is released by session drop; the next acquirer becomes leader (crash recovery).

### Cancellation

- Cancelling one waiter cancels only that waiter’s lock wait. The leader and other waiters continue.
- Once a request has become leader, the shared collection continues with a bounded **leader-work timeout**, independent of the originating HTTP `CancellationToken`, so existing waiters are not stranded if the leader’s HTTP client disconnects.
- Leader-work timeout is treated as collection failure (Failed observation + coalesced waiters).

---

## Architecture Decisions Requiring Approval

1. **New `SharedCollectionObservation` (shared) + extended case `CollectionRun` (private).** Do not share CollectionRun.
2. **Successful CollectedNoMatch is reusable Fresh knowledge.** Failed is never Fresh; Failed does not occupy the unique **current successful** observation slot; this case’s Failed collect still means this investigation has Failed coverage (no silent fallback to stale success).
3. **Freshness = per-source max age + collector/parser semantic version**, evaluated with `IClock`. TTL **values** are configuration and **not** approved here.
4. **Fail-closed for pre-slice GIS:** no observation → Missing → collect. No invented backfill in the first slice.
5. **Analysis and new reports use only sources this case collected (external or reuse), filtered by CurrentEligibleSharedKnowledge.** No more implicit “all reachable shared facts.”
6. **Planning joins the same CollectionRun/observation model.** New snapshots include planning iff this case has a Planning run.
7. **Supersede facts/relations on result-set change; never delete Evidence.** Snapshots stay immutable copies.
8. **Parcel geometry fetch is bundled with Planning ExternalQuery** (not a fourth customer source in this slice).
9. **Resolved.** Production without max-age: MissingPolicy → ExternalQuery (fail-closed for reuse, not a customer error). Tests/dev may set explicit TTLs. Production TTL values remain a product/legal/operational decision.
10. **API:** same collect URLs; additive JSON; no cache vocabulary; no PDF/Phase 6 work.

---

## Stop

Implemented. Do **not** begin Phase 6. Production `MaxAgeHours` values remain unapproved.
