# PostgreSQL by default, Oracle 19c and 23ai supported

The new LegalDesk runs on **PostgreSQL** by default: in SaaS, and in on-premises installs unless the customer chooses otherwise. It also runs on **Oracle Database 19c and 23ai**, for on-premises customers who want to keep the Oracle database their DBAs already run and their licences already pay for.

This supersedes the plan's goal of "no Oracle dependency" and amends:
- **ADR-0002:** a Tenant is a PostgreSQL schema, or an Oracle schema (user), in the same way.
- **ADR-0003:** "the database holds data, not logic" applies to both.
- **ADR-0004:** the on-premises package ships PostgreSQL, or connects to the customer's Oracle.
- **ADR-0005:** EF Core with Npgsql, or with Oracle.EntityFrameworkCore.

Oracle's drivers (ODP.NET, `Oracle.EntityFrameworkCore`) are approved despite non-OSI licences: they are free to use, and no OSI-licensed alternative exists for .NET.

## Rules for portable code

- **One model, two providers.** The provider is chosen in configuration (`Database:Provider` = `PostgreSql` or `Oracle`). Each module has one EF migrations set per provider.
- **Oracle runs in 19c compatibility,** so the same SQL works on 19c and 23ai. JSON goes in `CLOB` with an `IS JSON` check, booleans are `NUMBER(1)`, and identifiers are at most 128 characters.
- **Banned in shared code:**
  - **PostgreSQL-only features:** `xmin` (use an explicit version column), `ILIKE` (compare in upper case), `ON CONFLICT` (use `MERGE` on Oracle) and `jsonb` operators in queries (read JSON in the application, or use a provider-specific query behind an interface).
  - **Oracle-only features** in the same way.
  - **Filtered unique indexes:** declared once. Each provider's migration creates them its own way, with a partial index on PostgreSQL and a function-based index on Oracle.
- **Schema per Tenant:** `search_path` on PostgreSQL, `ALTER SESSION SET CURRENT_SCHEMA` on Oracle. Both are set when the connection opens for the Tenant. *(As built, 2026-11-30, efficiency audit §1.1/§7.2.)* The Tenant is never in the connection string: each process has one pool for every Tenant (`TenantDatabase`). On PostgreSQL an interceptor runs `set_config('search_path', …)` on every open and checks the answer; connections opened outside a Tenant context see only a schema that never exists, and Npgsql resets session state when a connection returns to the pool. The pool is always non-multiplexed (multiplexing would share a session between Tenants' commands); the cost is one round trip (~0.1-0.3 ms) per connection open, instead of a pool, idle backends and cold handshakes per Tenant. If the hook fails, the connection is closed before the error propagates, so no query runs on an unknown schema. On Oracle the context sets `CURRENT_SCHEMA` on its first open and keeps that session until it is disposed: a context holds one session from its first query to its end (a request, a Widget's scope, a job), so size Oracle's `Max Pool Size` for concurrent requests plus Widget parallelism (6 per dashboard request) plus the worker. Size the pool per process with `Max Pool Size` in the connection string; a pooler in front (PgBouncer, RDS Proxy) must keep session state per client connection (session mode), since `search_path` is session state.
- **CI runs the whole backend test suite on both databases:** PostgreSQL 18 and Oracle Database Free 23ai (in 19c compatibility). A feature isn't done until both pass.

## Consequences

- The data layer and its tests cost roughly 20–30% more effort, permanently. We accept it because keeping Oracle removes a sales objection for on-premises customers.
- **SaaS stays PostgreSQL only.** We don't operate Oracle for anyone.
- **Database-specific performance work**, such as partitioning and some indexes, is done per provider when needed and tested on both.
