# A runtime configuration engine, built into the foundation

> **Extended by ADR-0044:** Tenant Settings are part of the versioned configuration; each change of settings publishes a new version.

Per-practice flexibility is delivered by runtime metadata, applied instantly and versioned. That metadata covers:

- Dossier Types with profile variants
- Custom Fields and Custom Records (JSONB, indexed where needed)
- Layouts, choice lists and cascading lookups
- field-level permissions
- conditions written in a safe, sandboxed expression language: CEL, chosen in the week-2 spike (ADR-0023)

Tenant admins and implementation consultants edit it in a visual editor in Tenant Admin. Every screen of the product is rendered from this engine from the first module onward.

This replaces LegalDesk 12's approach, which conflicts with ADR-0009 and cannot work in multi-Tenant SaaS:

- the configurator rewrites the compiled `Model.dll` / `ViewModel.dll` by IL and needs an app restart, run by consultants
- 67 hand-written per-type screen classes
- customer-owned physical tables and columns (`LDESK_CUSTOM`, `C_*`)
- dynamic LINQ and SQL in restrictions
- the `SIS_GATILHO` script interpreter

We rejected building the screens first and adding configurability later, because retrofitting it would mean rebuilding every screen.

## Consequences

- An agent-built Configuration Translator converts each Tenant's legacy dictionary records, custom screen classes, custom tables and columns, preferences and profile rules into the new metadata at Cutover. The Readiness Scan lists what cannot be translated, for an explicit decision.
- Tenants never write SQL or code. Behaviour they cannot express in configuration becomes an Automation, a webhook, a standard feature, or is dropped.
- Configuration is exportable as JSON, so it can be tested in a sandbox and promoted to production.
