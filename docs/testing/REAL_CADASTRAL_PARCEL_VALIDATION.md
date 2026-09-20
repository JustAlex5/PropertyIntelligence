# Real cadastral parcel validation

Slice: **known Gush / Parcel → Survey of Israel `Parcels_ITM` → real EPSG:2039 geometry → `SpatialEntity(Parcel)`**.

This is **not** Phase 6. It does **not** automate Address → Parcel. It does **not** acquire Tabu. It does **not** claim that an intake address was officially verified.

## Source queried

| | |
| --- | --- |
| Publisher | Survey of Israel / GovMap open GeoServer |
| Endpoint | `https://open.govmap.gov.il/geoserver/opendata/wfs` |
| Type name | `opendata:Parcels_ITM` |
| Protocol | WFS 1.1.0 `GetFeature` |
| Output | GeoJSON |
| CRS | `EPSG:2039` (`srsName=EPSG:2039`) |
| Filter | server-side `CQL_FILTER` on `GUSH_NUM`, `GUSH_SUFFI`, `PARCEL` |
| Cap | `maxFeatures=5` (enough to detect Ambiguous; never a national dump) |

Example request for the golden identity (URL-encoded in production):

```
https://open.govmap.gov.il/geoserver/opendata/wfs
  ?service=WFS
  &version=1.1.0
  &request=GetFeature
  &typeName=opendata:Parcels_ITM
  &outputFormat=application/json
  &srsName=EPSG:2039
  &maxFeatures=5
  &CQL_FILTER=GUSH_NUM=38103 AND GUSH_SUFFI=0 AND PARCEL=20
```

Implementation: `LiveSoiWfsCadastralParcelProvider`.

Not used: unpublished `govmap.gov.il/api/*`, HTML scraping, browser automation, Tel Aviv GIS, third-party cadastral aggregators.

## Request semantics

`POST /api/v1/property-cases/{id}/cadastral-validation`

```json
{ "gush": "38103", "gushSuffix": "0", "parcel": "20" }
```

Address Unique returns a cadastral **candidate**. `ResolvePropertyCase` then calls `ICadastralParcelProvider` for that Gush/Parcel. `SpatialEntity(Parcel)` is created only if validation is `Validated`. Fixture address + unavailable cadastre leaves the case unbound. Fixture address + fixture cadastre binds `6962/123` because the fixture provider independently validates that synthetic identity — not because the address string is authoritative.

The provider returns exactly one of:

| Status | SpatialEntity |
| --- | --- |
| `Validated` | `Kind=Parcel`, natural key `{gush}/{parcel}` |
| `NotFound` | none |
| `Ambiguous` | none (no first-record fallback) |
| `InvalidGeometry` | none |
| `SourceUnavailable` | none |

Existing case rows are not mutated on failure.

## Known-good case

Address (manually mapped **outside** this slice with the official MAPI Parcel/Address human-facing tool):

**רחבת רד"ק 16, באר שבע**

Manually observed cadastral identity:

| Field | Value |
| --- | --- |
| Gush | 38103 |
| Gush suffix | 0 |
| Parcel | 20 |
| Status shown by MAPI | מוסדר |
| Registered area shown by MAPI | 927 m² (**informational only**) |

This implementation independently validates **38103 / 0 / 20** against SOI `Parcels_ITM`. It does **not** validate that the address belongs to that parcel.

Sub-parcel remains unknown. Apartment 8 is not SubParcel 8.

Recorded live FeatureCollection (2026-09-19): `testdata/cadastre/soi-wfs-38103-0-20.json`.

## Response identity (golden record)

| Property | Value |
| --- | --- |
| `GUSH_NUM` | 38103 |
| `GUSH_SUFFI` | 0 |
| `PARCEL` | 20 |
| `PARCEL_ID` | 689116 |
| `ID` | 38103--20 |
| `STATUS_TEX` | מוסדר |
| `LOCALITY_I` | 9000 |
| `LOCALITY_N` | באר שבע |
| `LEGAL_AREA` | 927 (GIS registered-area field; **not** a legal area determination) |
| `SHAPE_AREA` | ~927.68 m² (GIS-computed; diagnostic only) |
| `SYS_DATE` | 2023-08-29 14:12:17 |
| Geometry | MultiPolygon |
| CRS | EPSG:2039 |
| Validity | non-empty, `IsValid`, area > 0 |

GIS-computed area and `LEGAL_AREA` may differ. Tests do not fail solely on that difference. Reports must not present 927 m² as legally authoritative.

SOI `NOTE` is persisted: registered GIS area is not a legal cadastral exhibit. Disclaimer code: `NotLegalCadastralReconstruction`.

## SpatialEntity

After `Validated`:

- `SpatialEntity.Kind = Parcel`
- `NaturalKey = 38103/20` (existing `SpatialEntity.ParcelKey`; suffix 0 is not added to the key)
- Geometry = official SOI polygon, SRID 2039
- Case `ResolvedParcelSpatialEntityId` is bound
- Evidence source kind `SurveyOfIsrael` (live) or `Other` (explicit fixture)
- Payload flag `addressAssociation = NotValidatedInThisSlice`
- `isFixture` recorded

A failed validation never creates this entity.

Gated live test: `LiveSoiCadastralParcelValidationTests` (`RUN_LIVE_SOI=1`). Artifact: [testdata/live-validation/radak-16-cadastral-result.json](../../testdata/live-validation/radak-16-cadastral-result.json).

Recorded 2026-09-19 live bind (ephemeral Testcontainers DB; IDs are from that run, not a durable production id):

| | |
| --- | --- |
| Case | `f74626ca-42ac-4079-983d-94f758db27e4` |
| `SpatialEntity` | `a53b6584-3b0f-434c-9d74-165f4b7e8ed5` |
| Kind / key | Parcel / `38103/20` |
| Geometry | MultiPolygon, EPSG:2039, valid |
| `PARCEL_ID` | 689116 |
| `SYS_DATE` | 2023-08-29 14:12:17 |
| `LEGAL_AREA` | 927 m² informational |
| Shape area diagnostic | ~927.68 m² |

## Collectors against the real polygon

Once 38103/20 is bound, existing collectors consume **stored** parcel geometry. They no longer call `FixtureParcelGeometryProvider`.

| Collector | Be'er Sheva 38103/20 |
| --- | --- |
| XPLAN (`LiveXplan`) | **MatchFound**. Live 2026-09-19: 9 intersecting plans, `ExternalQuery`, observation `df9cef78-ee7e-4ce6-88aa-caa8d74134cc`. |
| MOCH declared complexes | **NotCollected**. No live MOCH adapter (`LiveMoch` remains legally gated). Fixture MOCH was not used. |
| Municipal permits | **NotCollected**. No supported Be'er Sheva permit collector. Tel Aviv IView2 was not used. |

## Fixture isolation

| Setting | Development (no live GIS) | Production or live GIS (`PersistLiveGovernmentPayloads`, `LiveXplan`, `LiveTelAvivIView2`) |
| --- | --- | --- |
| `CadastreSource=Fixture` | Allowed (tests / explicit demo) | Startup throw |
| `AddressResolutionSource=Fixture` | Allowed (tests / explicit demo) | Startup throw |
| unset / blank | `Unavailable` (fail closed; **not** Fixture) | `Unavailable` |
| `CadastreSource=LiveSoiWfs` without persist | `Unavailable` (does not fall back to Fixture) | same |
| `CadastreSource=LiveSoiWfs` with persist | Live WFS provider | Live WFS provider |

Default `appsettings.json`: both sources `Unavailable`.

Integration tests opt in via `TestAuth.Configure` (`CadastreSource=Fixture`, `AddressResolutionSource=Fixture`).

`IParcelGeometryProvider` is registered only in explicit fixture cadastre mode. Collectors read geometry from the validated `SpatialEntity`.

If live cadastral resolution is unavailable, the API returns `SourceUnavailable` or `CadastralParcelNotValidated`. It does not substitute 6962/123.

## Limitations

- Address → Gush/Parcel is not implemented. The Radak 16 association is manual/external.
- Cadastral GIS is not a legal cadastral exhibit.
- `LEGAL_AREA` / 927 m² is informational.
- Sub-parcel is not inferred.
- WFS is a keyed live query, not a local national cadastre replica.
- Be'er Sheva municipal permits are unsupported.
- Live MOCH is unsupported.
- data.gov.il / SOI terms of use still apply to persisted WFS payloads (`PersistLiveGovernmentPayloads` is required for the live provider).

## How to run

```bash
dotnet test tests/PropertyIntelligence.UnitTests
dotnet test tests/PropertyIntelligence.IntegrationTests
RUN_LIVE_SOI=1 dotnet test tests/PropertyIntelligence.IntegrationTests --filter Category=LiveExternal
```
