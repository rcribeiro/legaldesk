# Matters

A matter is a client's unit of work and billing: time, expenses and invoices are recorded against it. Each matter has a matter number, such as 1023/7 (the client number and the matter's number; the format, and whether numbering is per client or one sequence for the firm, are set in Administration › Settings › Numbering), a title that's unique for the client, and a status (Open or Closed).

## Open a matter

Only roles with the permission **Add and change matters** open and change matters; among the built-in roles, Faturista, Administrador de faturamento and Administrador. Everyone else looks matters up.

1. In **Matters**, click **New matter** (or click **New matter** on the client's page).
2. Choose the **client** and enter the **title**. Optionally pick a **parent matter**.
3. Click **Save**. The number is the next in sequence; if the firm allows typed numbers, enter it in **Matter number** (it must be free) or leave it blank.

Closed clients, and clients that don't accept new matters, can't get new matters.

## People and classification

Under **People and classification**:

- **Responsible attorney:** an active partner, or an active professional flagged **reviewer**. A new matter starts with its client's responsible attorney; you can change it.
- **Requesting attorney** (who asked for the matter to be opened) and **originating attorney** (who brought in the work): any active professional.
- **Matter reviewer:** reviews the matter's time entries before billing; a partner, or a professional flagged reviewer.
- **Additional reviewers:** other timekeepers who also review the matter's time, besides the responsible attorney and the matter reviewer (for example, a senior associate who follows the client). Any active timekeeper, up to 20 per matter; pick one at a time and use the × to remove one. **The order counts**: on a pre-bill, the matter goes first to the matter reviewer, then to the responsible attorney, then to the additional reviewers, in this order. Each shows its number; use the ↑ and ↓ arrows to change the order and save the matter. Anyone you add goes to the end of the list. The responsible attorney and the matter reviewer don't go here: they already review the matter.
- **Office**, **practice area** and **sub-area:** from **Administration › Reference lists**. Choose the area first: the sub-area belongs to it.

A matter keeps these values when an attorney later leaves or stops being a partner, or an entry is deactivated; to choose them again, they must be active. Every field is optional; your firm can make them required in the screen layout.

In the list, the **Advanced filter** offers each of them; the list sorts by office, practice area and sub-area names, but not by an attorney's name. The export includes all of them, with codes and names. The **Reviewer (any role)** field shows the matters where a timekeeper is the responsible attorney, the matter reviewer or one of the additional reviewers; the export has an **Other reviewers** column with the names in the matter's order, separated by semicolons.

When migrating from LegalDesk 12, these fields come from the matter's office, practice area and sub-area, and its responsible, requesting, originating and reviewing professionals. A value the migration can't find leaves the field empty and shows a **Data Issue** with the previous value: choose the right one and save. The **additional reviewers** come from the matter's reviewers in LegalDesk 12, in their review order there (those without one come last); one who wasn't migrated is left out and shows a Data Issue, and a matter with more than 20 gets the first 20, also with a Data Issue.

## Billing and payors

When you save a new matter, it gets its own **billing arrangement**: it bills the matter's fees, flat-fee services, expenses and success fees from the opening month, with the client paying 100% at its main address. The **payors** and their shares are on the arrangement, not on the matter: see the Billing arrangements guide.

The **Billing** card on the matter's page (only for those with **View billing arrangements** or who change arrangements) shows which arrangement bills each kind of item this month. A kind with no arrangement shows as **Not covered** and won't be billed. Use **Change arrangement…** to move a kind of item to another arrangement of the same client from a month, for example to bill the expenses of several matters together.

On the matters list, the **Billing arrangement** column shows which arrangement bills each matter this month, linked to it. When kinds of item are billed by different arrangements (for example, the expenses by an arrangement shared by several matters), all of them show, each with the kinds it bills. **No billing arrangement** means nothing of the matter is covered this month. In the **Advanced filter**, the **Billing arrangement** field finds an arrangement by name or code and shows the matters it bills this month; the export has the same arrangements. The column, the filter and the export's columns show only to users with the permission **View billing arrangements** (in the standard profiles: Administrator, Sócio revisor, Faturista, Administrador de faturamento and Administrador financeiro).

## Child matters

A matter with a **parent matter** is a child matter, and it is always billed by the **parent matter's billing arrangements**: it never has an arrangement of its own.

- When a child matter is opened, each kind of item joins the arrangements that bill the same kind on the parent matter from the opening month (with an opening date in the past, it follows every arrangement change the parent had since). If the parent matter has no arrangement from that month, the child gets one of its own, as any matter.
- When the arrangement for a kind of item of the parent matter changes, its child matters (and their children) change with it, from the current month; months already on a pre-bill stay where they are.
- A child matter's **Billing** card says "Billed by the parent matter's billing arrangement", and **Change arrangement…** is disabled: to change it, change the parent matter's arrangement.
- When you set a parent matter on an existing matter whose items are billed by another arrangement, LegalDesk asks whether to **move the billing coverage to the parent matter's arrangement**. If you confirm, each kind of item moves to the parent matter's arrangement from this month and the matter is saved. Items from earlier months stay with the arrangement that billed them.

In the matters list, the **Parent matter** column shows the parent matter's code, linked to it. In the **Advanced filter**, the **Parent matter** field shows a matter's children or, with _is empty_, the matters that aren't anyone's child. The export includes the parent matter's code and title.

## Close, block and deactivate

- **Close/Reopen** requires a reason, which is kept in the history.
- **Block time entries** or **Block expenses** stops new entries without closing the matter; it also requires a reason.
- **Deactivate** only hides the matter from pick lists.

## Sort, filter and export

- **Search:** the search box understands the matter code (63/2, with a slash, hyphen or period), a client code followed by a slash (63/, all its matters), the client's CNPJ, or CPF if your role may see CPFs (with or without punctuation) and words of the title or of the client's name, in any order and ignoring accents: the same as the matter picker on the Timesheet. Each word matches the start of words ("labo" finds "labor", "abor" doesn't), and single letters are ignored. A very common word, such as a surname (Silva), works too: if every word is that common, the list shows the matters found among the first results, the totals show with a "+" and a note asks for another word or a filter to see the rest; the export includes them all and runs in the background. A word that finds a client with thousands of matters counts as broad too: to see all of a client's matters, use its code with a slash (63/) or the client filter.
- **Sort:** click a column heading to sort ascending; click again for descending, and once more to go back to the default order. **Shift+click** adds the column as the next sort key (up to three), and a number next to the arrow shows the order. With the keyboard: Tab to the heading and press Enter (Shift+Enter to add).
- **Advanced filter:** click **Advanced filter** and choose the field, the operator (for example _contains_, _is on or after_, _is between_, _is_) and the value. **Add condition** combines several: the list shows only the records that meet every one. For a field with options, check more than one to accept any of them. Then click **Apply filter**.
- Each condition shows as a chip above the list: click its × to remove it, or **Clear filters** to remove them all.
- The sort and filters are part of the page's address. Bookmark it, or send it to a colleague to open the same list.
- Move through the list with **Previous** and **Next** at the bottom; the position (for example "11–20 of 70") shows where you are, and **Per page** sets how many rows each page has. There is no jump to a page number: to reach a record, search, filter or sort by the column you know.
- **Export** creates a CSV file of the list, with the current filters and sort, which opens in Excel. Up to 10,000 rows the file downloads at once; above that, LegalDesk asks whether to export in the background, prepares the file while you keep working and lets you know in the bell when it's ready. Files are in [My exports](/exports). The most is 1,000,000 rows, what a spreadsheet can open.

For example, matters with time entries blocked opened since 2024: _Time entries blocked equals Yes_ and _Open date is on or after 01/01/2024_.
