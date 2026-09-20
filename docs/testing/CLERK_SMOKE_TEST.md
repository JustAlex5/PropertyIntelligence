# Clerk Development smoke test

Phase 4 production authentication path:

```text
Clerk Development user
  → session JWT (Authorization: Bearer)
  → ASP.NET Core JwtBearer
  → signature + issuer + lifetime + sub + azp
  → JIT Account
  → ICurrentActor
  → case authorization from our database
```

This is **not** Phase 5. Do not enable Clerk Organizations as an ACL, billing, or entitlements.

CI continues to use `Authentication:Mode=Test` and `X-Test-User`. Do not change that handler.

Do not commit secrets, tokens, or publishable/secret keys.

---

## 1. Required local configuration

`dotnet run` with `ASPNETCORE_ENVIRONMENT=Development` loads `appsettings.Development.json`, which sets **`Authentication:Mode=Test`**. Clerk mode must be an **override**.

### Required values

| Configuration | Environment variable | Meaning |
| --- | --- | --- |
| `Authentication:Mode` | `Authentication__Mode` | Must be `Clerk` |
| `Clerk:Authority` | `Clerk__Authority` | Clerk **Frontend API URL** and JWT `iss`. Development form: `https://<instance>.clerk.accounts.dev`. No trailing slash. |
| `Clerk:AuthorizedParties` | `Clerk__AuthorizedParties__0` … | Exact browser **Origin** values allowed in JWT `azp` (example: `http://localhost:3000`) |

### Not required (and must not be used as ACL)

| Item | Why |
| --- | --- |
| `CLERK_SECRET_KEY` | Not read by the API. Do not call Clerk Backend API on each request. |
| Clerk Organizations / Active Organization | Our `OrganizationMember` / `CaseAccess` rows authorize cases. |
| `pla` / `fea` billing claims | Out of scope. |

### Optional

| Item | Use |
| --- | --- |
| `ConnectionStrings:PropertyIntelligence` | Existing local PostgreSQL/PostGIS. Default: `Host=localhost;Port=5432;Database=propertyintelligence;Username=pi;Password=pi` |
| API listen URL | `http://localhost:5131` (`Properties/launchSettings.json` profile `http`) |

JwtBearer loads Clerk OIDC metadata from:

```text
{Clerk:Authority}/.well-known/openid-configuration
```

Public keys come from that document’s `jwks_uri` (Clerk also publishes `{Authority}/.well-known/jwks.json`).

Validation (do not weaken):

- RS256 signature against Clerk JWKS
- `iss` equals `Clerk:Authority`
- `exp` / `nbf` (1 minute clock skew)
- required `sub`
- if `azp` is present **and** `Clerk:AuthorizedParties` is non-empty, `azp` must match exactly (no trailing-slash normalization)

If `azp` is omitted, Clerk allows skipping that check. An empty `AuthorizedParties` array also skips `azp` (less safe; set at least the harness origin for this smoke test).

---

## 2. Create a Clerk Development instance

1. Open [https://dashboard.clerk.com](https://dashboard.clerk.com) and create or select a **Development** instance.
2. **Configure → Developers → API keys** (or **API keys**):
   - Copy **Publishable key** (`pk_test_…`) for the token harness only.
   - Do **not** put the Secret key in the API project.
3. **Configure → Developers → API keys → Frontend API** (or instance **Domains**):
   - Copy the Frontend API URL. That value **is** `Clerk:Authority` and must match JWT `iss`.
4. Disable Clerk Organizations for this smoke test (or ignore them). Personal accounts must work.
5. Create two users: **User A** and **User B** (Dashboard → Users, or sign-up in the harness).

---

## 3. Configure the `azp` origin

Clerk sets `azp` from the browser **Origin** used when the Frontend API issued the session token.

1. Serve the token harness at **`http://localhost:3000`** (see §6).
2. Set `Clerk:AuthorizedParties` to exactly `http://localhost:3000`.
3. In Clerk Dashboard, allow that origin if the instance restricts origins / satellite domains (Development usually allows localhost).

Mismatch example that must fail: token minted at `http://localhost:3000` while `AuthorizedParties` is only `https://example.com` → API **401**.

---

## 4. Configure the API locally

From the repo root. Do **not** commit the resulting secrets.

### Option A — environment variables

```bash
export Authentication__Mode=Clerk
export Clerk__Authority='https://YOUR-INSTANCE.clerk.accounts.dev'
export Clerk__AuthorizedParties__0='http://localhost:3000'
# optional if Postgres is not the default:
# export ConnectionStrings__PropertyIntelligence='Host=localhost;Port=5432;Database=propertyintelligence;Username=pi;Password=pi'
```

### Option B — user secrets (Development)

```bash
cd src/PropertyIntelligence.Api
dotnet user-secrets set "Authentication:Mode" "Clerk"
dotnet user-secrets set "Clerk:Authority" "https://YOUR-INSTANCE.clerk.accounts.dev"
dotnet user-secrets set "Clerk:AuthorizedParties:0" "http://localhost:3000"
```

Placeholders: [clerk.env.example](clerk.env.example).

---

## 5. Start the API (`dotnet run`, no Docker deploy)

Use the **existing** local PostgreSQL/PostGIS connection. There is no project Dockerfile for this verification.

```bash
dotnet run --project src/PropertyIntelligence.Api --launch-profile http
```

Expect listen address `http://localhost:5131`. Development calls `EnsureCreated` on that database.

Confirm Clerk mode: starting with `Authentication:Mode=Clerk` and an empty Authority must throw `Clerk:Authority is required`.

---

## 6. Obtain a real session token

Do not use `X-Test-User`. Do not log or commit the token.

From `docs/testing`:

```bash
python3 -m http.server 3000
```

Open `http://localhost:3000/clerk-token-harness.html`:

1. Paste the Development **publishable** key.
2. Sign in as User A.
3. Copy the displayed session token.
4. Sign out, sign in as User B, copy that token separately.

Equivalent from a real SPA: `await window.Clerk.session.getToken()` after sign-in at the same origin.

---

## 7–16. Procedure (curl)

Replace `TOKEN_A` / `TOKEN_B` in the shell only. Do not paste tokens into tickets or git.

```bash
API=http://localhost:5131
```

### Missing token → 401

```bash
curl -sS -o /tmp/pi-body -w '%{http_code}\n' "$API/api/v1/me"
# expect 401
```

### Malformed token → 401

```bash
curl -sS -o /tmp/pi-body -w '%{http_code}\n' \
  -H 'Authorization: Bearer not-a-jwt' \
  "$API/api/v1/me"
# expect 401
```

### User A — JIT `/me`

```bash
curl -sS -D - -H "Authorization: Bearer $TOKEN_A" "$API/api/v1/me"
```

Expect **200** and JSON with `id`, `externalIdentityId` (Clerk `user_…`), `status=Active`.

Repeat the same request. `id` must be unchanged (one Account per `sub`).

In PostgreSQL:

```sql
SELECT "Id", "ExternalIdentityId", "Status"
FROM accounts
WHERE "ExternalIdentityProvider" = 'Clerk';
```

Exactly one row for User A’s `sub`.

### User A — create and read Case A

```bash
curl -sS -H "Authorization: Bearer $TOKEN_A" -H 'Content-Type: application/json' \
  -d '{"address":{"city":"תל אביב-יפו","street":"שדרות בן גוריון","houseNumber":"10"},"seller":{"name":"ישראל ישראלי"}}' \
  "$API/api/v1/property-cases"
```

Expect **201**. Save `CASE_A` from `id`.

```bash
curl -sS -o /tmp/pi-body -w '%{http_code}\n' \
  -H "Authorization: Bearer $TOKEN_A" \
  "$API/api/v1/property-cases/$CASE_A"
# expect 200
```

### User B — isolation

```bash
curl -sS -H "Authorization: Bearer $TOKEN_B" "$API/api/v1/me"
# 200; different id than User A

curl -sS -o /tmp/pi-body -w '%{http_code}\n' \
  -H "Authorization: Bearer $TOKEN_B" \
  "$API/api/v1/property-cases/$CASE_A"
# expect 404 (not 403)
```

### Grant User B Viewer

```bash
# ACCOUNT_B = User B's id from GET /me
curl -sS -H "Authorization: Bearer $TOKEN_A" -H 'Content-Type: application/json' \
  -d "{\"accountId\":\"$ACCOUNT_B\",\"role\":\"Viewer\"}" \
  "$API/api/v1/property-cases/$CASE_A/access"
# expect 201; save GRANT_ID
```

```bash
curl -sS -o /tmp/pi-body -w '%{http_code}\n' \
  -H "Authorization: Bearer $TOKEN_B" \
  "$API/api/v1/property-cases/$CASE_A"
# expect 200

curl -sS -o /tmp/pi-body -w '%{http_code}\n' \
  -H "Authorization: Bearer $TOKEN_B" \
  -X POST "$API/api/v1/property-cases/$CASE_A/collections/planning"
# expect 403
```

### Revoke

```bash
curl -sS -o /tmp/pi-body -w '%{http_code}\n' \
  -H "Authorization: Bearer $TOKEN_A" \
  -X DELETE "$API/api/v1/property-cases/$CASE_A/access/$GRANT_ID"
# expect 204

curl -sS -o /tmp/pi-body -w '%{http_code}\n' \
  -H "Authorization: Bearer $TOKEN_B" \
  "$API/api/v1/property-cases/$CASE_A"
# expect 404
```

### Other negative JWT checks

| Case | How | Expect |
| --- | --- | --- |
| Expired / garbage JWT | Use an old token after Clerk session expiry, or any invalid compact JWT | 401 |
| Wrong instance | Token from a different Clerk Frontend API than `Clerk:Authority` | 401 |
| Unacceptable `azp` | Restart API with `AuthorizedParties` = `https://not-allowed.example` and replay a token that **has** `azp` | 401 |

Do not disable signature, issuer, lifetime, `sub`, or `azp` checks to pass this list.

---

## 8. Optional automated LiveExternal test

Not run in normal CI.

```bash
export RUN_LIVE_CLERK=1
export Clerk__Authority='https://YOUR-INSTANCE.clerk.accounts.dev'
export Clerk__AuthorizedParties__0='http://localhost:3000'
export CLERK_SMOKE_TOKEN_A='…'
export CLERK_SMOKE_TOKEN_B='…'
dotnet test tests/PropertyIntelligence.IntegrationTests \
  --filter 'FullyQualifiedName~LiveClerkSmokeTests'
```

The test never prints tokens. Unset the variables afterward.

---

## 9. Return to Test auth

```bash
unset Authentication__Mode Clerk__Authority Clerk__AuthorizedParties__0
# or: dotnet user-secrets clear  (from src/PropertyIntelligence.Api)
```

`appsettings.Development.json` remains `Mode=Test` for everyday `dotnet run`.
