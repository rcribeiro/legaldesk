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

## Decimal hours

Wherever LegalDesk shows decimal hours (for example, the Timesheet's week total), they are always computed from the **total in minutes**, to **two decimals**, rounding halves up: 10 minutes = 0.17 hrs; 1:30 = 1.50 hrs. So a sum of already rounded values may differ from the total by a few hundredths.
