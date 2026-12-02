# Exchange rates and indexes

Under **Administration › Exchange rates and indexes** are the **exchange rates** (what one currency is worth in another on a day), the **adjustment indexes** (IPCA, IGP-M and the firm's own, month by month) and the firm's **currencies**. Every user can view them; users allowed to edit exchange rates and indexes (out of the box, **Faturista**, **Administrador de faturamento** and **Administrador financeiro**) enter and import them.

## Exchange rates

An exchange rate says what **1 unit of the source currency** is worth in the **target currency** on a day: for example, USD → BRL 5.1234 on 03/09/2027 means 1 dollar was worth R$ 5.1234.

LegalDesk imports the **closing PTAX** rate (the sell rate) from the Central Bank of Brazil for the **active** currencies that have an **ISO code**, against the real, several times a day. PTAX exists on business days only. **Import now** fetches the missing rates and indexes right away. If the Central Bank doesn't answer, the page says which sources failed; try again later or enter the rate.

To enter a rate, click **Enter rate**, choose the currencies, the date and the rate (up to 10 decimal places). A rate the firm already entered for the same pair and day is replaced. Only rates the firm entered can be deleted; imported rates and those brought from the previous system stay as a record.

**Which rate applies to a date.** The rule is the previous systems' one: the rate of the **day before** the date applies. If that day has no rate (a weekend or holiday), the latest rate of the **5 business days** before it applies. The direct pair (USD → BRL) applies when there is one; with only the reverse (BRL → USD), LegalDesk uses 1 divided by it, without rounding. When the same day has both PTAX and a rate the firm entered, the firm's applies. With no rate in those days, LegalDesk doesn't make one up: what needed it isn't computed and an issue shows. SISJURI required the rate of that exact day (billing on a Monday meant keying in Sunday's rate); LegalDesk looks back over business days because PTAX isn't published on weekends and holidays. The 5 business days and the preference for the firm's rate are defaults: a tenant administrator can change them under [Settings](/settings), in the Exchange rates section (with 0 days, only the exact day counts, as in SISJURI).

## Adjustment indexes

Choose the index and the year to see each month's value. IPCA, INPC (IBGE), IGP-M and IGP-DI (FGV) are imported from the Central Bank (SGS) for the last 24 months; when the Central Bank revises a month already imported, the value is updated and the change is kept in the history. A value the firm entered is never overwritten by the import.

To enter or correct a month's value, type it on the month's row and click **Save**. Only values the firm entered can be deleted; imported values and those from the previous system stay as a record. To create one of the firm's own indexes (for example, a court's adjustment table), click **New index** and choose its **type**:

- **Monthly change (%)**: the value is the month's change, like IPCA.
- **Decreasing cumulative (Selic)**: a cumulative figure that decreases month by month, like the Federal Revenue's Selic table; the month's change is the previous month's figure minus the month's.
- **Increasing cumulative**: a cumulative figure that grows; the change is the month's figure minus the previous month's.
- **Factor (table)**: an index number; the change is the month's factor divided by the previous month's, minus 1.

Inflation adjustment of fixed amounts in Brazilian contracts may happen at most once a year (Law 10,192/2001, art. 2, §1). When a contract sets no index, the Civil Code applies IPCA to overdue debts (art. 389, sole paragraph, as worded by Law 14,905/2024); that applies to late payments, not to the agreed adjustment of a flat fee.

## Currencies

The list shows the firm's currencies, with the **code** used in records, the **ISO code**, the name, the symbol and the decimal places. Only active currencies with an ISO code get PTAX rates. To add a currency, click **New currency**.
