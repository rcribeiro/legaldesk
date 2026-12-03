# Firm holidays

Under **Administration › Firm holidays**, administrators list the days the firm doesn't work. Together with Saturdays and Sundays, holidays decide the firm's **business days**: Monday to Friday, except holidays. The **timesheet cut-off** counts business days in its grace period and in the rolling close. For example, if January 1 is a holiday on a Friday and the monthly close has a grace period of 1 business day, December closes only on the following Monday.

Changing holidays changes business days from then on: a cut-off period that hasn't closed yet may close a day earlier or later. So that closed periods never reopen, while the cut-off is on **you can't add, change or delete a holiday up to the day of the latest close**, nor a yearly holiday that would reopen closed days; the page says up to which day.

## Add a holiday

1. Click **New holiday**.
2. Enter the **date** and the **name**, for example _City anniversary_.
3. Check **Repeats every year** for a fixed-date holiday, like 12/25 or 5/1: it applies every year on the same day and month. Leave it cleared for a one-time holiday, like Carnival, Corpus Christi or a bridge day the firm decides.
4. Click **Save**: the page confirms and shows the holiday in its year.

A yearly holiday on February 29 counts in leap years only. You can't add two holidays on the same day with the same scope: not two equal dates, not a one-time holiday on the day and month of a holiday of the same scope that repeats every year (say, another holiday on 8/11/2026 when Lawyers' Day, 8/11, already repeats), nor a holiday that repeats every year on a day and month that already has, in the same scope, a one-time holiday this year or later (delete it first). One-time holidays of past years don't stop anything: they are history. The page says which holiday already takes the day. Changing only a holiday's name is always possible. In the migration, a one-time holiday on a yearly holiday's day is kept and shown in the migration report.

## Where a holiday applies

Each holiday **applies to**:

- **Whole firm:** every office (for example, a recess the firm decided).
- **National:** every office in Brazil. National holidays are those set by law: 1/1, 4/21, 5/1, 9/7, 10/12, 11/2, 11/15, 11/20 and 12/25 (Law 662/1949 as worded by Law 10,607/2002; Law 6,802/1980; Law 14,759/2023, from 2024).
- **State:** offices in one state, like July 9 in São Paulo (São Paulo State Law 9,497/1997).
- **Municipal:** offices in one municipality. Under Law 9,093/1995, municipalities declare up to four religious holidays, Good Friday included.
- **One office:** that office only.

Carnival, Ash Wednesday and Corpus Christi aren't holidays under federal law: add them as whole-firm, state or municipal holidays, as the firm closes on those days.

Each office has its own calendar: whole-firm holidays, national ones, those of the office's state and municipality (its **location** in Reference lists) and its own. Under **Office calendar**, pick an office to see every holiday that applies to it; the tabs filter by scope, with a count for each. Two holidays of different scopes may fall on the same day (for example, national Christmas and an office's old copy of it); the day counts once.

A holiday may be a **partial day**: enter the **hours off** (for example, 4). The day stays closed for the timesheet cut-off, but the day's hours target is the daily hours minus those hours. **Counts for deadlines** records that, although the firm is closed, the day still counts for court deadlines. The **code** is optional, for integration with other systems.

## Review, change and delete

The list shows one year at a time, with each holiday's day of the week; use the arrows to change the year. Holidays that repeat show up in every year. In each row's **Actions** menu, **Edit** opens the holiday in the form and **Delete** asks you to confirm. When you delete a holiday, the day becomes a business day again if it falls Monday to Friday.

## Import a year's holidays

**Import holidays** shows, for the chosen year, what can be added at once:

- the **national holidays** set by law, already checked;
- **Carnival** (Monday and Tuesday), **Ash Wednesday**, **Good Friday** and **Corpus Christi**, also checked: they are holidays only where a state or municipal law says so (Good Friday is a municipal religious holiday under Law 9,093/1995), but most firms close on them; uncheck the ones the firm doesn't observe;
- known state and municipal holidays of your offices' places, each with its law (for example, July 9 in São Paulo);
- the lines of a **CSV file**, if you send one (up to 1 MB), with the columns `date`, `name`, `scope`, `uf`, `municipality_code`, `office_code`, `every_year`, `hours_off` and `counts_for_deadlines`.

Click **See what will be imported**: each line says whether it is **New**, **Already there** or why it would be **Refused** (for example, a day the cut-off has already closed). Then click **Import checked**: each holiday is saved under the same rules as a typed one, and the page says how many were added. LegalDesk doesn't fetch holidays from the internet.

Every year from November 1, if next year's national holidays aren't in yet, the administrators get a notice with a link to import them. Under **Settings › Holidays** you can have LegalDesk add them automatically.

## Who can

Every user can see the holidays. Adding, changing and deleting them takes a role allowed to change settings (out of the box, **Administrador**).

When migrating from LegalDesk 12, holidays come from its holiday list: those without a year repeat every year; an office's holidays stay that office's, and those without an office apply to the whole firm; the number of hours becomes a partial day's hours off, and "counts for legal deadlines" and the code are kept.

Each timekeeper's timesheet cut-off and hours target count the holidays of the office they belonged to that month: whole-firm, national, those of the office's state and municipality (see its location in Reference lists), and the office's own.
