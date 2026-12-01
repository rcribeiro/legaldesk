# Clients and Matters reference Professionals: Legal owns the columns, Time & Expense adds their foreign keys

**Status:** Accepted 2026-11-30 (product owner: option C). Amends ADR-0031 §2-3 (who writes a cross-module foreign key). The product owner decided on 2026-11-30 that the Responsible Partner, Requesting and Originating Professionals and the Matter Reviewer (`docs/legacy/field-gap-analysis.md` §4) reference the **Professional** record itself, not its Person.

## The problem

- Clients and Matters live in **Legal**; Professionals and Categories in **Time & Expense** (ADR-0033). Time & Expense already references Legal: `professional.person_id → person`, `time_entry.matter_id → matter` (`Professionals` and `TimeEntries` migrations; `ModuleOrderTests.Professionals_and_Time_Entries_reference_Legal_so_Legal_comes_before_TimeExpense`).
- ADR-0031 lets a module declare a foreign key to another module's table **in its own migration**, and requires the referenced module to be migrated first. A `matter.responsible_professional_id → professional` key written by Legal would need Time & Expense migrated before Legal, which it can't be: each module would wait for the other.
- The Pre-load has the same order: Clients and Matters (step 100) before Professionals (step 200).

## Options

| | Option | For | Against |
|---|---|---|---|
| A | **Move Professionals and Categories to a module registered before Legal** (a "Staff" platform module) | Ordinary foreign keys, both ways sorted | A Professional is a role of a Person (ADR-0024), and Persons live in Legal: the new module would itself need Legal first. It only works if Persons move too, out of Legal into a Parties module, the largest change of all (Persons, addresses, Contact Points, merges, Data Issues, the Clients list's joins) |
| B | **Move Professionals, Categories and Professional Periods into Legal** | Every foreign key inside one module; lists can join the Professional's Person and sort by name | Supersedes ADR-0033 and the slices built on it. The tables already exist in every Tenant schema, created by Time & Expense's migrations, so ownership must be handed over: Legal's model takes the tables without creating them on existing schemas, and Time & Expense's released migrations would still create them on new schemas before Legal could. Work Groups, Cut-off exemptions, Hours Targets and every Time & Expense query stay behind, reading Professionals through a contract they used to own. Legal grows into "everything about people" |
| C | **Legal owns the columns; Time & Expense's migration adds their foreign keys** | No code moves; the database still refuses a missing Professional; ADR-0033 stands; the order works for new and existing schemas (Legal adds the columns, Time & Expense, migrated after, adds `fk_matter_responsible_professional` etc. once `professional` exists) | A constraint on a Legal table is written by another module's migration, which ADR-0031 didn't foresee; Legal's lists can't join Professional names (ADR-0007) |
| D | **Soft reference** (Legal stores the id, the application checks it, a nightly integrity check reports orphans) | Simplest | ADR-0031 already rejected checks after the fact for billing data: the Responsible Partner drives review and billing |

## Decision

**Option C.**

1. **Columns in Legal.** `client.responsible_professional_id`; `matter.responsible_professional_id`, `matter.requesting_professional_id`, `matter.originating_professional_id`, `matter.reviewer_professional_id` (nullable uuid). They are mapped in Legal's model as plain ids, never as navigations to another module's entity, and indexed (the list filters and "Meus casos" in the Matter picker read them).
2. **Foreign keys from Time & Expense.** A Time & Expense migration (PostgreSQL and Oracle) adds `fk_<table>_<column>` `ON DELETE RESTRICT` onto those columns with raw SQL, like its existing keys to `matter` and `person`. Professionals are never deleted (ADR-0031 §1), so the restriction never blocks a normal operation.
3. **ADR-0031 §2-3 amended:** when the referenced module is migrated *after* the referencing one, the referenced module's migration adds the constraint, and the column's XML comment in the earlier module names that migration. `ModuleOrderTests` gains a check that every Legal column ending in `_professional_id` has its constraint once all modules are migrated, so a new column can't be left without one.
4. **What Legal checks through contracts.** A new `IProfessionalDirectory` in `TimeExpense.Contracts` (Legal may reference it: the project graph stays acyclic, Legal → TimeExpense.Contracts → Legal.Contracts) answers, for an id and a day, whether the Professional is active and may hold the role: a partner or a reviewer for the Responsible Partner and the Matter Reviewer, in the Professional Period of that day (ADR-0033 §4); any active Professional for the others. It also returns names and initials for a set of ids, for screens and exports.
5. **Lists.** Clients and Matters filter by these Professionals (`in`/`notIn` on the ids, the Professional picker giving the ids) and show their names, resolved for each page or export batch through `IProfessionalDirectory` (one call per page). They **don't sort** by a Professional's name until a read model exists, exactly like the Professional column of the Time entries list (`docs/ux/list-parity.md`).
6. **Pre-load.** A Legal step **after** Professionals (order 205) maps `SOCIO_RESPONSAVEL`, `ID_PROFISSIONAL_RESP`, `ID_PROFISSIONAL_SOLIC`, `ID_PROFISSIONAL_ORIGINADOR`, `ID_PROFISSIONAL_REVISOR` (and the SISJURI `NOME`, `PASCORIGINADOR`, `REVISOR`) from the Legacy Archive by legacy key, through `IProfessionalDirectory`. A legacy value with no Professional (exit-dated is fine; missing is not) leaves the column empty and raises a Data Issue on the Client or Matter with the legacy value (ADR-0028), never a skipped row.

## Why not B

B is the cleaner model if Legal were starting today, and the only one that lets lists sort by the Responsible Partner's name in SQL. But it supersedes an accepted ADR, hands over tables that already exist in every schema (and that released Time & Expense migrations still create on new ones), and moves code that five merged or open slices depend on, for one capability (sorting by a person's name) that list-parity already accepts as missing for Time entries. If sorting by Professional becomes necessary, a read model (a name column in Legal refreshed through a contract event) adds it without moving anything.

## Consequences

- *Note (owner, 2026-12-01):* a Professional always has an Office and a Practice Group (required on every Professional Period; `docs/specs/pilot-fields.md` §3), so a Client's or Matter's Professional always has the Office whose calendar counts their days (ADR-0054 §4).

- One Time & Expense migration per new Professional column in Legal; the comment on the column says so, and `ModuleOrderTests` enforces it.
- `IProfessionalDirectory` becomes the way any earlier module reads Professionals (Billing, registered later, may still use foreign keys the ordinary way).
- On a Tenant created from scratch, Legal's columns exist before their constraints, for the length of one provisioning run; no row can be written in between.
