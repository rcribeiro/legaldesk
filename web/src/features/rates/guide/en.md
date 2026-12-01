# Rate tables

A **rate table** gives the **hourly rate of each classification** of timekeeper, in one currency, from a month on. Each matter bills its time at the table set in its **rates**. Tables are at [Billing › Rate tables](/rates/tables).

## Who sees and who changes them

Hourly rates are the firm's confidential information. Only users with the permission **View rate tables and rate exceptions** see tables, matter rates and clients' default tables; only those with **Edit rate tables and rate exceptions** change them. Among the built-in profiles, the Sócio revisor, the Faturista and the Administrador de faturamento view them, and the Faturista and the Administrador de faturamento change them. Lawyers, trainees, paralegals and secretaries don't see rates.

## Creating a table

Enter the **code** (up to 10 characters, unique in the firm), the **name**, the **currency** (its three-letter code, such as BRL or USD) and the month the rates start in. **The currency can't change later**: every rate in the table and every exception on it is in that currency. To bill in another currency, create another table.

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

## History

Every change to a table, a set of rates, a matter's rates or a client's default table is recorded, with who, when and the values before and after.
