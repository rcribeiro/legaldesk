# Timekeepers

Add the people in your firm whose time is recorded: partners, associates, paralegals and interns. Each timekeeper is an **individual** already on file (or added here) and has initials, a classification and a status (Active or Inactive). Only your firm's **administrators** change timekeepers and classifications; every user can look them up.

## Before you start: classifications

In [Administration › Classifications](/professionals/categories), add your firm's classifications (for example, Partner, Senior Associate, Paralegal), each with a code and a name. Rate tables will give each classification an hourly rate. An **inactive** classification can no longer be chosen, but timekeepers who have it keep it in their history. Nothing is deleted.

The **daily hour limit** is optional: the most a timekeeper in the classification can record on one day (for example, 6:00 for interns; blank means only the 24-hour limit applies). It is checked against the classification of the **entry's month**: if an intern was promoted, the months before the promotion keep the intern limit and the months after it use the new classification's.

## Add a timekeeper

1. In **Timekeepers**, click **New timekeeper** (or use **New › Timekeeper**).
2. Under **Person**, search for the person by name or CPF (Brazilian individual tax ID) and click **Choose**. If they aren't on file yet, click **Add a new person** and enter their name, CPF and email. A person who is already a timekeeper can't be chosen again.
3. Enter the **initials** (up to 10 characters, unique), the **classification**, whether they're a **partner** or a **reviewer**, and the **expected hours per day**.
4. Enter the **start date** and, if the person signs in to LegalDesk, their **user name**. Without a user name, they can't record time.
5. Click **Save**.

A person's details (name, CPF, email) apply to every role they have: if they're also a client or a payor, the change shows there too. Use **Edit person details** on the timekeeper's page.

## Classification changes take effect by month

The classification, partner flag and hours per day are **effective by month**: each month's time is classified by that month's values. When you change one of them, pick **Effective from** (this month, a past month to correct, or a future month to schedule a promotion). The change applies from that month on and replaces later changes in the history; the page warns you before you save. **Monthly history** lists each period, the current one and any scheduled ones.

## Office and practice group

Each timekeeper must have an **office** (where they work from) and a **practice group** (their team), chosen from **Administration › Reference lists**; without them the record isn't saved. The office's holidays count in the timekeeper's timesheet cut-off and hours target. Like the classification, both are kept by month: a change takes effect from the month in **Effective from**, so earlier months keep the office and group they had. Only active entries can be chosen; a timekeeper keeps an entry that is later deactivated. The list filters by office and practice group and sorts by their names, and the export includes both.

When migrating from LegalDesk 12, each month's office and legal group come from the timekeeper's monthly history; one that wasn't migrated, or was empty there (in the record or in some month of the history), leaves the field empty with a **Data Issue** listing the months; in those months, the timekeeper's days count only whole-firm and national holidays.

**Correct period.** In the periods history, **Correct period** changes only that period's office and practice group, for example a migrated month without them or with the wrong office: the classification, hours, partner flag and later periods don't change. Enter the reason; the correction is kept in the timekeeper's history. An office or group deactivated since may be chosen, because the period is in the past. The Data Issue resolves only when no period is left without an office (or a practice group); saving other fields doesn't resolve it.

## Deactivate or reactivate

Open the timekeeper and click **Deactivate**: enter a reason and the end date (today or earlier). To undo it, click **Reactivate** and enter a reason. Both go to the status history, with who and when. Timekeepers are never deleted.

## Find a timekeeper

Search by name, initials, bar number, user name or CPF. Use the **Active**, **Inactive** and **All** tabs, and **More filters** for classification, partner, user name, office, practice group and data issues.

## Your firm's fields

Your firm's administrator can add fields and arrange the page in **Configuration**, as for clients.

## Sort, filter and export

- **Sort:** click a column heading to sort ascending; click again for descending, and once more to go back to the default order. **Shift+click** adds the column as the next sort key (up to three), and a number next to the arrow shows the order. With the keyboard: Tab to the heading and press Enter (Shift+Enter to add).
- **Advanced filter:** click **Advanced filter** and choose the field, the operator (for example _contains_, _is on or after_, _is between_, _is_) and the value. **Add condition** combines several: the list shows only the records that meet every one. For a field with options, check more than one to accept any of them. Then click **Apply filter**.
- Each condition shows as a chip above the list: click its × to remove it, or **Clear filters** to remove them all.
- The sort and filters are part of the page's address. Bookmark it, or send it to a colleague to open the same list.
- **Export** creates a CSV file of the list, with the current filters and sort, which opens in Excel. Up to 10,000 rows the file downloads at once; above that, LegalDesk asks whether to export in the background, prepares the file while you keep working and lets you know in the bell when it's ready. Files are in [My exports](/exports). The most is 1,000,000 rows, what a spreadsheet can open.

For example, the partners of one classification: _Partner equals Yes_ and _Classification is …_. The classifications list sorts and filters the same way.

## Help on screen

Each timekeeper page (list, form and classifications) shows a guided tour on your first visit. To replay it, or to read each field's help, click **Help** (?) at the top of the screen.
