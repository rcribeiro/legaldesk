# Billing integrity

In **Administration › Billing integrity**, the administrator follows a cross-check the platform runs on its own every night, after 2:00 a.m. Brasília time. It compares billing figures with each other: pre-bill totals, invoice and draft invoice series numbering, the amounts of issued invoices and draft invoices, and billed time entries. When something doesn't match, the discrepancy shows on this page.

## Nothing to do in billing

These are the platform's own checks. **No user caused these discrepancies** and **nothing on this page changes billing data**: there are no buttons, and the billing team's work goes on as usual. If an **open** discrepancy appears, contact support and give them the check's **code** (for example `invoice-number-gap`) and the document shown on the row.

## Open, to confirm and resolved

- **To confirm:** the discrepancy was found once. A document may have been saving at the exact moment of the check, so the platform waits for the next night. If it doesn't show up again, it moves to **Resolved**.
- **Open:** the discrepancy was found on two nights in a row. This is the tab to raise with support.
- **Resolved:** the check no longer finds the discrepancy; the row shows when.

Above the tabs, the **last check** says when it ran, how many items it checked, and how many discrepancies it found and resolved. A pre-bill whose time entries were still being updated is checked the next night; if the same update still hasn't finished by then, that becomes a discrepancy. If the check finds too many discrepancies of one kind (over a thousand), it keeps the first ones and shows how many it didn't keep: contact support. Before the first night, the page says the check hasn't run yet.

## What each check looks at

| Check                                     | Code                         | What it means                                                                                                              |
| ----------------------------------------- | ---------------------------- | -------------------------------------------------------------------------------------------------------------------------- |
| Pre-bill totals vs. matters               | `prebill-totals-sections`    | The pre-bill's totals don't match the sum of its matters.                                                                  |
| Pre-bill totals vs. payors                | `prebill-totals-payors`      | The payors' amounts don't add up to the pre-bill's totals.                                                                 |
| Skipped numbers in a series               | `invoice-number-gap`         | Numbers are missing in an invoice or draft invoice series, with no reserved range or administrator change to explain them. |
| Series' last issued number                | `invoice-highest-issued`     | A document is numbered above the series' last issued number, or the next number isn't above it.                            |
| Duplicate invoice                         | `invoice-live-duplicate`     | Two issued invoices for the same pre-bill and payor.                                                                       |
| Amounts at issue                          | `issuance-amounts`           | An invoice's or draft invoice's amounts differ from those recorded when it was issued.                                     |
| Invoice vs. draft invoice                 | `draft-invoice-mismatch`     | An invoice issued from approved draft invoices doesn't match its draft.                                                    |
| Time entries not marked billed            | `entries-not-billed`         | Time entries of an invoiced pre-bill are neither marked Billed by one of its invoices nor written down.                    |
| Time entries billed by a canceled invoice | `entries-billed-by-canceled` | Time entries are still marked Billed by a canceled invoice that wasn't reissued.                                           |
| Time entries still being updated          | `entries-still-marking`      | Marking the time entries of an invoiced pre-bill hasn't finished since the previous check.                                 |

## Reading a discrepancy

Each row shows the check, the document (pre-bill, invoice, draft invoice or series, with its number; the pre-bill, invoice and series open with one click), when it was first and last seen, and how many times. **Show details** lists the compared amounts side by side, with the differing line highlighted, or the numbers missing from the series, or the time entries involved. Support will ask for these details.
