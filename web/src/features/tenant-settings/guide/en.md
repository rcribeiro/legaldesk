# Settings

In **Administration › Settings**, **firm administrators** set options that apply to the whole firm. Each time you save, LegalDesk creates a **new configuration version**, recording who changed it and when; an earlier version can be restored. If someone else saved after you opened the page, LegalDesk tells you and asks you to reload, so no change is overwritten unseen.

## Time entries

| Field                           | What it does                                                                                                                                                                                                         |
| ------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Billing increment (minutes)** | Time recorded is rounded up to a multiple of this value: 10 (default), 6, 5, 1 or any other from 1 to 60. With 6, `0:07` becomes `0:12`. It applies to new entries and to changed times; saved entries don't change. |
| **Complementary time client**   | The firm's own internal client. Only its matters accept time entries on **future dates**, for example scheduled vacation. Blank means no matter accepts future dates.                                                |
| **Vacation matter**             | The complementary time client's matter where vacation time is recorded. Choose the client first.                                                                                                                     |

To find the client, type part of its name, number or CNPJ/CPF and pick it from the list; **Remove** clears the field. Click **Save**: the page confirms with the new version number.

When migrating from LegalDesk 12, these fields come from the _UT_QUANT_MINUTOS_, _CLIENTE_TEMPOCOMP_ and _CASO_FERIAS_ preferences. **Until the cutover, each pre-load brings the legacy values again**: anything changed here before then goes back to the legacy value.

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

Business days are Monday to Friday, except the **firm holidays** (Administration › Firm holidays). Click **Save cut-off**: the page confirms with the new version number. The cut-off applies from then on to every user, except roles with the exception **May record time in a closed period**.

When migrating from LegalDesk 12, the cut-off comes from the general preferences _PERIODO_CORTE_MENSAL_, _PERIODO_CORTE_DATA_, _PERIODO_CORTE_SEMANAL_, _PERIODO_CORTE_N_DIAS_ and their grace periods (_days/hh:mm_). Grace periods come over as they are. The semi-monthly close is new.

## Decimal hours

Wherever LegalDesk shows decimal hours (for example, the Timesheet's week total), they are always computed from the **total in minutes**, to **two decimals**, rounding halves up: 10 minutes = 0.17 hrs; 1:30 = 1.50 hrs. So a sum of already rounded values may differ from the total by a few hundredths.

## Exports

**Days exported files stay available** (1 to 30; default 7): how long after it's ready an export's file can be downloaded from [My exports](/exports). After that the file is deleted and the export shows as Expired; the record of who exported what stays for 5 years. A shorter period keeps copies of personal data around for less time.
