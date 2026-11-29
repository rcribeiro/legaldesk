# Legacy Archive scope: every column of the legacy tables the platform takes over

Supersedes the scope of ADR-0029 ("every table in every legacy schema"). The first full Readiness Scan of a real copy found 2,783 tables, 236 million rows and about 60 GB, mostly logs, backups, trash schemas and other products' tables. That isn't what the platform needs. The intent behind ADR-0029 was to never lose a column of a record the new platform takes over: even when we don't understand a column yet, it must not be left behind at the Cutover.

## Decision

1. **The Legacy Archive keeps every column of every row of the legacy tables the platform takes over.** Logs, backups, temporary tables, trash schemas and other products' tables stay out.
2. **Each module declares its legacy tables** on its Pre-load step (`IPreloadStep.ArchivedTables`). They include:
   - the tables it maps;
   - the child tables of its entities, even ones not mapped yet (e.g. a Client's origination shares);
   - their SISJURI v11 counterparts, which hold back-office-only fields (e.g. multi-payer splits, 2026 IBS/CBS fields).

   Every table its `MappedColumns` reads is archived too. A name without a schema means the LegalDesk 12 schema (`LDESK` by default).
3. **New tables join as modules arrive.** When a module is built, its Mapping Spec lists its legacy tables and the step declares them. The archive then picks them up on the next Pre-load, or the Delta.
4. **A declared table missing from a copy is reported, never fatal.** For example, back-office-only tables don't exist in a front-office-only install. The Readiness Scan lists such tables as `table-not-in-this-database` warnings.
5. **Unchanged from ADR-0029:**
   - values are kept exactly, and BLOBs go to object storage;
   - the run is re-runnable;
   - rows archived must equal rows read;
   - the report shows mapped vs archived-only columns;
   - clean-up happens only by a recorded decision;
   - privacy rules (ADR-0025).

## Consequences

- **Volume follows the product.** It's tens of thousands of rows for Clients and Matters today. When large tables join (time entries, the financial history), bulk loading and comparing in the database become necessary, and get built then.
- **Coverage is meaningful.** It's measured against tables the platform owns, so the archived-only columns are a real backlog, not noise.
- **Dropping the old option.** `LEGACY_ARCHIVE_SCHEMAS` and `--archive-schemas` go away.
