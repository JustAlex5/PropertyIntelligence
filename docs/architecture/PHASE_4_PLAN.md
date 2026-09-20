# Phase 4 plan — Identity, organizations, and case authorization

## Status

- Design: **Accepted**
- Implementation: **Completed** (smallest approved slice)
- Phase 1–3: **Complete and accepted** (unchanged)
- ADR-005 / ADR-006 / ADR-007: **Accepted** (unchanged)

This document remains the architecture record for the Phase 4 identity/authorization slice. Sections after this status block are the **approved design** and are preserved. Do not relitigate them in code. Do **not** begin Phase 5 without explicit approval.

Local Clerk Development verification: [CLERK_SMOKE_TEST.md](../testing/CLERK_SMOKE_TEST.md).

The intelligence pipeline is unchanged:

```text
PropertyCase → Evidence / Facts → Claims → Findings / ClaimAssessments → ReportSnapshot
```

Phase 4 wraps that pipeline with identity and authorization. It does **not** fork the domain into consumer vs professional implementations.

Labels used below:

- **DOCUMENTED** — stated in current official Clerk docs (URLs in §2)
- **DESIGN DECISION** — our choice
- **FUTURE** — not Phase 4 implementation
- **SECURITY REQUIREMENT** — must hold when implementation is approved
- **PLAN-DEPENDENT** — Clerk capability that varies by Clerk plan / add-on
- **OPTIONAL** — available, not required for the Phase 4 slice
- **NOT REQUIRED FOR PHASE 4**

---

## 1. Executive summary

Today every `/api/v1/property-cases/**` call is unauthenticated. Anyone who can guess a GUID can read Tabu, claims, and reports. Shared official knowledge (XPLAN, MOCH, TLV fixtures) is correctly XOR-custodied on `SpatialEntity`, but private evidence hashes sit on a **global** `ContentHash` index, and `FindEvidenceByHashAsync` looks up **any** evidence by hash.

Phase 4 adds:

1. Clerk as the **identity** provider (“who is this user?”).
2. Application `Account`, `Organization`, `OrganizationMember`, and `CaseAccess` as the **authorization** source of truth (“what may they touch?”).
3. Additive ownership on `PropertyCase` without changing investigation tables.
4. One authorization boundary in Application, used by every existing use case and every nested resource.

There remains **one** `PropertyCase`. A buyer can create a case; a professional can later be granted access to that same case. No conversion. No `IndividualPropertyCase`.

**Clerk Organizations are not required and must not be authoritative** for membership or case access. Clerk answers identity (and optionally later a UX org-switcher). Our database answers business authorization. Billing, if added later, answers entitlements — a third question.

---

## 2. Current Clerk capability research

Research date: **2026-09-19**. Sources are official Clerk documentation unless noted. Do not treat community .NET blogs as Clerk contracts.

### 2.1 Authentication model — DOCUMENTED

Clerk authenticates the user in the client (hosted/Account Portal or embedded components). After sign-in, Clerk issues a **session token** (JWT) that backends must verify on each request.

Official:

- How session tokens work: <https://clerk.com/docs/guides/sessions/session-tokens>
- Manual JWT verification: <https://clerk.com/docs/guides/sessions/manual-jwt-verification>

Token transport (**DOCUMENTED**):

- Same-origin: cookie `__session`
- Cross-origin (our API + separate UI): `Authorization` header

**DESIGN DECISION:** Property Intelligence API is a separate ASP.NET host. Clients send `Authorization: Bearer <session JWT>` from `getToken()`. Do not rely on `__session` cookies on the API host.

### 2.2 Session / token model — DOCUMENTED

Session tokens are short-lived JWTs. Default claims (session token **version 2**; v1 deprecated 2025-04-14):

| Claim | Meaning |
| --- | --- |
| `sub` | Clerk user id (`user_…`) |
| `sid` | Session id (`sess_…`) |
| `iss` | Frontend API URL of the instance |
| `exp` / `nbf` / `iat` | Lifetime |
| `azp` | Authorized party (Origin of the Frontend API request). **May be omitted** if Origin was empty |
| `jti` | Token id |
| `v` | Token version (`2`) |
| `sts` | Session status (`pending` possible if Organizations require membership and user has none) |
| `pla` / `fea` | Clerk Billing plan/features — **NOT REQUIRED FOR PHASE 4**; do not treat as our entitlements |
| `o` | Compact Active Organization object **only if** user has an Active Organization |

Organization object `o` (when present): `id`, `slg`, `rol`, `per`, `fpm`. Clerk warns these are compact and hard to decode by hand; use a current SDK if you must decode org permissions from the token.

Impersonation adds `act` (`sub` = impersonator). **SECURITY REQUIREMENT:** if Dashboard impersonation is enabled, audit the impersonator id; do not treat impersonated sessions as invisible.

Official: <https://clerk.com/docs/guides/sessions/session-tokens>

### 2.3 JWT verification — DOCUMENTED

For every request:

1. Read the token from `Authorization` (our case) or `__session`.
2. Verify **RS256** signature against instance public keys.
3. Validate `exp` / `nbf`.
4. Validate `azp` against an allow-list of frontend origins. Clerk states that **not** setting authorized parties can open CSRF / token-replay from other origins. If `azp` is absent, Clerk says this check may be skipped.
5. Optional: reject `sts=pending` if you require an organization before use. We will **not** require Clerk orgs, so `sts=pending` is not a Phase 4 deny reason unless we later enable “Personal Accounts disabled.”

Public keys (**DOCUMENTED**, three options):

1. Backend API JWKS: `https://api.clerk.com/v1/jwks` (requires Clerk secret)
2. Frontend API JWKS: `{FrontendApiUrl}/.well-known/jwks.json`
3. Dashboard PEM / `CLERK_JWT_KEY` for networkless verify

Official: <https://clerk.com/docs/guides/sessions/manual-jwt-verification>

`clerkClient.authenticateRequest()` is the SDK helper. There is **no first-party Clerk ASP.NET Core SDK** in the official docs fetched for this research. ASP.NET integration is therefore **JwtBearer against Clerk JWKS + explicit `azp` validation** (**DESIGN DECISION**, pattern documented by Clerk’s JWT rules, not a Clerk-published .NET package).

**SECURITY REQUIREMENT:**

- `ValidateIssuer = true` against the instance Frontend API URL
- `ValidateAudience = false` (Clerk uses `azp`, not standard `aud`)
- Validate `azp` against configured origins
- Cache JWKS; do not hard-code a single key in production without rotation plan
- Never log the bearer token

### 2.4 ASP.NET Core integration options

| Option | Status |
| --- | --- |
| `Microsoft.AspNetCore.Authentication.JwtBearer` + Clerk JWKS / Authority | **DESIGN DECISION** — recommended |
| Community `Clerk.Net` / blog samples | **OPTIONAL**, not official Clerk docs; do not make Domain depend on them |
| Call Clerk Backend API on every request | **NOT REQUIRED FOR PHASE 4**; rate-limited; Clerk themselves recommend session token for the current user |
| Clerk middleware in Domain | **Forbidden** by architecture |

Infrastructure (API host) owns authentication. Application receives `ICurrentActor`. Domain has no Clerk types.

### 2.5 User identifiers — DOCUMENTED

Stable external id: `sub` / `user.id` (`user_…`). Store as `Account.ExternalIdentityId`. Do not use email as the primary key (emails change; Clerk can have multiple).

Official user management / delete: <https://clerk.com/docs/guides/users/managing>

### 2.6 Organization support — DOCUMENTED + PLAN-DEPENDENT

Clerk Organizations group users with Roles and an **Active Organization** in the session. Users may belong to many orgs; the **active** one is per browser tab. Clerk warns: the session cookie is a singleton — background fetches in another tab can send the wrong org context; clients should call `getToken()` per request.

Official: <https://clerk.com/docs/guides/organizations/overview>

Default roles: `org:admin`, `org:member`. Custom roles/permissions exist. System permissions include manage members, billing, domains, etc.

Official: <https://clerk.com/docs/guides/organizations/control-access/roles-and-permissions>

**PLAN-DEPENDENT** (Clerk pricing, retrieved 2026-09-19):

- Organizations exist on all plans with included **Monthly Retained Organizations (MROs)**
- An MRO is an org with **at least two members**, one of whom is a Monthly Retained User; single-member orgs do not count
- Docs overview: up to 50 MROs in development / 100 in production on free; increase via [pricing](https://clerk.com/pricing)
- Without B2B Authentication add-on: **max 20 members** per Organization
- With B2B add-on (~$100/mo): unlimited members, verified domains, custom role sets, enterprise connections
- Default dashboard member cap can be 5 until raised

Official overview: <https://clerk.com/docs/guides/organizations/overview>  
Configure limits: <https://clerk.com/docs/guides/organizations/configure>  
Pricing: <https://clerk.com/pricing>

**DESIGN DECISION:** Phase 4 does **not** require Clerk Organizations. See §6 and question A.

### 2.7 Invitation support — DOCUMENTED + OPTIONAL

Clerk organization invitations: email + role, default expiry **30 days**, `redirect_url` only from **Backend** `createOrganizationInvitation`. Client `inviteMember()` cannot set redirect URL.

Official:

- <https://clerk.com/docs/guides/organizations/add-members/invitations>
- <https://clerk.com/docs/reference/backend/organization/create-organization-invitation>

Direct add (skip invite): `createOrganizationMembership` — <https://clerk.com/docs/reference/backend/organization/create-organization-membership>

Instance-level user invitations exist separately from org invitations.

**DESIGN DECISION:** Phase 4 uses **application-owned** organization invitations so we do not stand up a second membership authority. Clerk email/org invitations are **OPTIONAL** / **NOT REQUIRED FOR PHASE 4**.

### 2.8 Webhooks — DOCUMENTED + OPTIONAL

Clerk sends signed HTTP POST via **Svix**. Delivery is **asynchronous and not guaranteed immediately**. Clerk says: do **not** use webhooks as the synchronous onboarding path.

Official:

- <https://clerk.com/docs/guides/development/webhooks/overview>
- <https://clerk.com/docs/guides/development/webhooks/syncing>

Protect: `verifyWebhook` / Svix signature; optionally allow-list Svix IPs. Endpoint must be **public** (no user JWT).

Events relevant later: `user.created`, `user.updated`, `user.deleted`; org/membership events if Clerk Orgs are enabled.

`user.deleted` payload is a **deleted-object** shape, not a full User (**DOCUMENTED** in Clerk JS webhook types).

Retries: Svix retry schedule; Dashboard replay.

Local: tunnel (ngrok) — **DOCUMENTED**.

**DESIGN DECISION:** Hybrid provisioning — JIT on first API request; webhooks **OPTIONAL** in the first slice for `user.deleted` / disable. Not on the create-case critical path.

### 2.9 Custom metadata — DOCUMENTED — do not use as business SoT

| Type | Frontend | Backend | Notes |
| --- | --- | --- | --- |
| Public | Read | Read/write | 8KB cap |
| Private | None | Read/write | Clerk example: Stripe customer id |
| Unsafe | Read/write | Read/write | Settable at sign-up; **tamperable** |

Official: <https://clerk.com/docs/guides/users/extending>

Clerk **explicitly recommends** storing extra/queryable data in **your database**, and warns session-token custom claims should stay under **~1.2KB** (cookie 4KB). Server-side metadata changes appear in the JWT only after refresh.

**SECURITY REQUIREMENT / DESIGN DECISION:** Do **not** store subscription, credits, case ownership, case access, org settings, or investigation permissions solely in Clerk metadata. `unsafeMetadata` must never authorize.

### 2.10 Roles / permissions — DOCUMENTED — NOT our case ACL

Clerk org roles/permissions authorize **Clerk org resources** (members, billing, domains). They are **NOT REQUIRED FOR PHASE 4** as the case-authorization system.

`pla` / `fea` are Clerk Billing features — **FUTURE**, not our `CanGeneratePaidReport`.

### 2.11 Limits / plan dependencies — PLAN-DEPENDENT

See §2.6. Backend API rate limits apply if we call `getUser()` per request — Clerk recommends avoiding that (**DOCUMENTED** in syncing + metadata guides).

### 2.12 Backend / API authentication recommendations — DOCUMENTED

Clerk’s recommended backend pattern: verify the session JWT; use `sub` as user id; fetch Backend User only when needed; store extra/queryable data locally.

For our API: JwtBearer + `azp` + JIT `Account` lookup. **DESIGN DECISION.**

### 2.13 Local-development strategy — DESIGN DECISION

- Clerk **development** instance (`*.clerk.accounts.dev` issuer)
- Test users in Clerk Dashboard
- API `Clerk:Authority`, `Clerk:AuthorizedParties` including `http://localhost:*` as configured
- Integration tests: **do not** call live Clerk. Use an ASP.NET `AuthenticationHandler` test scheme that injects `sub` → provisioned Account, or a Development bypass **only** in `Environment=Test`
- Existing Phase 1–3 tests become authenticated via the test handler, same fixtures
- Webhooks: ngrok only if webhook slice is implemented; not required for first slice

### 2.14 Account deletion / lifecycle — DOCUMENTED

Users can be deleted in Dashboard or `deleteUser()`. Webhook `user.deleted` should soft-delete / disable the local Account. Bulk delete is not self-serve (**DOCUMENTED**).

**DESIGN DECISION:** On delete: `Account.Status=Disabled`, revoke `CaseAccess`, keep cases (legal retention) unless a later erasure workflow is designed. Do not hard-delete investigation rows in Phase 4.

---

## 3. Identity boundary

```text
Identity        = Clerk user / session          → "Who is this?"
Account         = our row keyed by Clerk user   → "Which local principal?"
Organization    = our firm/workspace            → "Which team?"
Authorization   = CaseAccess + membership       → "May they do this to this case?"
Subscription    = FUTURE entitlement            → "Have they paid for this verb?"
```

**SECURITY REQUIREMENT:** These are four different questions. A valid Clerk JWT is necessary and not sufficient.

Clerk owns: credentials, MFA, session lifetime, user profile basics, optional hosted UI.

Our DB owns: Account, Organization, membership, case ownership, CaseAccess, collection runs, private evidence, claims, reports, audit of access changes.

Do not put business truth only in Clerk metadata.

---

## 4. Account model

Smallest useful Account (**DESIGN DECISION**):

```text
Account
  Id                          uuid PK
  ExternalIdentityProvider    text  -- "Clerk"
  ExternalIdentityId          text  -- Clerk user_…  UNIQUE
  Status                      text  -- Active | Disabled
  PreferredUsageType          text  -- Individual | Professional
  ProfessionalType            text  NULL  -- Lawyer | Appraiser | Developer | RealEstateProfessional | Other
  OnboardingCompletedAt       timestamptz NULL
  CreatedAt, UpdatedAt
```

Uniqueness: `(ExternalIdentityProvider, ExternalIdentityId)`.

`ProfessionalType` is **profile metadata**. It is **not** `OrganizationRole` and **not** a permission.

One Account per human Clerk user. Do not duplicate Accounts when the user both investigates personally and joins a firm.

---

## 5. UsageType / ProfessionalType semantics

**DESIGN DECISION:** `PreferredUsageType` is an **onboarding preference and default UI mode**, not a lock and not a capability bit.

| Concept | What it is | What it is not |
| --- | --- | --- |
| `PreferredUsageType` | Last chosen personal/professional home | Authorization |
| `ProfessionalType` | Self-described profession | Org Owner / case Manager |
| Active workspace (UI) | Personal desk **or** viewing org X | Hidden second Account |
| Entitlement (FUTURE) | Paid verbs | Identity |

Transitions without new Accounts:

- Individual later joins a firm → `OrganizationMember` row; cases they already own stay `OwnerKind=Account`
- Professional investigates a personal property → create case with `OwnerKind=Account` (themselves)
- Individual later creates a firm → `Organization` + Owner membership; they may **grant** existing personal cases to the org or keep them personal

Do **not** migrate `PropertyCase` between domain types. There is only `PropertyCase`.

UI copy: **שימוש אישי** / **שימוש מקצועי**. Do not ask “Lawyer / not lawyer” as the primary fork.

A solo professional may have `PreferredUsageType=Professional` and **zero** organizations.

---

## 6. Organization model

```text
Organization
  Id, Name, Slug? UNIQUE NULL, CreatedByAccountId, CreatedAt, UpdatedAt, ArchivedAt?

OrganizationMember
  Id
  OrganizationId
  AccountId
  Role            -- Owner | Admin | Member
  CreatedAt
  RevokedAt?      -- NULL = current
```

Uniqueness: one **current** membership per `(OrganizationId, AccountId)` (`RevokedAt IS NULL`).

Roles are **org administration**, not profession:

| Org role | Meaning |
| --- | --- |
| Owner | Org settings, members, all org-owned cases, grant/revoke, archive org cases |
| Admin | Members + same case powers as Owner except delete/archive the Organization itself |
| Member | Collaborator on **org-owned** cases; cannot manage members; cannot grant CaseAccess unless they are also case Owner via a personal grant |

**Do not** create an org role `Lawyer`.

### Clerk vs our DB

| Concern | Owner | Why |
| --- | --- | --- |
| Password / session | Clerk | DOCUMENTED identity |
| `user_…` | Clerk | External reference |
| Firm name, members, roles | **Our DB** | Case ACL must not wait on JWT `o` or webhook lag |
| Active org in UI | Client local state | Clerk Active Org is tab-scoped and easy to send wrong (**DOCUMENTED**) |
| Case access | **Our DB** | Includes individual↔individual share, not representable as Clerk org membership alone |

**If they disagree:** our DB wins for `CanAccessCase`. A Clerk org membership without an `OrganizationMember` row grants **nothing**. An `OrganizationMember` row without a Clerk org grants access.

**Clerk Organizations for Phase 4:** **NOT REQUIRED.** Enabling them later as a UX mirror is **FUTURE** and must be one-way (our DB → optional Clerk org), never the reverse as authority.

Avoid two authoritative authorization systems: **do not** evaluate Clerk `o.rol` in `ICaseAccessEvaluator`.

---

## 7. Organization membership model

- Owner/Admin invite (application invitation) → invitee has/creates Account → accept → `OrganizationMember` current row
- Remove member: set `RevokedAt`, do **not** rely on cached membership (**SECURITY REQUIREMENT:** evaluate membership on each request from DB)
- Disabled Account: treated as no membership
- Users may belong to many orgs
- Creating an org does not move existing personal cases

---

## 8. Case ownership / access model

Additive columns on `property_cases` plus `case_access`. No change to investigation child tables (they already inherit via `PropertyCaseId`).

```text
PropertyCase  (additive)
  AccessState              -- Active | Archived | LegacyUnauthenticated
  OwnerKind                -- Account | Organization | None
  OwnerAccountId           -- NULL XOR OwnerOrganizationId
  OwnerOrganizationId
  CreatedByAccountId       -- NULL only for LegacyUnauthenticated

CaseAccess
  Id
  PropertyCaseId
  GranteeKind              -- Account | Organization
  AccountId                -- XOR OrganizationId
  OrganizationId
  Role                     -- Collaborator | Viewer
  GrantedByAccountId
  CreatedAt
  RevokedAt?
```

XOR: exactly one owner kind when `AccessState=Active`; both owner FKs null when `LegacyUnauthenticated`.

### Scenarios

| | Owner | Extra access |
| --- | --- | --- |
| A. Individual private case | `OwnerKind=Account` | none |
| B. Org professional matter | `OwnerKind=Organization` | all **current** org members (via membership, not per-member CaseAccess) |
| C. Individual grants a professional | `OwnerKind=Account` | `CaseAccess` to Account B **or** Organization B |
| D. Org members on org case | `OwnerKind=Organization` | implicit via `OrganizationMember` |

**DESIGN DECISION:** Do not copy every org member onto `CaseAccess`. Implicit org-owner path + explicit grants keeps one permission system.

`Viewer` can read case, findings, reports, claims. `Collaborator` can mutate investigation (evidence, claims, collect, analyze, generate report). Grant/revoke/archive: Owner Account, or org Owner/Admin for org-owned cases.

CreatedBy is audit, not a backdoor after transfer.

---

## 9. Authorization matrix (verbs)

Application enum `CaseAction` evaluated by `ICaseAccessEvaluator` (name illustrative). **DESIGN DECISION:** no extra authorization framework (no OpenFGA / OPA) — one service, one query path.

| Action | Owner Account | Org Owner/Admin (org-owned) | Org Member (org-owned) | CaseAccess Collaborator | CaseAccess Viewer |
| --- | --- | --- | --- | --- | --- |
| Create case | (new: self or org they Owner/Admin) | create as org | create personal only | — | — |
| Read case / findings / claims / report | yes | yes | yes | yes | yes |
| Update intake | yes | yes | yes | yes | no |
| Upload private evidence | yes | yes | yes | yes | no |
| Add Claim | yes | yes | yes | yes | no |
| Run collectors | yes | yes | yes | yes | no |
| Run analysis | yes | yes | yes | yes | no |
| Generate report | yes | yes | yes | yes | no |
| Read report | yes | yes | yes | yes | yes |
| Grant / revoke access | yes | yes | no | no | no |
| Archive case | yes | yes | no | no | no |

Create-as-org: only Owner/Admin of that org. Members do not invent org-owned cases unless product later says otherwise (**DESIGN DECISION:** Owner/Admin only).

**FUTURE** entitlement `CanGeneratePaidReport` is AND-ed after `CaseAction.GenerateReport`, never instead of it.

---

## 10. Existing endpoint authorization matrix

All of these require authentication except a future public webhook. **GET remains side-effect free.**

| Method | Path | Authn | Resource | Permission | Ownership path | Shared/private |
| --- | --- | --- | --- | --- | --- | --- |
| `POST` | `/property-cases` | required | new case | create (self or org) | new Owner* | private shell |
| `GET` | `/property-cases/{id}` | required | case | Read | owner / member / CaseAccess | private |
| `POST` | `/{id}/evidence` | required | case | UploadEvidence | same | **private** Tabu/upload |
| `POST` | `/{id}/resolution` | required | case | UpdateIntake | same | private bind; may write **shared** Property/Parcel |
| `POST` | `/{id}/collections/planning` | required | case | Collect | same | run **private**; XPLAN/geom **shared** |
| `POST` | `/{id}/collections/urban-renewal` | required | case | Collect | same | run private; MOCH **shared** |
| `POST` | `/{id}/collections/permits` | required | case | Collect | same | run private; permit facts **shared** if persisted |
| `POST` | `/{id}/claims` | required | case | AddClaim | same | private |
| `GET` | `/{id}/claims` | required | case | Read | same | private |
| `POST` | `/{id}/analysis` | required | case | Analyze | same | findings **private** |
| `GET` | `/{id}/findings` | required | case | Read | same | private (+ cites shared fact ids) |
| `POST` | `/{id}/reports` | required | case | GenerateReport | same | snapshot **private** |
| `GET` | `/{id}/report` | required | case | Read | same | private |
| `GET` | `/{id}/reports/{reportId}` | required | case+report | Read | case then `report.PropertyCaseId == id` | private |

**Additive (recommended with auth, or users cannot find work):**

| `GET` | `/property-cases` | required | list | — | filter to authorized cases only | private metadata |

Do **not** add `GET /claims/{id}`, `GET /reports/{id}`, `GET /evidence/{id}` without resolving `PropertyCaseId` and running the same evaluator. Today those standalone routes do not exist — **keep it that way** unless the list/detail is case-scoped.

`GetFindings` already loads fact/evidence **by id** after loading case findings. That is safe **only if** the case was authorized first and ids come from that case’s finding links. **SECURITY REQUIREMENT:** never expose `GetFactsByIdsAsync` / `GetEvidenceByIdsAsync` as public endpoints.

---

## 11. Authentication request flow

```text
Client (Clerk session)
  → Authorization: Bearer <JWT>
  → PropertyIntelligence.Api JwtBearer
       verify RS256, iss, exp/nbf, azp
  → ICurrentActorAccessor
       sub → Account (JIT provision if missing and Status would be Active)
       if no Account and JIT fails → 401/403 per §17
       if Account.Status=Disabled → 401 (treat as unauthenticated user)
  → Use case
       ICaseAccessEvaluator.Require(caseId, action)
  → Domain / repositories (unchanged intelligence)
```

Missing Account on valid JWT: **JIT create** Active Account with `OnboardingCompletedAt=null` (**DESIGN DECISION**). First write that needs a completed profile (create case) may return `409 OnboardingRequired` if we require usage-type selection first — **OPTIONAL**; smallest slice may default `PreferredUsageType=Individual`.

Revoked org membership: next DB read fails. Do not cache membership in memory across requests.

Token expiry: 401. Client refreshes via Clerk `getToken()`.

---

## 12. Provisioning strategy

**DESIGN DECISION: Hybrid**

| Path | Role |
| --- | --- |
| JIT on first authenticated API call | Makes the product usable if webhooks are late |
| `user.deleted` webhook | Disable Account; revoke memberships and CaseAccess |
| `user.updated` | Optional; we do not copy profile as SoT |
| `user.created` webhook | Optional upsert; **idempotent** on `ExternalIdentityId` |

Failure cases:

| Situation | Behavior |
| --- | --- |
| Clerk user, no Account | JIT creates Account |
| Account, Clerk user deleted | Webhook or next JWT fail; if stale JWT before expiry, `getUser` is **not** required each request — accept JWT until `exp` **or** consult `Account.Status` after webhook. **SECURITY REQUIREMENT:** webhook/disable must win even if JWT still valid: check `Account.Status` after mapping `sub` |
| Webhook delayed | JIT already created Account; webhook upserts |
| Webhook duplicate | Idempotent upsert / disable |
| Out of order `deleted` then `created` | Ignore `created` for same id after Disabled+deleted marker; or version by Clerk `updated_at` |

Webhook handlers: verify Svix signature; public route; no bearer user token.

---

## 13. Invitation strategy

**DESIGN DECISION:** One invitation system — **ours**.

```text
organization_invitations
  Id, OrganizationId, EmailNormalized, Role, TokenHash, ExpiresAt,
  InvitedByAccountId, AcceptedByAccountId?, RevokedAt?, CreatedAt
```

Token: high-entropy, store **hash only**. Expiry default 14 days (**DESIGN DECISION**).

Flow: Owner/Admin creates invite → email link to client → Clerk sign-up/sign-in → `POST /organizations/{id}/invitations/{token}/accept` with JWT → membership row → revoke token.

Authoritative steps:

| Step | Authority |
| --- | --- |
| Invite exists / expiry / revoke | Our DB |
| User authenticates | Clerk |
| Membership usable | Our `OrganizationMember` |
| Case access for org-owned cases | Membership + case OwnerKind |

Do not also send Clerk org invitations in Phase 4.

---

## 14. Shared / private data impact

ADR-006 remains mandatory.

**Must never gain `OrganizationId`:**

- `SpatialEntity`, Plan, Parcel, UrbanRenewalProject
- Eligible official Evidence/Facts/ObservedEvents (`SpatialEntityId` set)

Firm A collecting 6962/123 may persist shared XPLAN. Firm B may reuse by hash. Firm B must not learn Firm A, Case A, collection run A, claims, or reports.

**Remain case-authorized:**

- Intake, parties, Tabu, private evidence, claims, assessments, findings, reports, collection_runs, future comments/contracts

Shared Facts cited from a report do not make the **report** shared.

---

## 15. Private evidence deduplication strategy

**Current code (inspect):**

- Shared collectors call `FindEvidenceByHashAsync` with **no custody filter** — reuse is intentional for official GIS/JSON
- Tabu ingest (`IngestFixtureEvidence`) **does not** look up by hash globally; it creates a new CasePrivate row. Duplicate fixture on the **same** case is blocked by locator/`HasFixtureAsync`

**SECURITY REQUIREMENT (do not implement yet):**

1. `FindEvidenceByHashAsync` used only for **shared** custody (`SpatialEntityId IS NOT NULL`).
2. Private uploads: **never** return another case’s Evidence id, even on identical bytes.
3. Within one case: unique `(PropertyCaseId, ContentHash)` to prevent accidental double-attach.
4. Indexes: unique `ContentHash` **filtered** to shared rows; unique `(PropertyCaseId, ContentHash)` for private rows.
5. APIs must not return `"this document already exists"` across tenants.
6. Do not salt hashes in a way that breaks **shared** official reuse; salting is unnecessary if lookups are custody-scoped.

Identical `contract.pdf` at Firm A and Firm B → two Evidence rows, two hashes stored, no cross-link.

---

## 16. Cross-tenant threat model

| Threat | Mitigation |
| --- | --- |
| Guess `PropertyCaseId` | Authorize then **404** if no access |
| Guess ClaimId / ReportId / EvidenceId | No standalone GET; if added, resolve case → same 404 |
| Shared content-hash leak of private docs | Custody-scoped hash lookup (§15) |
| Dedup message | Never reveal foreign existence |
| Error / timing differences | Same 404 body for missing and forbidden case-scoped resources |
| Search / autocomplete | No global search in Phase 4; list is authorized-only |
| Report endpoint | Nested under case id + matching `PropertyCaseId` |
| Collection status | `collection_runs` only via authorized case |
| Audit logs | Identifiers only; no payloads |
| List another org’s cases | Query filter by evaluator, never `SELECT *` |
| Invitation misuse | Hashed token, expiry, role allow-list, revoke |
| Stale membership | `RevokedAt` checked per request |
| Org switch confusion | Do **not** use JWT `o.id` to select cases; client sends `organizationId` only on **create** when acting for an org, and server checks membership |
| Shared knowledge reveals collector customer | No `CreatedBy` / case id on shared evidence; reports never reused |
| Shared Fact → private Evidence | Shared facts link only shared evidence; private facts XOR; analysis union is in-memory per authorized case |
| Webhook spoof / replay | Svix verify; idempotency keys (`svix-id`); timestamp tolerance |
| Token from another origin | `azp` allow-list |
| Privilege escalation via ProfessionalType | Profession ignored by evaluator |

---

## 17. HTTP privacy / error policy

| Situation | Status | Body |
| --- | --- | --- |
| No/invalid JWT | **401** | `Unauthenticated` |
| Disabled Account | **401** | `Unauthenticated` (do not confirm the user id exists) |
| Case / nested resource: not found **or** found but no access | **404** | `CaseNotFound` / `ReportNotFound` / `ClaimNotFound` — **same codes as today for missing** |
| Authenticated, resource exists, action forbidden but existence is already implied (e.g. Viewer POSTs analyze) | **403** | `Forbidden` |
| Validation | **400** | unchanged |
| Conflict / unprocessable | **409** / **422** | unchanged |

**DESIGN DECISION:** Prefer **404** whenever the client supplied a **resource id they should not be able to enumerate**. Prefer **403** when they clearly already have Read on that case (Viewer hitting Collect).

Do not return 403 with “you cannot access case X” for unknown GUIDs.

---

## 18. Collection authorization behavior

1. Actor must pass `CaseAction.Collect` on the **PropertyCase**.
2. Collector may write eligible **shared** rows with `SpatialEntityId` and **null** `PropertyCaseId`.
3. `collection_runs` stay on the case — unauthorized users cannot read them.
4. Reuse-by-hash does not record “reused from Firm A.”
5. GET still never collects.

---

## 19. Report authorization behavior

Reports stay CasePrivate. Authorization = `CaseAction.Read` / `GenerateReport` on the parent case.

`reportId` alone is insufficient: `GET .../reports/{reportId}` must verify `report.PropertyCaseId == {id}` after case auth.

Same `ReportSnapshot` for future consumer vs professional **renderers**. No branding/PDF in Phase 4.

**FUTURE:** `CanGeneratePaidReport` entitlement is a second gate.

---

## 20. Proposed database delta

Additive. No `OrganizationId` on shared knowledge. No tenant id on evidence/facts/findings.

| Table | Why |
| --- | --- |
| `accounts` | Local principal; unique Clerk id |
| `organizations` | Firm workspace |
| `organization_members` | Authoritative membership; filtered unique current pair |
| `organization_invitations` | Single invite system |
| `case_access` | Explicit grants; filtered unique current grant |
| `security_audit_events` | Minimal access audit |
| `property_cases` columns | Owner XOR, AccessState, CreatedBy |

FK: owners → accounts/organizations; CaseAccess → cases + grantee; members → org+account. Restrict delete of Account if they own cases (archive first) or RESTRICT.

Indexes: `accounts(ExternalIdentityId)`; `organization_members(OrganizationId)` where current; `case_access(PropertyCaseId)` where current; `property_cases(OwnerAccountId)`, `property_cases(OwnerOrganizationId)`.

Check: owner XOR; CaseAccess grantee XOR; shared vs private evidence hash uniqueness as §15.

---

## 21. Existing-case migration strategy

Existing Phase 1–3 rows: `AccessState=LegacyUnauthenticated`, owner FKs null.

**Do not** assign them to the first logged-in user.

**DESIGN DECISION:** They are invisible to all Accounts. Development/test: explicit bootstrap (`adopt-legacy-case` only in Development) or recreate fixtures under an Account. Production (when any exist): manual runbook, never implicit.

Phase 1–3 tests use the Test auth handler + provisioned Account and **new** cases, **or** a test-only adopt helper. Do not weaken 404 isolation in Production.

---

## 22. Minimal audit strategy

Append-only `security_audit_events`: `Id, At, ActorAccountId?, Action, PropertyCaseId?, OrganizationId?, TargetAccountId?, CorrelationId`.

Events: `CaseCreated`, `CaseAccessGranted`, `CaseAccessRevoked`, `OrganizationMemberAdded`, `OrganizationMemberRemoved`, `ReportGenerated`.

Not event-sourcing. No Tabu/claim text in the row.

---

## 23. Security logging policy

Never log: bearer tokens, Clerk secrets, webhook signing secrets, raw Tabu, private documents, full claim statements.

Do log: `RequestId` / `TraceIdentifier` (ASP.NET already has one — use it as `CorrelationId`), Account id, case id, action, status code.

---

## 24. Future billing boundary

No Stripe. No Clerk Billing as SoT.

```text
CanAccessCase(case, actor)     -- Phase 4
AND CanPerformPaid(actor, GenerateReport)  -- FUTURE Entitlement
```

Credits, subscriptions, meters live in **our** tables later. Clerk `pla`/`fea` and Clerk private metadata are not the subscription ledger.

---

## 25. Test plan (before implementation)

1. Unauthenticated → 401 on every current case route.
2. Account A owns Case A; Account B: GET/mutate/claim/collect/analyze/report → 404.
3. Nested IDOR: B with ClaimId/ReportId/EvidenceId from A → 404; no standalone leak.
4. Org Owner/Admin/Member per matrix; other org → 404.
5. Member removed → next request 404; no in-memory cache of membership.
6. Firm A collects XPLAN; Firm B collects same parcel: shared reuse allowed; B’s report/list/errors contain no A identifiers.
7. Identical private upload: two Evidence ids; hash lookup does not return A’s row to B.
8. Phase 3 claim isolation still passes.
9. Phase 1–3 deterministic tests pass under Test auth + owned cases.
10. Viewer cannot POST collect/analyze.
11. Legacy cases not visible without explicit adopt (dev only).

---

## 26. Security-review findings (design)

Reviewed against the proposed model and **current** unauthenticated code. No implementation performed.

| ID | Finding | Severity | Treatment |
| --- | --- | --- | --- |
| S1 | All case routes are unauthenticated today | Critical (current) | Phase 4 JWT + evaluator — **implementation** |
| S2 | `FindEvidenceByHashAsync` is global | High if private bytes ever match or future upload uses it | Custody filter — **SECURITY REQUIREMENT** |
| S3 | Global `ContentHash` index on all evidence | Medium | Filtered unique indexes |
| S4 | JWT `o` / Active Org is a footgun | High if used as ACL | **Do not use** for CanAccessCase |
| S5 | Webhook without signature | Critical if added naively | Svix verify; public route only |
| S6 | JIT vs deleted user race | Medium | Check `Account.Status` after `sub` map |
| S7 | 403 vs 404 enumeration | Medium | Policy §17 |
| S8 | Standalone resource GETs | High if added later | Forbid or case-join |
| S9 | Shared report / findings reuse | High if someone “optimizes” | Never reuse reports/findings |
| S10 | Profession / UsageType as role | High if confused | Evaluator ignores them |
| S11 | Impersonation `act` claim | Low–Med | Audit impersonator if enabled |
| S12 | Test bypass leaking to Production | High | Test handler only `Environment=Test` |
| S13 | List endpoint without filter | High if `GET /property-cases` dumps all | Authorized filter only |
| S14 | Clerk metadata as credits | High if done later | Forbidden |
| S15 | Collection run leakage via shared evidence | Med | No case id on shared rows (already XOR) |

No extra brokers, policy engines, or graph ACL products are justified.

---

## 27. Exact recommended Phase 4 implementation slice

Smallest slice that yields **real multi-user isolation** and scenarios A–D:

1. JwtBearer + `azp` + `ICurrentActor` (Infrastructure/API only).
2. `Account` JIT; `Status` check.
3. Additive case ownership XOR + `CaseAccess` + `Organization` / `OrganizationMember`.
4. `ICaseAccessEvaluator` used by **every** existing use case (not only controllers).
5. Privacy 401/404/403 policy.
6. Custody-scoped evidence hash lookup + private unique hash.
7. `GET /property-cases` authorized list.
8. Org invite accept (application tokens).
9. Legacy cases invisible; Test auth for regression tests.
10. Minimal audit rows for grant/revoke/create/report.

Sequence inside the slice if needed: **auth + personal cases first**, then orgs + grants — but do not ship personal-only auth to production without org+share if professionals are in-scope.

---

## 28. OUT OF SCOPE

- Clerk packages / middleware **until approval**
- Clerk Organizations as authorization authority
- Clerk Billing / `pla`/`fea` gating
- Stripe, subscriptions, credits
- PDF, lawyer branding, templates
- Comments (ownership model allows them later: `Comment.PropertyCaseId`)
- Vertex / AI
- New collectors
- Enterprise RBAC, custom Clerk role sets, SAML
- Graph DB/UI, monitoring, Docker Swarm
- Phase 5
- Audience-specific PropertyCase types
- `TenantId` on shared knowledge

---

## Critical questions

### A. Clerk Organizations vs our database for membership?

**Our database is authoritative.** Clerk Organizations are **not required** for Phase 4.

Why: case ACL must include individual-to-individual and individual-to-firm grants; Clerk Active Org is tab-scoped and unsafe as a silent ACL; webhooks are eventually consistent; member caps are plan-dependent; Clerk roles are not “Lawyer” and are not case verbs. Two SoTs would disagree. Clerk remains identity only.

### B. Smallest authorization model for the four ownership shapes?

One `PropertyCase` + `OwnerKind` XOR (`Account` | `Organization`) + implicit access for **current** org members on org-owned cases + `CaseAccess` grants to an Account or Organization + three org roles (Owner/Admin/Member) + two grant roles (Collaborator/Viewer). One evaluator. No second RBAC product.

### C. Reuse shared knowledge without revealing who collected it?

Shared rows use ADR-006 XOR (`SpatialEntityId` only). No collector Account/Org/Case id on those rows. Hash reuse returns the **shared** Evidence. Collection runs, claims, and reports stay on the case and are 404 to outsiders. Analysis builds a new private finding set.

### D. Nested IDs known to an attacker?

Do not add id-only routes. Every read/write resolves `PropertyCaseId` (from the path or from the row) and runs `ICaseAccessEvaluator`. Mismatch or no access → 404. `GetFactsByIdsAsync` stays internal.

### E. Existing unauthenticated cases?

`LegacyUnauthenticated`, no owner, invisible. Explicit Development adopt only. Never auto-assign to the first user.

### F. Smallest implementation slice?

Clerk JWT validation + Account + org membership + case owner XOR + CaseAccess + Application evaluator on all Phase 1–3 endpoints + private hash isolation + authorized list + 401/404 tests. No billing, PDF, branding, Clerk-org SoT, or enterprise RBAC.

---

## Stop

Phase 4 implementation of the approved slice is complete. Do **not** begin Phase 5 without explicit approval.
