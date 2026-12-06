# Invoice number series

In **Administration › Invoice number series**, the billing administrator sets where each invoice's and each draft invoice's number comes from. Each **billing office** has its own numbering, continuous and **with no gaps**: invoices get consecutive numbers in the order they are issued, and no number is ever used twice. A canceled invoice keeps its number for good.

## Why the number never goes back

The invoice number is the firm's own control: clients, e-billing systems, finance and auditors use it to find each document, and a gap looks like a missing document. That's why the **next number only goes up**. To skip numbers, raise the next number or reserve a range; it can never be lowered below the last number already issued.

A Brazilian law firm issues an **invoice** (_fatura_), never a _duplicata_: the Brazilian Bar's Code of Ethics doesn't allow a _duplicata_ for fees, and the invoice can't be protested (OAB Resolution 02/2015, art. 52; Law 5,474/1968, art. 20). The invoice number is also not the number of the **service tax invoice (NFS-e)**, which has its own numbering, controlled by the municipality.

## Create a series

1. Click **New series**.
2. Choose the **billing office** and whether the series numbers **invoices** or **draft invoices**.
3. For invoices, choose the **series type**:
   - **Standard:** numbers every invoice of the office. Every office that bills needs it.
   - **Foreign currency**, **expenses only** and **with fees** are optional: when the office has one, invoices of that type take that series, and the others stay in the standard one. **With fees** numbers every invoice that bills fees, including those that also bill expenses, as the previous system did; **expenses only**, those that bill only expenses. Foreign currency comes first: an invoice in US dollars takes the foreign currency series when the office has one. For example, with a foreign currency series, an invoice in US dollars gets that series' number; an invoice in reais, the standard one.
4. Enter the **first number**. Optionally, the **last number allowed** (the series issues nothing above it, and issuing is refused until someone raises the limit) and a **prefix** of up to 10 characters, such as _SP-_, printed on the invoice and in the LEDES file before the number.
5. Click **Save**: the page confirms and shows the series in the list.

An office never repeats an invoice number, in any of its series. So an office's invoice series can't share numbers: before creating an optional series, set the standard series' **last number allowed** below the new series' first number. A new series, or a changed last number, that would share numbers with another series of the office is refused, and the screen says which range.

Draft invoices have a single series per office, separate from invoices.

### From a pre-bill

When a pre-bill can't be issued because the office has no active series, its message offers **Create this office's series**. The link opens this page showing only that office's series, with an **Office: …** chip, and says whether the series is still missing. If it is, the new series form comes with the office and the document filled in: enter the first number (continuing the previous system's numbering, if that applies) and save. The chip's × shows every office again.

## Continuing the previous system's numbers

At migration, each series starts right after the last number the previous system used at that office, with the same reserved ranges and the same separate numberings (foreign currency, expenses, fees). These series show the **brought over from the previous system** icon. Until go-live, each new load only moves the next number forward, never back, and keeps a last number allowed that you changed.

If a range brought over from the previous system shares numbers with a series created here, both show the **Overlapping range** mark. Before issuing invoices, give the series that starts first a **last number allowed** below the other one's first number.

## Reserved ranges

A **reserved range** is a span of numbers the series skips, for example numbers the firm uses on invoices made by hand. If the next number falls in a range, the invoice gets the first number after it. Under **Actions › Reserved ranges**, enter the first and last number and, if you like, the reason. Two ranges of one series can't overlap. A range the series hasn't reached yet can be removed; once the series has passed it, it stays, so the history explains the skipped numbers.

## Edit, deactivate and history

Under **Actions › Edit**, change the next number (only upward), the last number allowed and the prefix. **Deactivate** asks you to confirm. Deactivating a **Foreign currency**, **Expenses only** or **With fees** series sends those invoices to the office's **Standard** series until you reactivate it. Only without an active **Standard** series (or draft series) does the office issue none of those documents, until you reactivate it or create another. **History** shows each change: who, when and what changed.
