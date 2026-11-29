# Billing arrangements

A **billing arrangement** is the deal with a client about how some of its work is billed: the fee type, the currency, who pays and what share, who receives the invoice. Each arrangement has a **fee type**, which decides how it is calculated.

## Fee types

Under [Administration › Fee types](/billing-arrangements/fee-types), your firm names the fee types it uses, for example "Hourly", "Monthly flat fee" or "Monthly retainer with excess". Each fee type has:

- a short, unique **code** (for example `HORA`), not case-sensitive;
- a **name** in Portuguese and, optionally, in English and Spanish for people using LegalDesk in those languages (without them, the Portuguese name shows);
- a **billing method**, chosen from the list below.

Every firm starts with one fee type per method (codes `HORA`, `HORA-LG`, `HORA-LF`, `FIXO`, `MISTO`, `MINIMO` and `NCOBRAR`). Rename them, deactivate them or add others as you need. There is no delete: an **inactive** fee type can no longer be chosen for new arrangements, but the arrangements that already use it keep it.

The **billing method** can't change once saved, because the arrangements with that fee type are billed by it. To use another method, add another fee type.

## Billing methods

The platform defines the billing methods; your firm doesn't add methods, it only names them.

| Method                        | How it bills                                                                                                        |
| ----------------------------- | ------------------------------------------------------------------------------------------------------------------- |
| Hourly                        | The time recorded, at the matter's rate table.                                                                      |
| Hourly with an overall cap    | The time, up to a total cap for the arrangement. Anything above it shows on the invoice as an amount above the cap. |
| Hourly with a per-invoice cap | The time, up to a cap on each invoice.                                                                              |
| Flat fee in installments      | A fixed amount, in installments, whatever the time.                                                                 |
| Flat fee plus hourly (mixed)  | A fixed amount every period and, at the excess's own frequency, the time above the amount included for that period. |
| Minimum fee                   | In each period, the greater of the time's value and a minimum amount.                                               |
| No charge                     | Nothing is billed.                                                                                                  |

For example, with a **minimum fee** of R$ 10,000.00 a month: if January's time is worth R$ 8,000.00, the invoice is R$ 10,000.00 (the time plus a minimum fee adjustment of R$ 2,000.00); if February's is worth R$ 13,500.00, the invoice is R$ 13,500.00.

With a **mixed** fee of R$ 10,000.00 a month and a quarterly excess, if the quarter's time is worth R$ 12,000.00 + R$ 7,000.00 + R$ 14,000.00 = R$ 33,000.00, the excess billed at the end of the quarter is R$ 33,000.00 − R$ 30,000.00 = R$ 3,000.00: a month below the flat fee offsets a month above it.

## Who maintains them

Anyone whose active role has the **Add fee types** permission: Administrador and Administrador de faturamento, to begin with. Everyone sees the list, to choose a fee type for an arrangement.

## Sort and filter

Click a column heading to sort (Shift+click adds columns). In **Advanced filter**, combine conditions, for example _Billing method is Minimum fee_ or _Active is No_. The sort and filters stay in the page's address.
