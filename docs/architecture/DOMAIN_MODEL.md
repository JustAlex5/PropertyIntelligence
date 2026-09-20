# Domain model

This document defines the minimum domain required for an evidence-backed investigation. Phase 1 implements a subset, called out at the end.

The model prefers explicit types over inheritance. There is no `Person : Party` / `Mortgage : Encumbrance` class tree.

## Ubiquitous language

| Term | Meaning |
| --- | --- |
| Property case | One investigation of one property interest |
| Property | The subject of the case: address intake plus identifiers learned from evidence |
| Parcel | Cadastral identity: block, parcel, sub-parcel |
| Party | A person or company involved in the case (seller first) |
| Source | Origin of information, with channel and authority classification |
| Evidence | One retrieved artifact from a source |
| Fact | Structured assertion supported by evidence |
| Claim | Unverified statement (designed now, not implemented in Phase 1) |
| Finding | Deterministic conclusion, always explainable |
| Report | Immutable snapshot of known state |

Ownership and encumbrance are **fact categories**, not separate aggregates. The words still appear in the language and in report sections.

## Type map

| Name | Kind | Phase 1 |
| --- | --- | --- |
| `PropertyCase` | Entity, aggregate root | Yes |
| `Report` | Entity, aggregate root | Yes |
| `CaseParty` | Entity | Yes |
| `Source` | Entity | Yes |
| `Evidence` | Entity | Yes |
| `Fact` | Entity | Yes |
| `Finding` | Entity | Yes |
| `Claim` | Entity | **No** |
| `PropertyAddress` | Value object | Yes |
| `ParcelRef` | Value object | Yes |
| `OwnershipShare` | Value object | Yes |
| `ContentHash` | Value object | Yes |
| `SourceLocator` | Value object | Yes |
| `PersonName` | Value object | Yes |
| `FindingExplanation` | Value object | Yes |
| `ProcessObservation` | Entity | **No** (urban renewal later) |
| Account / Organization / Client | Identity/CRM (later) | **No** — not property truth |
| `CaseNote` | Entity (later) | **No** |
| `Property` (shared identity) | Entity | **No** — [PROPERTY_KNOWLEDGE.md](PROPERTY_KNOWLEDGE.md) |
| `SpatialEntity` | Entity | **No** — [ADR-007](../adr/ADR-007-spatial-entity-levels.md) |
| `SpatialEntityRelation` | Entity | **No** — typed relevance only; not a graph DB |

## Aggregates and ownership

```mermaid
classDiagram
    class PropertyCase {
      +Id
      +Status
      +CreatedAt
    }
    class PropertyAddress {
      +City
      +Street
      +HouseNumber
      +Raw
    }
    class ParcelRef {
      +Block
      +Parcel
      +SubParcel
    }
    class CaseParty {
      +Id
      +Role
      +Kind
      +DisplayName
    }
    class Source {
      +Id
      +Kind
      +Channel
      +AuthorityClass
      +Name
    }
    class Evidence {
      +Id
      +RetrievedAt
      +ContentHash
      +Payload
    }
    class Fact {
      +Id
      +Type
      +Origin
      +VerificationStatus
      +Payload
    }
    class Finding {
      +Id
      +Code
      +Severity
      +RuleId
      +RuleVersion
    }
    class Report {
      +Id
      +GeneratedAt
      +SchemaVersion
      +Snapshot
    }

    PropertyCase *-- PropertyAddress
    PropertyCase *-- ParcelRef
    PropertyCase *-- CaseParty
    PropertyCase *-- Source
    Source *-- Evidence
    PropertyCase *-- Fact
    PropertyCase *-- Finding
    Fact --> Evidence : supported by
    Finding --> Fact : caused by
    Finding --> Evidence : caused by
    Report --> PropertyCase : snapshot of
```

Lifecycle:

- A case is created with intake (address + seller). Status: `Open`.
- Evidence is appended. Evidence is never mutated or deleted in place.
- Analysis (re)builds facts from parsers and (re)places current findings.
- A report is inserted and then frozen.
- Facts may be superseded by newer facts (`SupersededByFactId`). Old facts remain for provenance.

`ParcelRef` is empty until evidence supplies it. The intake address is **not** automatically a cadastral fact.

## PropertyCase

The investigation. It owns current knowledge.

| Field | Notes |
| --- | --- |
| `Id` | UUID |
| `Status` | `Open` \| `Analyzed` |
| `CreatedAt` / `UpdatedAt` | Audit timestamps only |
| Address | Intake `PropertyAddress` |
| Parcel | Optional `ParcelRef` copied from the latest official parcel fact for convenience |
| Parties | At least the seller |
| Sources / Evidence / Facts / Findings | Child entities |

No `OrganizationId`, `ProductMode`, or `ClientId` in Phase 1. No workflow engine. Those belong to identity/CRM later; they do not split this aggregate into individual vs professional subtypes.

`Analyzed` means "current findings exist," not "complete" or "safe."

## Property identity

Split into two concerns that must not be collapsed:

1. **Intake address** — what the user typed. User-provided. Ambiguous in a multi-unit building.
2. **Cadastral identity** — גוש / חלקה / תת-חלקה from official evidence.

### PropertyAddress (value object)

| Field | Phase 1 example |
| --- | --- |
| `City` | תל אביב-יפו |
| `Street` | שדרות בן גוריון |
| `HouseNumber` | 10 |
| `Country` | IL (default) |
| `Raw` | original string if supplied |

No apartment number is required at intake. The mock extract, not the address, identifies sub-parcel 17.

Later: unit/entrance, geocode timestamp, PostGIS point. Not now.

### ParcelRef (value object)

| Field | Mock |
| --- | --- |
| `Block` | 6962 |
| `Parcel` | 123 |
| `SubParcel` | 17 |

Stored as text or integer consistently (recommend **text** to preserve leading zeros if they appear). All three parts are required to identify a sub-parcel; block+parcel without sub-parcel is a different, coarser identity and must not be treated as equal.

### PropertyIdentifier

Not a separate entity. Identifiers are:

- `PropertyCaseId`
- `ParcelRef` when known
- future: municipality ID, plan numbers — as facts, not extra roots

## Party

One entity, two enums. No `Person` / `Company` subclasses.

| Field | Notes |
| --- | --- |
| `Role` | `Seller` in Phase 1. Later: `Buyer`, `Broker`, `Developer` |
| `Kind` | `Person` \| `Company` |
| `DisplayName` | ישראל ישראלי |
| `NationalId` | Optional; absent in Phase 1 mock |

The **registered owner** is not duplicated as a party unless we need to treat them as an actor. In Phase 1 the registered owner lives on an ownership **fact**. The seller is a party. The match finding compares the two.

A professional firm's **client** (the person who hired the lawyer) is not a `CaseParty`. When CRM exists, link `client_id` on the case. Do not reuse `PartyRole` for that.

## Source

See [EVIDENCE_MODEL.md](EVIDENCE_MODEL.md) for authority vs channel.

Source is an entity under the case: name, kind, channel, authority class, locator, retrieved-at.

Examples:

- Israel Land Registry, channel `UserProvided` (uploaded extract), authority `OfficialRegistry`
- Same registry, channel `OfficialApi` (future live pull), authority `OfficialRegistry`

## Evidence

An immutable artifact. Minimum provenance:

- `SourceId`
- `RetrievedAt`
- `SourceLocator` (URL, document reference, page/section)
- `ContentType`
- `ContentHash` (SHA-256 of canonical bytes)
- Raw or reference content (`raw_payload` JSONB and/or future object-store key)
- `ParserId` / `ParserVersion` when parsed

Phase 1 content is the mock Tabu JSON (and optionally a human-readable extract text stored beside it).

## Fact

A fact is typed, structured, and evidence-backed.

| Field | Purpose |
| --- | --- |
| `Type` | Closed list for Phase 1; extend later |
| `Origin` | How it entered the system |
| `VerificationStatus` | `AssertedFromOfficialRecord` in Phase 1 |
| `AssertedAt` | Usually evidence `RetrievedAt` |
| `Payload` | Versioned structured value object |
| `SupersededByFactId` | Null unless replaced |

### Fact types (Phase 1)

| Type | Payload | Mock value |
| --- | --- | --- |
| `ParcelIdentity` | `ParcelRef` | 6962 / 123 / 17 |
| `PropertyDescription` | usage/type text | apartment |
| `RegisteredOwnership` | owner name, `OwnershipShare`, rights notes | ישראל ישראלי, 1/1 |
| `RegisteredEncumbrance` | `EncumbranceKind`, rank, `legalBasis`, beneficiary if known | mortgage rank 1; caution note §126 |
| `EncumbranceAbsenceInExtract` | which kinds were listed as none | attachments, court orders |

`EncumbranceAbsenceInExtract` is scoped to **this extract**. It is not a finding that no attachments exist anywhere.

### Fact types (later, do not implement in Phase 1)

Phase 2 **implemented:** `PlanIdentity`, `PlanStatus`, `ParcelGeometry` on the correct `SpatialEntity` kind. See [PHASE_2_PLAN.md](PHASE_2_PLAN.md).

Still later: building permit, committee decision, tax transaction, process observation, geocode point.

### Origins

| Origin | Who may write it |
| --- | --- |
| `OfficialRecord` | Deterministic parser against a source with official authority |
| `UserSupplied` | Intake that we choose to persist as a fact (Phase 1 does not; address stays intake) |
| `CollectorNormalized` | Future adapters |
| `ExtractedCandidate` | Future AI / OCR — **must not** be used as official |

Phase 1 writes only `OfficialRecord` facts from the Tabu parser.

### OwnershipShare

`numerator` / `denominator` integers. Mock: `1/1`. Reject `0` denominator. Do not convert to floating point.

## Encumbrance kinds (enum, not subclasses)

| Kind | Phase 1 mock |
| --- | --- |
| `Mortgage` | First-ranking mortgage present |
| `CautionNote` | Section 126 |
| `Attachment` | Listed as none in extract |
| `CourtOrder` | Listed as none in extract |
| `Restriction` | Not in mock; enum value reserved |

Rank is data on the mortgage (`1`), not a subclass.

## Claim (later)

A claim has a statement, speaker/origin, optional evidence, and `VerificationStatus` of `Unverified` / `Supported` / `Contradicted` / `InsufficientEvidence`.

Origins include seller, broker, developer, news, website, social, `AiExtraction`.

Claims never become facts by being stored next to them. Promotion is a future explicit policy, not an AI side effect.

Phase 1 does not persist claims. The seller name is intake, not a claim.

## Finding

| Field | Notes |
| --- | --- |
| `Code` | Stable identifier, e.g. `RegisteredMortgageFound` |
| `Severity` | See below |
| `RuleId` / `RuleVersion` | Which rule produced it |
| `Explanation` | Code + parameters |
| Links | Facts and evidence that caused it |

### Severity

| Value | Meaning | Phase 1 use |
| --- | --- | --- |
| `Info` | Recorded for the reader; no legal clearance | `SellerMatchesRegisteredOwner` |
| `ReviewRequired` | Professional review is warranted | mortgage, caution note, seller mismatch |

Do not add `Safe`, `Pass`, `Fail`, `Approved`, or a numeric risk score.

Severity and codes are **audience-agnostic**. Consumer plain language is a copy catalog over `explanation_code`, not a second set of findings. A buyer UI may not drop `ReviewRequired` items.

### Phase 1 finding codes

| Code | When | Severity |
| --- | --- | --- |
| `SellerMatchesRegisteredOwner` | Normalized seller name equals registered owner name | `Info` |
| `SellerDoesNotMatchRegisteredOwner` | Both names present and they differ | `ReviewRequired` |
| `RegisteredMortgageFound` | A `RegisteredEncumbrance` fact of kind `Mortgage` | `ReviewRequired` |
| `CautionNoteFound` | A `RegisteredEncumbrance` fact of kind `CautionNote` | `ReviewRequired` |

Rules still run in the mismatch path so tests can cover it. The happy-path mock produces the three expected findings: match, mortgage, caution note.

Do **not** emit `NoAttachmentsFound` as a global conclusion. The report may quote the extract-level absence fact.

### Finding rules (domain)

Each rule is a class in Domain, no I/O:

- `SellerMatchRule`
- `RegisteredMortgageRule`
- `CautionNoteRule`

They consume `AnalysisContext` (seller, facts, evidence ids) and return zero or more `Finding` values. Application persists them.

Name normalization for Phase 1: Unicode NFC, trim, collapse internal whitespace. No phonetic matching. Hebrew has no case fold of consequence.

## Report

Separate aggregate. Fields: `Id`, `PropertyCaseId`, `GeneratedAt`, `SchemaVersion`, `RuleSetVersion`, `Snapshot` (structured document). `SchemaVersion` (report contract) and `RuleSetVersion` (finding rules) are independent; they need not match. See [REPORT_MODEL.md](REPORT_MODEL.md).

Never updated. A new investigation state requires a new report. See [REPORT_MODEL.md](REPORT_MODEL.md).

## Enums (canonical list)

```text
CaseStatus              Open, Analyzed
PartyRole               Seller
PartyKind               Person, Company
SourceKind              LandRegistry, PlanningAdministration, Municipality,
                        UrbanRenewalAuthority, TaxAuthority, Professional,
                        CompanyOrDeveloper, News, OpenWeb, Other
SourceChannel           OfficialApi, UserProvided, OpenWebFetch, ManualEntry
AuthorityClass          OfficialRegistry, Government, Municipality,
                        Professional, FirstParty, Informal, Unknown
EvidenceContentType     Json, Pdf, Html, Text, Other
FactType                ParcelIdentity, PropertyDescription,
                        RegisteredOwnership, RegisteredEncumbrance,
                        EncumbranceAbsenceInExtract, PlanIdentity,
                        PlanStatus, ParcelGeometry
FactOrigin              OfficialRecord, UserSupplied, CollectorNormalized,
                        ExtractedCandidate
VerificationStatus      AssertedFromOfficialRecord, Unverified,
                        Corroborated, Contradicted, InsufficientEvidence, Superseded
EncumbranceKind         Mortgage, CautionNote, Attachment, CourtOrder, Restriction
FactEvidenceRole        Primary, Supporting
FindingSeverity         Info, ReviewRequired
FindingCode             SellerMatchesRegisteredOwner, SellerDoesNotMatchRegisteredOwner,
                        RegisteredMortgageFound, CautionNoteFound,
                        IntersectingPlanFound, ActivePlanningProcedureFound,
                        AddressResolvedToMultipleParcels, XplanCoverageLimitedToOnlinePlans
SpatialEntityKind       SubParcel, Building, Parcel, PlanningArea, UrbanRenewalProject, Plan
SpatialRelationType     Contains, Within, Intersects, IncludedIn, Covers
SpatialRelationMethod   CadastralHierarchy, SpatialPredicate, OfficialAttribute
AddressResolutionStatus Unique, Ambiguous, NotFound, Unavailable
```

`SourceKind` and `AuthorityClass` are independent. A developer website is `CompanyOrDeveloper` + `FirstParty`. A Tabu upload is `LandRegistry` + `UserProvided` + `OfficialRegistry`.

## What Phase 1 must not build

- `Claim`
- `ProcessObservation` / urban-renewal ladder
- Geometry on address or parcel
- Company registry fields
- National ID verification
- Account, organization, client, product mode, notes, manual findings
- Finding codes for permits, planning, OSINT, or "transaction is valid"
- Inheritance hierarchies for party, encumbrance, or customer type
- Domain references to parsers, HTTP, or Vertex

## Invariants

1. Every fact has at least one evidence link.
2. Every finding has a rule id/version and at least one fact or evidence link.
3. Evidence and reports are immutable after insert.
4. `ExtractedCandidate` facts are never treated as official by finding rules that require `OfficialRegistry`.
5. Findings never assert legal validity of a purchase.
6. Absence facts are scoped to a named extract.
7. Audience (buyer vs professional) never changes fact payloads or finding codes.
8. Long-term: platform-shared knowledge is keyed by `SpatialEntity`, not copied from another customer's case and not flattened onto a unit `Property`. Uploads, claims, comments, findings, and reports stay case-private. See [ADR-006](../adr/ADR-006-shared-property-knowledge.md) and [ADR-007](../adr/ADR-007-spatial-entity-levels.md).
