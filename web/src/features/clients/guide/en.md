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

## Emails, phones and social profiles

A person can have several **emails**, **phones** and **social profiles**, as well as several addresses. Each can have a short **label**, such as "Accounts payable" or "Personal", so you know what it is for.

- **Primary:** in each kind, one is the primary one. It is the email and phone the client uses, and the list's **Email** and **Phone** filters search them. In the phone filter, type the number any way you like: only the digits count.
- **They belong to the person, not to the client.** If the same person is also one of your timekeepers, the primary email is the same on both screens: correcting it here corrects it there.
- **Removing archives.** A saved email, phone or social profile is never deleted: **Archive** takes it off the screen but keeps it. Click **Show archived**, then **Restore**, to bring it back. A new entry that was never saved is simply removed. Changes apply when you click **Save**.
- **No duplicates:** a person can't have the same email twice (case doesn't matter), or the same phone typed another way: "(11) 98765-4321" and "11 987654321" are the same number. A phone has at least 8 digits.
- **Phone:** choose the type (**Mobile**, **Landline**, **Fax** or **Other**) and tick **WhatsApp** when the number takes WhatsApp.
- **Social profiles:** paste the profile's URL and the network is recognised (LinkedIn, Instagram, Facebook, X, YouTube, TikTok); any other web address becomes **Website**. For an @handle, choose the network. Only web addresses starting with http:// or https:// are accepted as a profile address.

The **main address** can have a label too. Addresses follow the same rule: a removed address is archived, never deleted.

The **primary** email, phone and social profile are in the list export only for profiles with the permission **Export email, phone and social profile from the clients list** (the Administrator and the Billing administrator have it out of the box). Without it, the file has no such columns, because they are personal data (Brazil's LGPD, Law 13,709/2018, art. 6, III: only what the purpose needs). A background export checks the permission again when it starts and when you download the file. Archived contacts are visible to everyone who can see the client.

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

## E-billing

On a saved client's page, the **E-billing** section turns on the client's LEDES e-billing: check **Uses e-billing**, choose the **code set**, the **LEDES format** and the **required codes** (task and activity, by default). From then on, timekeepers recording time on the client's matters pick those codes. The section shows to those who see billing arrangements or manage e-billing; only roles with the permission **Manage e-billing codes and clients' e-billing** change it; changing it never changes time already recorded. The codes are in [Administration › E-billing codes](/ebilling/code-sets).

## Flat fee installment lead time

On a saved client's page, **Flat fee installment lead time** says how many days before the due date the client's flat fee installments go on a prebill, in reais and in a foreign currency. Blank uses the firm's lead time, from Settings › Flat fee. Whoever changes billing arrangements changes it; each client's own values in SISJURI were brought over.

## Payment terms

Under **Payment terms**, set how the due dates of the client's invoices are computed: days after the invoice date and, if you like, days of the month or weekdays. They are copied to each new billing arrangement of the client; changing them here doesn't change existing arrangements. Without terms, the firm's default due date applies. See the Billing arrangements guide for the details.

Under **Days until due without terms**, enter, if the client has them, how many days after the invoice date its invoices without payment terms are due: **in reais** and **in a foreign currency**; the invoice's currency picks which. Blank uses the firm default (Settings › Invoices). In a firm that used SISJURI, they came from the client's own suggested due dates.

## Sort, filter and export

- **Sort:** click a column heading to sort ascending; click again for descending, and once more to go back to the default order. **Shift+click** adds the column as the next sort key (up to three), and a number next to the arrow shows the order. With the keyboard: Tab to the heading and press Enter (Shift+Enter to add).
- **Advanced filter:** click **Advanced filter** and choose the field, the operator (for example _contains_, _is on or after_, _is between_, _is_) and the value. **Add condition** combines several: the list shows only the records that meet every one. For a field with options, check more than one to accept any of them. Then click **Apply filter**.
- Each condition shows as a chip above the list: click its × to remove it, or **Clear filters** to remove them all.
- The sort and filters are part of the page's address. Bookmark it, or send it to a colleague to open the same list.
- Move through the list with **Previous** and **Next** at the bottom; the position (for example "11–20 of 70") shows where you are, and **Per page** sets how many rows each page has. There is no jump to a page number: to reach a record, search, filter or sort by the column you know.
- **Export** creates a CSV file of the list, with the current filters and sort, which opens in Excel. Up to 10,000 rows the file downloads at once; above that, LegalDesk asks whether to export in the background, prepares the file while you keep working and lets you know in the bell when it's ready. Files are in [My exports](/exports). The most is 1,000,000 rows, what a spreadsheet can open.

For example, clients opened in 2024 at the Prospect stage: _Open date is between 01/01/2024 and 12/31/2024_ and _Stage is Prospect_.

A **full CPF** is a permission (Brazil's LGPD). On screen, in the list, on the client's page and when choosing people and payors, a CPF is masked (`***.456.789-**`) for anyone without the permission "See full CPFs on screen" (among the built-in roles: Administrador, Faturista, Administrador de faturamento and Administrador financeiro, and every role that adds clients); without it you also can't search, filter or sort by CPF. Saving a client with a masked CPF keeps the stored CPF. In the export, a CPF is masked for anyone without the permission "Export full CPFs from the clients list" (Administrador, Faturista, Administrador de faturamento and Administrador financeiro, who issue invoices and collect). A CNPJ is never masked: it is public company data. Someone with the full CPF permission exports the whole CPF, and the export records that it did.
