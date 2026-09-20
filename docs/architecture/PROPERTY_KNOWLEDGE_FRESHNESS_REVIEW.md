# Property knowledge freshness vs report reuse

**Date:** 2026-09-19  
**Status:** Accepted verification. Implementation: [PROPERTY_KNOWLEDGE_FRESHNESS_PLAN.md](PROPERTY_KNOWLEDGE_FRESHNESS_PLAN.md). Not Phase 6.  
**Inspected:** Phase 1–5 code as of this date (collectors, resolution, analysis, reports, PDFs, ADR-006/007 docs).

This document answers whether a later `PropertyCase` on the same cadastral identity can inherit another customer’s **ReportSnapshot** / **PDF**, and how **shared Property Knowledge** is actually reused today versus the intended freshness model.

TTL numbers are **not** approved here.

---

## Vocabulary (do not collapse)

| Concept | Meaning in this product |
| --- | --- |
| **Property** | Stable cadastral / case-facing identity (`properties` keyed by block/parcel/sub-parcel → `SpatialEntity` SubParcel). |
| **Shared Property Knowledge** | Platform-custodied Source / Evidence / Facts / Relations / ObservedEvents keyed by `SpatialEntityId` (XOR: no `PropertyCaseId`). |
| **PropertyCase** | One customer’s investigation. Private evidence, claims, findings, collection runs, reports, PDFs. |
| **ReportSnapshot** | Immutable JSON intelligence document for **one case at one generate time**. Insert-only `reports` row. |
| **ReportPdf** | Immutable presentation of **one** ReportSnapshot (`report_pdfs` → case-owned Asset). |

**Allowed:** reuse eligible **shared knowledge** across cases (subject to source policy and legal review).

**Forbidden:** reuse ReportSnapshot or ReportPdf as the intelligence source or deliverable for another case.

---

## 1. Current behavior found in code

### 1.1 Resolution (Case B → same Property as Case A)

`ResolvePropertyCase` (`src/PropertyIntelligence.Application/Resolution/ResolvePropertyCase.cs`):

- If Case B has case-private Tabu facts/evidence, parcel ref is read from **B’s** private extract (or parser peek). Same fixture bytes as A do **not** share an Evidence row.
- `GetPropertyByParcelRefAsync(block, parcel, subParcel)` reuses the existing **Property** identity and links `property_cases.property_id` + `ResolvedParcelSpatialEntityId`.
- Shared `SpatialEntity` Parcel / SubParcel and `IncludedIn` are get-or-create. Hierarchy evidence is reused **by ContentHash** of a synthetic cadastral-key payload, not by TTL.

Case B therefore resolves to the **same Property / parcel SpatialEntity** as Case A. It does **not** copy Case A’s report, findings, claims, Tabu, or PDF.

### 1.2 What is reused when collectors run

Planning (`CollectPlanningKnowledge`), urban renewal (`CollectUrbanRenewalKnowledge`), and permits (`CollectPermitKnowledge`) all follow the same pattern:

1. Require resolved parcel geometry.
2. **Always call** the provider/collector (`IPlanningFeatureCollector`, `IUrbanRenewalComplexProvider`, `IMunicipalPermitCollector`, `IParcelGeometryProvider`). Fixture or live — the adapter is invoked.
3. For each returned feature, SHA-256 the raw JSON (or use geometry `ContentHash`).
4. `ISharedKnowledgeWriter.FindEvidenceByHashAsync` — **shared custody only** (`SpatialEntityId IS NOT NULL`).
5. If a shared Evidence row with that hash exists → count `reusedEvidenceCount`, do **not** insert a second evidence/fact payload; may still ensure an `Intersects` relation exists.
6. If missing → insert new shared Source + Evidence + Facts (and ObservedEvents for Phase 3).

There is **no** `RetrievedAt` vs TTL comparison. There is **no** parser-version gate. “Reuse” means **byte-identical payload already stored**, after the external/fixture call has already returned.

`FindEvidenceByHashAsync` (`SpatialKnowledgeRepository`):

```text
WHERE ContentHash = :hash AND SpatialEntityId IS NOT NULL
```

Private Tabu hashes are invisible to this lookup (Phase 4 test `Private_evidence_hash_is_isolated_across_cases`).

### 1.3 Analysis silently unions reachable shared knowledge

`AnalyzePropertyCase` always:

- Parses **this case’s** private evidence into case-private facts (Tabu).
- Loads `GetReachableSharedKnowledgeAsync(subParcel, parcel)` — **all** shared facts/evidence/relations/events on reachable entities (current relations only: `SupersededById IS NULL`).
- Runs `FindingRuleSet` on the **union**.
- Writes **new** case-private findings / claim assessments. Replaces case-private facts from Tabu only (`ReplaceFactsAsync` with private facts). Shared facts are not copied onto the case.

Therefore Case B can receive planning / urban-renewal / permit **findings** from Case A’s shared facts **even if B never POSTed those collectors**, as long as B is resolved to the same parcel and analyzes.

Planning report section inclusion (`HasPlanningCollection`) is “shared plan/geometry facts or Intersects-to-Plan exist,” not a case `CollectionRun`.

Phase 3 **report section** `urbanRenewalAndPermits` requires a **case-private** `CollectionRun` (`HasPhase3Collection`). Findings for overlapping complexes/permits can still fire from shared facts without B’s CollectionRun (`UrbanRenewalPermitCoverageLimitationRule` also fires if those facts exist).

### 1.4 Reports and PDFs

`GenerateReport`:

- New `reportId` every POST.
- Snapshot JSON is a **copy** of intelligence at `generatedAt` (section payloads, evidence ids, hashes, collection-run coverage for 1.2).
- Insert-only. GET returns stored JSON. GET does not re-analyze or re-collect.

`GenerateReportPdf`:

- Requires the report to belong to **this** `propertyCaseId`.
- Idempotent only on `(ReportId, BrandingRevisionId, RendererVersion)` (or `(ReportId, RendererVersion)` when system cover).
- Asset custody is **PropertyCase**. No lookup by Property / parcel / ContentHash of another case’s PDF.

There is no API that returns Case A’s snapshot or PDF for Case B. Authorization 404s nested IDs on the wrong case (Phase 4 / Phase 5 tests).

### 1.5 Supersession and geometry

Schema supports `facts.SupersededByFactId` and `spatial_entity_relations.SupersededById`. Collectors **never write** supersession. `AddCurrentRelationAsync` inserts; it does not close the previous current relation.

If the source later returns **different bytes** (new hash), collectors **append** a second Evidence + Facts on the same Plan/Project entity. `GetReachableSharedKnowledgeAsync` returns **both**. Rules use `FirstOrDefault` for `PlanIdentity` — which row wins is undefined. Old evidence rows remain (append-only bytes). `spatial_entities.geom` is **overwritten** in place (`UpdateGeometryAsync`).

### 1.6 CollectionRun

Case-private. Kinds today: `UrbanRenewal`, `Permits` only (no `Planning`). Upsert **deletes** the previous row for `(PropertyCaseId, Kind)` then inserts — not an append-only history even on one case. Written **after** the provider call (or on failure). No field for “external source was not called.”

`CollectedNoMatch` / `Failed` persist **only** this case’s CollectionRun. They do **not** write shared “absence” evidence. Negative collection is therefore **not** a reusable shared fact.

### 1.7 Live providers

Live XPLAN / TLV persist is still gated (`PersistLiveGovernmentPayloads` / Live MOCH rejected). When enabled, the same hash-after-fetch path would apply. Fixture adapters always return the same JSON, so the second case always “reuses” after always calling the fixture.

---

## 2. Intended behavior

Product rule (this clarification):

```text
New PropertyCase
  → Resolve Property (reuse identity, not reports)
  → For each required collector / source
        shared knowledge missing  → COLLECT
        shared knowledge FRESH    → REUSE, skip external call
        shared knowledge STALE    → COLLECT, append + supersede
  → Analyze Case B = current eligible shared ∪ B private evidence ∪ B claims ∪ B coverage
  → NEW ReportSnapshot B
  → NEW PDF B if requested
ReportSnapshot A and PDF A unchanged
```

Private data from A never becomes shared. Freshness is **source-specific policy**, not one global TTL, and not a domain enum on every row (ADR-006 §6).

Reports/PDFs remain immutable issued deliverables for **one** case. Download again: yes. Serve as property cache: no.

---

## 3. Gaps

| # | Gap | Severity |
| --- | --- | --- |
| G1 | No freshness policy object, config, or evaluation | **Product** — intended model not implemented |
| G2 | Collectors always call the provider before hash reuse; cannot skip the external API | **Ops / legal** (rate limits, ToS) |
| G3 | Analysis unions all reachable shared facts with no freshness filter and no explicit collect requirement for planning | **Semantics** — B may “inherit” A’s GIS age silently |
| G4 | Stale refresh with new bytes duplicates facts; does not supersede | **Correctness** after real source change |
| G5 | `CollectedNoMatch` / `Failed` are case-private only — cannot reuse “we already queried, nothing found” | **Coverage honesty** |
| G6 | `CollectionRun` cannot represent “not called because fresh shared knowledge reused” | **Coverage / audit** |
| G7 | Planning has no `CollectionRun`; coverage is “section present vs omitted” | **Inconsistent** with Phase 3 |
| G8 | `GetReachableSharedKnowledgeAsync` does not filter `SupersededByFactId` (harmless until supersession exists) | Latent |
| G9 | Live `spatial_entities.geom` overwrite vs append-only evidence payloads | Provenance of *current* geometry |
| G10 | Illustrative TTLs in PHASE_2/3 plans were never coded; must not be treated as approved | Docs vs code |

What is **not** a gap relative to this clarification:

- Reports and PDFs are already case-scoped and not a shared cache.
- Private Tabu / claims / findings are already not hash-promoted into shared knowledge.
- Snapshot JSON already pins evidence ids/hashes for historical GET.

---

## 4. Current reusable-data rules (as implemented)

**May be reused across cases (by hash, after fetch, no TTL):**

- Shared Evidence/Facts on Parcel geometry, Plan, UrbanRenewalProject, permit features
- Shared `Intersects` / `IncludedIn` relations (current only)
- Shared ObservedEvents
- Property identity + SpatialEntity get-or-create

**Never reused across cases:**

- User-provided Tabu (case-private; same hash → two rows)
- Claims, claim assessments, findings
- CollectionRun
- ReportSnapshot, ReportPdf, branding
- Case parties / seller / intake

**Legal overlay (unchanged):** persisting live government payloads across customers remains **LEGAL REVIEW REQUIRED**. Fixtures + persist flag false is the current safety rail, not a freshness engine.

---

## 5. Proposed freshness-policy abstraction

Do **not** add `Reusable | ReusableUntilStale | NeverReuse` on every evidence row (ADR-006). Never-reuse stays implied by CasePrivate custody.

Application (not Domain) should own evaluation. Domain keeps `RetrievedAt`, `ContentHash`, `ParserId` / `ParserVersion`, supersession links.

Illustrative port (names not frozen):

```text
SharedKnowledgeFreshness: Missing | Fresh | Stale

ISourceFreshnessPolicy
  SourceKey                 -- e.g. XplanLayer1, MochDeclaredComplexes, TelAvivIView2772
  Evaluate(probe) → freshness

SharedKnowledgeProbe
  ParcelSpatialEntityId
  LatestSharedRetrievedAt?  -- max RetrievedAt of current eligible evidence for that source on reachable entities
  ParserId? / ParserVersion?
  HasCurrentMatchFacts      -- Intersects / identity facts exist
  HasRecordedCoverage?      -- see §9; today only case CollectionRun
```

Policy inputs (configuration, **values not approved**):

| Input | Role |
| --- | --- |
| Max age from `RetrievedAt` | Source-specific clock |
| Parser/collector version | Stale if stored parser is older than current collector |
| ContentHash | Identity of bytes; not a freshness clock by itself |
| Legal persist flag | If persist disallowed, treat as Missing (must not reuse cache) |

One policy instance per collector/source. No Redis, no generic cache framework, no background jobs in this design.

Optional later denormalized `fresh_until` is still unnecessary if evaluation is `now - RetrievedAt`.

---

## 6. Fresh / stale / missing decision flow

Per required source, **before** the external client:

```text
probe = latest shared evidence for this source on this parcel’s reachable entities
        (and, if we add it, shared coverage of absence)

if legal persist disabled or no eligible shared custody
    → Missing → COLLECT (and persist only if allowed)

if no current match facts AND no reusable coverage record
    → Missing → COLLECT
    (today: CollectedNoMatch is not shared, so this is always Missing for “empty” parcels)

if parserVersion incompatible with this collector
    → Stale → COLLECT (append + supersede)

if RetrievedAt older than source policy max age
    → Stale → COLLECT

else
    → Fresh → REUSE, skip provider
```

Hash equality is **not** the freshness decision. Hash is used **after** a collect to avoid duplicating identical bytes. Fresh reuse must not require a round trip to discover the hash.

POST collect remains explicit (GET never collects). Freshness short-circuits **inside** that command (or a future “ensure knowledge” coordinator). Analysis should consume **current eligible** shared knowledge as defined by the same policies, not “whatever rows exist.”

**Open product choice (see decisions):** if Case B analyzes without POSTing a collector, should planning facts from A appear? Intended flow says collectors are determined and evaluated first — implying analysis should not silently treat un-gated shared GIS as in-scope for B.

---

## 7. Provenance / supersession behavior

When COLLECT returns new bytes:

1. Insert new shared Source + Evidence (new id, new hash, new `RetrievedAt`).
2. Insert new Facts; set previous current facts’ `SupersededByFactId`.
3. Insert new `Intersects` (or other) relation; set previous current relation `SupersededById`.
4. Do not delete old evidence. Do not rewrite old fact payloads.

When COLLECT returns **identical** hash while policy said Stale (source unchanged):

- Keep existing evidence row (hash reuse).
- Optionally bump a **coverage** `RetrievedAt` (“reconfirmed”) without cloning bytes — only if we introduce a coverage record. Do not pretend a new intelligence document exists.

When FRESH:

- Do not insert evidence.
- Do not mutate historical rows.

`spatial_entities.geom`: prefer treating live geometry as **current cache** derived from the latest geometry evidence, or version it; in-place overwrite is acceptable only if reports never depend on the live column (snapshots cite evidence ids / payloads). Confirm before changing.

Historical ReportSnapshot already stores copied section JSON + evidence ids. Refresh must not UPDATE `reports.snapshot`.

---

## 8. CollectionRun implications

Today CollectionRun is the only place that records “this case asked this source,” and only for UrbanRenewal / Permits. It is the wrong grain for **shared** freshness, and the wrong place to hide A’s collection inside B’s case.

Problems if we skip the API but keep the current type:

- B would have no run → Phase 3 section omitted (`HasPhase3Collection`) even though shared permit facts exist; **or**
- B’s analysis still emits Phase 3 findings from shared facts while the snapshot omits the 1.2 section (inconsistent).
- No way to say NotCollected vs ReusedFresh vs CollectedNow.
- Replace-in-place upsert destroys even B’s own previous collect attempt.

**Proposed direction (not implemented):**

Keep CollectionRun **case-private** as “what this investigation used.”

Add an outcome that does not require a fake external timestamp:

| Outcome | Meaning |
| --- | --- |
| `CollectedExternal` | Provider called; persist as today |
| `ReusedFreshShared` | Provider not called; probe was Fresh |
| `Failed` | Provider called and failed |

`RetrievedAt` on a reuse run should be the **shared evidence’s** retrievedAt (or coverage retrievedAt), not `clock.UtcNow`, so wording cannot imply “queried just now.”

Planning should get the same coverage mechanism (new `CollectionKind.Planning` **or** a small `CaseSourceCoverage` table). Do not infer planning collection only from leftover shared facts.

Do **not** copy A’s CollectionRun row onto B (that leaks “A collected”). B writes **B’s** run with outcome ReusedFreshShared and links to shared evidence ids / hashes.

Shared **absence** (CollectedNoMatch) cannot be inferred from missing facts. If reuse of negative results is required, add **shared coverage** keyed by `(SpatialEntityId parcel, SourceKey)` with state, retrievedAt, parser version — still no case id, no customer id. That is a later schema decision (see below).

---

## 9. Source-coverage implications

| Situation | Today in snapshot | Honest representation if freshness reuse exists |
| --- | --- | --- |
| B collected, MatchFound | 1.2 `sourceCoverage.state=MatchFound`, `retrievedAt=now` | Unchanged if B actually called the source |
| B collected, hash-reused after fetch | Same; `reusedEvidenceCount` only on collect HTTP result | Coverage still looks like a live query |
| B skipped API because Fresh | No 1.2 section unless B has CollectionRun; planning section may still appear from facts | `state` from current shared matches; `retrievedAt` of reused evidence; **note: not re-queried; reused shared knowledge** |
| A had CollectedNoMatch last week | Only on A’s CollectionRun | B cannot reuse; would omit or show NotCollected unless shared coverage exists |
| Failed | A’s case only | Same — failure is not a reusable “truth” |

Never transform reuse into `CollectedNoMatch` ≠ `NotCollected` ≠ `Failed` ≠ `MatchFound`. Reuse is a **how we know**, not a new intelligence state.

`noneFoundWording` / `failedWording` must remain tied to a real collect (or a shared coverage record that recorded that state), never invented because B skipped the API.

---

## 10. Cross-case privacy verification

| Artifact | Case B can see Case A’s? | Mechanism |
| --- | --- | --- |
| ReportSnapshot / PDF | **No** | Nested under case + `ICaseAccessEvaluator`; PDF Asset is case-custodied |
| Findings / claims / assessments | **No** | Case-private tables; analysis writes new rows |
| Tabu / user upload | **No** | XOR custody; hash lookup ignores private rows |
| Seller / intake | **No** | Case row |
| Shared XPLAN / MOCH / TLV GIS | **Yes, if B is authorized on B’s case and knowledge is reachable** | No tenant FK by design (ADR-006). Residual **cache inference** risk remains (we already have GIS because someone asked) |
| CollectionRun of A | **No** | `property_case_id` |

Phase 4 test `Shared_knowledge_reuses_without_leaking_private_case_data` asserts hash reuse of planning evidence and 404 on A’s case/report. It does **not** assert freshness or skipped HTTP.

---

## 11. ReportSnapshot historical reproducibility verification

| Question | Answer in current code |
| --- | --- |
| Can old snapshot keep old evidence ids after a later collect? | **Yes.** Snapshot JSON is a copy. GET does not re-walk live facts. |
| Can a new snapshot use newer evidence? | **Yes, if** a new collect inserted new hashes **and** analysis/generate run after that. Today both old and new facts may appear together (G4). |
| Does PDF GET regenerate from live knowledge? | **No.** Streams stored Asset for that ReportPdf. |
| Could PDF B be A’s bytes? | **No**, unless someone passed A’s reportId on A’s case. Identity includes `ReportId` + case. |
| Are findings reused into B’s snapshot? | **No.** New analysis. Findings in the snapshot are B’s finding ids/codes copied at generate time. |

Reproducibility of A is **snapshot immutability**, not a live pin of the shared catalog. If shared evidence rows were **deleted**, A’s JSON would still contain hashes/payload excerpts already copied into sections; full raw payloads live in `evidence` and should not be deleted (append-only). Do not add GC of shared evidence referenced only by old snapshots without an explicit design.

---

## 12. Minimal changes required, if any

**No production change is required** to keep the Phase 5 PDF slice correct, or to keep “do not reuse reports/PDFs” true. That behavior already matches the clarification.

To match the **desired collector freshness flow**, a later approved slice (not Phase 6 by default — this is ADR-006 completion, not billing) would be approximately:

1. `ISourceFreshnessPolicy` + configuration keys (TTL values still unapproved; can ship with “always Missing” = today’s always-collect, or “Fresh if any shared hash exists” as an explicit interim — both need approval).
2. Collect use cases: evaluate **before** provider call; skip client on Fresh; persist B’s CollectionRun outcome.
3. On Stale collect: supersede facts/relations; keep old evidence.
4. Analysis: filter shared facts to **current non-superseded and policy-Fresh** (or require collect outcomes on the case). Pick one (decision below).
5. Shared coverage for absence **if** negative reuse is in scope; otherwise document that empty GIS results are never cross-case cached.
6. `CollectionKind.Planning` or equivalent coverage on the case.
7. Tests in §13.

Out of scope for that slice: Redis, job scheduler, AI, new collectors, SeaweedFS, billing, Docker.

---

## 13. Tests that would be needed

When a freshness slice is approved (not now):

| Test | Assert |
| --- | --- |
| Same Property, two cases, two reports | Distinct report ids; B GET A’s report → 404; B GET A’s PDF → 404 |
| Fresh shared planning | Second collect does **not** call provider (fake collector counter); reused evidence id; B CollectionRun outcome = ReusedFreshShared; snapshot coverage note does not claim a new query time |
| Stale shared planning (clock / parser) | Provider called; new evidence id; old evidence still GET-able via A’s snapshot ids; old snapshot JSON byte-identical; new snapshot cites new evidence id |
| Identical bytes on stale reconfirm | No duplicate Evidence row; supersession not required |
| Private Tabu same hash | Two evidence rows; `FindEvidenceByHashAsync` null for that hash |
| CollectedNoMatch on A | B does not inherit “no permit” without B collect **unless** shared coverage exists (then test that path separately) |
| Failed on A | B does not treat failure as reusable absence |
| Analysis without B collect | Per approved decision: either no planning findings, or findings only if Fresh and coverage recorded |
| PDF idempotency | Unchanged Phase 5 tuple; new snapshot → new PDF |
| Wording | Reuse path never says “there is no permit” / “plan applies” |

Existing tests to keep: Phase 2/3 `reusedEvidenceCount`, Phase 4 hash isolation and report 404, Phase 5 PDF IDOR.

---

## Answers to the twelve investigation questions

1. **Reused when B resolves to A’s Property:** Property identity, SpatialEntities, current relations, shared Evidence/Facts/ObservedEvents reachable from that parcel. Not Tabu, claims, findings, CollectionRuns, reports, PDFs.
2. **Reuse basis:** ContentHash (and get-or-create natural keys). **Freshness is not evaluated.**
3. **Freshness policy today:** Documented only (ADR-006, PROPERTY_KNOWLEDGE.md, PHASE_2/3 illustrative TTL). **Not represented in code or configuration.**
4. **Fresh / Stale / Missing:** Collectors cannot distinguish. Only “hash exists after fetch” vs “insert.” Analysis cannot distinguish stale vs fresh.
5. **Skip external API if fresh?** **No.** Provider is always called on collect.
6. **Recollect and supersede?** Recollect (always). Append on new hash. **Does not supersede.** Does not destroy old evidence rows. Does overwrite live `geom`.
7. **Old snapshot after refresh?** **Yes** — stored JSON + old evidence ids remain.
8. **New snapshot use newer evidence?** **Yes**, if new rows exist; may also still include old non-superseded facts.
9. **Private evidence A → B?** **No** (XOR + shared-only hash lookup). Confirmed by test.
10. **Snapshot/PDF as property cache?** **No.** New generate always inserts; PDF keyed by report+case.
11. **CollectionRun vs skipped fetch?** **Yes, a problem.** Runs are case-private, replace-in-place, written after fetch, missing for planning, and cannot encode reuse-without-call. Negative results are not shared.
12. **Coverage when reusing:** Not defined in code. Must not look like a live query at `now`. Should cite reused `retrievedAt`, hash/parser, and an explicit reuse note. Absence cannot be covered until shared coverage exists.

---

## Architecture Decisions Requiring Approval

1. **Confirm product rule:** Shared Property Knowledge may be reused; ReportSnapshot and ReportPdf are never a cross-case intelligence cache. (Code already matches the report/PDF half.)
2. **Analysis vs collect:** If Case B is resolved to a Property that already has shared GIS, must B still POST each collector (which may then no-op as Fresh), or may analysis consume Fresh shared knowledge with no collect command? **Recommended:** keep collect explicit; Fresh short-circuits inside collect; analysis uses shared facts only when this case has a coverage outcome for that source (CollectedExternal or ReusedFreshShared). Planning gets the same coverage hook.
3. **Negative reuse:** Is `CollectedNoMatch` reusable across cases via a new shared coverage record, or must every case query to establish absence? **Default recommendation:** do **not** reuse negative/failed results until a shared coverage type is designed and legally reviewed. Missing → COLLECT.
4. **Freshness policies:** Approve the `ISourceFreshnessPolicy` shape (Missing / Fresh / Stale from RetrievedAt + parser version + legal persist flag). **Do not approve TTL numbers in this document.**
5. **Interim policy if we implement before TTLs exist:** (a) always Missing (status quo collect), or (b) Fresh iff any shared current match facts exist (skip API; never expire). Pick explicitly; (b) is **not** the long-term model.
6. **Stale collect:** Require fact/relation supersession (not duplicate current facts) when hash changes.
7. **CollectionRun (or CaseSourceCoverage):** Add reuse outcome + Planning kind; `RetrievedAt` on reuse = shared evidence time; do not copy another case’s run.
8. **Snapshot coverage copy:** When ReusedFreshShared, store reused retrievedAt + reuse note; never rewrite A’s snapshot.
9. **Do not implement this slice until the above are approved.** Not Phase 6. No Redis, jobs, AI, new collectors, billing, or object-store change.

---

## Stop

Verification only. Production code was not modified. Phase 6 was not started.
