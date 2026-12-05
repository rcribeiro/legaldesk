# LegalDesk 2027 — Tech stack and deployment

> Moved here on 2026-12-05 from the product owner's Claude Doc "LegalDesk 2027 — Tech stack and deployment"; this file is now the source, kept in step with [the Portuguese version](tech-stack.pt-BR.md). The ADRs ([index](../adr/README.md)) are authoritative; this is their readable summary. [Docs hub](../README.md).

## At a glance

LegalDesk 2027 is one modular monolith in C#/.NET 10 with a React front end. It runs on PostgreSQL, or on a customer's own Oracle, and ships as the same Linux containers for the AWS SaaS and for on-premises installs. The application is built and tested on both databases on every change. The production packaging (cloud infrastructure as code, Helm charts, release images, the on-premises installer) is designed in the ADRs but not built yet; see Readiness.

| Layer | Choice (version in use) | Why, in one line | ADR |
| --- | --- | --- | --- |
| Backend | C# on .NET 10 LTS, ASP.NET Core, EF Core 10 | The team reviews C# fastest, and LegalDesk 12's C# rules and tests stay usable as reference | 0005 |
| Structure | Modular monolith: API host + worker host from the same code | 3 engineers and light on-premises installs; module walls keep a later split possible | 0007 |
| Database | PostgreSQL 18 by default; Oracle 19c/23ai supported | Free and portable for SaaS; Oracle removes an objection from on-premises customers | 0026 |
| Tenancy | One database schema per Tenant | One missed filter can never expose one firm's data to another; backup, restore and deletion per firm | 0002 |
| Front end | React 19, TypeScript 6, Vite 8, shadcn/ui, Tailwind 4 | No paid UI licence (Kendo), modern look from juriTIs DS Core, written mostly by AI agents | 0006 |
| Identity | Keycloak 26 (sign-in, MFA, SSO); permissions in the platform | Proven open-source identity without owning security-critical sign-in code | 0010, 0036 |
| Configuration | Runtime configuration engine, CEL expressions, one Automation engine | Tenants differ by configuration only: no per-customer code | 0009, 0019, 0020, 0023 |
| Files | S3 API (AWS S3 in SaaS; SeaweedFS locally and on-premises) | One storage interface everywhere | 0012, 0004 |
| Reports | Telerik Reporting (existing licence) | Migrates LegalDesk 12 `.trdp` reports and keeps the web designer | 0005 |
| Packaging | Linux containers: Kubernetes for SaaS, Docker Compose or k3s on-premises | One artifact, only configuration differs | 0004 |
| SaaS cloud | AWS `sa-east-1` (EKS, RDS for PostgreSQL, S3) | Data stays in Brazil; only services with portable equivalents | 0011, 0012 |
| Infrastructure | OpenTofu, Helm, Argo CD (GitOps) | Nothing in production changed by hand | 0018 |
| Quality | GitHub Actions; xUnit v3 + Testcontainers on PostgreSQL and Oracle; Playwright e2e | The same commands run on laptops, agents and CI | 0013, 0026 |

## Architecture

```mermaid
flowchart TB
  subgraph channels["Channels"]
    web["Web app<br/>React, 3 languages"]
    rest["Public REST API<br/>webhooks, planned"]
    mcp["MCP server<br/>AI clients, planned"]
    outlook["Outlook add-in<br/>later"]
  end
  subgraph backend["LegalDesk backend: one .NET 10 codebase"]
    apihost["API host<br/>ASP.NET Core, short requests"]
    worker["Worker host<br/>Pre-bill batches, big exports"]
    business["Business modules<br/>Legal · Time and Expense<br/>Billing · Receivables · Accounting Export"]
    platformmods["Platform modules<br/>Identity · Configuration<br/>Automation · Calendar · Jobs …"]
  end
  keycloak["Keycloak<br/>sign-in, MFA, SSO<br/>Entra ID, Google, SAML"]
  db[("PostgreSQL 18 or Oracle 19c/23ai<br/>one schema per Tenant:<br/>platform · tenant_a · tenant_b …")]
  files[("File storage, S3 API<br/>Amazon S3 or SeaweedFS<br/>one folder per Tenant")]
  external["External services<br/>BrasilAPI, PTAX, SMTP<br/>NFS-e, banks: later"]
  channels --> backend
  backend -->|tokens checked by the API| keycloak
  backend --> db
  backend --> files
  backend --> external
```

*Modules call each other only through their Contracts. The same containers run in SaaS (Kubernetes) and on-premises (Docker Compose or k3s).*

Web, API, AI and Outlook clients all reach the same backend. The API host answers requests and the worker runs long jobs, and both are built from the same modules. Each firm's data lives in its own database schema and its own storage folder.

## Backend: C#/.NET 10, one modular monolith

The backend is one .NET 10 LTS solution that builds two processes: the **API host** (ASP.NET Core) and the **worker host** for background jobs. Both are composed from the same modules, listed in `ModuleRegistration.cs`.

**Modules.** Business modules live in `src/Modules` (Legal, Time & Expense, Billing, Receivables & Payables, Accounting Export). Platform modules live in `src/Platform` (Tenancy, Identity, Configuration, Automation, Calendar, Localities, Storage, Jobs, Exports, Notifications, Audit, Data Issues, Dashboard, Indicators, Migration, Messaging). Each module has Domain, Application, Infrastructure and Api folders plus a `.Contracts` project. Another module may reference only the `.Contracts` project; an architecture test fails the build otherwise.

**Data access.** EF Core 10, with Npgsql for PostgreSQL and `Oracle.EntityFrameworkCore` for Oracle. Each module owns its tables through its own DbContext. Business rules live in C# only, never in triggers or stored procedures (ADR-0003).

**Background work.** The worker claims jobs from a durable queue table in each Tenant's schema (`worker_job`). It runs Pre-bill emission, large exports and other long work, so web requests stay short. We built this small queue instead of buying Hangfire Pro, and it runs the same on both databases.

**Why C# and not TypeScript end to end.** AI agents write both equally well. The limit on our throughput is how fast 3 engineers can review agent-written code, and they review C# fastest. LegalDesk 12's C# business rules and tests also stay usable as a reference (ADR-0005).

**Why a monolith and not microservices.** With 3 engineers, and on-premises installs that must stay light (API, worker, web, database, Keycloak), the cost of running many services outweighs the benefit. Strict module walls keep a later split possible if one module ever needs to scale alone (ADR-0007).

```mermaid
flowchart LR
  s1["1. Sign in with Keycloak<br/>the token names the Tenant<br/>MFA or the firm's SSO"]
  s2["2. API checks the token<br/>ASP.NET Core JWT bearer<br/>finds the Tenant in the catalog"]
  s3["3. Pick the Tenant schema<br/>set on every connection opened<br/>search_path / CURRENT_SCHEMA"]
  s4["4. Check the Permission<br/>from the Active Profile<br/>403 when it is missing"]
  s5["5. Module service runs<br/>business rules in C# only<br/>other modules via Contracts"]
  s6["6. EF Core reads and writes<br/>only that Tenant's tables<br/>a version column guards edits"]
  s1 --> s2 --> s3 --> s4 --> s5 --> s6
```

*Every request runs inside one Tenant schema and one Active Profile. A connection with no Tenant sees an empty schema, never another firm's data.*

The Tenant comes from the signed token, never from the URL or the request body. The schema is set when the connection opens, so a query cannot reach another firm's tables even if a filter is missing.

## Data: PostgreSQL by default, Oracle supported, one schema per Tenant

Every Tenant (law firm) gets its own database schema. In SaaS the schemas share one PostgreSQL cluster, a large or regulated Tenant can pay for a dedicated database, and an on-premises install holds a single Tenant. A shared catalog schema, `platform`, lists the Tenants.

**Why a schema per Tenant (ADR-0002).** A shared-table model with a `tenant_id` column is cheaper, but one missed filter would show one firm's privileged data to another. Per-schema backup, restore and LGPD deletion also map one-to-one onto today's per-customer Oracle schemas and onto the one-weekend Cutover per firm. The cost is that every migration runs across every Tenant schema; `make migrate` and the release tooling do that.

**Why PostgreSQL, and why Oracle too (ADR-0026).** PostgreSQL is free, runs everywhere, and has managed services on every cloud. Oracle 19c and 23ai are supported because many on-premises customers already pay for Oracle and have DBAs who know it. The SaaS itself never runs Oracle.

**What supporting both costs.** About 20–30% more effort on the data layer, permanently. The rules that make it work:

- **One model, two providers.** Every schema change ships two EF migrations, one per database.
- **Portable SQL only in shared code.** No `xmin`, `ILIKE`, `ON CONFLICT` or `jsonb` operators; no Oracle-only features either. Concurrency uses an explicit version column.
- **Oracle in 19c compatibility,** so one script works on 19c and 23ai.
- **The whole backend test suite runs on both** PostgreSQL 18 and Oracle Database Free 23ai in CI. A feature is not done until both pass.

**No business logic in the database (ADR-0003).** No business triggers or stored procedures. The database enforces integrity only: keys, foreign keys, unique indexes, and CHECK constraints on enum and range columns.

**Performance rules.** Lists page with keyset cursors, never OFFSET over a whole table (ADR-0048). Hot endpoints have query budgets that tests assert and that may only go down. Every Spec has a "Volumes and performance" section, with rows per Tenant now and in 5 years, before code starts.

**Database diagrams.** Every table, column, key and cross-module foreign key, by module: [database/README.md](database/README.md). They are generated from the migrated schema by `make db-diagram`, and CI fails when a schema change does not commit them.

**Legacy data.** Each migrated row keeps its legacy source and id, so the Pre-load can run again safely (ADR-0016, ADR-0017). Every row and column of the legacy tables the platform takes over is also copied into a per-Tenant Legacy Archive (ADR-0029, ADR-0030).

## Front end: React, TypeScript, Vite, shadcn/ui

The web app is a single-page React 19 app in TypeScript 6, built by Vite 8. Its components come from shadcn/ui (Radix primitives with Tailwind CSS 4), themed from the juriTIs DS Core design system. Pages are declared once in a route table and loaded on demand, so the code every page loads at startup stays under a 170 kB (gzip) entry budget that lint enforces.

**Why this stack (ADR-0006).**

- **Not Vue 3 (LegalDesk 12's front end):** it is tied to a paid Kendo UI licence.
- **Not Angular with PO UI (TOTVS's library):** it carries TOTVS's identity and looks like a corporate ERP, not the modern, simple product we want.
- **React with shadcn/ui:** components are copied into our repo, not rented from a vendor. AI agents, who write most of the UI, know it best.

**Libraries in use.** React Router 8 for navigation, TanStack Virtual for long lists, Recharts for dashboard charts, `@bufbuild/cel` to evaluate Conditions in the browser.

**Rules every screen follows.**

- **Look and accessibility:** colours come only from DS tokens, light and dark, and lint checks WCAG 2.2 AA contrast in both themes.
- **Three languages:** text is never hard-coded. Every message exists in pt-BR, en and es, or TypeScript refuses to compile.
- **Learnability:** every Feature ships its Feature Guide (help text in three languages), a Guided Tour per page and field help. CI fails a page with no guide or tour (ADR-0013).
- **Interaction patterns:** screens follow our own patterns (filter chips, status tabs with counts, row actions). Disabled actions say why. Browser `alert` and `confirm` are banned.

## Identity and access: Keycloak signs Users in, the platform decides what they may do

Keycloak 26 handles authentication only. The platform's Identity module handles authorization, with each Tenant's Profiles and Permissions stored in that Tenant's own schema (ADR-0010, ADR-0036).

| Concern | Owner | What it covers |
| --- | --- | --- |
| Who you are | Keycloak | Passwords, MFA, SSO with the firm's Entra ID, Google or SAML provider, tokens for the web app and the public API, the `tenant` claim, themed sign-in pages (ADR-0050) |
| What you may do | Platform (Identity module) | Profiles, their Permissions, which Users hold which Profiles, the Active Profile the User picked for the session |
| Sensitive fields | Platform | Without the read Permission (amounts, CPFs, rates) a field is left out of the API, filters, exports and dashboards |
| Staff access | Keycloak, separate realm with MFA | Legal Desk staff sign in to the Operations Console |

**Every endpoint checks a Permission, never a Keycloak role.** An architecture test keeps realm roles out of authorization code. The one exception is a safety net: a User with the Keycloak role `tenant-admin` always holds the Administrator Profile, so a firm can never lock itself out.

**Why permissions are not Keycloak roles.** A Tenant Admin would need Keycloak admin rights, and roles are realm-wide while Profiles belong to one Tenant. Switching the Active Profile, as LegalDesk 12 users do, would need a new token. On-premises installs would also drift from the SaaS.

**Why Keycloak and not our own sign-in.** It is open source and self-hostable, and ships as one more container in both SaaS and on-premises installs. Building sign-in with ASP.NET Core Identity and OpenIddict would save a container but leave us owning security-critical code.

**Still to build:** creating and inviting Keycloak accounts from the app (a Setup Checklist step). Today accounts are created in Keycloak, and a Tenant Admin can assign Profiles to a sign-in name before the User's first visit.

## Configuration, expressions and Automations: no per-customer code

Tenants differ only by configuration, Automations, the API and webhooks; there is never code written for one customer (ADR-0009). This replaces LegalDesk 12's per-customer DLL generation.

**The configuration engine (ADR-0019, ADR-0044).**

- **What it holds:** Custom Fields, Custom Records, Layouts, choice lists and field-level rules, plus Tenant Settings.
- **How it changes:** it is versioned. A Tenant Admin edits a draft, publishes it, and can roll back to an earlier version.
- **How modules plug in:** a module makes an entity configurable by registering it with the engine. Layout rules then run identically on the server, before a save, and in the browser, as the User types.

**CEL for Conditions and Formulas (ADR-0023).** Every Condition and Formula a Tenant writes is in CEL, the Common Expression Language. It runs with the `Cel` library on the server and `@bufbuild/cel` in the browser, and a shared conformance suite keeps the two in agreement. We chose it over JsonLogic after a spike with 28 cases taken from the legacy system:

|  | CEL | JsonLogic |
| --- | --- | --- |
| Cases passing in both browser and server | 26 of 28 | 23 of 28 |
| Browser and server disagree | 0 cases | 3 cases, all on money |
| Misspelled field | Error | Silently false |
| Text compared with a number | Error | Silently converted |

CEL has no decimal type, so a money Formula must end with an explicit rounding function (half-up, or ABNT NBR 5891). A Condition never runs SQL or calls a service.

**One Automation engine (ADR-0020).** Event, then condition, then actions, with every run logged and loop protection built in. We dropped a general scripting language: it caused the recursion and swallowed-error bugs listed in LegalDesk 12, and it cannot be supported safely in a multi-Tenant SaaS.

## Platform services

These are shared services that every module uses through a small interface. That way the same code runs on AWS, on another cloud or on a customer's server.

| Service | How it works | Why |
| --- | --- | --- |
| Files (ADR-0012) | `IFileStore` keeps each Tenant's files under `tenants/{slug}/` through the S3 API (AWS SDK): Amazon S3 in SaaS, SeaweedFS locally and on-premises | S3 is the de-facto standard API; SeaweedFS replaced MinIO, whose repository was archived in 2025 |
| E-mail | Notifications sent with MailKit over SMTP; Mailpit catches every message locally | Free, works with any provider (Amazon SES, the customer's own SMTP server) |
| Background jobs (ADR-0047) | Durable `worker_job` queue per Tenant, run by the worker host | Long work (Pre-bill batches, large exports) never blocks a web request; no paid Hangfire Pro |
| Exports (ADR-0048) | Every list export is audited. Up to 10,000 rows it runs in the request; larger ones (up to 1,000,000) run in the worker and download by a short-lived signed link | No browser or server runs out of memory; the firm sees who exported what |
| Reports (ADR-0005) | Telerik Reporting on .NET for Linux (SkiaSharp) | Existing licence; migrates LegalDesk 12 `.trdp` reports and keeps the web designer. Not integrated yet |
| Caching | Only through `BoundedCache`: every entry has a size and an expiry, and keys start with the Tenant schema | No cache can grow without limit or leak across Tenants; a change shows at once on every instance |
| Calendar (ADR-0054) | Business days per Office from firm holidays and IBGE municipalities | Due dates and deadlines use one rule everywhere |
| Audit, Data Issues, Migration Report | History of changes, problems found while migrating, the record of every Pre-load | Every migrated value is traceable to its legacy source |

## Integrations and AI

Every channel reaches the same backend through the same rules: the web app, the public REST API with webhooks, the MCP server for AI clients, and later the Outlook add-in. No channel has its own business logic.

| Integration | Purpose | Status |
| --- | --- | --- |
| BrasilAPI (ADR-0027) | Look up a company by CNPJ when registering a Client | Built |
| Central Bank PTAX | Exchange rates for foreign-currency billing | Built |
| LEDES e-billing (ADR-0037, ADR-0038) | UTBMS code sets on Time Entries; one writer per LEDES format | Code sets built; files with invoices (M5) |
| NFS-e Padrão Nacional, IBS/CBS | Service invoices and the new consumption taxes | Planned (milestone 6) |
| Boleto/CNAB, PIX, bank reconciliation | Receivables | Planned |
| Public REST API + webhooks (ADR-0009) | Integrations by customers and partners | Planned |
| MCP server (ADR-0022) | Claude or other AI clients act for a User, with that User's own Permissions, signed in through Keycloak OAuth; the Tenant Admin turns it on | Planned |
| Help Assistant (ADR-0046) | Answers Users' questions only from the Feature Guides and the Help Reference | Planned; the guides it reads are written with every Feature now |

**Data residency for AI (ADR-0011).** The Help Assistant's documentation level is on by default because it sends only the documentation and the question, never Tenant data. Every other AI feature is opt-in per Tenant and needs the Tenant's explicit consent, because data leaves the platform.

## Engineering and quality

The same commands run on a laptop, in an AI agent's worktree and in CI. `make up seed` starts the stack, and `make lint test e2e` runs what CI runs. The dev container brings the whole toolchain (.NET 10 SDK, Node, Playwright).

| Check | Tooling | What it guarantees |
| --- | --- | --- |
| Backend tests | xUnit v3, ASP.NET Core test host, Testcontainers | Every API and rule tested against a real database, not mocks |
| Both databases | Same suite on PostgreSQL 18 and Oracle Free 23ai, in 3 parallel PostgreSQL shards and 10 Oracle shards | Portable data code (ADR-0026) |
| End-to-end | Playwright on the full Docker Compose stack | Screens, sign-in and every Guided Tour work in a browser |
| Architecture tests | Tests over the compiled modules | Modules use only each other's Contracts; no Keycloak role checks; registration order |
| Query budgets | `[QueryBudget]` tests against `tests/budgets.json` | Hot endpoints cannot get more expensive unnoticed |
| Conformance | Shared JSON cases run by both C# and TypeScript | Expressions, Layout rules and durations agree on server and browser |
| Feature Guides (ADR-0013) | CI script over every route | No page without its guide, tour and field help in three languages |
| Lint | ESLint, `dotnet format`, contrast check, bundle budget | Style, accessibility (WCAG 2.2 AA) and page weight |

**How the code is written.** AI agents (Claude Code) write most of the code: one task per git worktree and branch, small PRs linked to their Linear issue. Engineers specify the work and review it. Each PR gets an independent review before merge, and merges only when every check passes. Conventions live in `CLAUDE.md`, the ADRs, the glossary and the Specs, so every agent works from the same rules.

## Deployment targets: AWS SaaS, on-premises, GCP and other clouds

One build runs everywhere as Linux containers, and only configuration differs (ADR-0004). AWS is the official SaaS (ADR-0012). On-premises is a first-class target, and the design keeps GCP and other clouds open, because the core platform uses only services with portable equivalents: Kubernetes, managed PostgreSQL and S3-compatible storage. No Lambda, DynamoDB or other AWS-only service is allowed in the core.

```mermaid
flowchart TB
  release["Release: the same container images and Helm charts<br/>API · worker · web · Keycloak, built once per release"]
  subgraph aws["AWS sa-east-1 (SaaS): official, data in Brazil"]
    aws1["EKS: app + Keycloak"]
    aws2["RDS PostgreSQL + replica"]
    aws3["S3 and Secrets Manager"]
    aws4["Argo CD, GitOps"]
  end
  subgraph onprem["On-premises: the customer's own server"]
    op1["Docker Compose or k3s"]
    op2["PostgreSQL or the customer's Oracle"]
    op3["SeaweedFS, SOPS secrets"]
    op4["Update tool + rollback"]
  end
  subgraph other["GCP, Azure or OCI: possible, not yet tested"]
    ot1["GKE, AKS or OKE"]
    ot2["Managed PostgreSQL"]
    ot3["S3-compatible storage"]
    ot4["New OpenTofu module"]
  end
  release -->|continuous, by Release Ring| aws
  release -->|monthly stable release| onprem
  release -->|same charts| other
```

*Only configuration differs; no AWS-only services in the core platform.*

The AWS SaaS is the official target and gets every release continuously. On-premises installs get a monthly stable release from the same charts. Other clouds need only a new infrastructure module, not application changes.

| Component | AWS SaaS (official) | On-premises | GCP (possible, not yet tested) | Azure / OCI (possible, not yet tested) |
| --- | --- | --- | --- | --- |
| Containers | EKS | Docker Compose or k3s on the customer's Linux server | GKE | AKS / OKE |
| Database | RDS for PostgreSQL, primary + replica | Bundled PostgreSQL with backup and monitoring, or the customer's Oracle 19c/23ai | Cloud SQL for PostgreSQL | Azure Database for PostgreSQL / OCI Database with PostgreSQL |
| Files | Amazon S3 | SeaweedFS container | Cloud Storage through its S3-compatible API, or SeaweedFS in the cluster | OCI Object Storage (S3-compatible); on Azure, SeaweedFS in the cluster (Blob is not S3-compatible) |
| Sign-in | Keycloak in the cluster | Keycloak container | Keycloak in the cluster | Keycloak in the cluster |
| Secrets | Secrets Manager + External Secrets | SOPS-encrypted files | Secret Manager + External Secrets | Key Vault / OCI Vault + External Secrets |
| E-mail | Amazon SES or any SMTP | The customer's SMTP server | Any SMTP relay | Any SMTP relay |
| Region | `sa-east-1` São Paulo, data in Brazil (ADR-0011) | The customer's site | `southamerica-east1` São Paulo recommended | A Brazilian region recommended |
| Infrastructure code | OpenTofu modules + Helm + Argo CD | Package generated from the same Helm charts; update tool with automatic rollback | New OpenTofu module needed; same Helm charts | New OpenTofu module needed; same Helm charts |

**Release cadence.** The SaaS releases continuously through Release Rings: internal, then pilots, early adopters and everyone. On-premises gets one stable release a month, versioned `YYYY.M.patch`, and only the last 2 are supported.

**On-premises requirement.** Customers who run Windows/IIS today must host Linux containers. A Docker Compose or k3s install needs one Linux server or VM.

**What GCP would take.** The application needs no change. The work is an OpenTofu module for GKE, Cloud SQL and storage, a check that the S3 client works with Cloud Storage's S3-compatible API (otherwise SeaweedFS in the cluster), and a full test run on that environment. No GCP work is planned today.

## Readiness: what is built and what production still needs

The application is well advanced and runs locally on the full stack. Production deployment is not ready: the cloud infrastructure, release images and on-premises package are designed in the ADRs but not built yet, and they are not scheduled in the current milestones.

**Built and tested in CI today**

- **Modules:** Clients and Matters, Persons, Professionals and Work Groups, Time Entries with cut-off and reviews, Rates and valuation (milestone 1), Billing Arrangements, Pre-bills and their review (milestones 2–4, in progress), Draft Invoices and Invoices with numbering, issued from Draft Invoices with their items marked billed (milestone 5, in progress), Workflow Templates (ADR-0059). Expenses (milestone 5b) are specified, not built.
- **Platform services:** Profiles and Permissions, the configuration engine with Tenant Settings, Firm Holidays and business days, Exports, Data Issues, the Home Dashboard.
- **Migration tooling:** the Pre-load from SISJURI and LegalDesk 12 with the Legacy Archive and the Migration Report, tested against a synthetic legacy Oracle.
- **Running it:** the local Docker Compose stack (PostgreSQL, Keycloak with its themed image, SeaweedFS, Mailpit, API, worker, web), and CI on both databases.
- **Optional dev dashboard:** [Tilt](https://tilt.dev) (Apache-2.0) drives the same Compose stack with logs, restarts and buttons for migrate, seed, lint and test (`make tilt`, `Tiltfile`). The same Tiltfile is meant to target a Kubernetes dev namespace once the Helm charts exist (ADR-0004, ADR-0018).

**Still to build before the first SaaS customer**

- [ ] Production container images for the API, worker and web (today they run from SDK images in development)
- [ ] OpenTofu modules for the AWS network, EKS, RDS, S3, KMS, IAM and backups
- [ ] Helm charts and Argo CD (GitOps), with per-PR preview environments
- [ ] Dev, staging and production environments on AWS
- [ ] Monitoring and alerts (Grafana dashboards, logs, traces)
- [ ] Supply-chain checks: Kyverno, Checkov, Renovate, signed images (cosign), SBOM (Syft)
- [ ] Backups with point-in-time recovery and a monthly restore test
- [ ] Operations Console (Tenant lifecycle, Release Rings, support access)

**Still to build for on-premises**

- [ ] The package generated from the Helm charts (Docker Compose and k3s), with bundled PostgreSQL backup and monitoring
- [ ] The update tool: signed releases, migrations, automatic rollback
- [ ] A test VM installed and upgraded nightly by CI

**Security and hardening (ADR-0058, accepted 4 Dec 2026).** There is no API gateway product. Protection comes in three layers: AWS WAF and Shield at the edge (Coraza with the OWASP Core Rule Set on-premises), the Kubernetes Gateway API with Envoy Gateway in the cluster, and rate limits per Tenant and User in the application.

- **Phase A, application side, from the week of 7 Dec 2026:** rate limits on writes, exports and sign-in-adjacent routes; security headers (HSTS, CSP, no framing); Keycloak brute-force lockout, MFA policy and an admin console not reachable from the internet; ClamAV malware scanning of uploads; per-Tenant database timeouts and connection caps; fair job scheduling in the worker.
- **Phase B, with the infrastructure track from 4 Jan 2027 (owned by the product owner):** WAF and gateway; OpenTelemetry with Prometheus, Loki and Grafana, plus a security event stream; multi-AZ backups, point-in-time recovery and monthly restore tests (copies go to a second AWS account in `sa-east-1`, since Brazil has one region); supply-chain checks (Renovate, Trivy, cosign, SBOM); SPF, DKIM and DMARC; a status page; an external penetration test before the first pilot Cutover.
- **Still to confirm:** the recovery point and recovery time targets, backup retention, the starting rate limits and token lifetimes, and the licence of Semgrep's maintained rules (not OSI).

## Versions in use

Read from the repository on 5 Dec 2026 (`global.json`, `Directory.Packages.props`, `web/package.json`, `compose.yaml`). Update this table when a version changes.

| Component | Version | Where it is pinned |
| --- | --- | --- |
| .NET SDK | 10.0.404 | `global.json` |
| ASP.NET Core, EF Core | 10.0.15 | `Directory.Packages.props` |
| Npgsql EF Core provider | 10.0.4 | `Directory.Packages.props` |
| Oracle EF Core provider | 10.23.26400 | `Directory.Packages.props` |
| CEL (server) / `@bufbuild/cel` (browser) | 0.3.3 / 0.6.2 | `Directory.Packages.props` / `web/package.json` |
| xUnit v3, Testcontainers | 4.0.3, 4.17.0 | `Directory.Packages.props` |
| AWS SDK for S3, MailKit | 4.0.104.12, 4.18.2 | `Directory.Packages.props` |
| React, React Router | 19.3.1, 8.5.3 | `web/package.json` |
| TypeScript, Vite, Tailwind CSS | 6.0.3, 8.4.0, 4.3.5 | `web/package.json` |
| TanStack Virtual, Recharts | 3.14.26, 3.10.1 | `web/package.json` |
| Playwright, ESLint | 1.65.1, 10.16.0 | `web/package.json` |
| Node.js | 26.13.1 | `compose.yaml`, CI |
| PostgreSQL | 18.7 | `compose.yaml` (18, to match what RDS offers) |
| Oracle Database Free (CI and tests) | 23.26.4 | `compose.yaml`, Testcontainers |
| Keycloak | 26.8.2 | `compose.yaml`, `infra/keycloak/Dockerfile` |
| SeaweedFS, Mailpit | 4.55, 1.34.0 | `compose.yaml` |

## Licences and costs

The software stack is free and open source, plus the Telerik Reporting licence Legal Desk already owns. Recurring costs are cloud usage, collaboration tools and AI subscriptions. The stack replaces the Oracle, Kendo UI, Hangfire Pro and Crystal Reports licences of the legacy products.

| Item | Licence or plan | Cost |
| --- | --- | --- |
| .NET 10, ASP.NET Core, EF Core, Npgsql | MIT / PostgreSQL licence | Free |
| PostgreSQL, Keycloak, SeaweedFS, React, Vite, shadcn/ui, Tailwind | OSI open source | Free |
| OpenTofu, Helm, Argo CD, Grafana | OSI open source (OpenTofu chosen over Terraform's Business Source Licence) | Free |
| Oracle drivers (ODP.NET, `Oracle.EntityFrameworkCore`) | Non-OSI but free to use; approved by exception, since no OSI driver exists for .NET | Free |
| Telerik Reporting | Existing commercial licence | Existing; an upgrade may cost about US$499–1,199 per developer per year |
| AWS `sa-east-1` | Usage | Grows with Tenants; the KPI is infrastructure cost per Tenant |
| GitHub (Team plan with Actions), Linear | Per user + usage | Paid |
| Claude Code and the Claude API | Per user; in-product AI passed through | Paid |

**Rule:** any new dependency with a non-OSI licence needs approval first (CLAUDE.md).

## How this doc stays current

The ADRs in `docs/adr/` are the source of truth; this doc is their readable summary for the team. It is updated whenever a change touches it:

- an ADR is accepted, amended or superseded;
- a stack version changes (.NET, PostgreSQL, React, Keycloak);
- an item in Readiness is built;
- a new deployment target is tested.

It lives in the repository: change it in the same PR as the ADR, version bump or Readiness change, in both languages. The database pages and the ADR and Spec indexes are generated and checked by CI, so they don't drift.

| Date | Change |
| --- | --- |
| 3 Dec 2026 | First version, from ADRs 0001–0057, the plan and the repository as of main 719b51a1 |
| 5 Dec 2026 | Moved into the repository (`docs/architecture/`) with the diagrams redrawn in Mermaid. Corrected against ADRs 0001–0059 and the code: entry bundle budget 170 kB (was 178), PostgreSQL tests in 3 shards, milestone 5 progress, Workflow Templates (ADR-0059), the schema set per connection on Oracle too. Added the versions table and the link to the database diagrams |
