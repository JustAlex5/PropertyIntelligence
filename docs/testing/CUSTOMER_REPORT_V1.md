# Customer Report V1 — semantics and presentation

**Date:** 2026-09-20  
**Not Phase 6.** No new collectors, no Tabu parser changes, no transaction history, Discovery Report, Address → Parcel, MOCH, Be'er Sheva permits, OSINT, or Vertex.

This slice changes **report mapping and PDF presentation** of existing Facts/Findings.

Golden property (privacy-safe identifiers only):

- Address: רחבת רד"ק 16, באר שבע
- SOI parcel: **38103 / 0 / 20**
- Tabu unit: **38103 / 20 / 8**

Private generated PDF (gitignored, not committed):

`data/reports/beer-sheva-radak-16-customer-report-v1.pdf`

---

## Schema

| Axis | Previous | V1 |
| --- | --- | --- |
| Report snapshot | 1.0 / 1.1 / 1.2 | **1.3** for new reports |
| Finding rule set | 1.2 | **1.3** (`SellerMatchRule` 1.1: placeholder/missing seller is not a mismatch) |

Old 1.0–1.2 snapshots are not mutated and still render with the previous PDF layout.

---

## Customer structure

1. Cover — title, address, גוש/חלקה/תת-חלקה, datetime. No internal IDs.
2. תקציר הבדיקה
3. הנכס והיחידה הרשומה
4. רישום ובעלות
5. שעבודים ורישומים בנסח (always with coverage wording)
6. מה נבדק ומה לא נבדק
7. תכנון (if collected) — grouped, with spatial-intersection disclaimer
8. פריטים לבדיקה נוספת
9. מקורות ומתודולוגיה
10. הבהרה

`sourcesAndEvidence` remains in the snapshot for audit. It is not the primary customer PDF flow.

---

## Invariants kept

- ApartmentNumber is not inferred from SubParcel.
- OwnershipShare ≠ CommonPropertyShare.
- NotParsed / Unsupported / NotCollected are not absence.
- ST_Intersects is not statutory applicability.
- No buy/don’t-buy, score, valuation, or prediction language.
