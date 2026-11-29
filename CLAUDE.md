# LegalDesk 2027

The new LegalDesk platform: back-office (replacing TOTVS's SISJURI v11) and front-office (replacing LegalDesk 12) in one product, built by Legal Desk with AI agents. SaaS on AWS, or installed by the customer.

## Read first, in this order

1. `GLOSSARY.md`: the canonical domain language. Use these terms exactly in code, tests, docs and conversation. Never use a term listed under _Avoid_. If a new concept appears, propose a glossary entry before naming it in code.
2. `docs/adr/`: binding architecture decisions. Follow them. To change one, propose a new ADR that supersedes it (format in the domain-modeling skill); never silently deviate.
3. `docs/PLAN.en.md` (English) / `docs/PLAN.md` (pt-BR, reference): scope, MVP, roadmap, team, environments.

## Non-negotiable rules

- **No real customer data.** Never on a laptop, in a prompt, a test, a fixture or a log. Only anonymized copies inside the locked-down reference environment (ADR-0015). The single exception is Juritis's own copy for the first pilot, handled only by its partner; agents still never see its records (ADR-0025).
- **No per-customer code.** Tenants differ only by configuration, Automations, API and webhooks (ADR-0009, ADR-0019, ADR-0020).
- **No business logic in the database.** No business triggers or stored procedures (ADR-0003).
- **No secrets in Git.** Use `.env.local` (git-ignored) locally, and AWS Secrets Manager or SOPS elsewhere.
- **Every Feature ships with its Feature Guide** (pt-BR, en, es docs, Guided Tour, field help). CI enforces it (ADR-0013).
- **Licences:** only free/OSS dependencies, plus Telerik Reporting (ADR-0005). Ask before adding any dependency with a non-OSI licence.

## Stack (summary; the ADRs are authoritative)

- C#/.NET 10, ASP.NET Core, EF Core; PostgreSQL by default and Oracle 19c/23ai supported (ADR-0026: portable data code, CI on both), one schema per Tenant; a modular monolith plus a worker.
- React + TypeScript + Vite + shadcn/ui, themed from juriTIs DS Core.
- Keycloak; Docker Compose locally; Helm + Argo CD + OpenTofu in the cloud.

## Working agreements for agents

- One task per git worktree and branch. Small PRs that link their Linear issue and carry a label (`feature`, `fix`, `breaking`, `internal`).
- Run the same commands CI runs before opening a PR: `make lint test` (and `make up seed e2e` when you touch the UI or sign-in).
- CI minutes are paid: push when a change is ready, not every edit (a newer push cancels the running one). Docs-only PRs (`docs/**`, `*.md` outside `web/`) run only the Feature Guide check; `web/**` adds `make lint test e2e`; backend and data code adds Oracle; main always runs everything (rules at the top of `.github/workflows/ci.yml`).
- Follow the golden module (Clients and Matters) as the template for new modules, once it exists.
- When unsure about a business rule, stop and ask the Domain Expert; never guess billing, tax or deadline behaviour.
- When you build a Feature, write its Feature Guide sections from its ADR and Spec, in user words and in pt-BR, en and es: the decisions Users will ask about ("why does the file show the gross amount?"), with legal citations; a rule shared across Features goes in a Rule Note of the Help Reference (`web/src/help/reference/` once it exists, with `rulesAsOf` and sources, approved by the Domain Expert). Add golden Help Assistant cases for the new sections (`tests/help-assistant/golden/`, once it exists). Never copy developer material into guides (legacy `file:line`, Suspects, rejected options, open questions, unshipped behaviour): guides and the Help Reference are the only sources the Help Assistant reads (ADR-0046). The reviewer checks that guide, Spec and code agree.

## Getting started

New engineer: follow `docs/ONBOARDING.md`, then run `/bootstrap` in Claude Code at the repo root (it verifies everything below).

```bash
devcontainer up --workspace-folder .   # or VS Code: "Reopen in Container". Toolchain: .NET 10, Node, Playwright
make up seed                           # start the stack, provision the synthetic 'demo' Tenant
make lint test e2e                     # what CI runs
make help                              # every command (down, logs, migrate, format, reset)
```

| Service | Local URL | Notes |
| --- | --- | --- |
| Web app | http://localhost:5173 | sign in as `ana.admin` (Tenant Admin) or `bruno.lawyer`; password is `DEMO_USER_PASSWORD` in `.env.local` |
| API | http://localhost:5080/health | `dotnet watch`, hot reload |
| Keycloak | http://localhost:8180/admin | realm `legaldesk`, from `infra/keycloak/realm-dev.json`; port 8180 because Windows often reserves 8080 |
| Mailpit | http://localhost:8025 | all outgoing e-mail |
| SeaweedFS | http://localhost:8888 (filer), :8333 (S3 API) | S3-compatible storage; MinIO's repository was archived in 2025 |
| PostgreSQL | localhost:5432 | catalog in schema `platform`; one `tenant_<slug>` schema per Tenant |

Code map:

- `src/Host.Api`, `src/Host.Worker`: hosts that compose the modules; `ModuleRegistration.cs` lists every module.
- `src/Platform/*` and `src/Modules/*`: one project per module (Domain / Application / Infrastructure / Api folders) plus a `.Contracts` project, the only thing other modules may reference. `tests/Architecture.Tests` fails the build otherwise.
- Module tables: a DbContext registered with `AddTenantDbContext<T>(Name)`, never `HasDefaultSchema`; migrations are applied to every Tenant schema by `make migrate`. Every schema change needs two migrations (ADR-0026): `dotnet ef migrations add <Name> --project src/Modules/<Module> --startup-project src/Host.Api --context <Module>DbContext -o Infrastructure/Migrations` and the same with `--context Oracle<Module>DbContext -o Infrastructure/Migrations/Oracle`. Map tables with `ToTable(this.PortableTable("name"))`, JSON with `JsonColumn`, reserved words (number, comment, share, key, value) with `HasPortableName`, concurrency with `IVersioned` (never `xmin`). `make test` runs on PostgreSQL, `make test-oracle` on Oracle; CI runs both.
- Configuration (ADR-0019): a module makes an entity configurable by registering an `IConfigurableEntity` (its name and standard fields). Custom Fields and Layouts then live in the Tenant's versioned configuration (`/api/configuration`: draft, publish, versions, rollback; Tenant Admin only for changes). Tenant Settings (ADR-0044) live in the same configuration: a module defines them with an `ITenantSettingsProvider` and reads them with `ITenantSettings`; Tenant Admins change them at `/api/configuration/settings` (web `features/tenant-settings`), each change a new published version. Read the published version with `IConfigurationReader`; apply a Layout to a record with `ILayoutRules` on the server (call `MissingRequired` before saving) and `web/src/configuration/layout-rules.ts` in the browser (cases in `tests/conformance/layouts.json`).
- Conditions and Formulas (CEL, ADR-0023): use `IExpressionEngine` from `Configuration.Contracts` on the server and `web/src/configuration/expressions.ts` in the browser. A new host function goes in both `HostFunctions.cs` and `host-functions.ts`, with a case in `tests/conformance/expressions.json` (both test suites run it). Never evaluate SQL or call services from a Condition.
- Migration (ADR-0016, ADR-0017, ADR-0029): `src/Platform/Migration` first copies every row and column of the legacy tables the platform takes over (each step's `ArchivedTables`, ADR-0030) into the Tenant's Legacy Archive (`legacy_archive_row`; generate its EF migrations with `--namespace LegalDesk.LegacyArchiveMigrations[.Oracle]`); then each module adds an `IPreloadStep` (`Migration.Contracts`) that maps its legacy tables, matched by legacy key so it can run again, and declares its `MappedColumns` (the rest shows as archived only); reports carry codes and legacy IDs only, never personal data (ADR-0025). `src/Host.Migration` runs them (`docs/specs/migration-clients-matters.md`, "Running the Pre-load"); locally `make preload-check` / `make preload` wrap it, reading the legacy login from the git-ignored `.env.legacy` (never ask for it, never read that file). Test against the synthetic legacy Oracle (`make legacy`; `LEGALDESK_TEST_LEGACY=1` for `tests/Migration.Tests`), never real data.
- Migration Report (ADR-0028): `PreloadRunner` stores every run, Readiness Scans included, through `IMigrationRunLog` (`Migration.Contracts`) in the Tenant's `migration_run`; Tenant Admins read it at `/api/migration/report` and accept a Pre-load once (`/api/migration/runs/{id}/acceptance`, immutable); web `features/migration-report`. A step that reports a warning declares it in `IPreloadStep.Divergences` and explains it in `features/migration-report/messages.ts` (`IntentionalDivergenceCatalogueTests`).
- Data Issues (ADR-0028): a Pre-load step never skips a row it can repair; it raises Data Issues (`IDataIssues.SyncMigrationIssuesAsync`, `DataIssues.Contracts`) with the legacy value, and the owning module resolves them after a valid save (`ResolveAsync`) and describes its records for the list (`IDataIssueRecords`). Problems are only for rows that block the Cutover. Enum and range columns get CHECK constraints (`HasAllowedValues`, `HasRange`); integrity, not business rules (ADR-0003).
- Localities (ADR-0032): countries, states and IBGE Municipalities in every Tenant schema, loaded from the dated CSVs in `src/Platform/Localities/Data` by a migration (`LocalitiesRelease.Load`; a new IBGE release is a new CSV set and migration, never deleting a Municipality). Read them with `ILocalities` (`Localities.Contracts`; search with `LocalityNames.Normalize`) or `/api/localities/*`; a Brazilian address stores only `municipality_code`, with a foreign key across modules (ADR-0031: raw SQL in the referencing migration, the referenced module registered earlier in `ModuleRegistration`, checked by `ModuleOrderTests`). Web: `components/address/place-fields.tsx`.
- Professionals (ADR-0033, `docs/specs/professionals.md`): `src/Modules/TimeExpense` holds Categories and Professionals, a role of a Legal Person referenced by a cross-module foreign key. Read Persons through `IPersonDirectory` (`Legal.Contracts`) and create them with `POST /api/persons`. A Professional's Category, partner flag and hours per day are monthly Professional Periods: use `Professional.PeriodFor(date)`, never the current values, to classify a month's work. `GET /api/professionals/me` returns the signed-in User's Professional.
- Time Entries (ADR-0034, `docs/specs/time-entries.md`): `TimeEntry` and `ActivityType` in `src/Modules/TimeExpense`; time is whole minutes rounded up to the Tenant's Billing Increment (`TimeEntryPolicy`, ADR-0044), the day a `DateOnly`; every conversion to Decimal Hours goes through `Durations` (`TimeExpense.Contracts`) or `duration.ts`, which run `tests/conformance/durations.json`; a Matter's state (closed, time entries blocked) comes from `IMatterDirectory` (`Legal.Contracts`), and the Category from the Professional Period, never stored. Pre-load steps over large tables stream and save in batches like `TimeEntriesPreload`. Web: `web/src/features/time-entries` (`duration.ts` parses typed times).
- Files (ADR-0012): `IFileStore` (`Storage.Contracts`) keeps the current Tenant's files under `tenants/{slug}/` in S3, or SeaweedFS locally (`Storage:*` settings).
- `web/`: React + Vite + shadcn/ui, themed from juriTIs DS Core: `web/src/theme/tokens.css` holds the DS variables (`--ds-*`, light and dark) mapped to shadcn names; use the semantic Tailwind classes (`bg-primary`, `text-muted-foreground`), never raw colours. `make lint` checks WCAG AA contrast for both themes. Design decisions follow industry standards (WCAG 2.2 AA, platform conventions) without waiting for design review; where the DS falls short, code wins and the deviation is noted in `tokens.css`. Icons are Material Icons via `<Icon name="..." />` (`web/src/components/ui/icon.tsx`); after `npx shadcn add`, replace any `lucide-react` import with it. Screens follow `docs/ux/reference-patterns.md` (Conta Azul's interaction patterns, juriTIs DS Core's look): list pages use `components/list` (filter bar with chips, status tabs with counts, row "Ações" menu with next steps, skeletons, empty states, pagination); disabled actions say why; every action confirms visibly. UI text is never hard-coded: declare it with `defineMessages` (`web/src/i18n/locale.ts`; TypeScript rejects a key missing in pt-BR, en or es) and read it with `useI18n`, which also formats dates, numbers and money. Wording: pt-BR as LegalDesk 12 users know it, English as North American legal software says it, Spanish as South America says it (see `docs/terminology.md` once it exists). Features go in `web/src/features/<feature>/` with their Feature Guide in `guide/`: pages are declared once in the route table `web/src/routes.ts`, and `tour.json` lists the pages the Feature owns with a Guided Tour per page (steps target `data-tour` anchors; `optional`/`only` for state-dependent ones); when you add or change a route, anchor or guide link, update the guide in the same PR, since `make lint` and CI (`web/scripts/check-feature-guides.mjs`) fail on a page with no guide or tour, an anchor missing from that page's code, or a broken link, and `e2e/tours.spec.ts` plays every tour on every page and checks each step finds its element. The shell (`web/src/shell`: header, searchable and collapsible menu in `nav.ts`) and assisted first use (`web/src/help`: tours start on a User's first visit, the help panel) are shared; User Preferences go through `/api/me/preferences` (e2e demo Users have `tours.auto` off, set in `e2e/global-setup.ts`).
