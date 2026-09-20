# Phase 1 plan

The vertical slice is the **shared core**, valid for both a future buyer product and a professional product. Do not label cases, APIs, or tables as Individual or Professional. See [PRODUCT_MODES.md](PRODUCT_MODES.md).

## Scenario

Intake:

- Address: שדרות בן גוריון 10, תל אביב (API city: `תל אביב-יפו`)
- Seller: ישראל ישראלי

Evidence: fictional mock Land Registry extract (no live Tabu).

The mock states:

| Field | Value |
| --- | --- |
| Block (גוש) | 6962 |
| Parcel (חלקה) | 123 |
| Sub-parcel (תת-חלקה) | 17 |
| Description | apartment |
| Registered owner | ישראל ישראלי |
| Share | 1/1 |
| Mortgage | first-ranking present |
| Caution note | Section 126 present |
| Attachments | none in this extract |
| Court orders | none in this extract |

Expected current findings after analysis:

1. `SellerMatchesRegisteredOwner` (`Info`)
2. `RegisteredMortgageFound` (`ReviewRequired`)
3. `CautionNoteFound` (`ReviewRequired`)

The report must **not** say the transaction is valid or invalid.

A second unit-test case uses seller `יוסף כהן` and expects `SellerDoesNotMatchRegisteredOwner` instead of the match finding.

## Mock extract

No mock file exists in this workspace today. Phase 1 **creates** it as test data, not as production integration.

Path: `testdata/land-registry/mock-tabu-ben-gurion-10.json`

Proposed fixture (documentation of intent; write the file only in Phase 1):

```json
{
  "fixtureId": "mock-tabu-ben-gurion-10",
  "source": {
    "name": "Israel Land Registry extract",
    "kind": "LandRegistry",
    "channel": "UserProvided",
    "authorityClass": "OfficialRegistry"
  },
  "property": {
    "block": "6962",
    "parcel": "123",
    "subParcel": "17",
    "description": "apartment"
  },
  "ownership": {
    "registeredOwnerName": "ישראל ישראלי",
    "share": { "numerator": 1, "denominator": 1 }
  },
  "encumbrances": {
    "mortgages": [{ "rank": 1 }],
    "cautionNotes": [{ "legalBasis": "126" }],
    "attachments": [],
    "courtOrders": []
  }
}
```

This is already structured. The Phase 1 "parser" maps known JSON fields to Domain facts. It is still a parser/adapter: Domain never references the fixture DTO type.

Do not use Vertex to read this file.

## Implementation order

1. Solution + projects + domain types + finding rules + unit tests (no database).
2. Application use cases with interfaces.
3. PostgreSQL schema (EF migrations or SQL) + Infrastructure parser + repositories.
4. API endpoints.
5. Integration test: HTTP → PostgreSQL → analysis → report.

Stop when the scenario above is green. Do not add planning, OSINT, AI, Docker Swarm, or PDF.

## Testing

### Unit (no network, no AI, no PostgreSQL)

```text
Given seller = ישראל ישראלי
And registered owner = ישראל ישראלי
Then SellerMatchesRegisteredOwner exists
And SellerDoesNotMatchRegisteredOwner does not exist

Given a registered mortgage fact
Then RegisteredMortgageFound exists

Given a Section 126 caution note fact
Then CautionNoteFound exists
```

Also:

- Mismatch seller name
- Mortgage rule does not fire without a mortgage fact
- Findings include fact and evidence ids
- Rules do not emit legal-validity codes
- Name normalization: extra inner spaces do not break a match

### Integration

```text
POST case (Ben Gurion 10 + ישראל ישראלי)
POST evidence fixture mock-tabu-ben-gurion-10
POST analysis
GET findings → three expected codes
POST report
GET report → sections + disclaimer + hashes
```

PostgreSQL via Testcontainers (PostGIS image `ghcr.io/baosystems/postgis:16`) is preferred so developers do not need a standing server and Apple Silicon has an arm64 image. That uses the Docker *daemon*; it is not a project Dockerfile. Official `postgis/postgis` Hub tags were not multi-arch on this machine.

## Exact files proposed for Phase 1

Create these. Do not create others without a new decision.

### Solution

```text
PropertyIntelligence.sln
src/PropertyIntelligence.Api/PropertyIntelligence.Api.csproj
src/PropertyIntelligence.Api/Program.cs
src/PropertyIntelligence.Api/Controllers/PropertyCasesController.cs
src/PropertyIntelligence.Api/Contracts/*.cs
src/PropertyIntelligence.Api/appsettings.json
src/PropertyIntelligence.Api/appsettings.Development.json

src/PropertyIntelligence.Application/PropertyIntelligence.Application.csproj
src/PropertyIntelligence.Application/Abstractions/*.cs
src/PropertyIntelligence.Application/PropertyCases/*.cs
src/PropertyIntelligence.Application/Analysis/*.cs
src/PropertyIntelligence.Application/Reports/*.cs
src/PropertyIntelligence.Application/DependencyInjection.cs

src/PropertyIntelligence.Domain/PropertyIntelligence.Domain.csproj
src/PropertyIntelligence.Domain/Cases/*.cs
src/PropertyIntelligence.Domain/Parties/*.cs
src/PropertyIntelligence.Domain/Identity/*.cs
src/PropertyIntelligence.Domain/Evidence/*.cs
src/PropertyIntelligence.Domain/Facts/*.cs
src/PropertyIntelligence.Domain/Findings/*.cs
src/PropertyIntelligence.Domain/Findings/Rules/*.cs
src/PropertyIntelligence.Domain/Reports/*.cs

src/PropertyIntelligence.Infrastructure/PropertyIntelligence.Infrastructure.csproj
src/PropertyIntelligence.Infrastructure/Persistence/*.cs
src/PropertyIntelligence.Infrastructure/Persistence/Entities/*.cs
src/PropertyIntelligence.Infrastructure/Persistence/Migrations/*.cs
src/PropertyIntelligence.Infrastructure/Parsing/MockTabuParser.cs
src/PropertyIntelligence.Infrastructure/Fixtures/*.cs
src/PropertyIntelligence.Infrastructure/DependencyInjection.cs

tests/PropertyIntelligence.UnitTests/PropertyIntelligence.UnitTests.csproj
tests/PropertyIntelligence.UnitTests/Findings/SellerMatchRuleTests.cs
tests/PropertyIntelligence.UnitTests/Findings/RegisteredMortgageRuleTests.cs
tests/PropertyIntelligence.UnitTests/Findings/CautionNoteRuleTests.cs
tests/PropertyIntelligence.UnitTests/Reports/ReportSnapshotBuilderTests.cs

tests/PropertyIntelligence.IntegrationTests/PropertyIntelligence.IntegrationTests.csproj
tests/PropertyIntelligence.IntegrationTests/PropertyCaseVerticalSliceTests.cs

testdata/land-registry/mock-tabu-ben-gurion-10.json

Directory.Build.props
.gitignore
```

Plus small supporting files the templates require (`Properties/launchSettings.json`, `GlobalUsings.cs` if used).

### Explicitly do not create in Phase 1

```text
docker-compose.yml
Dockerfile
any Vertex/Python project
MinIO config
Kafka/Redis
Auth controllers
productMode / IndividualPropertyCase / ProfessionalPropertyCase
notes, clients, organizations, subscriptions
PDF renderer
Collectors for XPLAN, GIS, tax, urban renewal
Claim types in code
geometry columns
```

A docker-compose PostGIS file may be added later if Testcontainers is insufficient for local `dotnet run`. It is not required to start Phase 1.

## Domain types to implement

Implement: `PropertyCase`, `PropertyAddress`, `ParcelRef`, `CaseParty`, `Source`, `Evidence`, `Fact` + payloads, `Finding`, `Report` snapshot builder, three finding rules, enums listed in [DOMAIN_MODEL.md](DOMAIN_MODEL.md).

Do not implement: `Claim`, process observations, spatial types, tenant, user, account, product mode, notes, manual findings.

## Application flow

```mermaid
flowchart TD
    A[CreatePropertyCase] --> B[IngestFixtureEvidence]
    B --> C[AnalyzePropertyCase]
    C --> P[MockTabuParser]
    P --> F[Write facts]
    F --> R[Run domain finding rules]
    R --> S[Replace findings]
    S --> G[GenerateReport]
    G --> SNAP[Insert reports.snapshot]
```

## Definition of done

- Unit tests for the three happy-path findings and the mismatch path
- Integration test covering the API chain against PostgreSQL
- GET report includes disclaimer, identification, ownership, encumbrances, items requiring review, sources
- Channel `UserProvided` and authority `OfficialRegistry` both visible
- No finding or report field that means "safe to buy" or "title is clean"
- Domain project has no EF/HTTP/AI package references
- This documentation remains the design record; update ADRs only if implementation is forced to diverge

## After Phase 1 (Phase 2 complete)

Phase 2 is **implemented** per [PHASE_2_PLAN.md](PHASE_2_PLAN.md) and [ADR-007](../adr/ADR-007-spatial-entity-levels.md). Do not hang XPLAN off `PropertyCase`. Do not flatten plan evidence onto a unit. Do not start Phase 3 until approved.

Further themes, not Phase 2:

- Real Tabu upload / PDF
- Claims + OSINT
- Auth, organizations, subscriptions, and `organization_id`
- Buyer vs professional UIs (same core API)
- PDF renderer

Do not start them in the same change set as Phase 1.
