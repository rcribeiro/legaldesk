# Third-party notices

Material from third parties that LegalDesk ships, other than software dependencies (whose licences their package metadata
states). Each entry gives the source, the version and the notice exactly as published.

## UTBMS code sets (E-billing Codes, ADR-0037 §1)

Shipped as reference data in `src/Modules/TimeExpense/Data/Utbms/` and copied into a Tenant's Code Sets when activated; the
notice is shown with every activated set. Read from the spreadsheets published by the LEDES Oversight Committee on 2026-11-30.
Redistribution confirmed by the product owner on 2026-11-30 (`docs/specs/ebilling.md`).

| File | Source | Version | Notice (verbatim) |
| --- | --- | --- | --- |
| `aba-litigation-1997.csv` | LEDES Oversight Committee, https://utbms.com/aba-litigation-codes/ (ABA-UTBMS-Litigation-Codes-1997.xlsx) | ABA UTBMS Litigation Task Codes, 1997 | This is the intellectual property of the American Bar Association. Reproduced by the LOC with the permission of the ABA. |
| `aba-counseling-1997.csv` | LEDES Oversight Committee, https://utbms.com/aba-counseling-codes/ (ABA-UTBMS-Counseling-Codes-1997.xlsx) | ABA UTBMS Counseling Task Codes, 1997 | This is the intellectual property of the American Bar Association. Reproduced by LEDES Oversight Committee with the permission of the ABA. |
| `aba-activity-1997.csv` | LEDES Oversight Committee, https://utbms.com/aba-activity-codes/ (ABA-UTBMS-Activity-Codes-1997.xlsx) | ABA UTBMS Activity Codes, 1997 | This is the intellectual property of the American Bar Association. Reproduced by LEDES Oversight Committee with the permission of the ABA. |

The utbms.com pages also carry: "Copyright © LEDES Oversight Committee, 1998-2025, All Rights Reserved".
