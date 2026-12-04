# Data issues

When your firm moves from the legacy system, **every record is brought over**, including those with data problems: an invalid CPF/CNPJ, a person without a CPF/CNPJ, two records with the same CPF/CNPJ, a matter closed without a date. Each problem becomes a **data issue**. It stays on the record, with the value the legacy system had, until someone resolves it — before or after you switch to the new LegalDesk.

## Where to find them

- **Administration › Data issues** (firm administrators): the full list, with a count per type. Click a type to filter; use the tabs to see open, resolved or accepted issues.
- **On the record itself**: the client or matter shows a notice at the top saying what's wrong and what to do.
- **On the client and matter lists**: the **With data issues** filter (under **More filters**) shows only records with open issues.
- **On Home**: administrators see how many issues are open.

## Resolve an issue

1. Click **Open record** (or open the client or matter from its list).
2. Fix the value the notice points to and click **Save**. The issue resolves on its own.

Special cases:

- **Possible duplicate**: if both are the same person, merge the records; if not, correct one of the CPF/CNPJs.
- **Estimated close date**: reopen the client and close it again with the right date.

If your profile doesn't have the permission **See full CPFs on screen**, a CPF from the legacy system shows masked (`***.456.789-**`), here and in the export, and the list can't be filtered or sorted by the legacy value. This protects personal data under the LGPD (Law 13,709/2018); a CNPJ is public company data and always shows in full. In the list, a person's CPF next to the name is always masked.

## Accept as is

If the value is right as it is (for example, an old CNPJ of a company that has been dissolved), an administrator can click **Accept as is** and give a reason. The issue leaves the open list and stays in the history, with who accepted it and why.

## Sort, filter and export

- **Sort:** click a column heading to sort ascending; click again for descending, and once more to go back to the default order. **Shift+click** adds the column as the next sort key (up to three), and a number next to the arrow shows the order. With the keyboard: Tab to the heading and press Enter (Shift+Enter to add).
- **Advanced filter:** click **Advanced filter** and choose the field, the operator (for example _contains_, _is on or after_, _is between_, _is_) and the value. **Add condition** combines several: the list shows only the records that meet every one. For a field with options, check more than one to accept any of them. Then click **Apply filter**.
- Each condition shows as a chip above the list: click its × to remove it, or **Clear filters** to remove them all.
- The sort and filters are part of the page's address. Bookmark it, or send it to a colleague to open the same list.
- Move through the list with **Previous** and **Next** at the bottom; the position (for example "11–20 of 70") shows where you are, and **Per page** sets how many rows each page has. There is no jump to a page number: to reach an issue, filter by type or status, or sort by the column you know.
- **Export** creates a CSV file of the list (to split the work across your team, for example), with the current filters and sort, which opens in Excel. Up to 10,000 rows the file downloads at once; above that, LegalDesk asks whether to export in the background, prepares the file while you keep working and lets you know in the bell when it's ready. Files are in [My exports](/exports). The most is 1,000,000 rows, what a spreadsheet can open.

For example, the issues whose value in the legacy system contains some text: _Value in the legacy system contains …_.
