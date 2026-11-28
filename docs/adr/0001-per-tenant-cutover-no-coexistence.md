# Each Tenant moves by a single Cutover; no coexistence with the Legacy Solution

Customers move from the Legacy Solution to the new platform one Tenant at a time, in a single weekend Cutover: an automated, repeatable Oracle → PostgreSQL data migration, a short read-only parallel check, and a rehearsed rollback. We rejected a strangler approach (old and new modules running side by side for the same Tenant) because it would need bidirectional Oracle ↔ PostgreSQL synchronisation — a cross-database version of the 293-trigger SISJURI v11 ↔ LegalDesk 12 sync we are trying to retire. Consequence: a Tenant can only cut over once every module it uses exists on the new platform.

## Consequences

- A Cutover migrates the Tenant's **full history**, not only open items, so the Legacy Solution never has to stay running for lookups. The migration tool writes through the new domain model and must reconcile record counts and financial totals exactly against the source.

