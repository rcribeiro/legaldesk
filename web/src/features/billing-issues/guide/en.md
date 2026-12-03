# Billing issues

A **billing issue** is something that keeps the firm from billing work correctly. LegalDesk doesn't bill it wrong and doesn't silently leave the work behind: it records the issue, states the cause and shows where to fix it. It's under **Billing › Billing issues**.

## What shows up today

- **Entries with no billing arrangement**: a matter has unbilled entries of one kind (fees, flat-fee services, expenses or success fees) in a month that no [billing arrangement](/billing-arrangements) covers. They won't go on any pre-bill until an arrangement covers them. The issue is raised as soon as the entry is saved, and also by the nightly check.
- **Child matter off the parent's arrangement**: a child matter is billed by its parent matter's arrangements, but one of its kinds of item couldn't be moved to the parent's arrangement in the nightly check (for example, because the month is already on a pre-bill). Change the arrangement on the Billing card: the issue resolves at the next check.
- **Arrangement created automatically**: a matter was left with no arrangement at all (for example, because creating it failed part-way) and LegalDesk created its own one. Open the arrangement, check its payors and terms and save it: the issue resolves.

Prebill generation also records here whatever stops an arrangement's prebill. That **arrangement gets no prebill at all**, and the others in the batch carry on as usual. It gathers every cause it finds at once, so you fix them in one pass:

- **No rate on the table**, **no timekeeper period** or **matter with no rate table**: some entry has no hourly rate. The issue says how many entries and timekeepers.
- **Different currencies**: a matter's time is on rate tables in different currencies; use one table per matter.
- **Missing exchange rate**: the pre-bill must convert an amount (hours on a table in another currency, an installment, a minimum fee, a cap or a payor in another currency) and the pair has no rate on the day before it was generated nor on the business days before that. The issue names the pair and the day; enter the rate in Exchange rates and indexes and generate again.
- **Discounts above the amount**: the arrangement's discounts would exceed the fees.
- **Arrangement not ready**, **flat fee incomplete** or **installment not approved**: something is missing on the arrangement, or it requires installments to be approved and one due in the period isn't yet.
- **Time waiting for matter review**: the firm turned on **Hold prebills until matter review** (in Settings) and some entry of the period isn't reviewed yet.
- **Time entry values still updating**: a rate change was still being applied; generate again in a few minutes.
- **Missing adjustment index value**: the arrangement adjusts its flat fee by an index and a month the adjustment needs has no value. The issue names the index and the months; enter or import the value in Exchange rates and indexes and generate again. A month without a value never counts as 0%.
- **Billing method not available yet**: an issue from earlier versions, when flat fee adjustments weren't computed yet. Every billing method is handled now, and these issues were resolved automatically.
- **Many minimum fee periods at once**: more than three periods ended without being billed (the flat fee's reference start is in the past). On the arrangement, use **Bill the periods** or change the reference start.
- **Fee cap used up**: the arrangement's whole overall cap has been billed or is held by open prebills, and the firm doesn't generate prebills at a used-up cap (**Settings › Fee caps**). The time stays unbilled. Raise the cap on the arrangement, cancel a prebill that holds part of it (the amount goes back to the cap), or turn on billing at a used-up cap: the prebill comes out at zero and bills the time.
- **Fee cap usage from the previous system to check**: the overall cap came from the previous system, but how much was already billed there hasn't been brought over; until the next load, the arrangement isn't billed, so it never bills above the cap.
- **Fee cap amounts don't add up**: the nightly check adds up each arrangement's fee cap movements; when the total doesn't match the amount used or the carried-over amount the arrangement shows, it opens this issue. Nothing is corrected on its own: tell support. Once the amounts add up again, it resolves.
- **Migrated currency with no ISO code to confirm**: the arrangement's currency, or that of a rate table its matters use, came from the previous system with no ISO code, and the pre-load kept the firm's default currency only so the record wasn't lost. The arrangement isn't billed until someone confirms it: on the arrangement, choose the currency or check **Confirm currency** and save; on the table, use **Confirm currency**. Saving anything else on the arrangement doesn't confirm the currency.

Once the cause is fixed, the next prebill generation for that arrangement generates it and the issue resolves by itself.

## Where to fix

Every issue says **where to fix** it. Use **Actions › Fix** to go straight to that screen:

- Entries with no arrangement: the matter's **Billing** card, with **Change arrangement…**. As soon as an arrangement covers the month, the issue resolves on its own. It also resolves when the entries leave that month or are billed.
- Child matter off the parent's arrangement: the matter's Billing card.
- Arrangement created automatically: the billing arrangement itself.

The matter's **Billing** card also lists the months with no arrangement, with a link to the matter's issues.

## Check again

**Actions › Check again** checks the issue's matter right away, without waiting for the nightly check. The screen tells you whether the issue was resolved or is still open. Because it can reopen or resolve issues, it belongs to whoever can dismiss them.

## Dismiss and reopen

If the work isn't to be billed now (for example, "The client asked not to be billed this month"), use **Actions › Dismiss** and give the reason. The issue leaves the **Open** tab and moves to **Dismissed**, with who dismissed it, when and why.

- A dismissal covers the entries that existed when you dismissed it. If any entry of that matter, kind and month is **added or changed** afterwards, the issue **reopens** on its own, even if there are fewer entries now, so no new work is lost.
- If an arrangement comes to cover the month (or the entries are billed), the dismissed issue becomes **Resolved**, and the history keeps the dismissal and its reason.
- **Actions › Reopen** puts a dismissed issue back under **Open**.
- **Actions › History** shows everything that happened to the issue: when it was raised, who dismissed it and why, when it was reopened or resolved.

## Who sees and who dismisses

- Seeing the list: profiles with the **See billing issues** permission (out of the box, Faturista, Sócio revisor and Administrador de faturamento; the Administrator always).
- Dismissing, reopening and checking again: profiles with **Dismiss and reopen billing issues** (out of the box, the Faturista; the Administrator always).

The firm's Administrator can change this under **Administration › Profiles**.

## On Home

The **Billing issues** widget shows how many issues are open, by type. Click a type to open the list filtered by it.

## Filter and export

- **Tabs**: Open, Resolved, Dismissed and All, each with its count.
- **By type**: click a type to see only that one; click it again to clear the filter.
- **Client**: pick a client in the field next to the filters.
- **Advanced filter**: matter, item kind, month, date raised, raised by and number of entries. Each condition becomes a chip; click its × to remove it.
- The list shows the newest first. Use **Older** and **Newer** to move between pages.
- **Export** creates a CSV file (opens in Excel) with the issues of the current filter and tab. Large files are prepared in the background and kept in [My exports](/exports).
