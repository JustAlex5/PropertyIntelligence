# Phase 5 object storage and failure consistency

Local filesystem adapter only. SeaweedFS, MinIO, and cloud SDKs are not adopted.

## Ports

| Layer | Port | Role |
| --- | --- | --- |
| Application | `IAssetStore` | Asset metadata + hash + XOR custody. No filesystem paths, no vendor types. |
| Infrastructure | `IObjectStorage` | Dumb byte put/get/exists/delete by opaque key. |
| Infrastructure | `LocalFileObjectStorage` | Phase 5 adapter. Root from `ObjectStorage:LocalRoot`. |

`StorageKey` is server-generated (`{custody}/{ownerId:N}/{assetId:N}`). `OriginalFileName` is display metadata only and is never used as a path.

## Failure atomicity

Never insert a database row that points at missing bytes. Prefer orphan-object cleanup over a distributed transaction.

### Write path

1. Stream bytes to object storage under a new key (temp file, then atomic move).
2. Hash while streaming; verify stored byte size.
3. Insert `assets` row.
4. If step 3 fails: delete the object; do not leave an `assets` row.
5. Dependents (`organization_branding.LogoAssetId`, `report_pdfs`) are written only after the `assets` row exists.
6. If a dependent write fails after the asset insert: delete the `assets` row and the object. Existing branding / older PDFs stay unchanged.

### Logo change

A new `Asset` is always created. Current branding is updated to the new `LogoAssetId` only after the new asset exists. Historical `organization_branding_revisions` keep the previous `LogoAssetId`. If the branding update fails, the new asset is deleted; the previous logo remains current.

### PDF generate

Render to a memory stream first (no `report_pdfs` row yet). Then object write → `assets` insert → `report_pdfs` insert. Unique identity:

- Org-owned: `(ReportId, BrandingRevisionId, RendererVersion)` where `BrandingRevisionId` is not null.
- Account-owned / system cover: `(ReportId, RendererVersion)` where `BrandingRevisionId` is null (filtered unique index). No fake branding revision.

If the unique insert races, delete the newly written asset/object and return the existing `ReportPdf`.

### Read path

GET never writes objects or rows. Missing PDF → 404.

### Orphans

An object without an `assets` row is safe (no client can address it). An `assets` row without bytes is forbidden and is the case the cleanup above prevents.
