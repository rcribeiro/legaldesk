# Invoices

An **invoice** is the firm's billing document. Each invoice comes from a [pre-bill](/prebills) that was reviewed and released for invoicing: billing issues the invoices and LegalDesk creates **one invoice per payor** of the pre-bill, all at once, and the pre-bill becomes **Billed**. They're under **Billing › Invoices**.

## List of invoices

The tabs split invoices by status, each with its count: **Issued**, **Canceled** and **All**. Above the list, the **tab totals** add up the invoices in the tab and the chosen filters, one total per currency: the net amount and, under it, the gross fees and the discounts. When the filters find more than 50,000 invoices, **All** shows "50,000+", the other tabs show no count, and the screen asks for a filter (for example by issue date) before it shows the totals.

Under **Advanced filter**, filter by number, series kind, billing office, client, billing arrangement, billing attorney, issue date, due date, currency, amounts, status or pre-bill number. Filters show as chips and stay in the page's address. Click **Number**, **Issue date** or **Due date** to sort; the list starts with the newest invoices. **Export** downloads every invoice in the open tab, with the same filters and order.

The payor's name isn't a filter: filter by client. Amounts only show if your profile can see billing amounts; otherwise the amount columns, amount filters and totals are hidden.

## Invoice page

The page shows the invoice as it was issued:

- **Header**: number (with the series prefix), series and billing office, status, client, billing arrangement and a link to the pre-bill.
- **Bill to**: the payor's name, tax ID, address, purchase order, billing contacts and payment terms **as they were at issue**. Changing the record later doesn't change an issued invoice.
- **Amounts**: issue date, due date, gross fees, discounts and net amount, in the pre-bill's currency and, for a payor billed in another currency, also in that currency, with the rate used.
- **Matters**: this payor's amount on each matter and the discounts applied. The entries (hours and installments) are on the pre-bill, at their full amount, before the split among payors.
- **History**: who issued or canceled it, and when.

## Numbers and dates

Each billing office has **one continuous invoice numbering**, under Administration › [Invoice number series](/invoice-series): a pre-bill's invoices get consecutive numbers, and a number is never reused. The issue date is always the day the invoice was issued, and a higher number never has an earlier date than a lower number of the same series.

## Reissue and cancel

An issued invoice is never deleted or edited: it is **canceled**, keeps its number, amounts and reason, and shows in the **Canceled** tab. The invoice page has three actions, each with a confirmation dialog. The buttons are disabled, with the reason beside them, when your profile doesn't allow them, when the pre-bill is not **Invoiced**, or while the pre-bill's entries are still being updated by an earlier action (a few minutes on a large pre-bill).

### Reissue

Use it when only the billing details must change: the address, the PO number, the contacts, the invoice texts or the due date. The invoice is canceled and a new one is issued **for the same amounts**, with the **next number of the same series** and **today's date**. The new invoice carries the payor's current address, PO number and billing contacts on the billing arrangement, and the person's current name and tax ID. The texts you write print on the new invoice instead of the pre-bill's. Before you confirm, the dialog shows the new invoice date, the computed and the current due dates, and the payor's name and tax ID as they were and as they will be, when they changed (when the reissue isn't possible, for example because the payor left the billing arrangement, the dialog says why and the Reissue button is disabled); the new one is what you type or, left blank, it is computed again from the billing arrangement's current payment terms, starting today. The pre-bill stays **Invoiced** and its entries don't change. The page shows **Replaces invoice** on the new one and **Replaced by invoice** on the old one.

Why a new number? Invoice numbering is continuous and never goes back: a number once used, even if canceled, is never issued again.

Reissue doesn't apply when the payor left the billing arrangement or is now another person: another debtor is another invoice. Use **Cancel and release entries** and generate a new pre-bill (Cancel and correct keeps the pre-bill's payors).

### Cancel and correct

Use it when the amounts must change. **Every issued invoice of the pre-bill** is canceled (the dialog names them), and the pre-bill goes back to **Returned for changes** with what to correct and the same entries, which are no longer billed. Once changed, reviewed and invoiced again, each new invoice gets a new number and **replaces** the same payor's canceled invoice. Fixed-fee installments and minimum periods go back on the pre-bill, and what it consumed of a cap is reserved for it again.

### Cancel and release entries

Use it when this pre-bill should not bill at all. **Every issued invoice of the pre-bill** is canceled, the pre-bill too, and its entries go back to unbilled, free for the next pre-bill. Fixed-fee installments go back to pending (with the amount they had before a correction on this pre-bill), minimum periods reopen, and what the pre-bill reserved of a cap, or carried forward as a balance, is given back.

### When a cancel is refused

- **Balance used by other pre-bills**: the pre-bill carried a per-invoice cap's balance forward, and pre-bills already invoiced used it, so giving it back would make the balance negative. Cancel them first; the message names them. A pre-bill still in review that used the balance doesn't stop **Cancel and correct**, which keeps the balance; **Cancel and release entries** is refused while it holds that balance, and the message names it.
- **The invoices changed**: someone reissued an invoice of the pre-bill after you opened the page. Reload and check.
- **Entries still being updated**: wait a few minutes and try again.

## Who can

| Action                                         | Permission                                                                                                                                                 |
| ---------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------- |
| See every invoice                              | View invoices and draft invoices, Issue invoices, Issue draft invoices, Record draft approvals, Cancel draft invoices, Reissue invoices or Cancel invoices |
| Release a pre-bill for invoicing               | Release prebills                                                                                                                                           |
| Issue invoices                                 | Issue invoices                                                                                                                                             |
| Reissue invoices                               | Reissue invoices                                                                                                                                           |
| Cancel and correct, Cancel and release entries | Cancel invoices                                                                                                                                            |
| See amounts and totals                         | View billing amounts                                                                                                                                       |

Without these permissions, you see the invoices for which you are the billing attorney and, while your active profile reviews pre-bills (Review my matters on prebills or Review any prebill), the invoices of the pre-bills you review. You open them from the pre-bill's page; **Billing › Invoices** shows in the menu only with one of the permissions above.
