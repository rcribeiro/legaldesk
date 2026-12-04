# LegalDesk 2027 — Platform Plan

As of 2026-11-27. Portuguese (pt-BR) is the reference version (`docs/PLAN.md` and the shared document, which also holds the diagrams).

## Executive summary

**LegalDesk 2027** combines two systems into one platform in C#/.NET 10, React and PostgreSQL:
- the SISJURI v11 back-office (Delphi 7 + PL/SQL, owned by TOTVS)
- the LegalDesk 12 front-office (.NET Framework 4.8)

It is sold as SaaS on AWS or installed by the customer. The platform belongs to **Legal Desk**, which builds it; **TOTVS resells it** to the existing SISJURI customer base. The programme runs 2 years and starts with 1 engineer and 1 Domain Expert from Legal Desk (the 2nd engineer joins by week 3; the 3rd is to be confirmed). AI agents (Claude Code) write most of the code, tests and documentation.

| Milestone | When | Outcome |
| --- | --- | --- |
| MVP | Month 2 | Every module in its core flow, ready to sell to a new firm (no migration) |
| Pilots | Month 3 | 2 existing customers moved from TOTVS Cloud to the AWS SaaS |
| Waves 1–4 | Months 4–22 | All customers moved: TOTVS Cloud, on-premises → SaaS, AWS/OCI dedicated, on-premises staying |
| Shutdown | Month 24 | Legacy (SISJURI v11 + LegalDesk 12) retired |

The decisions that matter most:

- **A written agreement with TOTVS in week 1.** It covers the right to analyse SISJURI v11 code, run it in the reference environment, and cooperation on customer migration. Without it, billing work cannot start.
- **One Cutover per Tenant**, with no coexistence between legacy and new platform. Closed history is pre-loaded weeks ahead, so the weekend window only moves the Delta (≤ 4 h).
- **A runtime configuration engine from the foundation.** Dossier Types, Custom Fields, Custom Records, Layouts and Automations replace LegalDesk 12's per-customer DLL generation. There is no customer-specific code and no business logic in the database.
- **Spec Factory**: agents infer specs from the legacy code and hunt bugs with real data. The Domain Expert only decides Keep / Fix / Drop. Billing, deadlines and monetary correction pass a **Parity Run** with zero unexplained differences.
- **AI-ready**: an MCP server in the MVP lets Users work from Claude and other AI clients, under their own permissions.
- **Everything as code**, and an **assistive platform**: docs, tours and the assistant come from one source, enforced by CI.
- **Low cost**: a free, open-source stack plus Telerik Reporting, which is already licensed. Paid items are AWS, GitHub, Linear, Claude subscriptions and in-product AI usage (sold as an add-on).

## Vision, goals and scope

The goal is one modern, light and cheap-to-run product that moves as many firms as possible to SaaS and lets the team shrink over time.

| System | Technology | Own code | Critical points |
| --- | --- | --- | --- |
| SISJURI v11 (`C:\ProjetosTotvsDGF`, TOTVS-owned code) | Delphi 7 VCL desktop, dbExpress straight to Oracle, 96 Crystal 11 reports | ~430K lines Pascal + ~260K DFM | ~40% of billing in PL/SQL (`SSJR.FAT_FATURAMENTO` ~8.6K lines); no CI; no full baseline DDL; per-customer forks |
| LegalDesk 12 (`C:\ProjetosLegaldesk`) | .NET Framework 4.8, MVC 5, Web API 2/OData, EF6; Durandal/Knockout + Vue 3 with Kendo | ~935K lines C#, ~405K own JS | Bidirectional sync through 293 triggers in the same Oracle; configurator that rewrites DLLs per customer; paid Hangfire Pro and Kendo; IIS/Windows |

Assets reused as specification: the 298 rules in `.ia\rules.md`, 4,586 xUnit tests, ~3,160 Playwright tests and the **juriTIs DS Core** design system in Figma.

**Goals**

1. One platform (back-office + front-office) on PostgreSQL, with no Oracle dependency.
2. Move 100% of existing customers, predictably and with a short window.
3. Run as multi-Tenant SaaS (AWS) and installed on any cloud or on-premises, from the same artifact.
4. A modern experience (Conta Azul as reference) with the LegalDesk/juriTIs identity ("distributed by TOTVS" where resold).
5. Multi-language (pt-BR, en, es) and multi-currency; tax and banking for Brazil only.
6. Reliable, scalable, light and fast, with minimal licence cost.

**Principles**

- Rebuild only what customers actually use (measured), not 20 years of features.
- Legacy code is a specification, not code to translate; for tax rules, the law is the specification.
- Humans decide, agents execute. Anything that can be checked automatically is checked by CI.
- Legacy feature freeze from now: only legal/tax changes (IBS/CBS, NFS-e Nacional, REINF), critical bugs and security.

## Architecture and stack

LegalDesk 2027 is a **modular monolith** in C#/.NET 10 on PostgreSQL with a React front end, packaged as identical Linux containers for SaaS and on-premises. Every screen is rendered by the configuration engine. Each decision is an ADR in `docs/adr/`.

Channels (browser/PWA, Outlook add-in, REST + webhooks + MCP, Legal Desk Operations Console) all reach one backend. Its modules talk only through internal interfaces and events. The backend sits on PostgreSQL (schema per Tenant), S3 storage, Keycloak and external services (NFS-e, banks, PTAX).

| Layer | Choice | Cost | ADR |
| --- | --- | --- | --- |
| Backend | C# / .NET 10 LTS, ASP.NET Core, EF Core + Npgsql | Free (MIT) | 0005 |
| Structure | Modular monolith (Legal, Time & Expense, Billing, Receivables/Payables, Accounting Export…) + worker | — | 0007 |
| Configuration | Runtime engine: Dossier Types, Custom Fields, Custom Records, Layouts, field-level permissions, safe expression language | — | 0019 |
| Automation | One Automation engine (event → condition → actions), no scripts | — | 0020 |
| Database | PostgreSQL; one schema per Tenant; dedicated database for large Tenants | Free | 0002 |
| Rules | In code only; no business triggers/procedures | — | 0003 |
| Data model | New domain model; every migrated row keeps `legacy_source` + `legacy_id` | — | 0016 |
| Front end | React + TypeScript + Vite + shadcn/ui, theme generated from juriTIs DS Core (LegalDesk/juriTIs identity) | Free | 0006 |
| Identity | Keycloak (MFA, Entra ID/Google/SAML SSO) | Free | 0010 |
| External AI | Remote MCP server over the public API, under the User's permissions, enabled by the Tenant Admin | — | 0022 |
| Packaging | One artifact: Kubernetes (SaaS) and Docker Compose/k3s (on-premises), PostgreSQL bundled on-premises | Free | 0004 |
| Customization | Configuration, Automations, API + webhooks only; zero per-customer code | — | 0009 |
| Languages and tax | pt-BR, en, es; multi-currency; tax/banking Brazil only | — | 0008 |
| SaaS | AWS `sa-east-1` (EKS, RDS PostgreSQL, S3), Legal Desk accounts; data in Brazil | Paid (usage) | 0011, 0012, 0021 |
| Infrastructure | Everything as code: OpenTofu, Helm, Argo CD (GitOps) | Free | 0018 |
| Reports | Telerik Reporting (already licensed; .NET 8+ on Linux via SkiaSharp): LegalDesk 12 `.trdp` reports migrated and a web designer for Tenants | Existing licence | 0005 |
| Jobs | Free (Quartz.NET or a PostgreSQL queue) instead of Hangfire Pro | Free | 0005 |

MVP integrations: NFS-e Padrão Nacional (+ São Paulo if needed), IBS/CBS from the start, boleto/CNAB and PIX, Central Bank PTAX, LegalData (publications and monitoring). After the MVP: SPED/EFD/REINF/DIRF, Protheus, document management (iManage, LegalDocs, OneDrive), TAE, Loy e-filing, Outlook add-in.

## MVP (month 2) and pilot (month 3) scope

In month 2 a new firm runs its whole revenue cycle and legal core alone, guided by the Setup Checklist. In month 3, 2 existing TOTVS Cloud customers run on the SaaS after Cutover.

| Area | MVP — month 2 | Pilots — month 3 | Later |
| --- | --- | --- | --- |
| Master data | Clients, Matters, professionals, offices/companies, currencies, fee tables | Adjustments from the pilots' real use | — |
| Legal | Dossiers with 6 standard Dossier Types (Cível, Trabalhista, Tributário, Consultivo, Contratos, Atos Societários), Lawsuits and Instances, parties, Deadlines on the Court Holiday Calendar, agenda, case events, Publications via LegalData + manual triage, Automation "case event creates deadline" | Claims, Provisions and monetary correction by official indices, contingency report, full Automation, AI Publication triage | More providers |
| Time & expense | Timesheet, expenses, advances | Outlook add-in (before most Cutovers) | — |
| Billing | Pre-bill → Draft Invoice (minuta) → Invoice → NFS-e Nacional (+ SP) → boleto/PIX → settlement; multi-payer, write-off, multi-currency, IBS/CBS | Parity Run passed on the pilots' data | Other municipalities on demand |
| Finance | Basic receivables and payables, cash, bank reconciliation | DDA, CNAB for the pilots' banks | — |
| Accounting | Export of entries to the firm's accounting system | — | SPED/EFD/REINF/DIRF, Controllership, management KPIs |
| Other modules | — | As the pilots use them | Budget control, CRM, physical archive, document management, Protheus |
| Platform | Configuration engine (Custom Fields, Custom Records, Layouts), Tenant Admin, basic Operations Console, Keycloak, audit, LGPD, pt-BR/en/es, MCP server (read + safe writes) | Full console, Cutover Playbook, Configuration Translator, Release Rings | Data-aware assistant (opt-in) |
| Assistance | Feature Guides, Guided Tours, Setup Checklist, Help Assistant (docs only), "What's new" | First in-product AI feature | Tenant-data assistant |
| Reports | Telerik Reporting: standard reports + Excel on every grid + Client documents | The pilots' `.trdp` reports migrated + web report designer | Embedded Metabase OSS |

MVP "done" means: a test firm completes the Setup Checklist and issues its first Invoice with a valid NFS-e in the tax authority's test environment, with no human help.

### Billing milestones (baseline of 2026-11-30, re-baselined 2026-12-04)

The billing row above is delivered in steps. A date means "on main, CI green, reviewed". Each step includes its Pre-load from SISJURI v11 / LegalDesk 12 and a parity check against the legacy on the synthetic legacy database; parity on real data needs the locked-down reference environment (ADR-0015, ADR-0025).

| # | Milestone | Baseline | Now |
| --- | --- | --- | --- |
| M1 | Rates and valuation, Pre-load of fee tables, valuation parity | ~4–5 Dec 2026 | Done 1 Dec 2026 |
| M2 | Pre-bills for hourly and fixed fees, review by Matter, Pre-load of Billing Arrangements, Parity Report v1 | ~10–12 Dec | In progress |
| M3 | Every known Fee Type (Misto, Valor mínimo, caps, instalments, monetary correction, currency conversion) and its migration and parity | ~18–20 Dec | In progress; success fees deferred by the owner |
| M4 | Pre-bill Batches (background, schedulable) | ~22 Dec | Core on main |
| M5 | Draft Invoice → Invoice (numbering continuity, document, cancel and reissue), invoice history Pre-load, invoice-total parity | ~29–30 Dec | In progress |
| **5b** | **Expenses** (`docs/specs/expenses.md`): expense entries in Time & Expense, Expense Types with a reimbursable or taxable class per Office, billed on the same Pre-bill and Invoice by default (separately when the arrangement says so), expenses-only numbering band, review of expense lines, Pre-load of the legacy expenses and parity of the billed expense totals | — | **Added 4 Dec 2026**: ~1.5–2 weeks after M5 (early to mid-January 2027) |
| M6 | NFS-e Padrão Nacional (+ São Paulo) in the tax authority's test environment | ~mid-Jan 2027 | **~1 week later** (~late January 2027), after 5b, because the taxable expenses change the NFS-e base. External: certificate, municipal registration |
| M7 | Boleto/PIX, settlement, migration of open receivables | ~late Jan 2027 | Unchanged (decided by the owner on 4 Dec 2026): it does not wait for M6 (it needs issued Invoices from M5, not the NFS-e), so it runs in parallel with M6 |

Parity on the pilots' real data stays at pilot readiness (month 3).

## Legal module and configuration engine

The Legal module is LegalDesk 12's most used and most configured area. Its flexibility becomes the configuration engine of the whole platform, built in the foundation (ADR-0019, ADR-0020).

**What LegalDesk 12 has today (code survey)**

- **One polymorphic record:** `JUR_ASSUNTO` (136 columns) serves lawsuits, contracts, corporate acts, opinions and requests, across 11 types. Around it sit 119 `JUR_*` tables and 1,615 columns:
    - parties
    - instances (appeals, incidents)
    - case events
    - appointments and deadlines
    - claims with probable/possible/remote values
    - guarantees and judicial deposits
- **Variation per type and profile:**
    - 67 hand-written screen classes
    - a configurator that **rewrites DLLs per customer**, needs a restart and is run by consultants
    - one real customer (Vezzi) has about 1,484 customized screens
- **Five separate automation mechanisms**, including a script interpreter configured by SQL.
- **Calculations:**
    - deadlines are counted against office holidays only, with no court calendar
    - monetary correction uses text formulas stored in the database

**How it works in LegalDesk 2027**

| Topic | Decision | When |
| --- | --- | --- |
| Model | Matter (Caso, billing) → Dossiers (Assunto) of a Dossier Type → Lawsuit with Instances (Desdobramentos) | MVP |
| Dossier Types | Runtime metadata defines fields, sections, child records, Layouts, rules and Automations per type, with profile variants; 6 editable standard types | MVP |
| Configuration engine | Custom Fields, Custom Records, Layouts, choice lists and cascading lookups, field-level permissions, a safe expression language (CEL or JsonLogic, decided in a week-2 spike); versioned with history and rollback; edited in Tenant Admin. No SQL or code | Foundation (weeks 1–6) |
| Automation | One engine: event → condition → actions. Actions: create a deadline or task tree; assign by round-robin, workload, responsibility, area, state, comarca or Client; notify; set a field; call a webhook. Execution log and loop protection | Basic in MVP; full before Wave 1 |
| Court Holiday Calendar | National, state and municipal holidays, court recess (20 Dec–20 Jan), per-court suspensions maintained in the Console, office holidays; business-day or calendar-day counting per the law. Goes through the full Spec Factory | MVP; suspension feed by the pilots |
| Claims and Provisions | Typed, versioned official indices (IPCA-E, INPC, Selic, TR, court tables) instead of formulas; auditable contingency report (CPC 25 / IAS 37); Parity Run against `LegalCalculator` | Pilots |
| Publications | LegalData first, behind a provider interface; a standard mapping instead of XSL layouts | MVP |
| Configuration migration | The Configuration Translator converts dictionary records (E/T/O/S), screen classes, `C_*` fields, `LDESK_CUSTOM` tables, preferences and profile rules. The Readiness Scan lists what can't be translated (`SIS_GATILHO` scripts, SQL restrictions, XSL layouts) for an explicit decision | Pilots |

The configuration engine is the biggest new item in the plan and the main reason to start with 2 engineers: one builds the platform and the engine, the other the domain.

## Two-year roadmap and migration waves

Waves move from the environments we control most to those we control least; the legacy is switched off in month 24. Within each wave, small and simple firms go first, the most customized last.

| Wave | Months | Who | Destination |
| --- | --- | --- | --- |
| Foundation and MVP | 0–2 | — | — |
| Pilots | 2–3 | 2 TOTVS Cloud customers | AWS SaaS |
| Post-MVP modules | 3–22 | — | — |
| Wave 1 | 4–9 | Remaining TOTVS Cloud customers | AWS SaaS |
| Wave 2 | 6–15 | On-premises customers who accept SaaS (incentive: discount or price freeze) | AWS SaaS |
| Wave 3 | 9–18 | Dedicated AWS and OCI customers | SaaS or dedicated install on the customer's cloud |
| Wave 4 | 12–22 | On-premises customers who stay on-premises | On-premises package |
| Buffer | 22–24 | — | Legacy shutdown in month 24 |

Post-MVP modules arrive in parallel, ordered by what the next wave's Tenants need: a Tenant moves only when every module it uses exists (ADR-0001). In month 6, year-2 team size is decided from measured throughput.

## Migration strategy

Each Tenant moves in a single weekend Cutover, with the window cut to the Delta because all closed history was pre-loaded and reconciled weeks earlier (ADR-0001, ADR-0017). Resold customers keep their TOTVS contract: a Cutover is a product upgrade, not a change of supplier (ADR-0021).

**Data model.** The new database does not copy the legacy (ADR-0016). Today's three schemas (`RCR`, `SSJR`, `LDESK`) have duplicated tables kept in step by 293 triggers. In the new database:
- There is one table per concept, with proper types: money as `numeric` + currency, real dates, foreign keys.
- Performance is designed in: indexes from real usage, period partitioning, read models for reports.
- Each entity gets an agent-generated Legacy → New Mapping Spec, built from a real schema dump.
- Data bugs become an Intentional Divergence or a cleansing rule at the source.

**Customer configuration and reports.** In the same Cutover, the Configuration Translator converts the Tenant's LegalDesk 12 configuration into the new engine's metadata, and a check confirms every migrated screen shows the same fields. The Tenant's Telerik `.trdp` reports are migrated by repointing their data source.

**Cutover Playbook**

| When | Step | Exit criterion |
| --- | --- | --- |
| Week −8 | Automated Readiness Scan: modules and preferences in use, customizations (→ configuration or dropped), volume, data problems, Intentional Divergences, blockers | Readiness "go"; no blockers |
| Weeks −8 to −4 | Data cleansing in the legacy itself, with the customer | No critical problems left |
| Weeks −6 to −2 | Pre-load of closed history (before the last closed accounting period), reconciled | Zero differences |
| Weeks −6 to −1 | ≥ 3 full timed rehearsals on fresh copies | Last one: zero differences, < 50% of the window |
| Weeks −2 to 0 | Sandbox with the customer's own data: training + user acceptance | Formal customer sign-off |
| Friday 19:00 | Legacy read-only; Delta migration (per-row hash) | Delta ≤ 4 h |
| Saturday | Automated reconciliation: counts, balance per Client, receivables aging, open Pre-bills, accounting totals | Signed by the customer's finance lead |
| Sunday 18:00 | Go / no-go. No-go = legacy reopened Monday, untouched | Decision recorded |
| Weeks +1 and +2 | Hypercare: dedicated channel, Tenant health in the Console | Tickets under control |
| Day +30 | Legacy (read-only) archived | — |

**Preventing day-one rejections:**
- Numbering continues exactly where the legacy stopped: NFS-e/RPS, boleto nosso-número and Invoice number.
- Digital certificates and bank agreements are validated in rehearsals.
- Each Tenant gets the list of Intentional Divergences affecting it beforehand.

After go-live there is no rollback to the legacy, only forward fixes. For Tenants staying on-premises, the same tool runs as a container inside the customer's network and data never leaves it.

## AI-driven (agentic) development

Agents write code, tests, documentation and specs. The engineers own architecture, reviews and the pipeline. The Domain Expert decides only what only a human can.

**Spec Factory (per Capability, starting with billing — ADR-0014)**

1. **Catalogue (agents):** a Rule Catalogue built from:
    - PL/SQL: `SSJR.FAT_FATURAMENTO`, `FAT_FN_INDICE_*`, `FNMULTIPAYER` and 66 triggers
    - Delphi: `uFaturamento.pas` and the SQL in the data modules
    - LegalDesk 12 rules: the `Rule` project and `.ia\rules.md`
    - Crystal formulas
    - the 194 preference keys

    Analysing SISJURI v11 requires the TOTVS agreement (ADR-0021).
2. **Real behaviour (automated):** every historical Invoice becomes an Acceptance Example, together with the entries, tables and exchange rates that produced it. Where needed, legacy PL/SQL runs in the reference environment on anonymized data (ADR-0015). Manually corrected Invoices are flagged unreliable.
3. **Two independent drafts (agents):** two agents write the Spec without seeing each other's draft, and a third compares them. Format: plain-language rules + decision tables + examples + traceability.
4. **Bug hunt (agents):** every possible bug becomes a Suspect with evidence, and the agent proposes Keep / Fix / Drop. Signals:
    - PL/SQL × Delphi or v11 × LegalDesk 12 disagreement
    - disagreement between the two drafts
    - conflict with the Regulation Reference (ISS, IRRF, PIS/COFINS/CSLL, LC 116, LC 214/2025, CPC deadline rules)
    - data anomalies
    - past fixes and SysAid tickets
    - never-used code
5. **Domain Expert gate:** reviews decision tables and decides each Suspect. Each "Fix" becomes an Intentional Divergence. Target: a few hours per Capability.
6. **Build (agents):** tests from examples, plus invariant tests over thousands of random inputs. Example invariants:
    - items sum to the total
    - a multi-payer split sums to 100%
    - withholding is never negative
    - a currency round-trip stays within tolerance
7. **Parity Run (automated gate):** new platform × legacy on the same inputs. It passes only with zero differences that are not Intentional Divergences, and is repeated per Tenant during Cutover rehearsals.
8. **Communication:** each Tenant gets the Intentional Divergences affecting it before Cutover.

Billing, deadlines and claims/monetary correction use the full flow. Less sensitive areas use the light flow: Spec inferred from legacy, reviewed by the expert, without steps 3 and 7.

**Daily delivery flow**

1. An approved Spec becomes Linear issues.
2. Claude Code agents implement in parallel, one feature per agent in separate git worktrees. Each writes unit, integration and Playwright tests, updates the Feature Guide, and opens the PR.
3. CI runs everything and spins up a per-PR preview; a second agent reviews the PR.
4. An engineer approves and merges; the expert validates behaviour in the preview when needed.
5. Repo conventions (`CLAUDE.md`, module templates, skills, hooks) and a **golden module** keep the agents consistent. The golden module is Clients and Matters, built by hand on the configuration engine in weeks 1–2.

**Data:** no agent or developer laptop ever touches real data. Copies are anonymized inside a locked-down Oracle reference environment:
- Names, CPF/CNPJ, addresses, e-mails and Lawsuit numbers are replaced by consistent fakes.
- Amounts, dates, exchange rates and relationships are kept.
- The pilots authorize this in their contract or DPA.

**Daily routine of the core team**

| Time | Engineers (each owns 1–2 workstreams) | Domain Expert |
| --- | --- | --- |
| 08:30 | Review overnight agent output: CI, PRs opened by background agents, Parity Run reports | Spec Factory Suspects queue: Keep / Fix / Drop |
| 09:00 | 15-minute standup (all): yesterday's merges, blocked Specs, what the expert decides today | Same |
| 09:15–12:00 | Turn approved Specs into task briefs; launch 3–5 Claude Code agents in parallel (one per worktree); review and merge PRs as they finish | Approve Specs and decision tables; check finished features in preview |
| 13:00–16:00 | Second agent wave; architecture and hard problems by hand with Claude (configuration engine, platform, migration tool); fix flaky CI | Office hours for engineers and agents; maintain the Regulation Reference; write Acceptance Examples the legacy data can't provide |
| 16:00–17:00 | Queue overnight agent jobs: Rule Catalogue mining, Parity Runs, test backfill, Feature Guide translation | Approve the release-notes draft (on release days) |
| Friday | Review the weekly report (~10 min); half a day of retrospective and improving `CLAUDE.md`, skills and templates from what agents got wrong | Same |

Claude Code in the terminal is the main tool. VS Code (free, with the open-source C# extension) is installed as an option: for step-through debugging, viewing diffs and browsing code. Nobody is required to use an IDE.

## Assistive platform

All user help comes from one source per Feature, the Feature Guide, and CI keeps it from going stale (ADR-0013).

| Capability | How it works | When |
| --- | --- | --- |
| Feature Guide | Folder next to each Feature's code: pt-BR/en/es docs, Guided Tour definition, field help, screenshots. CI fails on a missing guide or language, or a tour pointing at a missing element; Playwright re-captures screenshots every release | MVP |
| Technical docs | Generated: API reference (OpenAPI), modules and architecture, ADRs, database diagram. Free static site (Docusaurus or Astro Starlight) + in-app | MVP |
| Guided Tour | On first visit to each Feature; skippable, replayable, progress per User. MIT library (e.g. driver.js) | MVP |
| Setup Checklist | Company and offices, NFS-e certificate, bank accounts, spreadsheet import of Clients and Matters, inviting Users | MVP |
| Empty states and "What's new" | Empty screens explain the next step; "What's new" fed by release notes | MVP |
| Help Assistant level 1 | Answers from Feature Guides only, with deep links and a "show me" button that starts the tour. On by default (no Tenant data), small cheap model, included in the subscription | MVP |
| Escalation | When it can't resolve, opens a support ticket with conversation, screen and error; support reviews unanswered questions weekly | MVP |
| Help Assistant level 2 | Answers with Tenant data under the User's permissions, reusing the MCP tools; opt-in with LGPD consent; part of the AI add-on | After pilots |
| In-product AI | Publication triage, time-entry wording, Pre-bill review, natural-language search. Off by default, metered, sold as an add-on | From pilots |

**Automatic release notes.**
1. Every PR links its Linear issue and carries a label (`feature`, `fix`, `breaking`, `internal`).
2. When a release is tagged, a GitHub Action collects the PRs and Claude drafts notes for three audiences: Users (3 languages), Tenant Admins, and technical/integrators.
3. The draft arrives as a PR and the expert approves it in minutes. Merging publishes it to "What's new", the docs site and the on-premises package.

Notes follow feature flags: a Tenant sees a feature as new when it is switched on for them.

## Environments

At the start there are 2 cloud environments; by month 2 there are 4, all created from the same OpenTofu modules.

**Local environment (one command: `devcontainer up` or `make up`)**

| Service | Purpose |
| --- | --- |
| Docker Desktop (free for Legal Desk: under 250 people and US$10M revenue) | Container host on Windows |
| .NET 10 SDK, Node LTS, Playwright browsers, Claude Code | Toolchain, inside the dev container |
| PostgreSQL | One database; each agent worktree uses its own schema so parallel agents don't collide |
| Keycloak | Sign-in with test Tenants and Users |
| LegalDesk API + worker + web (hot reload) | The app |
| Mailpit and MinIO | Outgoing e-mail and S3 storage, local only |
| Seed data | An anonymized demo Tenant + synthetic data generators |

Integration tests use Testcontainers. Agents run the same commands as CI. No real customer data on laptops.

**Shared environments**

| Environment | Purpose | When |
| --- | --- | --- |
| CI | Temporary per run (Testcontainers) | Week 1 |
| Dev cluster (AWS) | Per-PR previews + one shared "demo" namespace for the expert and sales demos | Week 2 |
| Legacy reference (Oracle, locked down) | Anonymization, behaviour capture, Parity Runs | Week 2 (after the TOTVS agreement) |
| Staging | Production copy: release checks, load tests, Cutover rehearsals | Month 2 |
| Production SaaS | Customers | Month 2 |
| On-premises test | One VM running the on-premises package on k3s, installed and upgraded nightly by CI | Month 3 |

## SaaS operations

The SaaS is run through two consoles built in the repo, on infrastructure where nothing in production is changed by hand.

**Consoles**

- **Tenant Admin**, in the app, for the firm's administrator. In the MVP. It covers:
    - Users, roles and SSO
    - Tenant Settings, Custom Fields and Layouts (configuration editor)
    - audit log
    - AI and MCP consents
    - usage and plan
- **Operations Console**, for Legal Desk staff only. It uses a separate Keycloak realm with MFA, and every action is audited. Basic in the MVP, complete for the pilots. It covers:
    - Tenant lifecycle: create, suspend, restore, export, LGPD deletion
    - plans and entitlements
    - feature flags and Release Rings (internal → pilots → early adopters → everyone)
    - per-Tenant health and Cutover tracking
    - court suspensions for the Court Holiday Calendar
    - time-limited support access, with the Tenant's consent
    - usage metering exported to billing: TOTVS for resold Tenants, Legal Desk for direct sales
    - on-premises fleet view: version, licence, heartbeat

**Everything as code (ADR-0018)**

| Layer | Free tool |
| --- | --- |
| Dev environment | Dev Container + Docker Compose — one command, for people and agents |
| Agent setup | `CLAUDE.md`, `.claude/` (settings, skills, hooks, subagents, MCP) |
| CI/CD | GitHub Actions |
| Cloud | OpenTofu (network, EKS, RDS, S3, KMS, IAM, backups), client-side encrypted state |
| Deployment | Helm + Argo CD (GitOps); on-premises package generated from the same charts |
| Database | Versioned migrations applied to every Tenant schema |
| Identity and monitoring | Keycloak OpenTofu provider; versioned Grafana dashboards and alerts |
| Security | Kyverno, Checkov, Renovate, cosign, SBOM (Syft) |
| Secrets | Never in Git: AWS Secrets Manager + External Secrets (SaaS), SOPS (on-premises) |
| Preview | Temporary namespace per PR with anonymized data |

Exception: each Tenant's data and configuration are runtime operations through Tenant Admin or the (audited) Console, not IaC. Feature flag definitions stay in code.

**Reliability, security and LGPD**

- SaaS data in Brazil (`sa-east-1`); daily backup + point-in-time recovery, monthly restore test.
- Availability 99.5% in year 1, 99.9% in year 2. Screens p95 < 300 ms; 1,000-line Pre-bill < 5 s.
- Sizing: ~50 Tenants and 2,000 concurrent Users in year 1, ~300 Tenants in year 2, load-tested before the pilots.
- Append-only audit trail per Tenant; encryption at rest and in transit; field-level encryption and field-level permissions for sensitive data; LGPD flows (consent, access, deletion, retention). Chain of DPAs: customer → TOTVS → Legal Desk for resold Tenants.
- On-premises: monthly stable release, update tool with automatic rollback, last 2 versions supported; on-premises contract priced higher to encourage SaaS.
- Observability: OpenTelemetry → Grafana, Prometheus, Loki.
- Edge security and hardening (ADR-0058): AWS WAF + Shield Standard in SaaS (Coraza + OWASP CRS elsewhere), Gateway API with Envoy Gateway, rate limits per Tenant and User, security headers, Keycloak hardening, ClamAV on uploads, noisy-neighbour limits, a security event stream, Multi-AZ backups with no copy outside Brazil, supply-chain scanning and a penetration test before the first pilot Cutover.
- Workflow Templates (ADR-0059): a firm chooses at setup, and may switch later, how it bills (Centralized billing or Small firm); the template sets the built-in Profiles' Permissions and a few Settings, previews every change and never undoes a firm adjustment unless the administrator selects it. Configuration only, no code per firm type.

**AI eval gate.** It exists before the first AI feature ships.
- **Dataset:** every AI feature has a versioned eval set of anonymized real cases with expected results. Every production 👎 becomes a new case.
- **Grading:** deterministic checks where possible, and Claude as a checklist-based judge for free text.
- **Gate:** any prompt or model change is a PR that runs the evals and shows quality, cost and latency against the current setup. It cannot merge if quality drops below the threshold. The evals also run nightly.
- **Rollout:** a new model goes through the Release Rings.
- **Configuration:** the model is configured per feature, behind one interface.

**Versioning**

| Layer | Scheme | Example | Rule |
| --- | --- | --- | --- |
| Marketing name | Generation + year | LegalDesk 2027 | Changes only for a generational leap, not every year |
| SaaS | Continuous delivery; build in "About" | `2027.3.14+a1b2c3d` | Every Tenant always on the latest; Release Rings and feature flags control what each sees |
| On-premises / dedicated | Calendar `YYYY.M.patch` | `2027.3.0`, `2027.3.1` | One stable release a month; the last 2 are supported |
| Public API and MCP server | Semantic, major version in the URL | `/api/v1`, MCP `v1` | Breaking change = new major; the previous one keeps working ≥ 12 months after a deprecation notice |
| Configuration and schema | Versioned migrations | — | Configuration exports record the schema version they were made with |

## Metrics, KPIs and weekly tracking

Indicators arrive in layers, each answering that phase's question; progress is measured by what is proven, not by tickets closed.

| From | Indicators | Question answered |
| --- | --- | --- |
| Day 1 (engineering) | DORA (deploy frequency, lead time, change-failure rate, time to restore), CI duration, PRs per week, % of agent PRs needing human rework, production defects, % of legacy Acceptance Examples passing, AI cost per PR | Does the small-core + agents model work? |
| MVP, month 2 (ops and product) | SLOs (availability, p95 latency, errors, job queue), % Setup Checklist completed, time to first Invoice, adoption per Feature, tour completion, Help Assistant resolution rate, unanswered questions, 👍/👎, MCP usage | Can a new firm start alone? Where does it get stuck? |
| Pilots, month 3 (Cutover) | Reconciliation differences (= 0), configuration translation coverage, rehearsals run, Cutover duration, rollbacks, tickets per Tenant in the first 30 days, NFS-e rejection rate | Can the next wave start? |
| Waves, month 4+ (business) | % of customers moved per wave, SaaS × on-premises mix, SaaS MRR/ARR, churn during migration, infrastructure cost per Tenant, gross margin, legacy maintenance cost, CSAT/NPS, tickets per Tenant, team size × throughput | Are we reaching SaaS, lower cost and a smaller team? |

Tools: OpenTelemetry → Grafana (operations); product events without personal data in a PostgreSQL analytics schema + Metabase OSS (product and business); GitHub and Linear APIs (engineering).

**Automatic weekly board report**

- **Three progress pipelines:** Capabilities (catalogued → Spec approved → built → Parity Run passed → released); Features (built → Feature Guide → in scope); Tenants (Readiness Scan → cleansed → Pre-load → rehearsals n/3 → sandbox → live).
- **Source:** milestones (MVP, Pilots, each wave) as Linear Projects with target dates; GitHub, CI, Parity Run results and KPIs feed in automatically.
- **Every Friday** a scheduled GitHub Action collects the data and Claude drafts a one-page pt-BR status. It covers:
    - overall RAG status
    - progress per milestone against plan, with burn-up
    - top risks
    - decisions needed from the board and from the TOTVS sponsor
    - KPIs
- **Publishing:** a live dashboard with weekly history, presented directly, plus a Linear project update for the team. The owner reviews the draft in ~10 minutes. If the board prefers slides, the same data produces a weekly deck.

## Team and roles

The whole LegalDesk 2027 team comes from Legal Desk (about 120 people, 40 in development, 18 engineers). The core starts with 1 engineer (platform) and the Domain Expert; the domain engineer joins by week 3; the rest keep the legacy running and join in stages. One named TOTVS sponsor approves scope, the weekly report and resale commercial decisions.

| Role | People | Responsibilities | From |
| --- | --- | --- | --- |
| Platform engineer | 1 | Infrastructure, Keycloak, configuration engine, CI/CD, agent pipeline | Week 1 |
| Domain engineer | 1 | Golden module (Clients and Matters), Spec Factory, Parity Run, migration tool | By week 3 |
| 3rd engineer | 1 | Billing and tax, once Specs start flowing | To be confirmed |
| Domain Expert | 1, full-time | Decides Suspects, maintains the Regulation Reference, approves Specs and release notes, validates in preview | Week 1 |
| Designer (on loan) | 1, ~2 weeks | Extends juriTIs DS Core: brand colour, info, dark mode, chart palette, combobox, command palette, drawer, empty states, modernization | Weeks 1–2 |
| Cutover Team | 4–6 from the legacy team who know customer data | Readiness Scans, cleansing, rehearsals, sandbox, Hypercare | Month 3 |
| Module squads | 1 engineer + agents each | Post-MVP modules (SPED/REINF, Controllership, budget, CRM, archive, document management, Protheus) following the golden module | Months 4–12 |
| Legacy maintenance | Rest of the team | Legal/tax changes, critical bugs, security; shrinks with each completed wave | Today |
| TOTVS sponsor | 1 | Scope, weekly report, Wave 2 incentives, IP agreement | Week 1 |

There is no dedicated QA or designer: agents write and run the tests, and the design system defines the UI. What AI cannot replace — knowing the right answer for billing, taxes and deadlines — stays with the Domain Expert and with each customer's user acceptance before Cutover. While there is a single engineer (weeks 1–2), they take the platform track (bootstrap, configuration engine, Keycloak, tenancy) and the Domain Expert already runs the Spec Factory on LegalDesk 12 code, which Legal Desk owns and which does not wait for the TOTVS agreement. The 2-month MVP holds if the 2nd engineer joins by week 3; each week of delay moves the MVP by about a week, and the weekly report shows it. In month 6 the year-2 team size is set from measured throughput.

## Tools and costs

The software stack is free and open source, plus the Telerik Reporting Legal Desk already licenses. Recurring cost sits in cloud, collaboration tools and Claude subscriptions. It replaces the Oracle, Kendo, Hangfire Pro and Crystal licences. All accounts and licences belong to Legal Desk (ADR-0021).

| Item | Option | Cost |
| --- | --- | --- |
| Languages and frameworks | .NET 10, React, PostgreSQL, Keycloak, OpenTofu, Argo CD, Grafana, Metabase OSS | Free |
| Developer tools | Claude Code in the terminal (main); VS Code + open-source C# extension (optional); Docker Desktop (free under 250 people and US$10M revenue). No Visual Studio or C# Dev Kit | Free |
| Reports | Telerik Reporting, existing licence. If the current version doesn't support .NET 10 on Linux, the upgrade is about US$499–1,199 per developer per year depending on support tier (~US$1.5–3.6K/year for 3 engineers), runtime royalty-free. Confirm with Telerik | Existing licence |
| Repository and CI | Paid GitHub (Team) with Actions minutes | Per user + usage |
| Tracking | Paid Linear plan (the free plan caps active issues) | Per user |
| AI development | Top-tier Claude Code subscription for the engineers and the expert | Per user; the best-returning paid item |
| In-product AI | Claude API: Help Assistant level 1 included; other features sold as an add-on | Usage, passed through |
| SaaS cloud | AWS `sa-east-1`: 1 small EKS cluster, RDS PostgreSQL primary + replica, S3, Secrets Manager | Usage; grows with Tenants |
| Reference environment | Oracle on a dev/test licence to be settled in the TOTVS agreement; retired after the last Cutover | Set in the agreement |

Alternative considered for reports: QuestPDF would need the Professional licence (US$1,999) and only produces developer-written PDFs, with no `.trdp` migration and no designer ([QuestPDF pricing](https://questpdf.com/pricing.html), [Telerik Reporting pricing](https://www.telerik.com/purchase/individual/reporting)). The KPI to watch is **infrastructure cost per Tenant**, which must fall as the SaaS grows.

## Risks and mitigations

The two biggest risks are the TOTVS agreement on SISJURI v11 code and the 2-month MVP, which now includes the configuration engine in the foundation.

| Risk | Impact | Mitigation |
| --- | --- | --- |
| The TOTVS agreement is late or doesn't cover code analysis, the reference environment and migration | Billing Spec Factory and Cutovers stall | Week-1 blocker owned by the TOTVS sponsor; meanwhile the Spec Factory starts on LegalDesk 12 (Legal Desk's own code) |
| MVP scope grows toward parity | MVP and pilots slip | Scope locked in the MVP table; everything else to the post-MVP backlog; weekly review |
| Configuration engine gets too complex or late | Every screen depends on it | Minimal scope in the foundation (Custom Fields, Layouts, Dossier Types), expression-language spike in week 2, golden module as first user |
| Big customers' configurations don't translate | Cutover turns into re-implementation | Configuration Translator + Readiness Scan with an explicit decision per untranslatable item |
| Domain Expert becomes a bottleneck | Specs stall | Expert only decides Suspects and approves; agents do the rest; hours per Capability tracked weekly |
| Legacy bugs copied or wrong rules (billing, deadlines, monetary correction) | Wrong amounts, taxes or deadlines in production | Suspect hunt, Regulation Reference wins, invariant tests, Parity Run with zero unexplained differences |
| Inconsistent or fragile agent code | Fast technical debt | Golden module, `CLAUDE.md`, templates, review by a second agent + an engineer, mandatory CI |
| Cutover window overruns for big customers | Firm down on Monday | History Pre-load, hash-based Delta, ≥ 3 rehearsals under 50% of the window, Sunday go/no-go |
| Customers depend on old behaviour | Resistance and churn | Intentional Divergence list before Cutover, sandbox with own data, TOTVS resale keeps the current contract |
| Law-firm data leak | End of the programme | Only anonymized data outside the locked-down environment, schema per Tenant, encryption, audit, DPA chain |
| Tax changes (IBS/CBS, NFS-e Nacional) during the programme | Rework in two systems | IBS/CBS designed in from day one; legacy frozen except legal changes |

## First 2 weeks

By the end of week 2 the golden module (Clients and Matters) runs end to end on the configuration engine in the preview environment, and agents start scaling from it.

**Week 1 — decisions and foundation**

- [ ] **Blocker:** sign the TOTVS agreement to analyse SISJURI v11 code, run it in the reference environment and cooperate on migration (resale and the DPA chain in the same agreement)
- [ ] Name the TOTVS sponsor; the platform engineer and the Domain Expert start; confirm the domain engineer joins by week 3; release the designer for 2 weeks
- [ ] Announce the legacy feature freeze
- [ ] Buy GitHub (Team), Linear and Claude Code subscriptions; confirm the Telerik Reporting version; create Legal Desk's AWS organization
- [ ] Create the `legaldesk` repository in the programme lead's personal GitHub (moved to Legal Desk's GitHub Enterprise once contracted) from `C:\ProjetosSisjuriNext` (glossary, 22 ADRs, `CLAUDE.md`, onboarding guide and `/bootstrap` skill ready); the engineer follows `docs/ONBOARDING.md` and runs `/bootstrap` in Claude Code
- [ ] Dev Container + Docker Compose, `CLAUDE.md`, modular-monolith skeleton, CI pipeline
- [ ] Designer: fix the brand colour and export juriTIs DS Core tokens to the shadcn theme
- [ ] Choose the 2 Pilot Customers on TOTVS Cloud and start the contract addendum/DPA for anonymized data

**Week 2 — configuration engine, golden module and Spec Factory**

- [ ] Expression-language spike (CEL or JsonLogic) and first version of the configuration engine (Custom Fields, Layouts)
- [ ] Build Clients and Matters by hand with Claude on the engine: domain, API, screens, tests, Feature Guide, tour
- [ ] Keycloak, schema per Tenant, minimal Tenant Admin, audit
- [ ] OpenTofu for the AWS dev cluster + Argo CD + per-PR preview
- [ ] After the agreement: Oracle reference environment and anonymization pipeline with the first pilot copy; full schema dump
- [ ] Domain Expert: first Specs from LegalDesk 12 (Clients, Matters, Dossier Types); after the agreement, the billing Rule Catalogue and the first Spec (currency conversion)
- [ ] Linear with milestones (MVP, Pilots, Waves) and the first automatic weekly report
- [ ] Designer: missing components (combobox, command palette, drawer, empty states) and modernization pass

## Glossary and references

Canonical terms are defined in `GLOSSARY.md`, with terms to avoid:

- **Products and parties:** LegalDesk / LegalDesk 2027, LegalDesk 12, SISJURI v11, Legacy Solution, Development Partner (Legal Desk), Tenant, Client, User
- **Legal:** Matter, Dossier, Dossier Type, Lawsuit, Instance, Claim, Provision, Publication, Deadline, Court Holiday Calendar
- **Configuration:** Custom Field, Custom Record, Layout, Automation
- **Billing and currency:** Pre-bill, Invoice, Service Tax Invoice, Functional/Billing Currency, Exchange Rate
- **E-billing:** E-billing, LEDES Format, E-billing Vendor, Code Set, E-billing Code, E-billing Profile, Timekeeper Classification, E-billing Mapping
- **Migration:** Cutover, Wave, Readiness Scan, Pre-load, Delta, Hypercare
- **Spec Factory:** Spec, Capability, Acceptance Example, Rule Catalogue, Suspect, Intentional Divergence, Regulation Reference, Parity Run
- **Assistance:** Feature, Feature Guide, Guided Tour, Help Assistant, Setup Checklist
- **Operations:** Tenant Admin, Operations Console, Release Ring

**ADRs** in `docs/adr/`:
- 0001 per-Tenant Cutover
- 0002 schema per Tenant
- 0003 no rules in the database
- 0004 one artifact for SaaS and on-premises
- 0005 C#/.NET 10 + Telerik Reporting
- 0006 React + shadcn + juriTIs DS
- 0007 modular monolith
- 0008 three languages, Brazil-only tax
- 0009 configuration, not customer code
- 0010 Keycloak
- 0011 data in Brazil
- 0012 AWS
- 0013 Feature Guides in CI
- 0014 legacy-derived Specs + Parity Run
- 0015 anonymized reference environment
- 0016 new data model
- 0017 Pre-load + Delta
- 0018 everything as code
- 0019 configuration engine
- 0020 single Automation engine
- 0021 Legal Desk owns, TOTVS resells
- 0022 MCP server in the MVP

**Internal sources:** surveys of `C:\ProjetosTotvsDGF` and `C:\ProjetosLegaldesk` (2026-11-27), including the Legal-module study, and the juriTIs DS Core design system in Figma.
