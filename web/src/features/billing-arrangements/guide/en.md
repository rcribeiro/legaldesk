# Billing arrangements

A **billing arrangement** is the deal with a client about how some of its work is billed: the **fee type**, the currency, the invoice language, **who pays and what share**, and which kinds of items of which matters it bills, from which month. Arrangements are under [Billing › Billing arrangements](/billing-arrangements).

## Each matter's own arrangement

Every new matter gets its own arrangement, named after the matter's number and title (for example "0001 – Consultoria Fictícia"). It bills the matter's **fees, flat-fee services, expenses and success fees** from the opening month, in reais and in Portuguese, with the **Hourly** fee type, and the client itself pays 100% at its main address. Matters that already existed got the same kind of arrangement, with the payors they had.

Most matters keep just their own arrangement. Add others when your firm bills differently, for example:

- **several matters on one monthly invoice**: one arrangement that bills the fees of a client's twelve matters;
- **expenses separately**: an arrangement "Quarterly expenses" that bills the expenses of several matters, on another invoice and at another time.

A new arrangement's values are **copied** from the client when it's created. Changing the client later doesn't change existing arrangements.

## Find an arrangement

In **Billing › Billing arrangements**, search by the arrangement's name or code, filter by **Fee type**, or choose a **Client** to see only that client's arrangements. The **Ready to bill**, **Incomplete**, **Inactive** and **All** tabs show how many arrangements are in each status. An **incomplete** arrangement can't generate a pre-bill yet: open it to see what is missing (see [Ready to bill](#ready-to-bill)). In **Advanced filter**, combine conditions; click a column title to sort; **Export** downloads a CSV file of the list, with the current filters and sort order.

## The arrangement page

An arrangement's page shows, from top to bottom:

- at the top, the arrangement's status and, if anything is missing, what it needs to be [ready to bill](#ready-to-bill); next to it, **Generate pre-bill** ([for this arrangement only](#generate-an-arrangement-s-pre-bill)) and **Deactivate** or **Activate** ([Deactivate an arrangement](#deactivate-an-arrangement));
- **General**: the client, the name, the fee type, the [billing office](#billing-office), the [currency](#currency) and the arrangement's texts;
- **Payors**: who pays and what share, with each one's language and contacts ([Payors](#payors), [Billing contacts](#billing-contacts));
- depending on the fee type, the [flat fee and installments](#flat-fee-and-installments) or the [minimum and caps](#mixed-fees-minimum-fees-and-caps);
- [Discounts](#discounts), [Invoice presentation](#invoice-presentation) and [Stop billing](#stop-billing);
- **Save arrangement** and, below it, the [matters and items covered](#matters-and-items-covered), saved separately ([Two save buttons](#two-save-buttons));
- the [History](#history) of changes.

On a new arrangement, coverage and history appear once you save the arrangement for the first time.

## Billing office

The **billing office** is the office that bills the arrangement. Its draft invoices and invoices are numbered in **that office's series** (see Invoice series) and their due dates skip **that office's holidays**. It is required: an arrangement without a billing office is **incomplete** and generates no pre-bill (billing issue "Arrangement without a billing office").

- **New matter:** the matter's own arrangement takes the matter's office. If the matter was opened without an office, choose the billing office on the arrangement before billing.
- **New arrangement:** choose the office from the list (active offices only). An office deactivated later stays on the arrangement that already has it.
- **Changing the office** applies to the next pre-bills. Each pre-bill keeps the office the arrangement had when it was generated, and its draft invoice and invoice use that office, as in SISJURI: a pre-bill's office doesn't change during review.
- **Arrangements brought over from the previous system:** the office comes from the **office to be billed** ("Escritório a faturar") of the matter whose terms the arrangement took in SISJURI (the lead matter of the group), not from the matter's own office, which may be another. For LegalDesk 12 BackOffice rules, it comes from the rule's office. If the matter had no office to be billed, or that office wasn't brought over, the arrangement has no billing office, with a data issue, until someone chooses it.

### A payor's billing office

A payor can be billed from **an office other than the arrangement's**: open the payor's **Contacts and own values** and choose its **Billing office**. **That payor's** draft invoice and invoice are numbered in that office's series (each office keeps its own numbering, with no gaps) and their due dates skip that office's holidays; the other payors stay with the arrangement's office. In one issue, each draft takes the next number of its payor's office series. Left blank, the arrangement's office applies.

Each pre-bill keeps every payor's office as it was when the pre-bill was generated. Changing a payor's office later applies to the next pre-bills only: when the drafts are canceled to adjust and issued again, each payor stays in the series the pre-bill kept.

For arrangements brought over from SISJURI, the own office of a payor of the lead matter (the payor's office in the matter's multi-payor record) becomes that payor's billing office. If that office wasn't brought over, the payor keeps the arrangement's office, the group's matters get a data issue, and the cutover waits until the office is brought over and the pre-load runs again. The cutover also waits when a child matter of a group had, in SISJURI, a payor of its own billed from another office: here the child matter is billed with the payors of the lead matter's arrangement, and the child matter gets a data issue for the migration team to decide.

## Currency

The arrangement's **currency**, a payor's own currency, the flat fee's and the caps' are chosen from a list: type the code (USD, BRL) or part of the name (dollar) and pick one. The list holds the **firm's active currencies**, by ISO 4217 code, named in the app's language ("USD — US Dollar"). A currency that isn't on the list can't be chosen; whoever manages **Exchange rates and indexes** activates others on its Currencies tab (the link shows at the end of the list for those who can).

An arrangement already in a currency deactivated later still saves with it; it just can't be chosen again. On arrangements brought over from the previous system, the currency comes through the migrated currencies (SISJURI's "R" becomes BRL). An old currency with no ISO code is never swapped for another: the pre-load keeps the firm's default currency only so the arrangement isn't lost, the arrangement gets a data issue with the old code, and go-live waits. Meanwhile the arrangement **isn't billed** (billing issue "Migrated currency with no ISO code to confirm"). To release it, choose the right currency or, if the one shown is right, check **Confirm currency** and save; saving anything else doesn't confirm the currency. The cap currency is confirmed on its own, the same way (**Confirm cap currency**): changing one currency never confirms the other. Setting that currency's ISO code in Exchange rates and indexes and running the pre-load again also clears it.

**Exchange rate date.** When something on a pre-bill is in another currency, the pre-bill always converts at the rate of the day before it is generated and shows the rate used. The **Exchange rate date** is recorded on the arrangement: the **invoice issue date** (the default) or the **pre-bill date**. For now it doesn't change any amount.

## Payors

**Payors** belong to each arrangement: who pays its invoices and what share. Each payor is a person with a CPF or CNPJ (or foreign), appears once and has a **billing address**, which must be one of its own: **the invoice and the NFS-e go to that address**. With no address chosen, the main address applies.

If the payor's person has no address at all, the payor has no **billing address**. The arrangement stays **Ready to bill** and hourly prebills are still generated, but the screen shows "Check before invoicing": add an address to the person and choose it on the payor before the invoice is issued, since the invoice goes to that address.

Shares have up to two decimals and must add up to **exactly 100%**; the system checks when you save. For example, 60% and 40% are accepted; 60% and 30% aren't. Each payor can have the client's **PO number**, printed on its invoices.

When two people are merged, the payors move to the record kept; if both paid the same arrangement, their shares are added up.

## Billing contacts

Each payor has one or more **billing contacts**: who receives its invoice. The payor owes the money; the contact receives the invoice. They are often the same, but not always: a company pays, and its invoices go to Maria at its accounting firm.

- A contact is a person (no CPF needed), reached at the **email**, **phone** and, when needed, **mailing address** chosen for them. Left blank, the person's main email and phone are used.
- **Exactly one contact is the primary one**: the addressee (Attn) of the invoice; the others get a copy.
- **The invoice and the NFS-e go to the payor's billing address.** Choose a mailing address only when the invoice is sent somewhere else.
- A new payor starts with itself as the primary contact, at its main email.
- If a chosen email, phone or address is removed from the person, the screen says so and uses the main one until you choose another.
- When two people are merged, the contacts move to the person kept, with the email chosen.

Open **Contacts and own values** on the payor's row to edit them. For someone not registered yet, use **New contact**: a name and an email are enough, no CPF. If a person with the same name and email already exists, that person is used.

A **payor** is the taker of the NFS-e and needs a CPF or CNPJ. A person without one can be chosen as a payor; the arrangement is saved with a warning to complete that person's record before invoicing.

## A payor's own values

Each payor receives its own invoice for its share. Some values can be different for it: **currency**, **invoice language**, **cover letter language** and **discount (%)**. A payor's own discount replaces the arrangement's percentage discounts on its share: for example, with payors of 60% and 40%, a 10% standard discount and a 20% own discount for the second, fees of R$ 1,000.00 get a R$ 60.00 discount on the first one's share and R$ 80.00 on the second's. Left blank, the arrangement's value applies.

Next to each one, the screen shows the **effective value** and where it comes from: "from the arrangement" or "this payor's". For example, in an arrangement billed in reais, the payor "Fictícia Holding Inc." with currency USD is billed its share in dollars ("USD (this payor's)") and stays in Portuguese ("Portuguese (from the arrangement)"). Clearing its currency goes back to "BRL (from the arrangement)". When any payor has its own values, the payors section says how many.

## Payment terms

**Payment terms** say how each invoice's due date is computed from its invoice date:

1. **Days after the invoice date**, calendar days or **business days** of the office only (no Saturdays, Sundays or the office's holidays).
2. Then the invoice is due:
   - **on the next business day** after the computed date; or
   - **on days of the month** (for example the 15th and the 30th): on the first of these days on or after the computed date; if none is left that month, on the smallest day of the next month. A day the month doesn't have becomes its last day (the 30th in February becomes the 28th or 29th). Tick **use the next business day in the month** so a day that falls on a weekend or holiday moves to the next business day, or to the previous one when the next is already in the following month; or
   - **on weekdays** (for example, Friday): on the first of these days on or after the computed date; with **only in the last week of the month**, on the last of these days in the month; if it is already before the computed date, on the last one of the next month (never before the computed date).

A due date found by a day of the month or a weekday that falls on a Saturday, Sunday or holiday of the billing office moves to the **next business day**, unless the firm turned that option off under Settings › Invoices.

Example: 10 days after the invoice date, then the 15th or the 30th. An invoice dated 01/05 has the reference date 01/15 and is due on 01/15; one dated 01/21 has the reference date 01/31, past the 30th, and is due on 02/15. The editor shows when an invoice issued today would be due, with the holidays of the office of the matter the arrangement bills (the matter it is presented as, otherwise the first one added); for a client's default terms and a new arrangement, with the firm-wide and national holidays.

An arrangement takes the **client's** terms when it is created (on the client's page, **Payment terms**); changing the client's later doesn't change the arrangement. Each **payor** can have its own, under **Own values**: without them, the arrangement's apply. With no terms on the arrangement or the payor, the invoice is due that many calendar days after the invoice date, on the next business day: the **client's days** (on the client's page, **Days until due without terms**) or, without them, the **firm's default due date** (Settings › Invoices). The invoice's currency picks which: in reais, the days in reais; in another currency, the foreign-currency days.

When migrating from SISJURI, an arrangement that bills several matters of a group took the terms of the group's **lead matter** (with none of its own, the client's).

## Flat fee and installments

On an arrangement whose fee type is **flat fee in installments**, fill in the **flat fee terms**: the currency, the **base amount** of each installment, the **frequency** (every how many months), the **reference start and end** and the **first due date**. Without them, the arrangement is incomplete.

**Generate installments** first shows the installments it will create (number, reference period, due date and amount) and creates them only when you confirm. They come from these terms: the first is due on the first due date and the next ones every so many months, as long as the due date is not after the reference end. Each installment has its **reference period**: from the first day of the previous due date's month to the last day of the month before its own due date (the first installment's is always the month before the first due date, whatever the frequency, as in SISJURI). For example, monthly with the first due date on 10/05/2026: the installment due on 12/05/2026 is November 2026's. The reference end limits due dates, not periods: with a December to February reference and the first due date on January 10, you get two installments (December's and January's); to get February's, set the reference end in March. The installments go on the arrangement's matter with the lowest number.

- You can generate again only after deleting the pending installments.
- A **pending** installment can be changed (due date, amount) or deleted.
- With **Installments need approval**, each installment is approved in the installments list.
- While there are pending installments, the arrangement's fee type can't be changed.
- Recurring installments are recorded on the arrangement; they don't renew themselves yet.
- An installment goes on a prebill once its due date is within the **lead time** in Settings › Flat fee (in reais or in a foreign currency). A client can have its own lead time, on the client's page; blank uses the firm's.

### Adjusting the amount

With **Adjustment** by index or by exchange rate, the pre-bill adjusts the fixed amounts on its own: each installment, the minimum fee and a mixed fee's value allowance. Nobody types the adjusted amount, and the arrangement's terms never change.

- **By index**: choose the **adjustment index** (IPCA, IGP-M or one of the firm's, with its monthly values in Exchange rates and indexes), the **base date** and the **adjustment frequency**. The amount changes only in anniversary months: the base date plus the frequency (yearly: 12 months). Each month multiplies by the previous month's index (1 + index ÷ 100), and the result is rounded to the cent once. A negative index lowers the amount. Example: R$ 10,000.00 with a January 2026 base date and an IPCA of 0.40% a month, adjusted yearly: the December 2026 installment is R$ 10,000.00; the January 2027 one is R$ 10,490.70.
- **By exchange rate**: choose the two currencies; the amount is multiplied by the rate at the end of the reference period and divided by the base date's rate (each the rate of the day before). A period that ends after the day the pre-bill is generated isn't adjusted yet.
- **Which month counts?** An installment is adjusted to the last month of its reference period; the minimum fee and the allowance, to the last month of the period billed.
- **A month's index is missing**: the arrangement gets the billing issue **Missing adjustment index value**, naming the index and the months. A month's index comes out the next month; once it is entered (or imported), generate the pre-bill again. LegalDesk never counts a month without a value as 0%.
- **Adjusted more often than every 12 months**: the arrangement warns and can be saved. Brazilian Law 10.192/2001, art. 2, § 1, voids inflation adjustments more frequent than once a year in contracts in Brazil; check the contract.
- The pre-bill shows on each adjusted line the base amount, the factor and the months used, and the installment keeps the amount the pre-bill billed. Canceling the pre-bill gives the installment back without it.
- With no adjustment, an installment's adjusted amount counts when it has one (for example, one brought over from the previous system), otherwise its base amount.

### Installments brought over from SISJURI

SISJURI's installments went to the arrangement that billed the matter's fees in the installment's reference month, with the same amount, due date and period. **Pending** ones are still pending; **billed** ones came over billed, with each payor's invoice number; **written-off** ones came over written off. No installment is billed twice: when in doubt it comes over billed, with a data issue to check. Numbers belong to the arrangement (an arrangement with several matters numbers all their installments by due date). Contingency fee conditions aren't installments and are kept for contingency fees.

## Mixed fees, minimum fees and caps

For a **mixed** fee, besides the flat fee terms, fill in the **excess**: the **excess period** (every how many months the hours are added up, counted from the flat fee's reference start) and the **allowance**, what the flat fee already includes, as an amount or as hours. In each period, the hours above the allowance are the excess.

For a **minimum fee**, the minimum is the flat fee's **base amount** and the period is the flat fee's **frequency**. Under **Calculation**, a new arrangement uses _the greater of the hours and the minimum_. Arrangements brought over from the previous system may use one of the two other calculations it had: _excess plus the discounted minimum_ (the discount applies to the minimum even when the hours exceed it) or _minimum plus the hours beyond those included_. If the previous system didn't say which, the field is blank and the arrangement stays incomplete until someone chooses. When more than three ended periods haven't been billed (a reference start in the past), the arrangement shows how many and bills them only after you use **Bill the periods**; or change the reference start.

For **capped** fee types, fill in the **overall cap** (for the whole arrangement), the **per-invoice cap** (for each pre-bill) or both, in the **cap currency** (blank: the arrangement's currency). The **opening amount used** is what had already been used of the overall cap before this system. The page shows the **overall cap remaining**, what was **used by pre-bills** and the per-invoice cap's **carried-over amount**; these aren't typed in. On an arrangement brought over from SISJURI, the remaining amount shows as unknown until what was used of the cap in SISJURI is migrated.

Without the **View billing amounts** permission, you see the terms without their amounts (flat fee base amount, allowance amount, caps and balances), can't filter or sort the list by them, and export the list without those columns; saving keeps the arrangement's amounts as they were.

## Stop billing

Under **Stop billing**, tick the kind of item whose billing is stopped (fees, flat-fee services, expenses or success fees) and say why. A stopped kind isn't billed: its entries stay unbilled until you untick it, and with fees stopped the arrangement gets no prebill (no hours, installments, minimum or excess). The arrangement's header shows what is stopped and why, and the arrangements list filters by **Stop billing**. In a firm that used SISJURI, a matter's stopped fees and expenses were brought over to its arrangement (stopped expenses also stop flat-fee services, as SISJURI did). A child matter whose billing was stopped on its own in SISJURI is billed with its group, under the group's arrangement, and gets a data issue for you to check.

## Discounts

Each arrangement has its own list of **discounts**, in the order you want them. For each one:

- **Type:** a **percentage** (two decimals; negative is a surcharge) or a **fixed amount** in the arrangement's currency.
- **Matters:** every covered matter (default) or some of them.
- **Base:** fees before discounts (default) or the amount after the discounts above it in the list.
- **Valid:** from which month until which month; blank means always.

The **standard discount** is the first discount in force in the month when it is a percentage on fees for every matter; a discount whose validity has ended doesn't count. The **matter discount**, typed on the matter's fees row under _Matters and items covered_, replaces the standard discount for that matter.

**Why does my prebill show the same discount twice?** When a prebill covers more than one month and the discounts in force change between those months (a discount that starts or ends mid-period, or a matter discount that changes from one month to the next), each month gets the discounts in force in it: September's time gets September's discount, and October's time gets October's. A fixed-fee installment counts in its reference month. So the same discount can appear once per month, each line with its month and its base. Example: a 10% matter discount through September and 5% from October, with R$ 400.00 of time in each month: R$ 40.00 for 09/2026 and R$ 20.00 for 10/2026. A fixed-amount discount is given once per prebill and shared among the months it is in force, in proportion to each month's fees; a payor's own discount is also computed month by month on its share, including months in which the arrangement has no discount. When the discounts are the same in every month, the prebill shows one line per discount, as for a single month.

## Invoice presentation

Under **Invoice presentation**, record whether the arrangement should have **one section per matter** (default) or show the matters **as one matter**, under the number and title of one of its matters or under a typed title, and whether each entry's matter should show. This doesn't change any matter's parent matter.

## Matters and items covered

Each **coverage** row says which kind of item of a matter the arrangement bills, **from which month** and, optionally, **until which month**. The kinds of items are **fees** (time, and what the fee type computes from it, such as a flat fee, a cap or a minimum), **flat-fee services**, **expenses** and **success fees**.

- **One arrangement per matter, kind and month.** Two arrangements can bill the same matter (fees on one, expenses on another), but never the same kind of item in the same month. If a row overlaps another arrangement's, the system refuses it and names that arrangement and the months.
- **Each item goes to the arrangement of its month:** a time entry by the day worked, an expense by its date.
- **Only the same client's matters** can be on an arrangement.
- **Not covered means not billed.** An item whose matter, kind and month no arrangement covers can still be recorded, but never reaches a pre-bill. The matter's Billing card shows "Not covered".

## Two save buttons

**Save arrangement** saves the arrangement details and payors. Coverage is saved separately, with **Save coverage** and the reason for the change, because it changes what each matter bills. While the coverage has unsaved changes, a note under it says so; if you click **Save arrangement** then, LegalDesk asks first, because those changes would be discarded.

## Change the arrangement for a kind of item

On the matter's page, in the **Billing** card, use **Change arrangement…** on a kind of item, choose the new arrangement (of the same client), the month it bills from and the reason. The current arrangement stops billing that kind the month before; items of earlier months stay with it. Both arrangements record the change in their history.

For example, to bill the expenses of matters 0001 and 0002 on a "Quarterly expenses" arrangement from January 2027: an expense of 0001 dated 12/20/2026 stays with the matter's own arrangement; one dated 01/05/2027 goes to "Quarterly expenses"; 0001's time stays on its own arrangement.

## Child matters

A child matter (one with a **parent matter**) is always billed by the parent matter's arrangements: each kind of item of the child stays on the arrangement that bills the same kind on the parent. So LegalDesk refuses to add a child matter to an arrangement that doesn't bill its parent, or to move a kind of item of the child to an arrangement other than the parent's; the message names the right arrangement. On the child matter's **Billing** card, **Change arrangement…** is disabled.

## Ready to bill

An arrangement is **ready to bill** when it covers at least one matter this month, its payors' shares add up to 100%, it has a [billing office](#billing-office) and it has everything its fee type needs. An **incomplete** arrangement can be saved; the page lists what's missing, and it doesn't bill until then. A mixed fee also needs its excess period and allowance; a minimum fee, how the minimum is computed; a capped fee type, the cap amount.

On the list, the **Ready to bill**, **Incomplete** and **Inactive** tabs show how many arrangements are in each.

Move through the list with **Previous** and **Next** at the bottom; the position (for example "11–20 of 70") shows where you are, and **Per page** sets how many rows each page has. There is no jump to a page number: to reach an arrangement, search, filter or sort by the column you know.

## Generate an arrangement's pre-bill

On the arrangement's page, **Generate pre-bill** generates the [pre-bill](/prebills) of this arrangement only, for the period you choose. If the arrangement is already in a running batch, the page says so. An incomplete arrangement doesn't get a pre-bill: it gets a billing issue saying what's missing. An inactive arrangement can't generate one: activate it first.

## No item is left without an arrangement

Your firm must never lose billing because a matter has no arrangement. So:

- **When you record time** on a matter, kind and month that no arrangement covers, the entry is saved as usual, but the page warns that it won't be billed until an arrangement covers it, and a **billing issue** opens at once. The matter's **Billing** card lists those months.
- **Every night**, the system checks every matter and opens a billing issue for each matter, kind of item and month with unbilled items that no arrangement covers. Once an arrangement covers them, or they're billed, the issue resolves by itself.
- These issues are listed under [Billing issues](/billing-issues), with the matter, the month and where to fix them.
- A matter always keeps at least one coverage row: it can be ended, not deleted. If a matter is left without an arrangement because its creation failed, the nightly check creates its own arrangement and opens a billing issue saying so.
- **Ending or removing coverage** (saving coverage or deactivating the arrangement) is refused when it would leave unbilled items without an arrangement; the message names the matters and months. First move those items to another arrangement with **Change arrangement…** on the matter, which does both in one action.

## Deactivate an arrangement

Use **Deactivate**, enter the **last month** the arrangement bills and the reason. Coverage ends that month; items of later months need another arrangement. **Activate** again doesn't reopen coverage that ended.

## Pre-bill reviewers

On the pre-bill, each matter is reviewed by its own flow: the matter reviewer, the responsible attorney and the additional reviewers, only those who may review pre-bills. When nobody on the matter may (nor on its parent, for a child matter), the matter goes to this arrangement's **pre-bill reviewers**, in list order. They **replace** the matter's flow; they are not a final review after it. If nobody here may review, the matter goes to the client's responsible attorney and, last, to the firm's default reviewer (Settings › Pre-bill review).

- Up to 10 active timekeepers whose profile has **Review my matters on prebills** or **Review any prebill**; the search shows only those.
- Change the order with the arrows and click **Save reviewers**. The list is saved apart from the rest of the arrangement, and the change goes to the history.
- Someone who loses the permission or leaves the firm stays on the list with the warning **May not review pre-bills** and is skipped at generation: remove or replace them.
- It applies to the next pre-bills; those already in review keep the flow they were generated with.
- On an inactive arrangement the list is read-only, like its coverage: reactivate the arrangement to change it.

## History

Every change is recorded on the arrangement, with who, when, the reason (when asked) and the values before and after, one change per line in the language of the screen: arrangement details ("Name: … → …"), payors with their percentages, and coverage by matter code, with the matter discount when there is one ("Fees of matter 63/2: not covered → from 11/2026 on"). Changes made before this way of recording show as they were written.

## Who changes arrangements

Anyone whose active role has the **Add and change billing arrangements** permission: Administrador, Administrador de faturamento and Faturista, to begin with. Only those with the **View billing arrangements** permission (built-in roles: Administrador, Sócio revisor, Faturista, Administrador de faturamento and Administrador financeiro) or who may change arrangements or fee types see the arrangements, the **Billing arrangements** menu, each matter's **Billing** card and the export: how the firm bills a client (payors and their shares, fee type, notes) doesn't show to lawyers, law clerks or legal assistants. Whoever adds matters also creates each new matter's own arrangement, without that permission. The payor search shows the full CPF only to those who may export full CPFs; others see it masked.

## Matters brought over from the previous system

Each migrated matter's payors moved to the matter's own arrangement exactly as they were. If the previous system had the same person twice as a payor of a matter, both rows were kept, with a **data issue** on the matter naming both: check the shares and keep only one before saving the arrangement (the system doesn't save a person twice).

## Fee types

Under [Administration › Fee types](/billing-arrangements/fee-types), your firm names the fee types it uses, for example "Hourly", "Monthly flat fee" or "Monthly retainer with excess". Each fee type has:

- a short, unique **code** (for example `HORA`), not case-sensitive;
- a **name** in Portuguese and, optionally, in English and Spanish for people using LegalDesk in those languages (without them, the Portuguese name shows);
- a **billing method**, chosen from the list below.

Every firm starts with one fee type per method (codes `HORA`, `HORA-LG`, `HORA-LF`, `FIXO`, `MISTO`, `MINIMO` and `NCOBRAR`). Rename them, deactivate them or add others as you need. There is no delete: an **inactive** fee type can no longer be chosen for new arrangements, but the arrangements that already use it keep it.

Each new matter's own arrangement starts with the **Hourly** fee type (`HORA`). If you deactivate it, new arrangements use the first active fee type with the Hourly method; with none, the arrangement stays incomplete until someone chooses a fee type.

The **billing method** can't change once saved, because the arrangements with that fee type are billed by it. To use another method, add another fee type.

### Billing methods

The platform defines the billing methods; your firm doesn't add methods, it only names them.

| Method                        | How it bills                                                                                                                     |
| ----------------------------- | -------------------------------------------------------------------------------------------------------------------------------- |
| Hourly                        | The time recorded, at the matter's rate table.                                                                                   |
| Hourly with an overall cap    | The time, up to a total cap for the arrangement. Anything above it shows on the pre-bill as "Amount over the overall cap".       |
| Hourly with a per-invoice cap | The time, up to a cap on each pre-bill. Anything above it is carried over and billed on later pre-bills that fall under the cap. |
| Flat fee in installments      | A fixed amount, in installments, whatever the time.                                                                              |
| Flat fee plus hourly (mixed)  | A fixed amount every period and, at the excess's own frequency, the time above the amount included for that period.              |
| Minimum fee                   | In each period, the greater of the time's value and a minimum amount.                                                            |
| No charge                     | Nothing is billed.                                                                                                               |

For example, with a **minimum fee** of R$ 10,000.00 a month: if January's time is worth R$ 8,000.00, the invoice is R$ 10,000.00 (the time plus a minimum fee adjustment of R$ 2,000.00); if February's is worth R$ 13,500.00, the invoice is R$ 13,500.00.

With a **mixed** fee of R$ 10,000.00 a month and a quarterly excess, if the quarter's time is worth R$ 12,000.00 + R$ 7,000.00 + R$ 14,000.00 = R$ 33,000.00, the excess billed at the end of the quarter is R$ 33,000.00 − R$ 30,000.00 = R$ 3,000.00: a month below the flat fee offsets a month above it.

### Who maintains them

Anyone whose active role has the **Add fee types** permission: Administrador and Administrador de faturamento, to begin with. The same people who see arrangements see the list.

### Sort and filter

Click a column heading to sort (Shift+click adds columns). In **Advanced filter**, combine conditions, for example _Billing method is Minimum fee_ or _Active is No_. The sort and filters stay in the page's address.
