# Rate tables

A **rate table** gives the **hourly rate of each classification** of timekeeper, in one currency, from a month on. Each matter bills its time at the table set in its **rates**. Tables are at [Billing › Rate tables](/rates/tables).

## Who sees and who changes them

Hourly rates are the firm's confidential information. Only users with the permission **View rate tables and rate exceptions** see tables, matter rates and clients' default tables; only those with **Edit rate tables and rate exceptions** change them. Among the built-in profiles, the Sócio revisor, the Faturista and the Administrador de faturamento view them, and the Faturista and the Administrador de faturamento change them. Lawyers, trainees, paralegals and secretaries don't see rates.

## Creating a table

Enter the **code** (up to 10 characters, unique in the firm), the **name**, the **currency** (chosen from the firm's active currencies by ISO code or name, such as USD or dollar; whoever manages Exchange rates and indexes activates others) and the month the rates start in. **The currency can't change later**: every rate in the table and every exception on it is in that currency. To bill in another currency, create another table. On a table brought over from SISJURI, the currency comes through the migrated currencies ("R" becomes BRL); an old currency with no ISO code is never swapped for another: the pre-load keeps the firm's default currency only so the table isn't lost, with a data issue, and matters that use the table aren't billed. On the table, choose the right currency (or keep the one shown) and click **Confirm currency**: the only time a table's currency changes. Setting that currency's ISO code in Exchange rates and indexes and running the pre-load again also clears it.

An **inactive** table can't be chosen for new matters or as a client's default; matters that already use it keep it.

## Effective months: rates month by month

A table's rates change by **effective month**: each set of rates applies from its month until the month before the next one. For example, with rates from 01/2026 (Associate 400.00) and from 01/2027 (Associate 450.00), time in November 2026 is billed at 400.00 and time in March 2027 at 450.00.

- A **new effective month** starts from the previous rates; change only what changes.
- A **blank** classification has no rate in those months: time of timekeepers in that classification is valued at **zero**.
- Rates take up to 4 decimal places and are never rounded.
- **Deleting a set of rates** makes the previous one apply to those months too. A table always keeps at least one.
- Changing a past month is allowed: **time already billed never changes value**.

A timekeeper's classification in a month comes from the timekeeper's record (that month's period), not from the table.

## Matter rates

The matter's **Rates** panel holds, month by month, the matter's **rate table** and, if any, a **matter hourly rate**:

- **From the table**: the classification's rate in the table.
- **Flat hourly rate**: all time on the matter is billed at this rate instead of the table's.
- **Maximum hourly rate**: the table's rate, up to this amount. For example, with a maximum of 380.00, an associate at 400.00 bills at 380.00 and a trainee at 150.00 stays at 150.00.

The maximum hourly rate limits the **rate**; it isn't a billing arrangement's cap, which limits the total billed.

Each row applies from its month until the next one, and two rows can't start in the same month. A matter with a **parent matter** can **inherit the parent matter's rate exceptions**; migrated matters don't, as in the previous system. A matter with no table has no value on its time until one is set.

## A client's default rate table

On the client's record, the **default rate table** is **copied** to the client's new matters, from their opening month. Changing it later doesn't change existing matters: change each matter's rates.

## Rate exceptions

A **rate exception** changes the hourly rate of a **classification** or a **timekeeper**, from a month on and, optionally, up to a month. Exceptions are at [Billing › Rate exceptions](/rates/rules), on the matter's **Rates** panel or on the client's. One applies:

- **on a rate table**: a timekeeper's own rate on that table (for example, a partner billed at 650.00 on a table where the classification is 600.00). On a table an exception is always a timekeeper's: the classification's rate is the table itself;
- **on a client**: on all of the client's matters. A 10% reduction for the whole client is **one** exception, not one per matter;
- **on a matter**: on that matter and on the child matters that inherit its exceptions.

**Adjustments:** **add a percentage** (−10% lowers by 10%), **add an amount** (may be negative), **fixed hourly rate** and, for timekeepers only, **use the classification rate** (ignores the timekeeper's own rate on the table). Prefer a percentage or an amount: a fixed rate doesn't follow the table's yearly increase.

**Stack or replace.** A percentage or amount either **stacks on earlier exceptions** (applies to the rate already adjusted) or **replaces** them (applies to the table's rate or the flat hourly rate, ignoring earlier exceptions of its kind). For example, with the table at 400.00, a client exception of −10% and a matter exception of +50.00: stacking, 410.00; replacing, 450.00. In the previous system this was the "Cumulativa?" field.

**Classification on bill.** On a timekeeper exception you may choose the classification printed on pre-bills and invoices. It doesn't change the rate.

**No overlaps.** Two exceptions for the same scope and the same classification or timekeeper never apply in the same month; end the earlier one before creating the new one. An exception in a currency other than the matter's table doesn't apply to that matter.

**Ending and deleting.** An exception that has started is **ended** at the last month it applies; it stays in the history. Only exceptions that haven't started yet can be deleted.

Move through the list with **Previous** and **Next** at the bottom; the position (for example "11–20 of 70") shows where you are, and **Per page** sets how many rows each page has. There is no jump to a page number: to reach an exception, filter or sort by the column you know.

## How the hourly rate is computed

For a timekeeper's time on a matter in a month, the hourly rate comes from these steps, in this order:

1. the rate of the timekeeper's **classification** that month on the matter's table, or the timekeeper's **own rate** on that table, if any;
2. the matter's **flat hourly rate**, if any, replaces it (a child matter without its own uses its parent matter's);
3. **classification** exceptions: the client's first, then the parent matter's (when the matter inherits), then the matter's;
4. **timekeeper** exceptions, in the same order;
5. the matter's **maximum hourly rate** limits the result, which is never negative.

A **time entry's value** is the hourly rate times its **billable time** (minutes ÷ 60), rounded as the firm chose under Settings › Value of time. Non-billable entries are worth zero. The hourly rate is never rounded.

**Explain rate.** On the matter's Rates panel, **Explain rate** shows, for a timekeeper and a month, each step above with the table, exception or matter rate that produced it, the rate before and after, and the classification printed on the bill. Users who may see billing amounts have this button.

## History

Every change to a table, a set of rates, a matter's rates or a client's default table is recorded, with who, when and the values before and after.
