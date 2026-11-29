# Migrate every row: Data Issues, the Migration Report and merging Persons

> **Amended by ADR-0035:** a merge never loses a name (merged names become Other Names, Parties keep their Name as Filed), Contact Points move with their ids, and every new role ships its merge handler.

The first Readiness Scan of a real copy (Juritis, 2026-11-28) would have left 20 Clients and 1,597 Matters behind because 54 Persons had a missing or invalid CPF/CNPJ, and 176 Persons shared a CPF/CNPJ with another. Customers do not clean up legacy data before a **Cutover**, and they should not have to: it is their data and their decision, before or after the Cutover. Supersedes the "unique per Tenant" tax ID rule of ADR-0024 and amends how ADR-0017's Pre-load and Delta treat imperfect rows.

## Decision

1. **Every legacy row is migrated.** A row stays behind only when it cannot exist in the new model. Today that is a Client or Matter still on a temporary negative code (never synced to SISJURI v11). Those rows block the Cutover and must be fixed in the legacy system before it.
2. **Imperfect rows carry a Data Issue** instead of being skipped. A Data Issue holds:
   - the record and its legacy ID;
   - a stable code, e.g. `invalid-tax-id`, `missing-tax-id`, `possible-duplicate`, `close-date-inferred` or `payor-fallback-to-client`;
   - the legacy value where one exists (an invalid CPF is kept in the Data Issue, not in the field).

   The record is saved as far as the model allows. An invalid tax ID is left empty, a missing name becomes `(sem nome)`, and an inferred date is used.
3. **The customer owns their Data Issues.** They appear:
   - on the record, as a visible notice;
   - in a Tenant Admin list with counts per code, filters and an Excel export;
   - as a "Com pendências" filter on lists;
   - as a count on Home.

   A Data Issue resolves itself when the record is saved valid. A Tenant Admin can also accept one as it is, with a reason. Data Issues live in the Tenant's own schema, so they may show personal data to the Tenant's Users.
4. **Migration never merges Persons.** Rows sharing a CPF/CNPJ are migrated as separate Persons, each with a `possible-duplicate` Data Issue.
   - The database no longer enforces a unique tax ID.
   - The application still refuses a tax ID that another Person already has when a User **creates a Person or changes its tax ID**, offering the existing Person (ADR-0024's "use the existing person").
   - Editing a migrated duplicate without touching its tax ID is allowed.
5. **The customer merges Persons with a built-in tool,** at any time before or after the Cutover.
   - They choose the Person to keep and, field by field, which values to keep. Addresses and contacts are combined.
   - Every role and reference moves to the kept Person: Clients, Payors and, as modules arrive, anything else. Modules react to a `PersonsMerged` event published from `Legal.Contracts`.
   - The merged Person stays as a tombstone pointing to the kept one, with its legacy key, so a later Pre-load or the Delta resolves it instead of recreating it.
   - The merge is written to the history of both Persons and can't be undone. The history shows what came from where.
   - Merging resolves the `possible-duplicate` Data Issues it settles.
6. **Every legacy row is accounted for.** Each run classifies every row read as either migrated or not migrated with a blocking reason.
   - **The count check:** per legacy table, rows read must equal rows migrated plus rows not migrated, or the run fails.
   - **The read-back:** after loading, the tool reads the new database back and compares totals with the legacy ones (open/closed, confidential, blocked, Matters per Client). The results form the reconciliation.
7. **The Migration Report goes to the customer at the Cutover.** It holds:
   - the reconciliation;
   - Data Issues by code, linking to the list in the product;
   - the mapping rules that differ from the legacy behaviour (the Intentional Divergences, approved by the Domain Expert).

   The customer signs it and decides, per code, whether to clean up before or after the Cutover. Each run's summary is stored in the Tenant so the product can show it.
8. **Unchanged:** reports shared with engineering and AI agents still hold only counts, codes and legacy IDs (ADR-0025).

## Considered options

- **Merge duplicates during migration**, keeping the row a Client uses. Rejected: the customer could not see or undo what was dropped from the other rows, and the same CPF typed on two different people would be merged silently.
- **Leave imperfect rows behind until the customer fixes them.** Rejected: in practice it does not happen before a Cutover, and it would leave Clients and Matters out of the new platform.

## Consequences

- Every module's Pre-load step writes Data Issues through `DataIssues.Contracts` rather than skipping rows. Its Readiness Scan reports blocking problems separately from Data Issues.
- Tax ID uniqueness moves from a database index to an application rule, on PostgreSQL and Oracle alike (ADR-0026).
- Every module that references a Person must handle `PersonsMerged`; `tests/Architecture.Tests` can check that each one subscribes.
