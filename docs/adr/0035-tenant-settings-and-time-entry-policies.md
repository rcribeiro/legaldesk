# Tenant Settings in the versioned configuration; time entry policies: Billing Increment, Decimal Hours, Daily Hour Limit, future days

Amends ADR-0034 §2 (the Billing Increment becomes a Tenant Setting; "fractional hours" no longer turns rounding off) and extends ADR-0019 (Tenant Settings are part of the Tenant's configuration). Decided by the product owner on 2026-11-29; the legacy research is `docs/specs/time-entries.md` and `docs/specs/professionals.md` (open questions 5, 11 and 13).

Time entries need four firm-level policies that LegalDesk 12 keeps as preferences or Category columns:

- the **Billing Increment** (`UT_QUANT_MINUTOS`, default 10; SISJURI v11 always counts UTs of 10 minutes, `TEMPO_REAL*10` in `TimeSheetF.pas:98`);
- the **Daily Hour Limit** of a Category (`CAD_CATEGORIA.LIMITE_HORAS`, rule `TimesheetEstagiario`), e.g. the 6 hours a day a trainee may work by law (Lei 11.788/2008, art. 10);
- the **Complementary Time Client** (`CLIENTE_TEMPOCOMP`; SISJURI `CLITSLANCFUT`), whose Matters alone accept entries on future days (`TimesheetFuturo.cs:55-72`), and its **Vacation Matter** (`CASO_FERIAS`);
- and, for the Billing slices to come, one way to turn minutes into **Decimal Hours**.

No Tenant Settings mechanism existed. ADR-0034 kept the increment as a constant "until Tenant Settings exist".

## Decision

1. **Tenant Settings live in the Tenant's versioned configuration** (ADR-0019): `ConfigurationDocument.Settings` holds the values that differ from their defaults. A module defines its settings (key `module.camelCase`, type Integer / Boolean / Text / Id, default, range) and checks what the Configuration module can't (records that must exist, settings that depend on each other) through an `ITenantSettingsProvider`. Modules read them with `ITenantSettings.GetAsync`; Tenant Admins change them at `/api/configuration/settings`. **Each change publishes a new configuration version** containing only that change, so it is audited, exported and rolled back like a Layout; a pending draft is left alone and publishing it later is refused as stale (the draft/publish rules of ADR-0019 already do this). The change carries the version read, and a stale one is refused (409).
2. **Time is always rounded up to the Billing Increment** on save, whatever the display format: the "fractional hours" exception of LegalDesk 12 (RN-200 vs RN-201) is not kept. The increment is the Tenant Setting `timeExpense.billingIncrementMinutes`, a whole number of 1 to 60 minutes, default 10. Changing it affects new entries and changed times only; stored minutes never change (ADR-0034 §3 still holds).
3. **One rule for Decimal Hours**: hours = minutes / 60 rounded to **two decimal places, halves away from zero**, computed in integer or `decimal` arithmetic, never floating point, and always from a **total** of minutes (never by summing converted values). This is what LegalDesk 12's reports do (`ROUND(SUM(minutes)/60, 2)`, Objetos.sql:29630). Money is computed from minutes, never from rounded hours. Decimal hours typed by a User convert to the nearest whole minute, halves away from zero, before rounding up to the increment. The rules live once per side, `Durations` (`TimeExpense.Contracts`) and `web/src/features/time-entries/duration.ts`, and both run `tests/conformance/durations.json`.
4. **The Daily Hour Limit is an optional attribute of the Category** (`category.daily_limit_minutes`, 1 to 1,440 minutes; null is no limit), set by Tenant Admins on the Categories list. A save is refused (`over-daily-hour-limit`) when the Professional's entries of that calendar day, the saved one included and counted once, exceed the limit of **the Category in the Professional Period of the entry's month** (ADR-0033 §4). LegalDesk 12 reads the Professional's current Category, which misclassifies past months; that is not carried over. The check runs under the same Professional row lock as the 24-hour rule, so concurrent saves can't pass it together. It applies to everyone for now, Tenant Admins included; an exemption by permission (LegalDesk 12 switches rules off per profile) plugs into `TimeEntryService.IsExemptFromDailyHourLimit` once profiles exist.
5. **Future days are refused except on the Complementary Time Client's Matters** (settings `timeExpense.complementaryTimeClientId` and `timeExpense.vacationMatterId`, which must be one of that Client's Matters). Vacation scheduling itself is a later slice.
6. **The Pre-load maps the legacy values**: `UT_QUANT_MINUTOS`, `CLIENTE_TEMPOCOMP` and `CASO_FERIAS` (general values; LegalDesk 12 allows no profile or User exception for them) by legacy key, and `LIMITE_HORAS` hours to whole minutes rounded down (equivalent for whole-minute entries). Values that can't be mapped are Intentional Divergences, never guesses.

## Considered options

- **A separate `tenant_setting` table saved immediately.** Rejected: a second, unversioned configuration store beside ADR-0019's, with its own audit and export, and settings that can't be promoted from a sandbox with the rest.
- **Editing settings through the configuration draft.** Rejected for the settings screen: an administrator changing the increment would also publish someone else's unfinished Layout work. The draft still carries settings, so a configuration exported and imported as a whole keeps them.
- **Daily caps as Tenant Settings per Category code.** Rejected: the cap belongs to the Category, as in LegalDesk 12, and a setting keyed by a code breaks when the code changes.
- **More decimal places, or banker's rounding, for Decimal Hours.** Rejected: two decimals and halves away from zero match the legacy reports and Oracle's `ROUND`; a Billing slice that needs another precision must supersede this decision, not add a second rule.

## Consequences

- `TimeEntryRules.IncrementMinutes` is gone; `GET /api/time-entries/settings` serves the Tenant Setting, the Complementary Time Client and the Vacation Matter to the Timesheet.
- Tenant Admins get **Administração › Configurações**, the first screen of Tenant Settings; later settings (time zone, closed-Matter tolerance `QTD_DIAS_ENCERRAMENTO_CASO`, cut-off periods) join it the same way.
- A setting that names a record (a Client, a Matter) holds its id, so a configuration promoted from a sandbox to production must have those settings checked; publishing validates them in the target Tenant.
