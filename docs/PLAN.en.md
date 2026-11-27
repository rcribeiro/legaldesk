# SISJURI One — Platform Plan

As of 2026-11-27. Portuguese (pt-BR) is the reference version: `docs/PLAN.md`.

## Executive summary

**SISJURI One** replaces SISJURI v11 (Delphi 7 + PL/SQL back-office) and LegalDesk (.NET Framework 4.8 front-office) with one platform in C#/.NET 10, React and PostgreSQL. It is sold as SaaS on AWS or installed by the customer. The programme runs for 2 years. A core of 3 engineers and 1 Domain Expert builds it, with AI agents (Claude Code) writing most of the code, tests and documentation.

| Milestone | When | Outcome |
| --- | --- | --- |
| MVP | Month 2 | Every module in its core flow, ready to sell to a new firm (no migration) |
| Pilots | Month 3 | 2 existing customers moved from TOTVS Cloud to the AWS SaaS |
| Waves 1–4 | Months 4–22 | All customers moved: TOTVS Cloud, on-premises → SaaS, AWS/OCI dedicated, on-premises staying |
| Shutdown | Month 24 | Legacy (SISJURI v11 + LegalDesk) retired |

The decisions that matter most:

- **One Cutover per Tenant**, with no coexistence between legacy and new platform. Closed history is pre-loaded weeks ahead, so the weekend window only moves the Delta (≤ 4 h).
- **No business rules in the database** and **no customer-specific code**, only configuration.
- **Spec Factory**: agents infer specs from the legacy code and hunt bugs with real data. The Domain Expert only decides Keep / Fix / Drop. Every billing delivery passes a **Parity Run** with zero unexplained differences.
- **Everything as code**, from developer machine to production. The platform is **assistive**: docs, tours and the assistant come from one source, enforced by CI.
- **Low cost**: the software stack is 100% free and open source. Paid items are AWS, GitHub, Linear, Claude subscriptions, and in-product AI usage (sold as an add-on).

## Vision, goals and scope

The goal is one modern, light and cheap-to-run product that moves as many firms as possible to SaaS and lets the team shrink over time.

**Current state (repository survey)**

| System | Technology | Own code | Critical points |
| --- | --- | --- | --- |
| SISJURI v11 (`C:\ProjetosTotvsDGF`) | Delphi 7 VCL desktop, dbExpress straight to Oracle, 96 Crystal 11 reports | ~430K lines Pascal + ~260K DFM | ~40% of billing in PL/SQL (`SSJR.FAT_FATURAMENTO` ~8.6K lines); no CI; no full baseline DDL; per-customer forks |
| LegalDesk (`C:\ProjetosLegaldesk`) | .NET Framework 4.8, MVC 5, Web API 2/OData, EF6; Durandal/Knockout + Vue 3 with Kendo | ~935K lines C#, ~405K own JS | Bidirectional sync through 293 triggers in the same Oracle; paid licences (Telerik/Kendo, Hangfire Pro); IIS/Windows |

Assets reused as specification: the 298 rules in `.ia\rules.md`, 4,586 xUnit tests, ~3,160 Playwright tests and the **juriTIs DS Core** design system in Figma.

**Goals**

1. One platform (back-office + front-office) on PostgreSQL, with no Oracle dependency.
2. Move 100% of existing customers, predictably and with a short window.
3. Run as multi-Tenant SaaS (AWS) and installed on any cloud or on-premises, from the same artifact.
4. A modern experience (Conta Azul as reference) that keeps the juriTIs/TOTVS identity.
5. Multi-language (pt-BR, en, es) and multi-currency; tax and banking for Brazil only.
6. Reliable, scalable, light and fast, with minimal licence cost.

**Principles**

- Rebuild only what customers actually use (measured), not 20 years of features.
- Legacy code is a specification, not code to translate; for tax rules, the law is the specification.
- Humans decide, agents execute. Anything that can be checked automatically is checked by CI.
- Legacy feature freeze from now on: only legal/tax changes (IBS/CBS, NFS-e Nacional, REINF), critical bugs and security.

## Architecture and stack

SISJURI One is a **modular monolith** in C#/.NET 10 on PostgreSQL, with a React front end, packaged as identical Linux containers for SaaS and on-premises. Each decision is an ADR in `docs/adr/`.

| Layer | Choice | Cost | ADR |
| --- | --- | --- | --- |
| Backend | C# / .NET 10 LTS, ASP.NET Core, EF Core + Npgsql | Free (MIT) | 0005 |
| Structure | Modular monolith (Legal, Time & Expense, Billing, Receivables/Payables, Accounting Export…) + worker process | — | 0007 |
| Database | PostgreSQL; one schema per Tenant; dedicated database for large Tenants | Free | 0002 |
| Rules | In code only; no business triggers/procedures | — | 0003 |
| Data model | New domain model; every migrated row keeps `legacy_source` + `legacy_id` | — | 0016 |
| Front end | React + TypeScript + Vite + shadcn/ui, theme generated from juriTIs DS Core | Free | 0006 |
| Identity | Keycloak (MFA, Entra ID/Google/SAML SSO) | Free | 0010 |
| Packaging | One artifact: Kubernetes (SaaS) and Docker Compose/k3s (on-premises), PostgreSQL bundled on-premises | Free | 0004 |
| Customization | Tenant Settings, Custom Fields, configurable rules, API + webhooks; zero per-customer code | — | 0009 |
| Languages and tax | pt-BR, en, es; multi-currency; tax/banking Brazil only | — | 0008 |
| SaaS | AWS `sa-east-1` (EKS, RDS PostgreSQL, S3); data in Brazil | Paid (usage) | 0011, 0012 |
| Infrastructure | Everything as code: OpenTofu, Helm, Argo CD (GitOps) | Free | 0018 |
| Jobs and reports | Free jobs (Quartz.NET or a PostgreSQL queue) instead of Hangfire Pro; QuestPDF + Excel export instead of Crystal/Telerik; Metabase OSS later | Free* | 0005 |

\*QuestPDF is free below a revenue threshold; legal must check the licence.

Channels (browser/PWA, Outlook add-in, REST API + webhooks, TOTVS Operations Console) all reach one backend whose modules talk only through internal interfaces and events, backed by PostgreSQL (schema per Tenant), S3 storage, Keycloak and external services.

MVP integrations: NFS-e Padrão Nacional (+ São Paulo if needed), IBS/CBS from the start, boleto/CNAB and PIX, Central Bank PTAX. After the MVP: SPED/EFD/REINF/DIRF, Protheus, document management (iManage, LegalDocs, OneDrive), TAE, Outlook add-in.

## MVP (month 2) and pilot (month 3) scope

In month 2, a new firm can run its whole revenue cycle and legal core on its own, guided by the Setup Checklist. In month 3, 2 existing TOTVS Cloud customers run on the SaaS after Cutover.

| Area | MVP — month 2 | Pilots — month 3 | Later |
| --- | --- | --- | --- |
| Master data | Clients, Matters, professionals, offices/companies, currencies, fee tables | Adjustments from the pilots' real use | — |
| Legal | Lawsuits, Deadlines, agenda, case events, Publication import (1–2 suppliers) + manual triage | AI Publication triage | More suppliers |
| Time & expense | Timesheet, expenses, advances | Outlook add-in (before most Cutovers) | — |
| Billing | Pre-invoice → Invoice → NFS-e Nacional (+ SP) → boleto/PIX → settlement; multi-payer, write-off, multi-currency, IBS/CBS | Parity Run passed on the pilots' data | Other municipalities on demand |
| Finance | Basic receivables and payables, cash, bank reconciliation | DDA, CNAB for the pilots' banks | — |
| Accounting | Export of entries to the firm's accounting system | — | SPED/EFD/REINF/DIRF, Controllership, management KPIs |
| Other modules | — | As the pilots use them | Budget control, CRM, physical archive, document management, Protheus |
| Platform | Tenant Admin, basic Operations Console, Keycloak, audit, LGPD, pt-BR/en/es | Full console, Cutover Playbook, Release Rings | Data-aware assistant (opt-in) |
| Assistance | Feature Guides, Guided Tours, Setup Checklist, Help Assistant (docs only), "What's new" | First in-product AI feature | Tenant-data assistant |
| Reports | Standard reports (PDF) + Excel on every grid + Client documents | Reports the pilots use | Embedded Metabase OSS |

MVP "done" means: a test firm completes the Setup Checklist and issues its first Invoice with a valid NFS-e in the tax authority's test environment, with no human help.

## Two-year roadmap and migration waves

Waves move from the environments we control most to those we control least; the legacy is switched off in month 24. Within each wave, small and simple firms go first and the most customized go last.

| Wave | Months | Who | Destination |
| --- | --- | --- | --- |
| Pilots | 3 | 2 TOTVS Cloud customers | AWS SaaS |
| Wave 1 | 4–9 | Remaining TOTVS Cloud customers | AWS SaaS |
| Wave 2 | 6–15 | On-premises customers who accept SaaS (with an incentive: discount or price freeze) | AWS SaaS |
| Wave 3 | 9–18 | Dedicated AWS and OCI customers | SaaS or a dedicated install on the customer's cloud |
| Wave 4 | 12–22 | On-premises customers who stay on-premises | On-premises package |
| Buffer | 22–24 | — | Legacy shutdown |

Post-MVP modules arrive in parallel, ordered by what the next wave's Tenants need: a Tenant moves only when every module it uses exists on the new platform (ADR-0001). In month 6, the year-2 team size is decided from measured throughput.

## Migration strategy

Each Tenant moves in a single weekend Cutover. The window is cut down to the Delta because all closed history was pre-loaded and reconciled weeks earlier (ADR-0001, ADR-0017).

**Data model.** The new database does not copy the legacy (ADR-0016). Today's three schemas (`RCR`, `SSJR`, `LDESK`), with duplicated tables kept in step by 293 triggers, become one table per concept. Types are proper (money as `numeric` + currency, real dates, foreign keys), and performance is designed in: indexes from real usage, period partitioning, read models for reports. Each entity gets a Legacy → New Mapping Spec generated by agents from a real schema dump. Data bugs become an Intentional Divergence or a cleansing rule applied at the source.

**Cutover Playbook**

| When | Step | Exit criterion |
| --- | --- | --- |
| Week −8 | Automated Readiness Scan: modules and preferences in use, customizations (→ configuration or dropped), volume, data problems, Intentional Divergences, blockers | Readiness score "go"; no blockers |
| Weeks −8 to −4 | Data cleansing in the legacy itself, with the customer | No critical problems left |
| Weeks −6 to −2 | Pre-load of closed history (before the last closed accounting period), reconciled | Zero differences |
| Weeks −6 to −1 | ≥ 3 full timed rehearsals on fresh copies | Last rehearsal: zero differences and < 50% of the window |
| Weeks −2 to 0 | Sandbox with the customer's own data: training + user acceptance | Formal customer sign-off |
| Friday 19:00 | Legacy read-only; Delta migration (per-row hash) | Delta ≤ 4 h |
| Saturday | Automated reconciliation: counts, balance per Client, receivables aging, open Pre-invoices, accounting totals | Signed by the customer's finance lead |
| Sunday 18:00 | Go / no-go. No-go = legacy reopened on Monday, untouched | Decision recorded |
| Weeks +1 and +2 | Hypercare: dedicated channel, Tenant health in the Console | Tickets under control |
| Day +30 | Legacy (read-only) archived | — |

**Things that prevent day-one rejections:**
- Numbering continues exactly where the legacy stopped: NFS-e/RPS, boleto nosso-número and Invoice number.
- Digital certificates and bank agreements are validated during rehearsals.
- Each Tenant receives the list of Intentional Divergences affecting it beforehand.

After go-live there is no rollback to the legacy, only forward fixes. For Tenants staying on-premises, the same tool runs as a container inside the customer's network and data never leaves it.

## AI-driven (agentic) development

Agents write the code, tests, documentation and specs. The 3 engineers own architecture, reviews and the pipeline. The Domain Expert decides only what only a human can decide.

**Spec Factory (per Capability, starting with billing — ADR-0014)**

1. **Catalogue (agents):** a Rule Catalogue built from:
    - PL/SQL: `SSJR.FAT_FATURAMENTO`, `FAT_FN_INDICE_*`, `FNMULTIPAYER` and 66 triggers
    - Delphi: `uFaturamento.pas` and the SQL in the data modules
    - LegalDesk rules: the `Rule` project and `.ia\rules.md`
    - Crystal report formulas
    - the 194 preference keys
2. **Real behaviour (automated):** every historical Invoice becomes an Acceptance Example, together with the entries, tables and exchange rates that produced it. Where that is not enough, the legacy PL/SQL runs in the reference environment on anonymized data (ADR-0015). Manually corrected Invoices are flagged as unreliable.
3. **Two independent drafts (agents):** two agents write the Spec without seeing each other's draft, and a third compares them. Format: plain-language rules + decision tables + examples + traceability.
4. **Bug hunt (agents):** every possible bug becomes a Suspect with evidence, and the agent proposes Keep / Fix / Drop. Signals:
    - PL/SQL × Delphi or v11 × LegalDesk disagreement
    - disagreement between the two drafts
    - conflict with the Regulation Reference (ISS, IRRF, PIS/COFINS/CSLL, LC 116, LC 214/2025)
    - data anomalies
    - past fixes and SysAid tickets
    - never-used code
5. **Domain Expert gate:** reviews the decision tables and decides each Suspect. Each "Fix" becomes an Intentional Divergence. Target: a few hours per Capability.
6. **Build (agents):** tests generated from the examples, plus invariant tests run on thousands of random inputs. Examples of invariants:
    - items add up to the total
    - a multi-payer split adds up to 100%
    - withholding is never negative
    - currency round-trips stay within tolerance
7. **Parity Run (automated gate):** new platform × legacy on the same inputs. It passes only with zero differences that are not Intentional Divergences, and is repeated per Tenant during Cutover rehearsals.
8. **Communication:** each Tenant receives the Intentional Divergences affecting it before Cutover.

Less sensitive modules (Legal, Time & Expense) use the light flow: the Spec is inferred from legacy and reviewed by the expert, without steps 3 and 7.

**Daily delivery flow**

1. An approved Spec becomes Linear issues.
2. Claude Code agents implement in parallel, one feature per agent in separate git worktrees. Each writes unit, integration and Playwright tests, updates the Feature Guide, and opens the PR.
3. CI runs everything and spins up a per-PR preview environment; a second agent reviews the PR.
4. An engineer approves and merges; the expert validates behaviour in the preview when needed.
5. Repo conventions (`CLAUDE.md`, module templates, skills, hooks) and a **golden module** keep the agents consistent. The golden module is Clients and Matters, built by hand in weeks 1–2.

**Data:** no agent or developer laptop ever touches real data. Copies are anonymized inside a locked-down Oracle reference environment:
- Names, CPF/CNPJ, addresses, e-mails and Lawsuit numbers are replaced by consistent fakes.
- Amounts, dates, exchange rates and relationships are kept.
- The pilots authorize this in their contract or DPA.

## Assistive platform

All user help comes from one source per Feature, the Feature Guide, and CI keeps it from going stale (ADR-0013).

| Capability | How it works | When |
| --- | --- | --- |
| Feature Guide | Folder next to each Feature's code: pt-BR/en/es docs, Guided Tour definition, field help, screenshots. CI fails on a missing guide or language, or a tour pointing at a missing element; Playwright re-captures screenshots every release | MVP |
| Technical docs | Generated: API reference (OpenAPI), modules and architecture, ADRs, database diagram. Free static site (Docusaurus or Astro Starlight) + inside the app | MVP |
| Guided Tour | On first visit to each Feature; skippable, replayable from the help menu, progress per User. MIT library (e.g. driver.js) | MVP |
| Setup Checklist | Company and offices, NFS-e certificate, bank accounts, spreadsheet import of Clients and Matters, inviting Users | MVP |
| Empty states and "What's new" | Empty screens explain the next step; "What's new" panel fed by release notes | MVP |
| Help Assistant level 1 | Answers from Feature Guides only, with deep links and a "show me" button that starts the tour. On by default (sends no Tenant data), small cheap model, included in the subscription | MVP |
| Escalation | When it can't resolve, opens a SysAid ticket with the conversation, screen and error; support reviews unanswered questions weekly and improves the guides | MVP |
| Help Assistant level 2 | Answers with Tenant data (e.g. "which Pre-invoices await my approval?") under the User's permissions; opt-in with LGPD consent; part of the AI add-on | After pilots |
| In-product AI | Publication triage, time-entry wording, Pre-invoice review, natural-language search. Off by default, metered and sold as an add-on | From pilots |

**Automatic release notes.**
1. Every PR links its Linear issue and carries a label (`feature`, `fix`, `breaking`, `internal`).
2. When a release is tagged, a GitHub Action collects the PRs and Claude drafts notes for three audiences: Users (3 languages), Tenant Admins, and technical/integrators.
3. The draft arrives as a PR and the expert approves it in minutes. Merging publishes it to "What's new", the docs site and the on-premises package.

Notes follow feature flags: a Tenant sees a feature as new when it is switched on for them, not when the code ships.

## SaaS operations

The SaaS is run through two consoles built in the repo, on infrastructure where nothing in production is changed by hand.

**Consoles**

- **Tenant Admin**, in the app, for the firm's administrator. In the MVP. It covers:
    - Users, roles and SSO
    - Tenant Settings and Custom Fields
    - audit log and AI consents
    - usage and plan
- **Operations Console**, for TOTVS staff only. It uses a separate Keycloak realm with MFA, and every action is audited. Basic in the MVP, complete for the pilots. It covers:
    - Tenant lifecycle: create, suspend, restore, export, LGPD deletion
    - plans and entitlements: modules, AI add-on, User limits
    - feature flags and Release Rings (internal → pilots → early adopters → everyone)
    - per-Tenant health and Cutover tracking
    - time-limited support access, with the Tenant's consent
    - usage metering exported to TOTVS billing
    - on-premises fleet view: version, licence, heartbeat

**Everything as code (ADR-0018)**

| Layer | Free tool |
| --- | --- |
| Dev environment | Dev Container + Docker Compose (PostgreSQL, Keycloak, worker) — one command, for people and agents |
| Agent setup | `CLAUDE.md`, `.claude/` (settings, skills, hooks, subagents, MCP) |
| CI/CD | GitHub Actions |
| Cloud | OpenTofu (network, EKS, RDS, S3, KMS, IAM, backups), client-side encrypted state |
| Deployment | Helm + Argo CD (GitOps); on-premises package generated from the same charts |
| Database | Versioned migrations applied to every Tenant schema |
| Identity and monitoring | Keycloak OpenTofu provider; versioned Grafana dashboards and alerts |
| Security | Kyverno, Checkov, Renovate, cosign, SBOM (Syft) |
| Secrets | Never in Git: AWS Secrets Manager + External Secrets (SaaS), SOPS (on-premises) |
| Preview | Temporary namespace per PR with anonymized data |

Exception: each Tenant's data and configuration are runtime operations done through the (audited) Console, not IaC. Feature flag definitions stay in code.

**Reliability, security and LGPD**

- SaaS data in Brazil (`sa-east-1`); daily backup + point-in-time recovery, monthly restore test.
- Availability: 99.5% in year 1, 99.9% in year 2. Performance: screens p95 < 300 ms; 1,000-line Pre-invoice < 5 s.
- Sizing: ~50 Tenants and 2,000 concurrent Users in year 1, ~300 Tenants in year 2, load-tested before the pilots.
- Append-only audit trail per Tenant; encryption at rest and in transit; field-level encryption for sensitive data; LGPD flows (consent, access, deletion, retention).
- On-premises: monthly stable release, update tool with automatic rollback, last 2 versions supported; on-premises contract priced higher to encourage SaaS.
- Observability: OpenTelemetry → Grafana, Prometheus, Loki.

**AI eval gate.** It exists before the first AI feature ships.
- **Dataset:** every AI feature has a versioned eval set of anonymized real cases with expected results. Every production 👎 becomes a new case.
- **Grading:** deterministic checks where possible, and Claude as a checklist-based judge for free text.
- **Gate:** any prompt or model change is a PR that runs the evals and shows quality, cost and latency against the current setup. It cannot merge if quality drops below the threshold. The evals also run nightly.
- **Rollout:** a new model goes through the Release Rings.
- **Configuration:** the model is configured per feature, behind one interface.

## Metrics, KPIs and weekly tracking

Indicators arrive in layers, each answering that phase's question. Progress is measured by what is proven, not by tickets closed.

| From | Indicators | Question answered |
| --- | --- | --- |
| Day 1 (engineering) | DORA (deploy frequency, lead time, change-failure rate, time to restore), CI duration, PRs per week, % of agent PRs needing human rework, production defects, % of legacy Acceptance Examples passing, AI cost per PR | Does the 3-engineer + agents model work? |
| MVP, month 2 (ops and product) | SLOs (availability, p95 latency, errors, job queue), % of Setup Checklist completed, time to first Invoice, adoption per Feature, tour completion, Help Assistant resolution rate, unanswered questions, 👍/👎 | Can a new firm start alone? Where does it get stuck? |
| Pilots, month 3 (Cutover) | Reconciliation differences (= 0), rehearsals run, Cutover duration, rollbacks, tickets per Tenant in the first 30 days, NFS-e rejection rate | Can the next wave start? |
| Waves, month 4+ (business) | % of customers moved per wave, SaaS × on-premises mix, SaaS MRR/ARR, churn during migration, infrastructure cost per Tenant, gross margin, legacy maintenance cost, CSAT/NPS, tickets per Tenant, team size × throughput | Are we reaching SaaS, lower cost and a smaller team? |

Tools: OpenTelemetry → Grafana (operations); product events without personal data in a PostgreSQL analytics schema + Metabase OSS (product and business); GitHub and Linear APIs (engineering).

**Automatic weekly board report**

- **Three progress pipelines:** Capabilities (catalogued → Spec approved → built → Parity Run passed → released); Features (built → Feature Guide → in scope); Tenants (Readiness Scan → cleansed → Pre-load → rehearsals n/3 → sandbox → live).
- **Source:** milestones (MVP, Pilots, each wave) as Linear Projects with target dates; GitHub, CI, Parity Run results and KPIs feed in automatically.
- **Every Friday** a scheduled GitHub Action collects the data and Claude drafts a one-page pt-BR status. It covers:
    - overall RAG status
    - progress per milestone against plan, with burn-up
    - top risks
    - decisions needed from the board
    - KPIs
- **Publishing:** a live dashboard, with weekly history to show trends, presented directly, plus a Linear project update for the team. The owner reviews the draft in ~10 minutes before the meeting. If the board prefers slides, the same data produces a weekly deck.

## Team and roles

For the first 3 months, 4 people plus agents build SISJURI One. The other ~37 keep the legacy running and join the new platform in stages.

| Role | People | Responsibilities | From |
| --- | --- | --- | --- |
| Core engineers | 3 (the strongest) | Architecture, golden module, agent pipeline, PR review and merge, Parity Run, IaC | Month 0 |
| Domain Expert | 1, full-time (the best billing and tax expert) | Decides Suspects, maintains the Regulation Reference, approves Specs and release notes, validates in preview | Month 0 |
| Designer (on loan) | 1, ~2 weeks | Extends juriTIs DS Core: brand colour, info, dark mode, chart palette, combobox, command palette, drawer, empty states, modernization | Weeks 1–2 |
| Cutover Team | 4–6 from the legacy team who know customer data | Readiness Scans, cleansing, rehearsals, sandbox, Hypercare | Month 3 |
| Module squads | 1 engineer + agents each | Post-MVP modules (SPED/REINF, Controllership, budget, CRM, archive, document management, Protheus) following the golden module | Months 4–12 |
| Legacy maintenance | Rest of the team | Legal/tax changes, critical bugs, security; shrinks with each completed wave | Today |

There is no dedicated QA or designer: agents write and run the tests, and the design system defines the UI. What AI cannot replace is knowing the right answer for billing, taxes and deadlines. That stays with the Domain Expert and with each customer's user acceptance before Cutover. In month 6 the year-2 team size is set from measured throughput.

## Tools and costs

The whole software stack is free and open source. Recurring cost sits in cloud, collaboration tools and Claude subscriptions, and it replaces the Oracle, Telerik/Kendo, Hangfire Pro and Crystal licences.

| Item | Option | Cost type |
| --- | --- | --- |
| Languages and frameworks | .NET 10, React, PostgreSQL, Keycloak, OpenTofu, Argo CD, Grafana, Metabase OSS | Free |
| Editor | VS Code + open-source C# extension + Claude Code (no Visual Studio or C# Dev Kit, which need paid licences at TOTVS's size) | Free |
| Repository and CI | Paid GitHub (Team) with Actions minutes | Per user + usage |
| Tracking | Paid Linear plan (the free plan caps active issues) | Per user |
| AI development | Top-tier Claude Code subscription for the 3 engineers and the expert | Per user; the best-returning paid item |
| In-product AI | Claude API: Help Assistant level 1 included in the subscription; other features sold as an add-on | Usage, passed through |
| SaaS cloud | AWS `sa-east-1`: 1 small EKS cluster, RDS PostgreSQL primary + replica, S3, Secrets Manager | Usage; grows with Tenants |
| Reference environment | Oracle on an existing TOTVS dev/test licence, retired after the last Cutover | No new cost |
| PDF reports | QuestPDF (free below a revenue threshold — check the licence) | To confirm |

Purchasing should quote the monthly figures at project start. The KPI to watch is **infrastructure cost per Tenant**, which must fall as the SaaS grows.

## Risks and mitigations

The biggest risk is the 2-month MVP with every module. It is only feasible at core-flow depth and with the scope locked.

| Risk | Impact | Mitigation |
| --- | --- | --- |
| MVP scope grows toward parity | MVP slips; pilots slip | Scope locked in the MVP table; everything else goes to the post-MVP backlog; weekly board review |
| Domain Expert becomes a bottleneck | Specs stall | Expert only decides Suspects and approves; agents do the rest; hours per Capability tracked weekly |
| Legacy bugs copied or wrong rules | Wrong Invoices and taxes in production | Suspect hunt, Regulation Reference wins, invariant tests, Parity Run with zero unexplained differences |
| Inconsistent or fragile agent code | Fast technical debt | Golden module, `CLAUDE.md`, templates, review by a second agent + an engineer, mandatory CI |
| Cutover window overruns for big customers | Firm down on Monday | History Pre-load, hash-based Delta, ≥ 3 rehearsals under 50% of the window, Sunday go/no-go |
| Customers depend on old behaviour or customizations | Resistance and churn | Readiness Scan, Intentional Divergence list before Cutover, sandbox with own data, commercial incentive |
| Law-firm data leak | End of the programme | Only anonymized data outside the locked-down environment, schema per Tenant, encryption, audit, DPA |
| Tax changes (IBS/CBS, NFS-e Nacional) during the programme | Rework in two systems | IBS/CBS designed in from day one; legacy frozen except for legal changes |
| Brand rules require PO UI or a corporate identity service | Front-end or Keycloak swap | Validate with TOTVS Brand/Design and Architecture in week 1 (ADR-0006, ADR-0010) |
| Name "SISJURI One" unavailable | Rebranding | INPI search by Legal/Marketing before announcing |

## First 2 weeks

By the end of week 2, the golden module (Clients and Matters) runs end to end in the preview environment, and agents start scaling out from it.

**Week 1 — decisions and foundation**

- [ ] Name the 3 engineers and the Domain Expert; release the designer for 2 weeks
- [ ] Announce the legacy feature freeze
- [ ] Check with Brand/Design whether PO UI is mandatory, with Architecture whether a corporate identity service is mandatory, and with Infrastructure whether an IaC standard exists
- [ ] Request an INPI trademark search for "SISJURI One"
- [ ] Buy GitHub (Team), Linear and Claude Code subscriptions; create the AWS account/organization
- [ ] Create the `sisjuri-one` GitHub repository from `C:\ProjetosSisjuriNext` (glossary and 18 ADRs already there)
- [ ] Dev Container + Docker Compose, `CLAUDE.md`, modular-monolith skeleton, CI pipeline
- [ ] Designer: fix the brand colour and export the juriTIs DS Core tokens to the shadcn theme
- [ ] Choose the 2 Pilot Customers on TOTVS Cloud and start the contract addendum/DPA for anonymized data use

**Week 2 — golden module and Spec Factory**

- [ ] Build Clients and Matters by hand with Claude: domain, API, screens, tests, Feature Guide, tour
- [ ] Keycloak, schema per Tenant, minimal Tenant Admin, audit
- [ ] OpenTofu for the AWS dev environment + Argo CD + per-PR preview
- [ ] Set up the Oracle reference environment and anonymization pipeline with the first pilot copy; extract a full schema dump
- [ ] Run the billing Rule Catalogue and the first Spec (currency conversion) up to the expert gate
- [ ] Set up Linear with milestones (MVP, Pilots, Waves) and the first automatic weekly report
- [ ] Designer: missing components (combobox, command palette, drawer, empty states) and modernization pass

## Glossary and references

Canonical terms are defined in `GLOSSARY.md` (with terms to avoid): Tenant, Client, User, Matter, Lawsuit, Publication, Deadline, Pre-invoice, Invoice, Service Tax Invoice, Functional/Billing Currency, Exchange Rate, Cutover, Wave, Readiness Scan, Pre-load, Delta, Hypercare, Spec, Capability, Acceptance Example, Rule Catalogue, Suspect, Intentional Divergence, Regulation Reference, Parity Run, Feature, Feature Guide, Guided Tour, Help Assistant, Setup Checklist, Tenant Admin, Operations Console, Release Ring.

**ADRs** in `docs/adr/`:
- 0001 per-Tenant Cutover, no coexistence
- 0002 schema per Tenant
- 0003 no rules in the database
- 0004 one artifact for SaaS and on-premises
- 0005 C#/.NET 10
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
- 0018 everything as code (OpenTofu)

**Internal sources:** surveys of `C:\ProjetosTotvsDGF` and `C:\ProjetosLegaldesk` (2026-11-27) and the juriTIs DS Core design system in Figma.
