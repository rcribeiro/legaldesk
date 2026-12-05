# Settings

In **Administration › Settings**, **firm administrators** set options that apply to the whole firm. Each time you save, LegalDesk creates a **new configuration version**, recording who changed it and when; an earlier version can be restored. If someone else saved after you opened the page, LegalDesk tells you and asks you to reload, so no change is overwritten unseen.

## Time entries

| Field                                     | What it does                                                                                                                                                                                                                                                                        |
| ----------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Billing increment (minutes)**           | Time recorded is rounded up to a multiple of this value: 10 (default), 6, 5, 1 or any other from 1 to 60. With 6, `0:07` becomes `0:12`. It applies to new entries and to changed times; saved entries don't change.                                                                |
| **Complementary time client**             | The firm's own internal client. Only its matters accept time entries on **future dates**, for example scheduled vacation. Blank means no matter accepts future dates.                                                                                                               |
| **Vacation matter**                       | The complementary time client's matter where vacation time is recorded. Choose the client first.                                                                                                                                                                                    |
| **Vacation activity type**                | The activity type of the time entries that scheduled vacations create.                                                                                                                                                                                                              |
| **Require a reason to cut billable time** | On, a matter reviewer must explain why they set billable time below the time worked; the reason stays in the entry's history. Off (default), no reason is asked.                                                                                                                    |
| **Show productive time**                  | On, the timesheet and matter review show **productive time**: the time productivity reports count. It follows the time worked until a reviewer changes it, is never more than the time worked and never changes the amount billed. Off (default), it isn't shown but is still kept. |

To find the client, type part of its name, number or CNPJ/CPF and pick it from the list; **Remove** clears the field. Click **Save**: the page confirms with the new version number.

When migrating from LegalDesk 12, these fields come from the matching preferences there. **Until the cutover, each pre-load brings the legacy values again**: anything changed here before then goes back to the legacy value.

Changing the billing increment doesn't change saved entries: an entry's time changes only when someone types a new time. Publishing other configuration changes or rolling back a version doesn't change these settings either, unless explicitly asked; every change is recorded with its old and new value. If a client or matter chosen here is no longer valid, the page shows a warning and the setting has no effect until it is reviewed.

## Timesheet cut-off

Sets when past days **close to time entry** (see the Timesheet guide). Turn on one or more kinds; a day is closed once any of them has closed it:

| Field                                          | What it does                                                                                                                                                                                                                                                                                                           |
| ---------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Monthly close**                              | Each month closes after its last day, plus the grace period.                                                                                                                                                                                                                                                           |
| **Semi-monthly close**                         | The 1st to the 15th and the 16th to month-end close separately.                                                                                                                                                                                                                                                        |
| **Close on day**                               | Periods end on this day of each month (the last day, if the month is shorter). **Off** doesn't use this close.                                                                                                                                                                                                         |
| **Weekly close**                               | The week starts on the day you choose and ends the day before the next one: with Monday, Monday to Sunday. It closes **on the day you choose**, plus the grace period: with 0 days, on that day itself (even a weekend or holiday), at the time set or at 00:00; with 1, on the next business day, as in LegalDesk 12. |
| **Rolling close (business days)**              | A day closes once it is this many business days in the past (1 to 60). Empty: off.                                                                                                                                                                                                                                     |
| **Grace period (business days)** and **Until** | For each close that is on, except the rolling one: how many business days the period stays open after its last day (0 to 30), and until what time on the last of them. Without a time, until the end of that day. With 0 days, the period closes at the end of its last day and the time doesn't count.                |

Business days are Monday to Friday, except the **firm holidays** (Administration › Firm holidays) that apply to each timekeeper's office that month; so the same period may close on different days in different offices. Click **Save cut-off**: the page confirms with the new version number. The cut-off applies from then on to every user, except roles with the exception **May record time in a closed period**.

**Days to fix rejected entries (business days)**, 0 to 30 (2 by default): when a reviewer rejects a time entry, the timekeeper can fix or delete it until the end of that business day after the rejection, even if the entry's day is already closed by the cut-off; with 0, until the end of the rejection day. See **Time approval** in the Timesheet guide.

When migrating from LegalDesk 12, the cut-off and its grace periods come over as they are from the general time cut-off preferences there. The semi-monthly close is new.

## Missing time reminders

**Send missing time reminders and leader digests** (on by default) lets LegalDesk tell each timekeeper, on business days, when the days they can still record are missing time, and tell work group leaders about their members. **Tolerance (minutes)**, 0 to 120, ignores a day that misses at most that much. Each user chooses the time and the digest's frequency in Preferences › Notifications.

## Numbering

Sets how **matters** and **clients** get their numbers.

| Field                    | What it does                                                                                                                                                                                                                                                                        |
| ------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Matter numbering**     | **Per client** (default): each client starts at matter 1. **One sequence for the whole firm**: a single sequence for every matter, whatever its client. Applies to new matters; existing numbers don't change.                                                                      |
| **Matter number format** | How the matter is written on every screen, export and invoice: `{client}` is the client number, `{number}` the matter's number and `{number:3}` the number with 3 digits (`007`). Separators `/ - . _` and letters (a prefix) are allowed. The screen shows an example as you type. |
| **Allow typed numbers**  | Adding a client or matter shows its number field; left blank, it takes the next in sequence. A typed number must be free.                                                                                                                                                           |

Examples: `{client}/{number}` (default) writes **1023/7**; `{client}-{number:3}` writes **1023-007**; with one sequence for the firm, `{number:6}` writes **104234**. With numbering per client the format must contain `{client}`, and a separator must sit between `{client}` and `{number}`, so two matters never share a number.

**The sequence only goes up.** The next number is the highest of the sequence plus one; a number left free (for example, below a higher typed number) is never used again. A typed number above the sequence moves it on: with client 1023 at matter 7, typing 15 creates **1023/15**, and the next is **1023/16**.

When you change the format, every matter's number is **updated in the background**; the screen shows "Updating matter numbers: n of N" until it ends. Meanwhile and afterwards, a matter is still found by its client number and number, with any separator (`1023/7`, `1023-7`).

On migration, numbering comes from the previous system's matter numbering preference (LegalDesk 12 or SISJURI), migrated numbers are kept as they are, typed numbers are allowed, and each sequence continues after the highest migrated number.

## Decimal hours

Wherever LegalDesk shows decimal hours (for example, the Timesheet's week total), they are always computed from the **total in minutes**, to **two decimals**, rounding halves up: 10 minutes = 0.17 hrs; 1:30 = 1.50 hrs. So a sum of already rounded values may differ from the total by a few hundredths.

## Exports

**Days exported files stay available** (1 to 30; default 7): how long after it's ready an export's file can be downloaded from [My exports](/exports). After that the file is deleted and the export shows as Expired; the record of who exported what stays for 5 years. A shorter period keeps copies of personal data around for less time.

## Exchange rates

**When a day has two rates** (default: the firm's rate applies): if a day has both PTAX and a rate the firm entered for the same currency pair, the one chosen here applies. **Business days back with no rate** (0 to 10; default 5): if the day before a conversion's date has no rate (a weekend or holiday), the latest of these previous business days applies; with 0, only the exact day counts, as in SISJURI. **Import PTAX from the Central Bank** (on by default): off, the firm enters every rate under [Exchange rates and indexes](/indicators).

## Holidays

**Add next year's national holidays automatically** (off by default): every year from November 1, if next year's national holidays aren't in yet, LegalDesk adds them as the law sets them (Law 662/1949, Law 6,802/1980 and Law 14,759/2023) and tells the administrators. Off, it only tells them, with a link to import them under Firm holidays. Carnival, Ash Wednesday, Good Friday and Corpus Christi are never added automatically, since they depend on state or municipal law.

## Value of time

A time entry's value is the **hourly rate times its billable time**. Under **Rounding of each time entry's value**, choose to round **to the cent per time entry** (the default; for example, 70 minutes at R$ 415.00 are worth R$ 484.17) or **not to round** and leave rounding to the pre-bill total (the same 70 minutes are worth R$ 484.1666…). Firms that came from SISJURI start unrounded, as it stored values. Rounding is always half up: half a cent rounds up.

**Hold prebills until matter review** (off by default): when on, a billing arrangement gets a prebill only once every billable entry of the period has been reviewed by matter. Until then it gets the billing issue **Time waiting for matter review**, which says how many entries of each matter are left. When off, the prebill is generated at once, and each line shows whether its entry has been reviewed.

## Flat fee

- **Installment lead time** (in reais and in a foreign currency): a flat fee installment goes on the prebill when it is due up to this many days after the end of the period billed. A client can have its own lead time, on the client's page.
- **Time entries of the installment's period are billed with it**: on a flat fee arrangement, the billable time in a billed installment's reference period is listed with it at 0.00 and becomes billed; unticked, it stays unbilled.

In a firm that used SISJURI, both came from SISJURI's preferences (days ahead of the due date, national and international, and linking time to the flat fee invoice).

## Fee caps

**Generate pre-bills at a used-up cap** (off by default): on a capped hourly arrangement whose overall cap is fully billed (or reserved by open pre-bills), when on, the pre-bill comes out at zero, with an **Amount over the overall cap** line taking off the fees, and the time becomes billed; when off, the arrangement gets the issue **Fee cap used up** and the time stays unbilled. In a firm that used SISJURI, it came from SISJURI's preference to issue pre-bills when the total cap is exceeded.

## Pre-bill review

The **default pre-bill reviewer** reviews a matter on a pre-bill when nobody else may review it. At generation, each matter goes to the first who may review pre-bills, in this order: the matter reviewer, the responsible attorney and the matter's additional reviewers; the parent matter (for a child matter); the billing arrangement's pre-bill reviewers; the client's responsible attorney; and, last, this default reviewer. Only active timekeepers with a user whose profile has **Review my matters on prebills** or **Review any prebill** can be chosen.

**It is required before the first pre-bill.** While it is not set, pre-bill generation is refused, with a message that points here. That way no matter is left without someone who may review it. It can be replaced but not removed. If the default reviewer loses the permission or leaves the firm, they stay saved and the screen shows a warning, but they count as not set: pre-bill generation is refused until you choose someone else.

## Invoices

**Default due date** (in reais and in a foreign currency, 30 days by default): for a payor with no payment terms of its own, the arrangement's or the client's, the invoice is due that many calendar days after the invoice date, on the next business day. A client can have its own days, in reais and in a foreign currency, on its **Payment terms** card; the invoice's currency picks which. In a firm that used SISJURI, both come from SISJURI's suggested due date preferences, the firm's and each client's.

**Move a due date that falls on a weekend or holiday to the next business day** (on by default): when payment terms find a day of the month or a weekday that is a Saturday, Sunday or holiday of the billing office, the invoice is due on the next business day. Uncheck it to keep the date found, as SISJURI did.

**Warn at issue when an exchange rate is older than (days)** (7 by default): the dialog that issues draft invoices warns when an exchange rate frozen on the pre-bill is older than this. It never blocks the issue; 0 turns the warning off.
