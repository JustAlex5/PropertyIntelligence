# API contracts

Phase 1–3 HTTP surface as implemented. **No authentication** until [PHASE_4_PLAN.md](PHASE_4_PLAN.md) is approved.

Phase 2 additive endpoints (resolution, planning collection, analysis union) are specified in [PHASE_2_PLAN.md](PHASE_2_PLAN.md) and **are implemented**. Live government payload persistence remains disabled by default.

Base path: `/api/v1`. JSON request/response. UTF-8. Hebrew strings are first-class.

`GET` is side-effect free. Analysis and report generation are `POST`.

## Endpoints

| Method | Path | Purpose |
| --- | --- | --- |
| `POST` | `/api/v1/property-cases` | Create an investigation |
| `GET` | `/api/v1/property-cases/{id}` | Current case intake + summary (`propertyId`, `resolvedParcelSpatialEntityId`) |
| `POST` | `/api/v1/property-cases/{id}/evidence` | Attach evidence (mock Tabu JSON fixture) |
| `POST` | `/api/v1/property-cases/{id}/land-registry-extracts` | Upload a private official Tabu PDF |
| `GET` | `/api/v1/property-cases/{id}/land-registry-extracts/{evidenceId}` | Private extract metadata (no storage key) |
| `GET` | `/api/v1/property-cases/{id}/land-registry-extracts/{evidenceId}/content` | Private extract PDF bytes |
| `POST` | `/api/v1/property-cases/{id}/resolution` | Bind Property/SubParcel/Parcel from Tabu or unique address |
| `POST` | `/api/v1/property-cases/{id}/collections/planning` | Parcel geometry + XPLAN intersect into shared knowledge |
| `POST` | `/api/v1/property-cases/{id}/analysis` | Parse evidence, write facts, replace findings |
| `GET` | `/api/v1/property-cases/{id}/findings` | Current findings with provenance |
| `POST` | `/api/v1/property-cases/{id}/reports` | Freeze a snapshot |
| `GET` | `/api/v1/property-cases/{id}/report` | Latest snapshot |
| `GET` | `/api/v1/property-cases/{id}/reports/{reportId}` | Snapshot by id |

### Why these differ from the sketch

The original sketch omitted **analyze** and **generate report** as writes. Implicit analysis on create or on GET hides the domain: facts and findings are produced by a command, reports are snapshots.

Phase 1 stays minimal: no list/search, no patch, no delete, no auth, no product-mode field.

Do not add `/api/v1/individual/property-cases` or `/api/v1/professional/property-cases`. The resource is `PropertyCase` for both future products. Professional extras (`/notes`, `/clients`) are additive later. Buyer UX may sequence the same commands in the UI.

## Create case

`POST /api/v1/property-cases`

```json
{
  "address": {
    "city": "תל אביב-יפו",
    "street": "שדרות בן גוריון",
    "houseNumber": "10"
  },
  "seller": {
    "name": "ישראל ישראלי"
  }
}
```

`201 Created` with `Location: /api/v1/property-cases/{id}`

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "status": "Open",
  "address": {
    "city": "תל אביב-יפו",
    "street": "שדרות בן גוריון",
    "houseNumber": "10",
    "country": "IL"
  },
  "seller": {
    "name": "ישראל ישראלי",
    "kind": "Person"
  },
  "parcel": null,
  "evidenceCount": 0,
  "findingCount": 0,
  "latestReportId": null
}
```

Validation: city, street, house number, seller name required and non-blank. No geocoding.

Creating a case does **not** attach the mock extract and does **not** run analysis. Tests and a future demo script can chain the calls.

Optional later convenience (not Phase 1 unless product insists): `source: "mock-tabu-ben-gurion-10"` on create. Prefer keeping ingest explicit.

## Get case

`GET /api/v1/property-cases/{id}`

Returns the create response plus current parcel (if analyzed), evidence count, finding count, latest report id. It does not return raw evidence payloads or the full report.

`404` if unknown.

## Attach evidence

`POST /api/v1/property-cases/{id}/evidence`

Phase 1 accepts a fixture identifier, not arbitrary file upload:

```json
{
  "fixtureId": "mock-tabu-ben-gurion-10"
}
```

This keeps Phase 1 free of multipart upload, virus scanning, and MinIO. The fixture is the documented mock extract.

`201` with evidence metadata (id, source, hash, retrievedAt). `404` unknown case. `409` if the same fixture is attached twice (optional; alternatively allow it as a new evidence row). Recommendation: **reject duplicate fixtureId on the same case** to keep the vertical slice obvious.

A future upload endpoint (`multipart/form-data`) will create `SourceChannel = UserProvided` evidence. Do not implement it now.

## Analyze

`POST /api/v1/property-cases/{id}/analysis`

Empty body. Server:

1. Loads case + evidence
2. Runs the Land Registry parser on unparsed (or all) Tabu evidence
3. Writes facts
4. Replaces current findings
5. Sets status `Analyzed`

`200` with the findings collection (same shape as GET findings).

`409` if there is no evidence. `422` if evidence exists but cannot be parsed. Unparsed evidence remains stored; no invented facts.

Re-running analysis is allowed. Current findings are replaced. Existing reports are left untouched.

## Get findings

`GET /api/v1/property-cases/{id}/findings`

```json
{
  "propertyCaseId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "findings": [
    {
      "id": "...",
      "code": "SellerMatchesRegisteredOwner",
      "severity": "Info",
      "ruleId": "SellerMatchRule",
      "ruleVersion": "1.0",
      "explanation": {
        "code": "SellerNameEqualsRegisteredOwner",
        "parameters": {
          "sellerName": "ישראל ישראלי",
          "registeredOwnerName": "ישראל ישראלי"
        }
      },
      "facts": [
        { "id": "...", "type": "RegisteredOwnership" }
      ],
      "evidence": [
        {
          "id": "...",
          "sourceName": "Israel Land Registry extract",
          "authorityClass": "OfficialRegistry"
        }
      ]
    },
    {
      "id": "...",
      "code": "RegisteredMortgageFound",
      "severity": "ReviewRequired",
      "ruleId": "RegisteredMortgageRule",
      "ruleVersion": "1.0",
      "explanation": {
        "code": "MortgageInOfficialExtract",
        "parameters": { "rank": 1 }
      },
      "facts": [{ "id": "...", "type": "RegisteredEncumbrance" }],
      "evidence": [{ "id": "...", "sourceName": "Israel Land Registry extract" }]
    },
    {
      "id": "...",
      "code": "CautionNoteFound",
      "severity": "ReviewRequired",
      "ruleId": "CautionNoteRule",
      "ruleVersion": "1.0",
      "explanation": {
        "code": "CautionNoteInOfficialExtract",
        "parameters": { "legalBasis": "126" }
      },
      "facts": [{ "id": "...", "type": "RegisteredEncumbrance" }],
      "evidence": [{ "id": "...", "sourceName": "Israel Land Registry extract" }]
    }
  ]
}
```

Empty `findings` array if the case exists but has not been analyzed. No legal-validity field anywhere.

## Generate report

`POST /api/v1/property-cases/{id}/reports`

Requires current findings (status `Analyzed`). `409` otherwise.

`201` with the snapshot body and `Location: /api/v1/property-cases/{id}/reports/{reportId}`.

## Get report

`GET /api/v1/property-cases/{id}/report` — latest by `generated_at`. `404` if none.

`GET /api/v1/property-cases/{id}/reports/{reportId}` — exact snapshot. `404` if none or if it does not belong to the case.

Response envelope is defined in [REPORT_MODEL.md](REPORT_MODEL.md).

## Errors

| Status | When |
| --- | --- |
| `400` | Malformed JSON / missing required fields |
| `404` | Unknown case or report |
| `409` | Command not valid in current state (no evidence, not analyzed, duplicate fixture) |
| `422` | Evidence present but parser cannot produce facts |
| `500` | Unexpected |

Error body:

```json
{
  "error": {
    "code": "CaseNotAnalyzed",
    "message": "A report can be generated only after analysis."
  }
}
```

Messages may be English in Phase 1. Codes are stable.

## Versioning and tenancy

URL version `v1`. Additive fields are compatible. Finding codes are part of the contract.

No `Authorization` header. Future: tenant and capabilities come from auth context, not from the client body. Do not accept `organizationId`, `accountId`, `clientId`, or `productMode` from the client in Phase 1 even as unused fields — that would be a ready-made IDOR hole.

Buyer vs professional presentation is not an API version. Same findings JSON; different copy catalogs in clients. See [PRODUCT_MODES.md](PRODUCT_MODES.md).

## Mapping to use cases

| HTTP | Application service |
| --- | --- |
| POST cases | `CreatePropertyCase` |
| GET case | `GetPropertyCase` |
| POST evidence | `IngestFixtureEvidence` |
| POST land-registry-extracts | `IngestOfficialLandRegistryExtract` |
| POST analysis | `AnalyzePropertyCase` |
| GET findings | `GetFindings` |
| POST reports | `GenerateReport` |
| GET report | `GetLatestReport` / `GetReport` |

Api DTOs ≠ Domain entities. Api does not return `raw_payload` on GET case. Evidence payload may appear inside the report snapshot's sources section as structured fields, not necessarily the entire mock file.
