# Professionals: a Person's role in Time & Expense, with monthly Professional Periods

> **§7 narrowed by ADR-0044:** the Category's Daily Hour Limit is decided there (read through the Professional Period of the entry's month).

Time entries, pre-bills, origination shares and the responsible attorney of a Client or Matter all point at a **Professional** (LegalDesk 12 `CAD_PROFISSIONAL`, SISJURI v11 `RCR.ADVOGADO`). The legacy research (`docs/legacy/professionals-time-mapping.md`) found three facts the model must keep:

- every Professional is a Person (`ID_PESSOA` NOT NULL), and not every Professional is a User, nor every User a Professional;
- a time entry is classified by its **month**: the Professional's Category, office, practice group and partner flag *of that month* decide its value and its managerial allocation. LegalDesk 12 keeps them in a monthly history (`CAD_RESUMOHISTORICO`, rebuilt from SISJURI v11's `RCR.ADVOGADO_ANOMES`; the back office's `CAD_PROFISSIONAL_HISTORICO`);
- the hourly value is the Category's value in the Matter's rate table for that month. No rate lives on the Professional.

## Decision

1. **Professionals and Categories live in the Time & Expense module** (`src/Modules/TimeExpense`), next to the time entries that need them most. Legal keeps Persons, Clients and Matters (ADR-0024).
2. **A Professional is a role of a Person.** `professional.person_id` is a foreign key to Legal's `person` (ADR-0031: raw SQL in the Time & Expense migration, `ON DELETE RESTRICT`, both providers). The name, CPF and e-mail stay on the Person; Time & Expense reads them through a small read interface in `Legal.Contracts` (`IPersonDirectory`) and never reads Legal's tables. A new Person is created through Legal's own API first. When Persons are merged (ADR-0028), Time & Expense moves its Professionals to the kept Person (`IPersonsMergedHandler`). A Person should hold one Professional: a second one is refused on create; migrated or merged duplicates are kept, each with a Data Issue.
3. **Link to Users.** A Professional may carry the sign-in user name (Keycloak `preferred_username`) of the User it is, unique when present. A User without a Professional can't record time. Who may record time on behalf of whom (LegalDesk 12 Work Groups) comes with time entries.
4. **Monthly Professional Periods.** The attributes that classify a month's work are kept as effective-dated periods, not as columns that are overwritten:
   - a period starts on the first day of a month and lasts until the next period starts; there are no gaps and no overlaps by construction, and the first period starts no later than the Professional's start month;
   - today a period carries the **Category**, the **partner flag** and the **expected hours per day**. **Office and practice group** join the period when those entities exist (*owner, 2026-12-01*: both required on every period, ADR-0054 §4); the "technical" flag joins with managerial reports;
   - "the values of month M" is the period with the latest start on or before M (`Professional.PeriodFor`). Time entries will store the Professional and their date only, and read the period when they are valued or reported;
   - editing a versioned value asks "effective from" (a month, default the current one). The change applies from that month onward and replaces any later periods, which the screen warns about. A future month schedules the change. Once time entries exist, changing a period that covers billed or pre-billed months will be refused (that rule comes with them). *Amended by ADR-0041 §9: allowed, because billed entries keep a frozen Valuation.*
5. **Status** is Active or Inactive. Deactivating needs a reason and an end date; reactivating needs a reason. Each change goes to `professional_status_change` with who and when (one history table per entity, ADR-0031 §5).
6. **Categories** are a Tenant Admin list (code, name, active). An inactive Category can't be chosen for a new period; existing periods keep it.
7. **Out of scope here**, each listed as an open question in `docs/specs/professionals.md`: rates and valuation, rate exceptions per Category or Professional, daily hour caps, targets, vacation, absences, remuneration and Work Groups.

## Considered options

- **Professionals inside Legal.** Rejected: Legal would grow into time and billing concerns, and every time entry query would cross modules for its most frequent lookup.
- **Current values only, with an audit log.** Rejected: rebuilding "the Category in March" from an audit log is fragile, and it is the question every valuation and report asks.
- **A monthly row per Professional and month** (SISJURI v11's `ADVOGADO_ANOMES`). Rejected: twelve identical rows a year per Professional, and a job to create them; periods carry the same facts and change only when something changes.
- **Periods with an end month** (LegalDesk 12's `ANO_MES_FINAL`, open row `9999-12`). Rejected: a start-only series can't have gaps or overlaps, which the legacy history has.

## Consequences

- The Professionals list filters and sorts in memory, because the name lives on the Person in Legal. Tenants have at most a few thousand Professionals.
- The Pre-load builds periods from `CAD_RESUMOHISTORICO`, merging consecutive months whose versioned values are the same. Gaps, overlaps and differences from the current record become Data Issues (ADR-0028).
- Legal's Pre-load migrates the Persons behind Professionals too, so the Time & Expense step runs after it.
