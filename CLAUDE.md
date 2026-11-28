# LegalDesk 2027

The new LegalDesk platform: back-office (replacing TOTVS's SISJURI v11) and front-office (replacing LegalDesk 12) in one product, built by Legal Desk with AI agents. SaaS on AWS, or installed by the customer.

## Read first, in this order

1. `GLOSSARY.md`: the canonical domain language. Use these terms exactly in code, tests, docs and conversation. Never use a term listed under _Avoid_. If a new concept appears, propose a glossary entry before naming it in code.
2. `docs/adr/`: binding architecture decisions. Follow them. To change one, propose a new ADR that supersedes it (format in the domain-modeling skill); never silently deviate.
3. `docs/PLAN.en.md` (English) / `docs/PLAN.md` (pt-BR, reference): scope, MVP, roadmap, team, environments.

## Non-negotiable rules

- **No real customer data.** Never on a laptop, in a prompt, a test, a fixture or a log. Only anonymized copies inside the locked-down reference environment (ADR-0015).
- **No per-customer code.** Tenants differ only by configuration, Automations, API and webhooks (ADR-0009, ADR-0019, ADR-0020).
- **No business logic in the database.** No business triggers or stored procedures (ADR-0003).
- **No secrets in Git.** Use `.env.local` (git-ignored) locally, and AWS Secrets Manager or SOPS elsewhere.
- **Every Feature ships with its Feature Guide** (pt-BR, en, es docs, Guided Tour, field help). CI enforces it (ADR-0013).
- **Licences:** only free/OSS dependencies, plus Telerik Reporting (ADR-0005). Ask before adding any dependency with a non-OSI licence.

## Stack (summary; the ADRs are authoritative)

- C#/.NET 10, ASP.NET Core, EF Core + Npgsql, PostgreSQL, one schema per Tenant; a modular monolith plus a worker.
- React + TypeScript + Vite + shadcn/ui, themed from juriTIs DS Core.
- Keycloak; Docker Compose locally; Helm + Argo CD + OpenTofu in the cloud.

## Working agreements for agents

- One task per git worktree and branch. Small PRs that link their Linear issue and carry a label (`feature`, `fix`, `breaking`, `internal`).
- Run the same commands CI runs before opening a PR: `make lint test`.
- Follow the golden module (Clients and Matters) as the template for new modules, once it exists.
- When unsure about a business rule, stop and ask the Domain Expert; never guess billing, tax or deadline behaviour.

## Getting started

New engineer: follow `docs/ONBOARDING.md`, then run `/bootstrap` in Claude Code at the repo root.
