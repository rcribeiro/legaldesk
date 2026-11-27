# One PostgreSQL schema per Tenant

In SaaS, each Tenant gets its own PostgreSQL schema in a shared cluster; large or regulated Tenants can pay for a dedicated database, and on-premises installs are a single-Tenant database. We rejected a shared-table model (`tenant_id` + row-level security) despite its lower cost, because one missed filter would expose one law firm's privileged data to another, and because per-schema backup, restore and LGPD deletion map one-to-one onto today's per-customer Oracle schemas and onto ADR-0001's per-Tenant Cutover.

## Consequences

- Schema migrations must be applied across every Tenant schema; tooling must handle hundreds of schemas.
