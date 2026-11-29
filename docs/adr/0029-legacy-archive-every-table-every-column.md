# Legacy Archive: every legacy table, every row, every column

> **Scope superseded by ADR-0030:** the archive holds only the legacy tables the platform takes over, with all their columns. The rest of this ADR still applies.

Mapping Specs (ADR-0016) carry over only the columns a module understands today. Everything else (unmapped columns, whole tables no module has reached, SISJURI v11-only tables) would be lost at the Cutover, and the legacy installation is not used after it. We don't yet know what all of that data is for. So we keep all of it, decide as the product grows, and clean up leftovers once the product is complete. Amends ADR-0016 ("Not carried over" now means "not mapped", never "lost") and ADR-0017.

## Decision

1. **The Pre-load and the Delta copy the whole legacy database into the Tenant's Legacy Archive.**
   - **Scope:** every table in every legacy schema the login can read (LegalDesk 12's `LDESK` and SISJURI v11's schemas). Oracle's own system schemas are excluded.
   - **Content:** every row and every column, with values kept exactly:
     - numbers as their exact decimal text;
     - dates and timestamps in ISO 8601 with their offset;
     - text and CLOBs as they are;
     - BLOBs in the Tenant's object storage, referenced from the row.
   - The archive step runs first, before any module's mapping step.
2. **Storage:** one table per Tenant schema, `legacy_archive_row`. Each row holds:
   - the source schema and table;
   - the legacy key: the primary key columns, or a content hash for tables without a primary key;
   - the row as JSON (`JsonColumn`: `jsonb` on PostgreSQL, a `CLOB` with `IS JSON` on Oracle, per ADR-0026);
   - the row hash;
   - the run that loaded it.

   The row hash is the one ADR-0017's Delta compares.
3. **It is an archive, not the model.** ADR-0016 still holds: features never read the archive for business logic. It feeds later Mapping Specs, which can map from it instead of a fresh legacy copy. Read-only, it backs support and a "Dados do sistema anterior" panel on migrated records.
4. **Every table is accounted for.** For each legacy table, rows archived must equal rows read, or the run fails. The Readiness Scan lists every schema and table with its row count and size, counts only (ADR-0025), so volume surprises appear before the Cutover.
5. **Coverage is visible.** Each Pre-load step declares the legacy columns it maps. The Readiness Scan and the Migration Report (ADR-0028) show, per table and column, whether it is **mapped** or **archived only**. That list is the backlog of legacy data still to understand.
6. **Clean-up is a later, explicit decision.** Once the product is complete, each archived-only table or column is either mapped or declared unused. Archived rows are then removed per table, by a recorded decision (ADR or Intentional Divergence), never silently.
7. **Privacy:** the archive lives in the Tenant's own schema, with the same access rules as the rest of the Tenant's data. Agents and engineering never read it. Their reports carry counts, codes and legacy IDs only (ADR-0025).

## Considered options

- **Map only what modules use.** Rejected: whatever we don't understand yet would be lost at the Cutover.
- **Keep a full legacy database dump next to the Tenant.** Rejected: a dump can't be queried from the product, can't be reconciled row by row, and would need a legacy-shaped database kept alive on every installation.
- **Copy the legacy tables as they are into the Tenant schema.** Rejected: that would bring legacy structure into the new database, which ADR-0016 rejects. The archive is one generic table that can be dropped table by table.

## Consequences

- Storage per Tenant roughly matches the legacy database size until the clean-up. Large tables (timesheets, audit and sync logs) are archived in batches with bulk inserts, and their volume shows in the Readiness Scan.
- The archive step must stream rows; it can't hold a table in memory. It must also be re-runnable: a row is matched by its legacy key and updated when its hash changes.
- The Delta becomes "archive the rows whose hash changed, then re-run the mapping steps for them".
