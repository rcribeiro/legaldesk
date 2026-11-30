# Matters

A matter is a client's unit of work and billing: time, expenses and invoices are recorded against it. Each matter has a matter number (sequential per client), a title that's unique for the client, and a status (Open or Closed).

## Open a matter

1. In **Matters**, click **New matter** (or click **New matter** on the client's page).
2. Choose the **client** and enter the **title**. Optionally pick a **parent matter**.
3. Click **Save**. The matter number is assigned automatically.

Closed clients, and clients that don't accept new matters, can't get new matters.

## Payors

With no payors, the client pays 100%. To split billing, add **payors** and enter each one's share: the shares must add up to exactly 100%. Each person can appear once.

## Close, block and deactivate

- **Close/Reopen** requires a reason, which is kept in the history.
- **Block time entries** or **Block expenses** stops new entries without closing the matter; it also requires a reason.
- **Deactivate** only hides the matter from pick lists.

## Sort, filter and export

- **Sort:** click a column heading to sort ascending; click again for descending, and once more to go back to the default order. **Shift+click** adds the column as the next sort key (up to three), and a number next to the arrow shows the order. With the keyboard: Tab to the heading and press Enter (Shift+Enter to add).
- **Advanced filter:** click **Advanced filter** and choose the field, the operator (for example _contains_, _is on or after_, _is between_, _is_) and the value. **Add condition** combines several: the list shows only the records that meet every one. For a field with options, check more than one to accept any of them. Then click **Apply filter**.
- Each condition shows as a chip above the list: click its × to remove it, or **Clear filters** to remove them all.
- The sort and filters are part of the page's address. Bookmark it, or send it to a colleague to open the same list.
- **Export** creates a CSV file of the list, with the current filters and sort, which opens in Excel. Up to 10,000 rows the file downloads at once; above that, LegalDesk asks whether to export in the background, prepares the file while you keep working and lets you know in the bell when it's ready. Files are in [My exports](/exports). The most is 1,000,000 rows, what a spreadsheet can open.

For example, matters with time entries blocked opened since 2024: _Time entries blocked equals Yes_ and _Open date is on or after 01/01/2024_.
