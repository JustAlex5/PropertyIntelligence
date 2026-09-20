# Evidence, provenance, and authority

The product is only useful if a reader can ask "why does this finding exist?" and get a documented chain. That includes an individual buyer, not only a lawyer. The chain must not depend on AI. Buyer vs professional UIs may differ in density of display; they may not differ in whether the chain exists. See [PRODUCT_MODES.md](PRODUCT_MODES.md).

This is the most important architectural requirement. See also [ADR-002](../adr/ADR-002-evidence-provenance.md) and [ADR-003](../adr/ADR-003-ai-boundary.md).

## Chain

```mermaid
flowchart TD
    S["Source: Official Land Registry extract"] --> E["Evidence: mock Tabu artifact, hash, retrievedAt"]
    E --> F["Fact: first-ranking mortgage"]
    F --> N["Finding: RegisteredMortgageFound"]
    N --> R["Report snapshot copies the chain"]
```

Worked Phase 1 example:

```text
Finding: RegisteredMortgageFound
  rule: RegisteredMortgageRule@1.0
  because Fact: RegisteredEncumbrance { kind: Mortgage, rank: 1 }
    because Evidence: mock-tabu-ben-gurion-10.json
      hash: sha256:…
      retrievedAt: …
      from Source:
        kind: LandRegistry
        channel: UserProvided
        authority: OfficialRegistry
        locator: testdata/land-registry/mock-tabu-ben-gurion-10.json
```

The same pattern applies to `CautionNoteFound` (legal basis Section 126) and `SellerMatchesRegisteredOwner` (seller party + ownership fact + the same extract).

## Source is not authority

Two independent classifications live on `Source`:

| Concept | Question it answers | Examples |
| --- | --- | --- |
| **Kind** | What sort of body/document is this? | Land registry, municipality, developer, news |
| **Channel** | How did *we* obtain it? | Official API, user upload, web fetch |
| **Authority class** | How much weight may official facts take from it? | Official registry, first-party, informal |

They must not be collapsed. A user-uploaded Tabu PDF is still a registry document. A live fetch of a developer site is still first-party marketing.

```mermaid
flowchart LR
    subgraph tabuUpload [Uploaded Tabu]
      K1[Kind: LandRegistry]
      C1[Channel: UserProvided]
      A1[Authority: OfficialRegistry]
    end
    subgraph devSite [Developer website]
      K2[Kind: CompanyOrDeveloper]
      C2[Channel: OpenWebFetch]
      A2[Authority: FirstParty]
    end
    subgraph fb [Facebook post]
      K3[Kind: OpenWeb]
      C3[Channel: OpenWebFetch]
      A3[Authority: Informal]
    end
```

Policy (which authority is required to assert which fact type) is **not** hard-coded as a frozen product matrix in Phase 0. Finding rules in Phase 1 only accept `RegisteredOwnership` / `RegisteredEncumbrance` facts that already have `origin = OfficialRecord` from the Land Registry parser. A later policy module can tighten or widen this without changing the evidence schema.

### Authority classes (initial vocabulary)

| Class | Typical use |
| --- | --- |
| `OfficialRegistry` | Tabu / Land Registry |
| `Government` | National agencies that are not the registry (planning admin, urban renewal authority, tax) |
| `Municipality` | City GIS, local committee materials |
| `Professional` | Surveyor, lawyer-supplied professional report |
| `FirstParty` | Developer or company speaking about itself |
| `Informal` | News, social, open web |
| `Unknown` | Unclassified; cannot support official facts |

`Professional` is not `OfficialRegistry`. A lawyer's letter is evidence of a claim or a professional opinion, not a substitute for the register.

## Evidence provenance fields

Every evidence row records:

| Field | Why |
| --- | --- |
| `source_id` | Origin |
| `retrieved_at` | When we obtained it |
| `locator` | URL, file name, registry reference, page/section |
| `content_type` | How to interpret bytes |
| `content_hash` | Tamper-evidence and snapshot binding |
| `raw_payload` or `storage_ref` | The artifact or a pointer to it |
| `parser_id` / `parser_version` | Which deterministic parser produced facts |

Provenance is never discarded to "save space" on findings or reports. Raw payloads may later move to MinIO; the hash and locator stay in PostgreSQL.

Evidence is **append-only**. A corrected extract is new evidence. Parsers may then write new facts that supersede old ones.

## Fact ↔ evidence

```text
facts 1 ─── * fact_evidence * ─── 1 evidence
```

`role`: `Primary` (the record that contains the assertion) or `Supporting` (corroboration).

Phase 1 facts have a single primary evidence row: the mock extract.

A fact is invalid without evidence. Application rejects that state; the database also enforces it with a constraint or a check in the repository plus tests.

## Finding ↔ fact / evidence

Findings store **both** fact links and evidence links.

Reasons:

- Explainability without assuming today's fact graph still exists in the same form
- A rule may cite evidence directly (for example "extract lists §126") as well as the structured fact
- Report snapshots copy these ids and the denormalized labels

```mermaid
flowchart LR
    Rule[RegisteredMortgageRule] --> Finding
    Finding --> Fact
    Finding --> Evidence
    Fact --> Evidence
    Evidence --> Source
```

`rule_id` + `rule_version` answer "which logic." Links answer "which data." Together they replace an opaque AI explanation.

## Claims vs facts

| | Fact | Claim |
| --- | --- | --- |
| Purpose | Structured information the system is willing to treat as asserted under a stated origin | A statement that may be false |
| Phase 1 | Yes | No |
| AI may create | No, except future `ExtractedCandidate` which rules must not treat as official | Yes, later |
| Example | Mortgage registered, rank 1 | "Construction will begin next year" |

Seller input is **not** a claim in Phase 1. It is a `CaseParty`. The match finding compares party to fact.

## AI boundary (design only)

Future Vertex/Python may:

- extract candidate claims from PDFs
- propose structured candidates
- summarize evidence for a UI
- classify documents
- suggest relationships
- draft report prose

It may not:

- write `FactOrigin.OfficialRecord`
- emit findings that skip evidence links
- overwrite hashes, sources, or snapshots
- be invoked inside Domain finding rules

If AI extraction is added, persist `Claim` (or `ExtractionCandidate`) with `origin = AiExtraction`, evidence pointing at the document, and a model/version field. Promotion to fact is a deterministic, reviewable step.

Phase 1 has no AI path at all. The mock parser is code.

## Explainability API shape (not implemented yet)

`GET .../findings` should return, for each finding:

```json
{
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
```

No model-generated narrative is required. UI can template Hebrew/English from `explanation.code`.

## Forgery and user uploads

Channel `UserProvided` plus authority `OfficialRegistry` is a known tension. Phase 1 uses a known mock fixture, so the risk is dormant. Before real uploads:

- keep channel and authority distinct in the UI ("user supplied this registry extract")
- never label a finding as "confirmed by the State" solely because a user said the file is a Tabu
- later: hash checks, parser confidence, optional live registry corroboration

Do not solve this with AI authenticity detection in Phase 1.

## What collectors must emit

A collector/parser returns Domain objects, not XPLAN/Tax/GIS DTOs:

1. `Source` (kind, channel, authority, locator)
2. `Evidence` (bytes/payload, hash, retrievedAt)
3. Zero or more `Fact` drafts with evidence links, or claims later

If the adapter cannot map a field, it stays in `raw_payload`. It does not become an invented fact.

Public collectors (XPLAN, GIS, …) must emit **platform-shared** evidence keyed by the **`SpatialEntity` the record actually describes** (a `Plan`, `Parcel`, later `Building` / project) — not as children of the requesting customer's case, and not flattened onto the unit `Property`. User uploads remain case-private. See [PROPERTY_KNOWLEDGE.md](PROPERTY_KNOWLEDGE.md) and [ADR-007](../adr/ADR-007-spatial-entity-levels.md).
