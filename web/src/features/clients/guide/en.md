# Clients

Register the people and companies your firm represents and bills. Each client has a client number, a stage (Lead, Prospect or Active client) and a status (Open or Closed).

## Add a client

Only roles with the permission **Add and change clients** add and change clients; among the built-in roles, Faturista, Administrador de faturamento and Administrador. Everyone else looks clients up, and **New client** doesn't show for them.

1. In **Clients**, click **New client**.
2. Choose the **type** and enter the **CNPJ/CPF** (Brazilian tax IDs), digits only. From July 2026 a CNPJ may also include letters. With a CNPJ, **Look up** fills in the company from the Receita Federal registry; there's no public lookup for a CPF, so type the details yourself.
3. Enter the **legal name** (or the name, for an individual) and the other details.
4. Enter the **main address** and click **Save**. The client number is assigned automatically.

### The address's municipality

For an address in Brazil, choose the **state** and start typing the **city (municipality)**, then pick it from the list (case and accents don't matter). It's required because Brazilian invoices and taxes identify a place by its IBGE code. **Look up** fills it in from the Receita Federal registry. For an address abroad, choose the **country** and type the city and state, province or region.

An address brought over from the previous system whose city wasn't recognized shows the issue **Municipality not recognized**: pick the municipality from the list and save.

If the CNPJ/CPF is already registered, you'll be told. To add a **branch** of the same company, use the existing person.

## Responsible attorney and client group

- **Responsible attorney:** the professional answerable for the client and its billing. You can choose an active partner, or an active professional flagged **reviewer**, as in LegalDesk 12. A new matter of the client starts with this attorney, and you can change it there.
- **Client group:** the corporate group the client belongs to. Your firm's administrator keeps the groups under **Administration › Reference lists**.

A client keeps its responsible attorney and group when the attorney later leaves the firm or stops being a partner, or when the group is deactivated; to choose them again, they must be active. Both fields are optional; your firm can make them required in the screen layout.

In the list, filter by **Responsible attorney** and **Client group** under **Advanced filter**; the list sorts by the client group's name. The export includes both.

## Find a client

Search by name, trade name, client number or CNPJ/CPF. Filter by status.

## Close or reopen

Open the client and click **Close** (or **Reopen**). A reason is required, and it's kept in the history with who and when. A client with open matters can be closed only after those matters are closed.

## Your firm's fields

Your firm's administrator defines custom fields and the screen layout in **Configuration**. Fields can show, become required or become read-only based on rules (for example, only for companies).

## Sort, filter and export

- **Sort:** click a column heading to sort ascending; click again for descending, and once more to go back to the default order. **Shift+click** adds the column as the next sort key (up to three), and a number next to the arrow shows the order. With the keyboard: Tab to the heading and press Enter (Shift+Enter to add).
- **Advanced filter:** click **Advanced filter** and choose the field, the operator (for example _contains_, _is on or after_, _is between_, _is_) and the value. **Add condition** combines several: the list shows only the records that meet every one. For a field with options, check more than one to accept any of them. Then click **Apply filter**.
- Each condition shows as a chip above the list: click its × to remove it, or **Clear filters** to remove them all.
- The sort and filters are part of the page's address. Bookmark it, or send it to a colleague to open the same list.
- **Export** creates a CSV file of the list, with the current filters and sort, which opens in Excel. Up to 10,000 rows the file downloads at once; above that, LegalDesk asks whether to export in the background, prepares the file while you keep working and lets you know in the bell when it's ready. Files are in [My exports](/exports). The most is 1,000,000 rows, what a spreadsheet can open.

For example, clients opened in 2024 at the Prospect stage: _Open date is between 01/01/2024 and 12/31/2024_ and _Stage is Prospect_.

In the export, a CPF is masked (`***.456.789-**`) for anyone without the permission "Export full CPFs from the clients list" (the Administrator and the Faturista have it). On screen, the list still shows the CNPJ/CPF to anyone who can see it. A CNPJ is never masked. Someone with the full CPF permission exports the whole CPF, and the export records that it did.
