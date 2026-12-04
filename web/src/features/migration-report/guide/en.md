# Migration report

When the firm moves from the legacy system to LegalDesk, the migration team first runs a **readiness scan** (which checks everything without saving anything) and then the **pre-load** (which brings over the history and can be repeated until the cutover). Every run is recorded and shows up on this screen, under **Administration › Migration report**. Only the firm's administrators can see it.

## What the report shows

- **Status:** whether the run finished and whether any record was left behind. Records left behind **block the cutover**.
- **Record reconciliation:** for people, clients and matters, how many records were read from the legacy system and how many were created, updated, merged (records the firm already merged into another) or not migrated. The sum must always balance; the **Balances** column shows it. Below are the totals in the new system (open, closed, confidential…).
- **Legacy system tables:** every row of the tables LegalDesk takes over is kept in the **legacy archive**, with all its columns. Click **Show tables** to see, per table, the rows read and kept and which columns the new system already uses.
- **Records left behind:** the reason and the IDs in the legacy system, so they can be fixed there before the next run. The screen shows the first 20 for each reason; **Download the full list** gets them all as a spreadsheet.
- **Data issues:** for each type, how many came up in the run and how many are still open now. **View issues** opens the list already filtered. The firm decides whether to fix them before or after the cutover.
- **Intentional divergences:** the approved differences between the legacy system and LegalDesk that affected your data, with an explanation and where it was decided.
- **Runs:** the history of every run. Click **View** to open an earlier one.

## Time value check

During the pre-load, LegalDesk computes the value of every time entry brought from the previous system, from the rate tables, matter rates and exceptions that came with it, and compares it with the value SISJURI stored. The **Time values** section (for users who may see billing amounts) shows how many entries got the same value and each difference:

- **explained** (warnings): rounding only; a zero value in the previous system, which left time without a value when it found no rate; a timekeeper's own rate under another classification than their record; an entry already billed, which keeps the previous system's value;
- **to check** (in [Data issues](/data-issues)): time without a rate on the table, another currency, an entry without a value in the previous system or any other different value, for example an entry the previous system didn't revalue after a table change.

The totals per currency of entries not yet billed show how much each system would bill after cutover, and the list to check can be exported. Resolve the entries to check before accepting.

## Pre-bill check

During the pre-load, LegalDesk also redoes the arithmetic of SISJURI's prebills: every one **open** today and every one **invoiced in the last 12 months**. It uses the prebill's own entries and terms (the matter's standard discount, the payors' percentages and any discount spread at billing) and compares per matter, per payor and in total. The **Prebills** section shows (amounts only for those who can see billing amounts):

- **same amounts**: the arithmetic matches to the cent;
- **explained** (warnings): a cent between payors (SISJURI rounded each payor's share on its own; here the shares always add up to the total and the leftover cent goes to the largest share); a cent of a discount spread over matters, which SISJURI didn't give back; fees typed at billing, when the amount computed here is what SISJURI had computed before it was typed over; a standard discount that changed after the prebill; and differences that come only from entries whose value the time value check already explained;
- **to check**: an entry on the prebill that wasn't brought over, a LegalDesk 12 review that hadn't reached SISJURI yet, a matter total that differs from the sum of its entries, time values still to check, or any other difference;
- **not checked**: pre-bills this version doesn't recompute yet, counted only: mixed fees, flat fees not yet invoiced, flat-fee services, a cap on a flat fee, entries in another currency (conversion), a flat fee on a matter that wasn't brought over, or pre-bills with no fees.

An invoiced flat-fee pre-bill is checked on the installments it billed; the time linked to it was billed at zero, with the installment.

On an open prebill, SISJURI hadn't split the amounts between payors yet: the previous-system column shows the split by its rule, marked **predicted**. Under **Migrated setup**, the section counts the prebills whose matter has a different discount on the migrated billing arrangement than in SISJURI, and those whose matters ended up on different arrangements: check those arrangements before billing. Each prebill to check opens its matters, payors and differing entries, and the list can be exported.

## Billing rules, prebills and draft invoices of the previous system

- **Billing rules:** each billing rule of the previous system becomes a billing arrangement, with its payors and matters. Only active rules take matters. A matter that was in two active rules goes, for each kind of item, to the newer one, with the data issue **Matter in two billing rules**; a matter in no rule gets its own arrangement, with the data issue **Matter in no billing rule**. Neither blocks the cutover.
- **Open prebills aren't brought over.** The entries of a prebill that is still open (pending, reviewed, under analysis…) come in **unbilled**, free to be billed in LegalDesk, with the data issue **Was on an open prebill in the previous system**. The reviewed time comes on each entry; the old prebill's notes stay in the previous system's archive. An unbilled entry on a prebill **already billed** comes in locked, so it's never billed twice, with the data issue **On a prebill already billed in the previous system**. The readiness scan counts open prebills by status, so the firm can plan its last billing cycle in the previous system.
- **Draft invoices sent to a client and not yet billed block the cutover.** The client already has their number and amount: bill or cancel them in the previous system before the last run.

## Accepting the report

At the cutover, the firm reviews and accepts the report of the latest pre-load (or the delta):

1. Review the sections above. Use **Print** to save a PDF, if you want to keep it or sign it by hand.
2. Under **Report acceptance**, type your full name and, optionally, your title and a note.
3. Check **I reviewed this report and accept it on behalf of the firm** and click **Accept report**.

The acceptance is recorded with your user, the date and time, and **can't be changed**. A readiness scan isn't accepted, and neither is a report with records left behind — the screen says why when the button is disabled.
