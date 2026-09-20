# PDF renderer licensing decision (Phase 5)

**Date researched:** 2026-09-19  
**Official sources (current at research time):**

- [Community License](https://www.questpdf.com/license/community.html) — Community License **v3.0**, effective **6 July 2026**
- [License Selection Guide](https://www.questpdf.com/license/)
- [Pricing / eligibility summary](https://www.questpdf.com/pricing.html)

This document records documented license terms. It is **not** legal advice and is **not** a determination that any particular operating entity is eligible.

## License model

QuestPDF is distributed under a **source-available commercial license**, not an OSI-approved open-source license. The MIT License does **not** govern Community use.

Two paths exist:

| Path | Documented terms |
| --- | --- |
| **Community License v3.0** | Royalty-free for qualifying users. Commercial use is allowed **if** the user is eligible. |
| **Professional / Enterprise** | Paid license when Community eligibility does not apply, or when the operator chooses a paid plan. |

The Community License Agreement together with the License Selection Guide control. FAQ text does not override them.

## Community eligibility (documented)

Community use is allowed only if the user falls in a License Selection Guide category. In summary:

1. Individual use, including commercial projects, below the revenue threshold.
2. Learning and evaluation.
3. Qualifying charitable organisations.
4. Qualifying academic institutions (public or private non-profit).
5. Eligible open-source projects.
6. Qualifying small businesses below the revenue threshold.
7. Transitive-dependency users whose own code does not directly call QuestPDF APIs.

**Revenue threshold:** annual **gross revenue under USD 1,000,000**, calculated on a **consolidated** basis (License Selection Guide).

**Not eligible regardless of revenue:**

- Public-sector / government entities (except qualifying public academic institutions).
- Publicly traded companies.

## If eligibility is lost

The Community License documents a **90-day** transition period to either purchase the appropriate paid license or stop using the Software. Continued use after that period without the correct license is a breach.

## Restrictions relevant to this product

Documented restrictions include: no competing general-purpose PDF generation library/SDK/hosted service; no sublicense of QuestPDF itself; no training-data use of QuestPDF source except ordinary developer tooling. Ordinary applications that include PDF generation as one feature among others are **not** prohibited.

Liability under Community is limited (documented cap USD 100; “AS IS”; no indemnity). Governing law: Poland.

## Can this project/company use Community?

**Facts known in this repository:**

- Property Intelligence is a private, early-stage product under active development (Phase 5).
- The repository is not a public-sector system and is not a publicly traded company.
- This slice uses QuestPDF only as an in-process presentation renderer for professional report PDFs (a `Derivative Application` feature, not a competing PDF SDK).
- Annual gross revenue, legal entity type, and any parent/affiliate consolidation are **not recorded in this repository**.

**Documented conclusion (not a legal opinion):**

- Community License v3.0 **can** be used by an individual or small business that currently meets the USD 1,000,000 consolidated revenue cap and is not public-sector or publicly traded.
- Community **cannot** be used if the operating entity is public-sector, publicly traded, or at/above the revenue cap.
- This implementation proceeds under **Community License v3.0** on the **operator-owned assumption** that the current operating entity qualifies (early-stage / under the cap; not excluded by entity type). Learning and evaluation during development is also a documented Community category.
- Before any production deployment, the operator must confirm current eligibility (or purchase Professional/Enterprise). If eligibility is uncertain or lost, stop using QuestPDF or buy a paid license within the documented transition period.

## Decision for Phase 5

| Question | Result |
| --- | --- |
| Is QuestPDF acceptable for this approved slice? | **Yes, under Community License v3.0**, subject to the operator eligibility assumption above. |
| Package | `QuestPDF` **2026.9.0** (current on nuget.org as of 2026-09-19) |
| Silent Playwright fallback? | **No.** Not used. |
| iText? | **No.** AGPL / paid commercial — not adopted. |

Renderer identity stored on each `ReportPdf`:

- `RendererId` = `QuestPdfReportRenderer`
- `RendererVersion` = `2026.9.0-pi.1`

System fonts are **not** used (QuestPDF 2026.9 disables them by default). Noto Sans + Noto Sans Hebrew are embedded.

## Operator action required

Confirm Community eligibility (entity type + consolidated revenue) before production use. If the entity does not qualify, obtain a QuestPDF paid license before shipping PDFs. Do not treat this file as counsel sign-off.
