# CI / CD

GitHub CI foundation for Property Intelligence. **DEPLOYMENT TARGET: NOT YET DECIDED.** This document is the CI architecture and the deployment-neutral CD boundary. It does not authorize production infrastructure.

Phases 1–5 remain the product scope. CI does not start Phase 6.

## Goals

- Verify every pull request to `master` with a deterministic, least-privilege GitHub Actions pipeline.
- Keep Israeli government live endpoints and private Tabu/customer artifacts **out** of mandatory CI.
- Preserve Testcontainers PostGIS for integration tests without implying Docker as a production deployment model.
- Leave CD unimplemented until an infrastructure target is explicitly selected.

## CI architecture

PR and `master` push run [`.github/workflows/ci.yml`](../../.github/workflows/ci.yml) (`CI`).

Runner: GitHub-hosted `ubuntu-latest`. Timeout: 30 minutes. Concurrency group `ci-CI-<ref>` cancels superseded runs.

Permissions: workflow `contents: read` (inherited by the build job). Checkout sets `persist-credentials: false`. Third-party Actions are GitHub-owned and pinned by commit SHA. TRX upload uses `actions/upload-artifact` without extra token write scopes.

```
Checkout
→ repository hygiene (tracked-path deny list)
→ setup .NET 10 (global.json)
→ NuGet package cache
→ restore
→ NuGet vulnerability audit (informational)
→ build (Release)
→ unit tests (Category != LiveExternal)
→ integration tests (Category != LiveExternal, Testcontainers PostGIS)
→ upload TRX (7-day retention, no PDFs / no data/)
```

| Step | Why it belongs |
| --- | --- |
| Hygiene | Cheap fail-fast if a private PDF, `.env`, or `data/` path is committed |
| `global.json` | Pins SDK 10.0.302 (`rollForward: latestFeature`) so CI matches local |
| NuGet cache | Speeds restore; keyed by csproj + `Directory.Build.props` + `global.json` hashes. `setup-dotnet` cache is unused because this repo has no `packages.lock.json` |
| Restore + Release build | Compiler, nullable, and `TreatWarningsAsErrors` already on in `Directory.Build.props` |
| Unit then integration | Fast deterministic tests first; Testcontainers suite needs Docker on the runner |
| `--filter Category!=LiveExternal` | Live government, real Tabu, and Clerk must not flake PR CI |
| NuGet audit (`continue-on-error`) | Surfaces CVEs via `dotnet list package --vulnerable` without failing the gate on the known Testcontainers → SSH.NET `NU1903` until Dependabot bumps it |
| TRX upload | GitHub-native artifact for failed-run diagnosis; not an application package |

Optional live verification is a **separate** workflow ([`.github/workflows/live-source-tests.yml`](../../.github/workflows/live-source-tests.yml)), `workflow_dispatch` only.

## Test classification

| Category | What | Mandatory PR CI |
| --- | --- | --- |
| 1. Deterministic unit | `tests/PropertyIntelligence.UnitTests` — parsers, findings, domain; mock fixtures under `testdata/` | Yes |
| 2. Deterministic integration | `tests/PropertyIntelligence.IntegrationTests` without `Category=LiveExternal` — API + EF + PostGIS via Testcontainers (`ghcr.io/baosystems/postgis:16`) | Yes |
| 3. Gated / live external | `[Trait("Category","LiveExternal")]` — live SOI / XPLAN / TLV permits; `RUN_REAL_TABU` (official `data/נסח.pdf`, real-property E2E); `RUN_LIVE_CLERK`; MOCH remains disabled | No |

Gating environment variables (never set in PR CI):

| Variable | Use | GitHub |
| --- | --- | --- |
| `RUN_LIVE_SOI` | Survey of Israel WFS | Optional live workflow |
| `RUN_LIVE_XPLAN` | Planning Administration XPLAN | Optional live workflow |
| `RUN_LIVE_TLV_PERMITS` | Tel Aviv IView2 | Optional live workflow |
| `RUN_REAL_TABU` | Official Tabu PDF on disk + Beer Sheva E2E | **Never** — private local `data/` |
| `RUN_LIVE_CLERK` | Clerk Development JWT | **Never** — tokens |
| MOCH live | Urban-renewal collector | **Never** — **LEGAL REVIEW REQUIRED** |

GitHub-hosted runners **can** run categories 1–2 (Docker is available for Testcontainers). They **must not** be given official Tabu PDFs, generated customer reports, Clerk secrets, or MOCH credentials.

The synthetic Phase 5 PDF `testdata/phase5/ben-gurion-10-demo.pdf` is a mock fixture (Ben Gurion 10 / `ישראל ישראלי`). It is the only tracked PDF. Official extracts and customer reports stay gitignored under `data/`.

## PR workflow

1. Branch from `master` (this foundation used `infra/github-ci-foundation`).
2. Open a pull request targeting `master`.
3. `CI / Build and test` must pass.
4. Do not merge from this document — humans merge after review.
5. Do not push secrets, `data/`, or generated reports.

Local equivalent:

```bash
bash .github/scripts/ci-hygiene.sh
dotnet restore PropertyIntelligence.slnx
dotnet build PropertyIntelligence.slnx --configuration Release --no-restore
dotnet test tests/PropertyIntelligence.UnitTests --configuration Release --no-build --filter "Category!=LiveExternal"
dotnet test tests/PropertyIntelligence.IntegrationTests --configuration Release --no-build --filter "Category!=LiveExternal"
```

Integration tests require a local Docker daemon. There is no project production Dockerfile.

## Security controls

| Control | Mechanism | Why |
| --- | --- | --- |
| Least-privilege token | `permissions: contents: read` default | PRs cannot push or approve |
| No `pull_request_target` | `pull_request` + `push` only | Untrusted PR code never runs with extra secrets |
| Pinned Actions | GitHub-owned actions at commit SHA | Reproducible, no arbitrary third-party marketplace actions |
| Credential-less checkout | `persist-credentials: false` | Later steps cannot push with the token |
| Secret scanning | GitHub-native (enable in repo settings) | Maintained detector set; no custom regex scanner in CI |
| Push protection | GitHub-native if the plan allows | Blocks committing known credential formats |
| Dependabot | [`.github/dependabot.yml`](../../.github/dependabot.yml) weekly NuGet + Actions, grouped minor/patch, PR caps | Dependency and action updates without daily spam |
| NuGet audit | `dotnet list package --vulnerable --include-transitive` informational | Visibility of `NU1903` / future CVEs without a red-herring gate |
| Hygiene script | Tracked-path deny list | Catches `data/`, `.env`, extra PDFs, `נסח.pdf`, pfx/pem |

`appsettings.json` contains only the local dummy `Username=pi;Password=pi` used with Testcontainers/localhost. Real secrets belong in `appsettings.*.local.json` / `.env` (gitignored). CI must not print connection strings or tokens.

## Private-data controls

Must never be git-tracked, CI-uploaded, or logged:

- `data/נסח.pdf` and any official Tabu extract
- Generated customer ReportSnapshot PDFs
- Owner/customer fixtures beyond the synthetic mock Tabu name
- `.env`, `.env.*`, `*.pfx`, `*.pem`, `credentials.json`, `appsettings.*.local.json`

`.gitignore` already excludes `data/`, `.env`, pfx, local appsettings, `TestResults/`, and `artifacts/`. Hygiene fails the build if those paths are nevertheless tracked. The only allowed PDF is `testdata/phase5/ben-gurion-10-demo.pdf`.

Uploaded CI artifacts are **TRX only**, 7-day retention. Live-source workflow uploads nothing (a live SOI test may persist payloads inside a throwaway Testcontainers database).

## Dependency management

- Package versions are in each `.csproj` (no `Directory.Packages.props`, no `nuget.config`, no `packages.lock.json`).
- Restore uses nuget.org. Locked restore is **not** enabled; introducing lock files is an open decision.
- Integration tests set `WarningsNotAsErrors=NU1903` because Testcontainers 4.6.0 pulls a vulnerable SSH.NET. PR CI does not fail the build on that existing advisory; Dependabot should bump the graph.
- Dependabot: weekly Monday, NuGet grouped minor/patch (max 5 PRs), Actions (max 3 PRs). Major NuGet bumps stay ungrouped.

## Artifact strategy

**Today:** CI does not publish an application package. The only CI artifact is TRX test results.

**Future (when CD exists):** an immutable application artifact must be traceable:

```
git commit SHA
  → GitHub Actions run ID
    → passing CI tests
      → published artifact (name includes SHA and optional tag)
        → environment-specific deployment
```

Suggested naming when publishing is approved: `property-intelligence-api-<shortsha>` plus `InformationalVersion` containing `GITHUB_SHA` and `GITHUB_RUN_ID`. Git tags `vX.Y.Z` for human releases. Do not implement publish jobs until a deployment target is chosen.

## Live-source test strategy

Workflow: `Live source tests`, trigger `workflow_dispatch`, input `soi` | `xplan` | `tlv-permits`.

- Does **not** run on pull requests.
- Sets only the matching `RUN_LIVE_*` flag.
- Job name states it is environmental, not a PR gate.
- No repository secrets. No artifact upload.
- MOCH is omitted while **LEGAL REVIEW REQUIRED** is unresolved.
- Tabu and Clerk are omitted (private files / tokens).

A red `Live source tests` run means the remote government endpoint, WAF, or network failed or changed. Investigate [SOURCE_MAP.md](SOURCE_MAP.md) / collector code separately from a red `CI` run, which means the application itself regressed.

Scheduled live runs are **not** enabled. Add a cron only if false-alarm rate is acceptable.

## Branch protection

Apply a ruleset (or classic protection) on `master` after the first green `CI` run. Sized for solo / small-team, not enterprise RBAC.

| Setting | Value |
| --- | --- |
| Target | `master` |
| Direct pushes | Blocked (require a pull request) |
| Required approvals | **0** while solo; raise to **1** when a second reviewer exists |
| Required status checks | `Build and test` (workflow `CI`) |
| Require branch up to date | Yes |
| Require conversation resolution | Yes |
| Force push | Blocked |
| Delete branch | Blocked |
| Bypass (admins) | Allowed while solo so the owner is not locked out; remove if the team grows |
| CODEOWNERS / signed commits / linear history | Not required |

Do not require the live-source workflow.

## Deployment boundary

**DEPLOYMENT TARGET: NOT YET DECIDED.**

CI verifies the application. CD, when it exists, must consume an immutable artifact produced from a specific commit and run. Environment configuration (connection strings, Clerk, object storage) is applied at deploy time, not baked into the PR pipeline.

This repository does **not** assume Docker production, Kubernetes, Swarm, Azure, AWS, GCP, Cloud Run, ECS, App Service, or VM/SSH deploy. Testcontainers using Docker on the CI runner is a test implementation detail only.

## Future CD

Not implemented. When a target is chosen, add a separate workflow (not this PR gate) that:

1. Runs only on tags or a release event after CI has passed for that SHA.
2. Publishes the immutable artifact (zip / container / whatever the target needs).
3. Deploys with environment-scoped GitHub Environments and secrets.

Do not create production Dockerfiles, Helm, Terraform, cloud credentials, or SSH deploy keys until that decision exists.

## Open decisions

- Deployment target and artifact format (zip vs container vs platform-native).
- Whether to adopt `packages.lock.json` / `RestorePackagesWithLockFile` for bit-for-bit restore.
- When to promote NuGet audit from informational to a failing gate (after SSH.NET is cleared).
- Whether to add `dotnet format` / extra analyzers after an `.editorconfig` baseline exists.
- Coverage collection (Coverlet is not in the solution; not added).
- GitHub Advanced Security / secret scanning / push protection availability on this private plan.
- Scheduling live-source tests.
- MOCH collector legal review.
- Raising required PR approvals from 0 to 1.
