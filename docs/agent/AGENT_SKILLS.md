# Agent skills and tooling

Development tools for the coding agent. They do **not** change the approved runtime architecture or Phase 1 scope.

Inspected: this Cursor session’s skills, MCP namespaces, subagents, plugins, extensions, and local CLIs (2026-09-18). Personal `~/.cursor/skills` does not exist. Project `.cursor/skills` did not exist at inspection. `~/.cursor/plugins` is empty. No C# or PostgreSQL editor extensions are installed in this Cursor profile (only Remote SSH and Remote Containers).

## Constraint

| Agent capability | Does not justify |
| --- | --- |
| PostgreSQL / EF knowledge | A second database |
| Docker on the machine | Docker Compose or Swarm in Phase 1 |
| Python / gcloud / Vertex knowledge | AI in Phase 1 |
| Browser MCP | A web UI in Phase 1 |
| PDF or OSINT skills (if added later) | Collectors or document ingestion now |

Authoritative product rules: [AGENTS.md](../../AGENTS.md) and `docs/architecture/`.

## Discovered (actually present)

### Cursor built-in skills (`~/.cursor/skills-cursor`)

| Skill | Status | Phase | Why |
| --- | --- | --- | --- |
| `create-rule` | Use Now | 0–1 | Persistent project instructions (this repo’s `.cursor/rules` + `AGENTS.md`) |
| `create-skill` | Use Later | After Phase 1 | Custom PI collector/finding/report skills only once those workflows repeat |
| `create-subagent` | Use Later | 2+ | Optional specialized reviewers; not needed to ship the slice |
| `review-bugbot` | Use Now | 1 | After the vertical slice exists, on request (`/review-bugbot`) |
| `review-security` | Use Later | 1 (on request) / 7 | Use when asked; more valuable once auth and uploads exist |
| `review` | Use Later | 1 | Router to Bugbot vs security; only when the user asks for a review |
| `explore` / `Task` generalPurpose | Use Now | 1 | Codebase search and bounded implementation help |
| `cursor-guide` | Not Needed | — | Cursor product questions, not this domain |
| `ci-investigator` | Use Later | When GitHub Actions CI fails | Workflows: `.github/workflows/ci.yml`, optional `live-source-tests.yml` |
| `split-to-prs` | Use Later | After a large branch | Phase 1 should stay one slice |
| `share` / `new-repo` / `origin` | Use Later | When hosting/backup is requested | Repo already exists locally |
| `create-hook` | Use Later | Optional | Guard rails after patterns stabilize |
| `loop` / `automate` | Use Later | Recurring jobs | No recurring Phase 1 task |
| `autopilot` | Use Later | PR loops | CI exists; autopilot still unused |
| `canvas` | Use Later | Analysis artifacts | Architecture is already markdown |
| `sdk` | Not Needed | — | Not building on Cursor SDK |
| `update-cursor-settings` / `statusline` / `shell` / `onboard` / `migrate-to-skills` / `goal` | Not Needed | — | IDE chrome, not Property Intelligence |

### MCP / native tools

| Capability | Status | Phase | Why |
| --- | --- | --- | --- |
| Shell | Use Now | 1 | `dotnet` build/test, git |
| ReadLints | Use Now | 1 | After C# edits |
| WebSearch / WebFetch | Use Now | 1 | EF/Npgsql/Testcontainers docs |
| TodoWrite | Use Now | 1 | Multi-step implementation |
| SwitchMode (Plan) | Use Later | Before a new phase | Phase 1 is already specified |
| cursor-ide-browser | Use Later | UI / PDF preview | No web UI in Phase 1 |
| cursor-app-control | Use Now | 0–1 | Workspace/project only as needed |
| GenerateImage | Not Needed | — | Not a product artifact |

### Subagents

| Subagent | Status | Phase | Why |
| --- | --- | --- | --- |
| `explore` | Use Now | 1 | Fast file/pattern search |
| `generalPurpose` | Use Now | 1 | Bounded parallel work |
| `bugbot` | Use Now | 1 | After implementation, if a review is requested |
| `security-review` | Use Later | On request / Phase 7 | Uploads, auth, tenancy |
| `ci-investigator` | Use Later | When GitHub Actions CI fails | Workflows: `.github/workflows/ci.yml`, optional `live-source-tests.yml` |
| `best-of-n-runner` | Not Needed | — | Isolated experiments; Phase 1 is specified |
| `cursor-guide` | Not Needed | — | Cursor product docs |

### Local machine (runtime tooling, not Cursor skills)

| Tool | Status | Phase | Why |
| --- | --- | --- | --- |
| .NET SDK 10.0.302 | Use Now | 1 | Authoritative business core |
| Docker 29 + Compose v5 | Use Now (daemon only) | 1 tests | Testcontainers needs the daemon. **No project Dockerfile/Compose** |
| Python 3.14 | Use Later | 5 | Vertex worker |
| `gcloud` | Use Later | 5 | Vertex/GCP |
| `gh` / `git` | Use Now | 1 | Version control; PRs when asked |
| `psql` client | Not Needed | 1 | Absent; EF + Testcontainers suffice |

### Editor extensions / plugins

None relevant installed. Do not treat Remote Containers as a reason to add a Phase 1 Dockerfile.

## Recommended “Use Now” set (Phase 1)

Agent/process:

- `AGENTS.md` + `.cursor/rules` (always-on project law)
- Shell + `dotnet` test/build
- `explore` / ReadLints
- WebSearch for library docs only
- Bugbot **after** the slice, if a review is requested

Runtime (approved architecture):

- .NET 10 / ASP.NET Core / C#
- EF Core + Npgsql + PostgreSQL
- xUnit unit tests
- Testcontainers + PostGIS **image** for integration tests
- Docker **daemon** (not Compose files)

## Recommended “Use Later” set

See [FUTURE_SKILLS.md](FUTURE_SKILLS.md). Highlights: PostGIS queries, Compose/Swarm, PDF skills, Vertex/Python, GIS/OSINT, auth, browser UI, official Microsoft `dotnet/skills` plugins.

## Missing capabilities (recommendations only — not installed)

Nothing below is installed. None of it expands Phase 1 runtime.

| Gap | Recommendation | Quality | Install now? |
| --- | --- | --- | --- |
| First-party .NET agent skills | Microsoft [`dotnet/skills`](https://github.com/dotnet/skills) plugins: `dotnet`, `dotnet-aspnetcore`, `dotnet-data` | Official, vendor-maintained | **Optional for the developer**, not required to implement Phase 1. Do not copy their samples if they add MediatR, Identity, or extra stores |
| EF/PostgreSQL idioms | Covered by `dotnet-data` if added | Official | Optional |
| PostGIS authoring | No official Cursor skill found. Optional third-party [geosql](https://github.com/dekart-xyz/geosql) later | Third-party map/SQL helper | **No** until spatial features exist |
| Israeli GIS / ArcGIS REST | **No real reusable skill found** | — | Do not invent one. A future **project** skill `property-source-integration` can encode XPLAN/municipal GIS adapters |
| Vertex structured output | No first-party Cursor skill found; use Google Vertex docs + a future project skill | — | **No** |
| PDF / official scans | Anthropic document/PDF skill ([anthropics/skills](https://github.com/anthropics/skills)) is a later **dev** aid, not a runtime parser | Vendor document skill | **No** until Phase 3 |
| OSINT / provenance | Generic “OSINT dossier” skills (person profiling, Apify swarms, Redis SIGINT) are **wrong domain** and conflict with provenance rules | Avoid | **No** |
| Testcontainers | No dedicated skill; agent + official Testcontainers docs | — | **No** extra skill |
| OpenAPI | ASP.NET built-in OpenAPI later if we add a spec; not a separate skill | — | Skip in Phase 1 |

**Do not add:** RoninForge ASP.NET plugin (pushes HybridCache, Identity, extra patterns), vertical-slice/CQRS marketplace skills that assume a mediator, or any skill that implies Redis/Kafka/Mongo.

Installing a Cursor marketplace plugin is a **user** action (`install_plugin` blocks on confirmation). It is not project-local. Recommend Microsoft `dotnet` / `dotnet-data` / `dotnet-aspnetcore` only if you want stronger C# generation; still follow this repo’s architecture over the plugin’s defaults.

## Custom PropertyIntelligence skills (not created yet)

The environment **does** support project skills in `.cursor/skills/`. There is **not** yet a repeated workflow (no collectors, no second finding family, no extra report sections). Creating them now would freeze unproven patterns.

Propose after Phase 1 is green and a second collector or rule is about to be added:

| Proposed skill | When | Purpose |
| --- | --- | --- |
| `property-source-integration` | First real collector (Tabu upload, XPLAN, GIS) | Provider DTO → Evidence → fact candidates + provenance; DTOs stay in Infrastructure |
| `property-finding-rule` | Second finding family | Facts/Evidence → rule → finding → explanation → tests; no legal conclusions |
| `property-report-section` | First new report section | Snapshot section without coupling PDF/UI to Domain |
| `property-ai-extraction` | Phase 5 only | Document → Claim/candidate → verification; never AI → authoritative Fact |

Until then, agents follow `AGENTS.md` and `docs/architecture/`.
