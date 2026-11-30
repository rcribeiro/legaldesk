# Foreign keys across modules, for records that are never deleted

> **Amended by ADR-0051:** when the referenced module is migrated *after* the referencing one (Legal's columns that reference a Professional, in Time & Expense), the referenced module's migration adds the constraint, and the column's comment in the earlier module names that migration. `ModuleOrderTests` checks that no such column lacks its key.
>
> **Amended by ADR-0035:** Contact Points (addresses, e-mails, phones, Social Profiles) are archived, never deleted, so other modules may reference them with a foreign key.

Amends ADR-0007. Modules talk only through Contracts and own their tables, but all of a Tenant's tables live in one schema (ADR-0002). A time entry pointing at a Matter, or an address pointing at a Municipality, would otherwise rely on application checks alone: a bug, a migration or a manual SQL fix could leave it pointing at nothing. Billing data must not.

## Decision

1. **A module may declare a foreign key to another module's table** when the referenced records are **never deleted**. Today these are:
   - Persons, Clients and Matters: they are closed or deactivated, and a merged Person stays as a tombstone (ADR-0028);
   - Professionals (when built);
   - reference data such as Municipalities (ADR-0032).
2. **The foreign key is `ON DELETE RESTRICT`.** It is written in the referencing module's migration with raw SQL, since EF can't reference another DbContext's entity, and is named `fk_<table>_<referenced table>`. The referencing module still uses only the other module's Contracts in code.
3. **Migration order follows dependencies.** The referenced module must be migrated first: `ModuleRegistration` lists modules in dependency order, and `TenantProvisioner` migrates them in that order. With the first cross-module foreign key, a test is added that fails if a module's migration references a table whose module comes later.
4. **Business state stays in the application.** A foreign key proves a Matter *exists*. Whether it is closed, or has time entries blocked, is checked through the owning module's Contracts when saving.
5. **Inside a module, every reference has a foreign key** (ADR-0016). A polymorphic reference (`entity_type` + `entity_id`) is avoided in favour of one table per referenced entity. Data Issues are the documented exception: a cross-cutting flag that points at any record, kept consistent by its owning modules.

## Considered options

- **No database foreign keys between modules** (the earlier reading of ADR-0007). This keeps a later split of a module into its own database easy. Rejected: with three engineers and light on-premises installs, that split is unlikely, and integrity of legal and billing data matters more.
- **A nightly integrity check instead of foreign keys.** Rejected: it finds damage after the fact instead of preventing it.

## Consequences

- **Splitting is harder:** extracting a module into its own database would mean replacing its foreign keys with events and checks first.
- **Renames are coordinated:** renaming a referenced table requires the referencing modules' migrations to follow, in the same PR.
- **Migrated data must respect the keys:** a legacy row that points at a missing record either becomes a Data Issue on a placeholder (decided per entity in its Mapping Spec) or is a blocking problem.
