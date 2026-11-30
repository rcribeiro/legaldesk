# Time Entries: whole minutes rounded up to the billing increment, on a calendar day

> **§1 amended by ADR-0053:** an entry keeps its Worked Time (`duration_minutes`) and a Billable Time (`billable_minutes`, null while it follows the Worked Time), set only by the Matter route's billing review, rounded up to the Billing Increment and allowed above the Worked Time.

> **§2 amended by ADR-0044:** the Billing Increment is the Tenant Setting `timeExpense.billingIncrementMinutes` (default 10), and time is always rounded up, with no "fractional hours" exception. Decimal Hours have one shared rule. The rest of this ADR still applies.

A Time Entry says that a Professional worked some time on a Matter on some day. The legacy systems store both facts awkwardly (`docs/legacy/professionals-time-mapping.md` §3.3, §3.6):

- **Time.** LegalDesk 12 stores minutes as `NUMBER(15,7)`; SISJURI v11 stores units of time (UT, 6 per hour) and the sync converts them. On save, LegalDesk 12 rounds the time up to a multiple of the firm's unit (`UT_QUANT_MINUTOS`, default 10), except when time is shown as fractional hours (manual, "Timesheet"; `Web/Scripts/global.ld.js:772-789`, `Rule/Faturamento/TimesheetHoraTrabalhada.cs:56-68`).
- **Day.** LegalDesk 12 stores the day as a `TIMESTAMP WITH TIME ZONE`, at noon for new entries "to avoid day shifts" (manual, "Peculiaridades"). Its 24-hour rule then compares exact instants (`Timesheet24Horas.cs:37`), so two entries of one day stored at different times are never added up.

Every later slice (valuation, pre-bills, reports, managerial allocation) sums and groups these two values, so their storage is decided once.

## Decision

1. **Time is stored as whole minutes** (`time_entry.duration_minutes`, an integer, 0 to 1,440 by a CHECK constraint). Hours, UTs and fractional hours are display formats only, converted in the screen.
2. **Entries recorded here are rounded up to the billing increment** (glossary: Billing Increment) on save, as LegalDesk 12 does with its default settings: 65 minutes become 70 with the default of 10. Until Tenant Settings exist, the increment is the legacy default, 10 minutes, in one place (`TimeEntryRules.IncrementMinutes`) and served to the screen by `GET /api/time-entries/settings`. The Tenant Setting (the increment, and "fractional hours", which turns rounding off) replaces that constant without changing stored data.
3. **Migrated entries keep their legacy minutes**, not re-rounded: a fraction of a minute is rounded up to the whole minute, with a Data Issue.
4. **The day is a calendar date** (`worked_on`, `DateOnly`), with no time and no time zone. "Today" and "a future day" are the Tenant's (Brasília until the Tenant Setting exists, like the rest of the module). The Pre-load reads a legacy day in the offset it was stored with, so an old entry stored at midnight under daylight saving time keeps its day.
5. **Daily rules compare calendar days.** At most 24 hours per Professional per day (LegalDesk 12 RN-187) sums every entry of that Professional on that date. This answers the professionals spec's open question 13 with the obvious intent of the rule.
6. **The Category is not stored on the entry.** It is read from the Professional Period of the entry's month (ADR-0033 §4), so a correction of a period reclassifies its entries.

## Considered options

- **Decimal hours** (Clio, many North American products). Rejected: rounding errors when summing, and LegalDesk 12 and SISJURI v11 both count in minutes or exact UTs.
- **Store the minutes as typed and round only when valuing.** Rejected for now: it would bill differently from LegalDesk 12 for the same entries, and the legacy screens show the rounded time right after saving. It stays possible later, because migrated entries are already unrounded.
- **A timestamp at noon**, as LegalDesk 12. Rejected: a date is what the user means, and it groups and compares exactly on PostgreSQL and Oracle.

## Consequences

- One constant stands in for a Tenant Setting until Tenant Settings exist; the Pre-load does not depend on it.
- Totals are exact integer sums on both databases.
- Changing a Professional Period changes the classification of past entries. Once entries are pre-billed, the Billing slice must refuse period changes that cover pre-billed months (ADR-0033 §4 already says so). *Amended by ADR-0041 §9: such changes are allowed; billed entries keep their frozen Valuation.*
