# A new domain data model, with every migrated row keeping its legacy key

The new database is designed around the domain, not copied from the Legacy Solution:

- one table per concept, replacing the RCR / SSJR / LDESK duplicates kept in step by triggers
- proper types: money as `numeric` plus a currency code, real dates, enums, foreign keys
- reporting read models, period partitioning on large tables, and no scratch `*_TMP` tables

Every migrated row keeps `legacy_source` + `legacy_id`, so support can trace it, Parity Runs can line results up and users can still search by old references. We rejected keeping the legacy structure to simplify migration: it would carry over the duplication, the untyped `NUMBER` columns and the data bugs the programme exists to remove.

## Consequences

- Each entity gets an agent-generated Legacy → New Mapping Spec, built from a live schema dump and checked by reconciliation.
- Data bugs found in the mapping become either an Intentional Divergence or a cleansing rule applied in the source before Cutover.
