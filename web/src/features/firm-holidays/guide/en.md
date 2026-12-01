# Firm holidays

Under **Administration › Firm holidays**, administrators list the days the firm doesn't work. Together with Saturdays and Sundays, holidays decide the firm's **business days**: Monday to Friday, except holidays. The **timesheet cut-off** counts business days in its grace period and in the rolling close. For example, if January 1 is a holiday on a Friday and the monthly close has a grace period of 1 business day, December closes only on the following Monday.

Changing holidays changes business days from then on: a cut-off period that hasn't closed yet may close a day earlier or later. So that closed periods never reopen, while the cut-off is on **you can't add, change or delete a holiday up to the day of the latest close**, nor a yearly holiday that would reopen closed days; the page says up to which day.

## Add a holiday

1. Click **New holiday**.
2. Enter the **date** and the **name**, for example _City anniversary_.
3. Check **Repeats every year** for a fixed-date holiday, like 12/25 or 5/1: it applies every year on the same day and month. Leave it cleared for a one-time holiday, like Carnival, Corpus Christi or a bridge day the firm decides.
4. Click **Save**: the page confirms and shows the holiday in its year.

A yearly holiday on February 29 counts in leap years only. You can't add two holidays on the same day.

## Review, change and delete

The list shows one year at a time, with each holiday's day of the week; use the arrows to change the year. Holidays that repeat show up in every year. In each row's **Actions** menu, **Edit** opens the holiday in the form and **Delete** asks you to confirm on the row itself. When you delete a holiday, the day becomes a business day again if it falls Monday to Friday.

## Who can

Every user can see the holidays. Adding, changing and deleting them takes a role allowed to change settings (out of the box, **Administrador**).

When migrating from LegalDesk 12, holidays come from its holiday list: those without a year repeat every year; an office's holidays stay that office's, and those without an office apply to the whole firm; the number of hours becomes a partial day's hours off, and "counts for legal deadlines" and the code are kept.

Each timekeeper's timesheet cut-off and hours target count the holidays of the office they belonged to that month: whole-firm, national, those of the office's state and municipality (see its location in Reference lists), and the office's own.
