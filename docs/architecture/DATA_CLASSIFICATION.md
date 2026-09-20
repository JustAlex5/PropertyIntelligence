# Data classification

Initial matrix for Property Intelligence. **Not legal advice.** Where reuse, caching, professional secrecy, or source terms are unclear, the cell is **LEGAL REVIEW REQUIRED** rather than a invented policy.

This is a planning document. It does not authorize collectors, retention jobs, or sharing behavior.

Definitions:

| Term | Meaning here |
| --- | --- |
| Source | Where the bytes or structured record came from |
| Sensitivity | Rough handling class for engineering (not a statutory label) |
| Ownership / custody | Who the row belongs to in our model |
| Sharing scope | Who may see it inside the product |
| Reuse eligibility | May another customer’s case use the **same artifact/fact** |
| Retention | What we know today; not a schedule |

Sensitivity (engineering shorthand):

- `PublicCacheable` — published official/open data we *might* store if ToS allow
- `ConfidentialMatter` — investigation / professional / customer content
- `RestrictedPersonal` — identity of natural persons beyond what a public register already states
- `Unknown` — do not treat as reusable

---

## Matrix

| Category | Typical source | Sensitivity | Ownership / custody | Sharing scope | Reuse eligibility | Retention considerations |
| --- | --- | --- | --- | --- | --- | --- |
| Official planning data | Planning Administration / XPLAN collector | PublicCacheable | PlatformShared on `SpatialEntity` kind `Plan` | Cases that reach that plan via typed relations | Eligible **if** ToS/license allow caching and redistribution to other customers | TTL + supersede; **LEGAL REVIEW REQUIRED** |
| Cadastral parcel geometry | Survey of Israel shapefile / GovMap `PARCEL_ALL` | PublicCacheable | PlatformShared on `Parcel` | Cases on units in that parcel | data.gov.il license is permissive; dataset notes forbid treating it as legal boundary reconstruction | Monthly file / live layer; **LEGAL REVIEW REQUIRED** |
| Municipality data | Municipal GIS / local committee materials | PublicCacheable | PlatformShared on the entity the layer describes (often `Building` or `Parcel`) | Same | Same; layer-specific licenses common | TTL; **LEGAL REVIEW REQUIRED** |
| Public transactions | Israel Tax Authority (or republication) | PublicCacheable or Unknown | PlatformShared **only after legal OK** | Same | Often restricted; do not assume reuse | **LEGAL REVIEW REQUIRED** (statutory + ToS) |
| Public company data | Companies registry / similar | PublicCacheable | PlatformShared on company or property-linked fact | Product users | Eligible if license allows | TTL; **LEGAL REVIEW REQUIRED** |
| Public web evidence | Open web / news / developer site | Unknown / Informal | Default **CasePrivate** or store as **Claim** evidence with Informal authority — do **not** auto-promote to shared official facts | Creating case until review | Raw page reuse/caching often disallowed; facts as claims only | Short TTL if stored; **LEGAL REVIEW REQUIRED** (copyright, scraping) |
| Land Registry extract (system-fetched, if ever) | Official registry API we call | PublicCacheable or RestrictedPersonal | PlatformShared **only after legal OK**; registry content includes personal names | Cases on that property | **LEGAL REVIEW REQUIRED** (personal data + registry terms) | Append-only + TTL; names are personal data |
| Land Registry extract (user- or lawyer-uploaded) | UserProvided channel | ConfidentialMatter | **CasePrivate** | That case (later CaseAccess) | **Never** auto-reuse across customers | Matter retention; **LEGAL REVIEW REQUIRED** |
| Consumer-uploaded document | Buyer upload | ConfidentialMatter | CasePrivate | That case | Never | Matter retention; **LEGAL REVIEW REQUIRED** |
| Lawyer-uploaded contract | Professional upload | ConfidentialMatter | CasePrivate | That case / firm CaseAccess only | Never | Professional file retention; **LEGAL REVIEW REQUIRED** (privilege) |
| Client identity | Firm CRM / case field | RestrictedPersonal | Organization + Case (not Property) | Firm members with CaseAccess | Never as property knowledge | **LEGAL REVIEW REQUIRED** (privacy + privilege) |
| Seller claim | Seller / broker / intake | ConfidentialMatter (statement) | CasePrivate `Claim` | That case | Never | Matter retention |
| Lawyer comment | Professional user | ConfidentialMatter | CasePrivate; pinned to case even if target evidence is shared | Internal or ClientVisible (later) | Never | Matter retention; **LEGAL REVIEW REQUIRED** |
| Manual professional finding | Analyst origin | ConfidentialMatter | CasePrivate Finding | That case | Never | Matter retention; not a registry fact |
| Generated report | System snapshot | ConfidentialMatter | CasePrivate Report aggregate | That case | **Never reuse** another customer’s report | Matter retention; snapshots remain even if shared facts later change |
| Phase 1 mock Tabu fixture | Test fixture | n/a (synthetic) | CasePrivate in tests | Tests only | n/a | Do not treat as production registry data |

---

## Rules of thumb (engineering)

1. **System-fetched + official + license-cleared → SpatialEntity-shared** (the grain of the source record: Plan, Parcel, later Building/Project — not automatically the unit).  
2. **Anything a human uploaded or typed about a matter → Case-private.**  
3. **Work product** (comments, manual findings, reports, client) → Case-private.  
4. **Informal web** → Claim/evidence with Informal authority; not OfficialRecord facts.  
5. If unsure → **CasePrivate** and **LEGAL REVIEW REQUIRED**.

## Cross-cutting legal flags

Do not implement policies for these without counsel:

- Caching and resale/republication of government GIS, XPLAN, Tabu, and tax transaction data to **other customers**
- Attorney–client privilege and firm duties when matter data sits in SaaS
- Retention/deletion (customer request, statutory, source contract)
- Using Customer A’s investigation as the **reason** we hold a parcel cache visible to Customer B (inference)
- Publishing personal names from registries in consumer reports beyond stated purpose

## Mapping to the domain

See [PROPERTY_KNOWLEDGE.md](PROPERTY_KNOWLEDGE.md). Custody `PlatformShared` vs `CasePrivate` is the implementation of “sharing scope” and “reuse eligibility” for stored artifacts. Shared rows are keyed by `SpatialEntity`, not by unit `Property`. Classification here is stricter than `AuthorityClass` (official vs informal): a document can be official **and** still CasePrivate because of **how we obtained it**.
