# Phase 5 plan — Professional reports, branding, assets & PDF

## Status

- Design: **Approved**
- Implementation: **Complete** (approved slice; local filesystem storage, QuestPDF Community renderer)
- Phase 1–4: **Complete and accepted**
- ADR-005 / ADR-006 / ADR-007: **Accepted** (unchanged)
- Visual/demo PDF created outside the application: **discussion aid only**, not a schema or renderer contract

Approved slice is implemented. Do not expand into Phase 6 or deferred items (SeaweedFS, signed URLs, billing, comments, AI narrative).

The intelligence pipeline is unchanged:

```text
Source → Evidence → Fact / Claim → Finding / ClaimAssessment → immutable ReportSnapshot → presentation renderer → PDF
```

AI must not become the source of truth. Findings remain deterministic and explainable.

---

## 1. Existing report architecture assessment

Inspected: `ReportSnapshot` / `ReportSnapshotBuilder`, `GenerateReport` / `GetReport`, finding/claim/collection enums, Phase 4 `Organization` + `ICaseAccessEvaluator`, EF `reports` / `organizations` / `evidence` tables.

### What already exists (authoritative)

| Area | Current state |
| --- | --- |
| Snapshot envelope | `id`, `propertyCaseId`, `generatedAt`, `schemaVersion`, `ruleSetVersion`, mandatory `disclaimer` (`NotALegalOpinion`), `sections[]` |
| Schema 1.0 | `propertyIdentification`, `ownership`, `encumbrances`, `itemsRequiringReview`, `sourcesAndEvidence` |
| Schema 1.1 | Additive `planning` when planning collection produced plan/geometry facts or Plan Intersects relations. Omission ≠ “no plans” |
| Schema 1.2 | Additive `urbanRenewalAndPermits` when a Phase 3 `collection_runs` row exists (UrbanRenewal or Permits). Includes `sourceCoverage` states, permit noneFound/failed wording, `claimsChecked`, observed events |
| Version axes | `schemaVersion` and `ruleSetVersion` are independent ([REPORT_MODEL.md](REPORT_MODEL.md)) |
| Persistence | `reports` insert-only: `Id`, `PropertyCaseId`, `SchemaVersion`, `RuleSetVersion`, `Snapshot` jsonb, `GeneratedAt`. GET is side-effect free |
| Generation | After `CaseStatus.Analyzed` + `CaseAction.GenerateReport`. Unions case-private + reachable shared facts/evidence. New snapshot each generate |
| Authorization | Phase 4 evaluator. GenerateReport vs Read. Viewer may read snapshot, may not generate |
| Organization | `Id`, `Name`, `CreatedByAccountId`, timestamps. No branding, no assets |
| Evidence binaries | Phase 1–3 store JSON payloads in `evidence.RawPayload` (jsonb), not files. No object store |
| Collection states | `NotCollected`, `CollectedNoMatch`, `MatchFound`, `Failed` on `collection_runs` (UrbanRenewal, Permits only) |
| Claims | Case-private. Assessments: `PartiallySupported`, `NotSupportedByCollectedEvidence`, `UnableToVerify` |
| Shared knowledge | ADR-006 XOR. Reports never reused across cases |

### What is missing for a professional deliverable

| Gap | Notes |
| --- | --- |
| Cover / letterhead | Not in snapshot (correct). No org logo, address, phone, email, footer |
| Executive summary section | Explicitly not a Phase 1 snapshot section. Counts can be **derived** from findings + coverage without a new truth graph |
| Standalone claim-verification section | Claims live inside `urbanRenewalAndPermits.claimsChecked` on 1.2 only |
| Planning as `CollectionRun` | Planning presence is inferred from facts/relations, not `CollectionKind.Planning` |
| Branding freeze | No revision of logo/name at render time |
| Binary assets | No Asset row, no object storage port |
| PDF | No renderer, no stored PDF, no PDF route |
| Language / theme | Not on snapshot (presentation) |
| Client / matter caption | CRM `Client` is out of scope (PRODUCT_MODES). Do not invent a second party model |
| Generated-by actor on snapshot | Audit has `ReportGenerated`; snapshot does not name the professional |

Do **not** redesign Phase 1–4 investigation tables to fill these gaps.

---

## 2. Proposed professional report structure

Recommended **render order** for a professional PDF. Inclusion is driven by the stored snapshot, not by a second investigation model.

| # | Rendered section | Source | Inclusion rule |
| --- | --- | --- | --- |
| 1 | Cover | Presentation (branding revision) + snapshot envelope (address, `generatedAt`, case id, disclaimer code) | Always, if a PDF is produced |
| 2 | Executive status (not a legal conclusion) | **Derived** from snapshot: finding counts, ReviewRequired list length, collection coverage | Always. Templated counts only. No AI. No traffic-light / score |
| 3 | Property identification | `propertyIdentification` | Always (present on 1.0+) |
| 4 | Ownership | `ownership` | Always |
| 5 | Encumbrances / registry | `encumbrances` | Always |
| 6 | Planning intelligence | `planning` | Only if section exists (schema ≥ 1.1 after planning collection) |
| 7 | Urban renewal | `urbanRenewalAndPermits.declaredComplexes` + applicability/coverage notes | Only if `urbanRenewalAndPermits` exists |
| 8 | Permits | `urbanRenewalAndPermits.permits` + `sourceCoverage.permits` | Same |
| 9 | Seller / broker claim verification | `urbanRenewalAndPermits.claimsChecked` | Only if that array is non-empty. If 1.2 section exists but no claims, omit the heading (do not invent “claims verified”) |
| 10 | Items requiring professional review | `itemsRequiringReview` plus Phase 3 review items already copied into 1.2 | Always render the 1.0 list. Deduplicate by finding code+rule if the same item also appears under 1.2 `reviewItems` |
| 11 | Evidence / source traceability | `sourcesAndEvidence` | Always |
| 12 | Source coverage / limitations | `planning.coverageNote` / `applicabilityNote`; `urbanRenewalAndPermits.sourceCoverage` + coverage notes | Render notes that exist. Do not invent a “all sources queried” page |
| 13 | Disclaimers | `disclaimer` + coverage/applicability notes | Always. Renderer must not drop `NotALegalOpinion` |

### Empty / unavailable / failed / no-match rules

| Situation | Render |
| --- | --- |
| Section omitted from snapshot (collection never ran) | **Do not render** that professional heading. Do not say “none found” |
| Section present, list empty, state `CollectedNoMatch` | Use stored `noneFoundWording` (or equivalent). Extract-scoped / source-scoped absence only |
| State `Failed` | Use stored `failedWording`. “Absence is not determined” |
| State `NotCollected` | If a coverage object exists, show “not collected.” If the whole section is omitted, stay silent |
| State `MatchFound` | Render listed complexes/permits/plans with Intersects ≠ applicability / participation |
| `absentInThisExtract` | Label as extract-scoped. Never “clear of attachments” |
| `PartiallySupported` claim | Show claim statement + status + rule/explanation + fact/evidence ids |
| `UnableToVerify` / `NotSupportedByCollectedEvidence` | Same. Never “claim is false” or “no project exists” |
| `parcel` / `registered` null | Show intake / seller; explicit “not in this snapshot” |

Preserve Phase 3 wording: never “there is no permit.”

---

## 3. ReportSnapshot vs presentation boundary

```text
ReportSnapshot          = intelligence document (immutable jsonb)
BrandingRevision        = frozen letterhead used for a specific PDF
Renderer + copy catalog = layout, locale, typography
PDF Asset               = bytes of one render of (snapshot, brandingRevision, rendererVersion)
```

| Belongs in ReportSnapshot | Does not belong in ReportSnapshot |
| --- | --- |
| Facts/findings/claims/assessments cited | Logo bytes or current logo URL |
| Evidence metadata + content hashes | Theme, fonts, page size, colors |
| Disclaimer + coverage/applicability notes | Organization phone/email/website (except as frozen on BrandingRevision) |
| Schema/rule-set versions | Language preference |
| Collection states and stored wording | “Prepared for {client}” CRM caption (out of scope) |
| Deterministic section payloads | PDF page numbers, running headers |

**Historical branding (Logo V1 vs V2):**

Do **not** copy logo bytes into `reports.snapshot` (bloats jsonb, mixes presentation with intelligence).

Do **not** re-render an old PDF against the *current* logo if the requirement is “the deliverable as issued.”

Recommended model:

1. `OrganizationBranding` — mutable **current** letterhead (what new PDFs use by default).
2. `OrganizationBrandingRevision` — **immutable** row created whenever current branding is applied to a PDF (or whenever branding fields/logo change). Stores display name, contact fields, footer text, `LogoAssetId`, and a content hash of those fields.
3. `ReportPdf` — `(ReportId, BrandingRevisionId, RendererVersion) → AssetId`. Insert-only.

A report generated under Logo V1 keeps `ReportPdf` → revision pointing at Logo V1’s `Asset`. Changing the org to Logo V2 does not mutate that row. A later `POST .../pdf` with current branding creates a **second** PDF asset.

GET of a specific PDF streams that asset. GET of “the” PDF for a report should mean the latest PDF for that report, or an explicit `pdfId` — see §12.

Re-rendering the **same** snapshot with V2 is a new deliverable, not a rewrite of V1.

---

## 4. Organization branding model

Keep `Organization` as membership/ownership identity (`Name` remains the org’s canonical name).

Put presentation fields on a **separate** 1:1 `OrganizationBranding` (current) plus append-only revisions.

Proposed current fields (profile only — never authorization):

| Field | Purpose |
| --- | --- |
| DisplayName | Letterhead; may differ from `Organization.Name` |
| LogoAssetId | Current logo `Asset` (org-custodied) |
| Address / Phone / Email / Website | Contact block |
| FooterText | Optional short footer |
| ProfessionalRegistrationText | Optional free text (license number). **Not** `ProfessionalType`, **not** a role |

Do **not** mix with permissions, `ProfessionalType`, billing, or case ownership.

`ProfessionalType` on Account stays profile metadata (Phase 4). It must not unlock branding or PDF.

Account-owned cases (no org): PDF may use a **personal letterhead** later; Phase 5 slice can allow unbranded/system cover only, or a minimal account-level branding revision. **DESIGN DECISION to approve:** org-owned cases get org branding; account-owned cases get a system cover + account display name only (no logo upload in the first slice).

---

## 5. Asset model

A generic `Asset` is justified: logo now; report PDFs now; Tabu/contracts/images later. Do not invent per-type tables for each MIME type.

Smallest correct shape:

```text
Asset
  Id
  StorageKey          -- opaque, not a public URL
  ContentType
  ByteSize
  ContentHash         -- sha256:…
  OriginalFileName    -- sanitized display name only
  CreatedAt
  CreatedByAccountId
  CustodyKind         -- Organization | PropertyCase
  OrganizationId      -- XOR
  PropertyCaseId      -- XOR
  Purpose             -- Logo | ReportPdf | (future: UploadedDocument, …)
```

Rejected extras for Phase 5: ACL columns on Asset, Seaweed fid, CDN URL, virus-scan status as SoT, thumbnail blobs.

Custody XOR: exactly one of `OrganizationId` / `PropertyCaseId`. **No** `OrganizationId` on shared SpatialEntity / shared Evidence / shared Facts.

Private-hash rule (same as Phase 4 evidence): never resolve another tenant’s asset by hash. Optional unique `(PropertyCaseId, ContentHash)` / `(OrganizationId, ContentHash)` for same-custody dedup only.

`StorageKey` recommended form: `{custody}/{ownerId}/{assetId}` — implementation detail of the adapter, not a capability.

---

## 6. Asset custody / authorization

Knowing `AssetId` or `StorageKey` must not bypass case/org authorization.

| Asset | Resolve | Authorize |
| --- | --- | --- |
| Org logo | `Asset.OrganizationId` | Current `OrganizationMember`. Mutate: Owner/Admin. Read: any current member (needed to render). Non-member → **404** |
| Case-private (future Tabu PDF, contract) | `Asset.PropertyCaseId` | `ICaseAccessEvaluator` `Read` (download) / `Modify` (upload). Unknown/no access → **404** |
| Report PDF | `ReportPdf.ReportId` → `reports.PropertyCaseId` (must match `Asset.PropertyCaseId`) | `Read` to download. `GenerateReport` to create. Viewer POST → **403**. Unrelated → **404** |

Do **not** expose SeaweedFS/S3/MinIO directly to browsers for private objects in Phase 5.

**Download mechanism (Phase 5):** stream through the API (`FileStream` / `PushStream`). Same cookie/Bearer as the rest of the API. Preserves 401 / 403 / 404.

**Signed URLs:** optional later if a public S3-compatible store exists and we can mint short-lived GET URLs **after** the same evaluator succeeds. Not required; adds clock-skew and leak-via-URL risk. Presigned PUT from the browser is **out of scope** (harder to enforce MIME/size).

Storage keys never appear in client JSON if we can return `assetId` only.

---

## 7. SeaweedFS feasibility

Research date: **2026-09-19**. Official wiki: [Amazon S3 API](https://github.com/seaweedfs/seaweedfs/wiki/Amazon-S3-API), [Production Setup](https://github.com/seaweedfs/seaweedfs/wiki/Production-Setup).

| Topic | Finding |
| --- | --- |
| Native API | Volume HTTP + Filer REST; clients speak `fid` / path. Tight coupling if used directly |
| S3-compatible API | First-class (`weed filer -s3`). Put/Get/Head, range, user metadata, presigned URLs, versioning (recent/ongoing) |
| Immutable keys | Application can use write-once keys (`assetId`). Store versioning is optional |
| Replace/version | Prefer new `Asset` + new key over overwrite. Matches branding revisions |
| Streaming | S3 Get range / native stream. Adequate for logos and PDFs |
| Content-Type | S3 metadata / filer attributes. We still store type on `Asset` |
| Size limits | Volume-oriented; logos/PDFs are tiny vs typical volume max. Not a product constraint |
| Integrity | Application `ContentHash` is SoT. S3 ETag is not a substitute |
| Deletion | S3 delete / filer delete; volume GC is operational. Soft-delete in DB first |
| Backup | Filer metadata **and** volumes. Two-plane backup. Easy to get wrong |
| Auth | S3 SigV4 keys, optional IAM/STS. Must not be the case ACL |
| Private access | Possible, but our ACL is PostgreSQL. Gateway must stay server-side |
| Production | Documented clustered filer + shared metadata store; more than “one binary” |
| Complexity | Master + volume + filer (+ S3 gateway). New ops surface |
| Replaceability | High **if** we only speak S3-shaped `IObjectStorage` |

### Comparison (this product, this stage)

| Option | Value now | Cost |
| --- | --- | --- |
| **S3-shaped port + local filesystem adapter** | Enough for logo + PDF in Development/`dotnet run` | No new process |
| **MinIO** | S3-compatible, common local/prod stand-in | Still a new daemon; no Docker commitment |
| **Cloud S3/GCS/Azure Blob** | Managed durability | Deployment topology still undecided; secrets/network |
| **SeaweedFS** | Cheap dense object store at scale; S3 gateway | Cluster ops, filer backup, no proven need at logo+PDF volume |

**Recommendation:** SeaweedFS does **not** provide meaningful value for Phase 5. Do not adopt it. Do not treat wiki Docker examples as our deployment architecture.

If object volume later justifies self-hosted blob storage, add a Seaweed (or MinIO) **adapter** behind the same port.

---

## 8. Storage abstraction recommendation

Introduce an Infrastructure-implemented port (name illustrative):

```text
IObjectStorage
  PutAsync(key, stream, contentType, ct) → stored metadata (size)
  OpenReadAsync(key, ct) → Stream
  ExistsAsync(key, ct)
  DeleteAsync(key, ct)          -- used only if a write fails mid-transaction; prefer orphan GC later
```

Not required in Phase 5: list-bucket, multipart, presign, copy, metadata-only HEAD (we have `Asset`).

Domain does **not** reference the port. Application use cases talk to `IAssetStore` (Asset row + hash + custody). Infrastructure `LocalFileObjectStorage` for Development; later `S3ObjectStorage` (AWS SDK against any S3-compatible endpoint).

Avoid vendor types (`AmazonS3Client`, Seaweed `fid`) in Application.

---

## 9. Upload security model

Phase 5 uploads: **organization logo only** (plus **system-written** report PDFs — not user-uploaded executables).

| Control | Logo | Generated PDF |
| --- | --- | --- |
| Allowed MIME | `image/jpeg`, `image/png`, `image/webp` | `application/pdf` (writer-set) |
| Sniff | Magic bytes; reject mismatch vs declared type | Writer-controlled |
| SVG | **Forbidden** (scriptable) | n/a |
| Max size | 2 MiB (indicative) | 20 MiB (indicative) |
| Filename | Store sanitized original; never use as path | `report-{id}.pdf` |
| Path | Server-generated `StorageKey` only | Same |
| Hash | SHA-256 of bytes before commit | Same |
| Dedup | Same org + same hash may reuse Asset | New asset per render (even if bytes match) |
| Images | Decode with a safe image pipeline; reject absurd dimensions (decompression bomb) | n/a |
| Executables | Reject by sniff | n/a |

Malware scanning: **not** in Phase 5. Future `IUploadScan` hook after bytes land in quarantine key, before `Asset` becomes current logo. Do not block the slice on AV.

---

## 10. PDF renderer comparison

No package is added until approval. Domain stays free of PDF types ([REPORT_MODEL.md](REPORT_MODEL.md)).

| Approach | Hebrew / mixed RTL | Tables / page breaks | Ops | Determinism | License (verify at implement time) |
| --- | --- | --- | --- | --- | --- |
| **QuestPDF** (native layout) | Improved since 2024.3 (HarfBuzz/ICU bidi). Mixed Hebrew/English still needs visual QA | First-class; headers/footers/pagination | In-process, no browser | High if fonts are **embedded** and renderer version is stored | Dual license: Community terms historically free for individuals / orgs under a revenue cap; Professional/Enterprise otherwise. **Must re-read current QuestPDF terms** |
| **HTML/CSS → Chromium** (Playwright / PuppeteerSharp) | Best-in-class bidi (Chromium). Closest to an external visual demo | CSS paged media is workable; headers via print CSS | Headless browser process, font/OS drift, memory | Weaker unless browser + CSS + fonts are pinned | Playwright: Apache-2.0; PuppeteerSharp: MIT; Chromium terms apply |
| **iText** | Capable | Capable | In-process | High | **AGPL** or paid commercial — AGPL is a poor fit for a closed product |
| **PdfSharp / PdfSharpCore** | Weak RTL history | Manual | Light | Medium | MIT-ish, but capability gap |

**Recommendation (pending approval):** QuestPDF in a future `PropertyIntelligence.ReportRender` (or Infrastructure) project, **if** Community license applies to the operating entity **or** a commercial license is purchased. Embed Noto Sans Hebrew + a Latin face. Store `RendererId` + `RendererVersion` on `ReportPdf`.

If mixed RTL tables fail QA, fall back to a **pinned** HTML template + Playwright — that is an implementation swap behind the same `IReportPdfRenderer`, not a snapshot change.

Do not choose a renderer only to clone the unofficial demo pixel-for-pixel.

---

## 11. PDF lifecycle recommendation

**Recommended: B — generate once per (ReportId, BrandingRevisionId, RendererVersion), store as an immutable case-private Asset.**

| Concern | Why B |
| --- | --- |
| Snapshot immutability | JSON stays the SoT; PDF is a projection |
| Branding version | Frozen via `BrandingRevision` |
| Reproducibility | GET returns the stored bytes |
| Audit | `ReportPdfGenerated` with report id + asset id + revision id |
| GET never mutates | `GET .../pdf` only streams an existing row; missing → 404, not silent generate |
| Performance / cost | One render per issued deliverable; logos/PDFs are small |
| New branding | Explicit `POST` creates another PDF; old client copies remain |

Not A (render every GET): violates GET side-effect-free if treated as “the” deliverable; non-deterministic Chromium risk; harder audit.

---

## 12. API proposal

Smallest surface. All routes stay under existing authn. No standalone `GET /assets/{id}` without custody join.

| Method | Path | Authz | Behavior |
| --- | --- | --- | --- |
| `GET` | `/api/v1/organizations/{id}/branding` | Current member else 404 | Current branding metadata (logo as `logoAssetId`, not bytes) |
| `PATCH` | `/api/v1/organizations/{id}/branding` | Owner/Admin else 403 if member / 404 if not | Update text fields; does not mutate old revisions |
| `POST` | `/api/v1/organizations/{id}/logo` | Owner/Admin | Multipart image → Asset + current `LogoAssetId` |
| `GET` | `/api/v1/organizations/{id}/logo` | Current member | Stream current logo (or 404 if none) |
| `POST` | `/api/v1/property-cases/{id}/reports/{reportId}/pdf` | `GenerateReport` | Create branding revision from **current** org branding (or system cover), render, insert `ReportPdf`. Idempotent if same triple exists → 200 existing |
| `GET` | `/api/v1/property-cases/{id}/reports/{reportId}/pdf` | `Read` | Latest PDF for that report, or 404 |
| `GET` | `/api/v1/property-cases/{id}/reports/{reportId}/pdfs/{pdfId}` | `Read` | Specific issued PDF (historical branding) |

`reportId` must belong to `{id}` (existing nested IDOR rule).

No `GET /pdf` by asset id alone.

---

## 13. Database delta (additive)

No tenant id on shared knowledge.

| Table | Role |
| --- | --- |
| `organization_branding` | 1:1 current letterhead; FK `OrganizationId` unique; `LogoAssetId` nullable |
| `organization_branding_revisions` | Immutable; copy of fields + `LogoAssetId` + `ContentHash`; `OrganizationId` |
| `assets` | XOR check: org XOR case; purpose check; hash; storage key unique |
| `report_pdfs` | `Id`, `ReportId`, `PropertyCaseId`, `BrandingRevisionId` nullable (system cover), `AssetId`, `RendererId`, `RendererVersion`, `CreatedAt`, `CreatedByAccountId` |
| Unique | `report_pdfs (ReportId, BrandingRevisionId, RendererVersion)` |

FKs: branding → organizations; assets → organizations **or** property_cases; report_pdfs → reports, assets, revisions. Restrict delete of assets referenced by current logo or report_pdfs.

`reports` table unchanged.

---

## 14. Authorization matrix

Existing `CaseAction` / org roles. No new enterprise RBAC. Optional audit: `OrganizationBrandingUpdated`, `ReportPdfGenerated`.

| Operation | Who |
| --- | --- |
| GET org branding / logo | Current org member |
| PATCH branding / POST logo | Org Owner or Admin |
| POST report PDF | `CaseAction.GenerateReport` (account owner, org Owner/Admin, org Member, Collaborator — **not** Viewer) |
| GET report PDF | `CaseAction.Read` (includes Viewer) |
| Viewer POST pdf | **403** |
| Unrelated account | **404** |
| Unauthenticated | **401** |
| Account-owned case PDF | Same case actions; branding = system/account cover per §4 decision |

`ProfessionalType` and Clerk org claims: ignored.

---

## 15. Ben Gurion 10 report mapping

Synthetic fixture `mock-tabu-ben-gurion-10`: block **6962**, parcel **123**, sub-parcel **17**, owner **ישראל ישראלי**, mortgage rank 1, caution note 126, description apartment. Phase 2/3 tests add XPLAN intersects, MOCH complex, TLV permits, seller claims.

| Snapshot field / section | Professional heading | Rendered output (honest) |
| --- | --- | --- |
| Envelope `generatedAt`, `id`, `propertyCaseId` | Cover subtitle / footer | Identifiers only |
| `disclaimer` | Disclaimers + cover footer | `NotALegalOpinion` text, all languages of the renderer |
| Derived counts | Executive status | e.g. “2 items require review (mortgage, caution note)”; “planning section present”; no “safe to buy” |
| `propertyIdentification.intakeAddress` | Property identification | תל אביב-יפו, שדרות בן גוריון 10 |
| `…parcel` | Same | 6962 / 123 / 17 + evidence id |
| `…description` | Same | apartment |
| `ownership.registered` / `seller` / findings | Ownership | ישראל ישראלי 1/1; seller name; `SellerMatchesRegisteredOwner` as info, not title opinion |
| `encumbrances.items` | Registry findings | Mortgage + caution; finding codes |
| `encumbrances.absentInThisExtract` | Same | Attachment/court-order **absent in this extract** |
| `planning.plans[]` | Planning intelligence | Intersecting plans; `statutoryApplicability: notInferredFromGeometry`; coverage ~2011+ |
| `urbanRenewalAndPermits.declaredComplexes` | Urban renewal | Intersects ≠ participation |
| `…permits` + wording | Permits | List or noneFound/failed wording |
| `…claimsChecked` | Claim verification | Status + explanation; no legal verdict |
| `itemsRequiringReview` | Items requiring review | Mortgage, caution; Phase 3 claim findings if present |
| `sourcesAndEvidence` | Traceability | Tabu fixture locator, hash, UserProvided + OfficialRegistry |
| `sourceCoverage` | Limitations | Collection states, source names, retrievedAt |

**Missing in snapshot (do not add for paint):** logo, theme, Hebrew title string, page chrome, client name.

**Optional additive schema 1.3 (only if approval wants it in JSON, not renderer):** a `statusHeader` object with finding counts and which section ids are present. Otherwise the renderer computes that. Prefer **no schema bump** for Phase 5.

**Known snapshot gap (do not silently “fix” in PDF):** planning has no `CollectionState` row; “planning not collected” is “section omitted.”

---

## 16. Risks / legal / licensing

| Risk | Treatment |
| --- | --- |
| PDF read as legal/appraisal advice | Keep `NotALegalOpinion`; no scores; preserve absence wording |
| Privilege / matter files | Case-private assets; 404 privacy; no cross-tenant hash |
| Logo/PII in branding | Org-scoped; members only |
| QuestPDF Community revenue cap | Counsel/ops must confirm before NuGet add |
| iText AGPL | Do not use without a paid license |
| Chromium ops | Avoid unless QuestPDF RTL fails |
| Object-store ACL confusion | DB is ACL; store is dumb bytes |
| Seaweed/MinIO as “the product” | Rejected for this stage |
| Demo PDF as SoT | Rejected |
| GET generating PDF | Forbidden |

---

## 17. Explicit implementation scope (when approved)

Smallest Phase 5 slice:

1. `OrganizationBranding` + revision + logo upload/download (org Owner/Admin / members).
2. `IObjectStorage` + **local filesystem** adapter; `Asset` + XOR custody.
3. `IReportPdfRenderer` + stored `ReportPdf` for existing 1.0–1.2 snapshots.
4. POST/GET PDF nested under case + report; branding freeze; GET side-effect free.
5. Tests: logo authz, Viewer 403 on POST pdf, IDOR 404, V1 logo remains after V2, no-match/failed wording unchanged, Phase 1–4 regression.

Out of this slice: SeaweedFS, MinIO-as-required-infra, signed URLs, user-uploaded Tabu PDFs, contracts, photos, signatures, AI summary, billing, email, client CRM.

---

## 18. Deferred items

- Billing / subscriptions / entitlements
- AI-generated narrative (`origin: AiDraft` remains a future tag, not Phase 5)
- Comments, e-sign, customer portal, email delivery
- New collectors / OSINT
- Enterprise RBAC, workflow
- Docker / Swarm / Kubernetes / production topology
- SeaweedFS (and any object cluster)
- Account-level full branding studio
- Planning `CollectionRun` backfill
- Report schema 1.3 unless approved
- Malware scanning
- Direct-to-browser object URLs

---

## Architecture Decisions Requiring Approval

1. **Snapshot vs branding:** intelligence stays in `ReportSnapshot`; letterhead is `OrganizationBranding` + immutable `OrganizationBrandingRevision`. Historical PDFs pin a revision (Logo V1 survives V2).
2. **No schema 1.3 required** for executive status (renderer-derived), unless product insists the counts live in jsonb.
3. **Asset** is generic with XOR custody (Organization \| PropertyCase). No shared-knowledge tenant ids.
4. **IObjectStorage** S3-shaped port; **local filesystem** for the first slice; **SeaweedFS not adopted**.
5. **Downloads** stream through the API; no public bucket and no Phase 5 signed URLs.
6. **PDF lifecycle:** insert-once per `(ReportId, BrandingRevisionId, RendererVersion)`; GET never renders.
7. **Renderer:** QuestPDF if license terms fit; otherwise pinned HTML+Playwright behind the same port. Confirm QuestPDF Community vs paid license before any NuGet add.
8. **Account-owned cases:** system/account cover without logo upload in the first slice (org branding only for org-owned cases).
9. **Reuse `CaseAction.GenerateReport` / `Read`** for PDF; no new RBAC verbs.
10. **Logo allowlist:** JPEG/PNG/WebP only; no SVG; size/sniff limits as in §9.
11. **API shape** in §12 (including explicit `pdfs/{pdfId}` for historical branding).
12. **Demo/external visual PDF is not authoritative.**

---

## Stop

Phase 5 approved slice is **implemented**. Do **not** begin Phase 6 or any item in §18.
