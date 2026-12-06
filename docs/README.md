# LegalDesk 2027 documentation

The one place to start. Everything the team needs is in this repository and linked from here, by need. The repository is public: nothing here holds secrets, customer data or details of a customer's environment.

The ADR and Spec indexes and the database pages are **generated** and checked by CI (`make docs-index`, `make db-diagram`), so they can't go stale.

## Getting started

- [Onboarding](ONBOARDING.md): requirements, install, the local stack, demo Users.
- [Local development reference](LOCAL-DEV.md): the demo Tenant's records, [memory on a 16 GB machine](LOCAL-DEV.md#running-on-a-machine-with-16-gb), [troubleshooting](LOCAL-DEV.md#troubleshooting-the-local-stack).
- [CLAUDE.md](../CLAUDE.md): the rules every engineer and agent follows, the stack and the code map.
- [Glossary](../GLOSSARY.md): the domain words to use in code, tests, docs and conversation.
- Agent types and their models: [`.claude/agents/`](../.claude/agents/).

## Architecture

- [Tech stack and deployment](architecture/tech-stack.md) ([pt-BR](architecture/tech-stack.pt-BR.md)): the stack and why, the architecture, request flow and deployment diagrams, versions in use, readiness for production, licences and costs.
- [Database](architecture/database/README.md): every table by module, with ER diagrams and the foreign keys across modules. Generated from the migrated schema; the same model on Oracle.
- [Architecture Decision Records](adr/README.md): the binding decisions, with status and date.

## Product

- [Plan](PLAN.en.md) ([pt-BR, reference](PLAN.md)): scope, MVP, roadmap, team, environments.
- [Specs](specs/INDEX.md): what each Feature does, with status and date. How a Spec is written: [specs/README.md](specs/README.md).
- UX: [reference patterns](ux/reference-patterns.md) (Conta Azul's interactions, juriTIs DS Core's look), [Design System fidelity](ux/ds-fidelity.md), [list parity with LegalDesk 12](ux/list-parity.md), [clickable prototypes](ux/prototypes/README.md).
- [Terminology](terminology.md): pt-BR, en and es wording for the UI.
- Feature Guides (user help in three languages) live with each Feature in `web/src/features/<feature>/guide/` (ADR-0013).

## Legacy and migration

Research on SISJURI v11 and LegalDesk 12, and how their data maps to the new model:

- Mappings: [Clients and Matters](legacy/client-matter-mapping.md), [Professionals and time](legacy/professionals-time-mapping.md), [field gaps](legacy/field-gap-analysis.md), [how SISJURI and LegalDesk 12 sync](legacy/sisjuri-ld12-sync.md).
- Billing research: [Billing Arrangements](legacy/billing-arrangements-research.md), [open points](legacy/billing-open-points-research.md), [rate exceptions](legacy/rate-exceptions-research.md), [batch Pre-bills](legacy/prebill-batch-research.md), [e-billing](legacy/ebilling-research.md), [LEDES formats](legacy/ledes-formats.md), [Brazilian tax rules](rules/brazilian-tax-legislation.md).
- Other: [person roles](legacy/person-roles-research.md), [timesheet policies](legacy/timesheet-policies-research.md), [home dashboard](legacy/lddashboard-research.md), [conditions stored as data](legacy/configurable-conditions.md), [revenue allocation for Analytics](legacy/analytics-allocation-summary.md).
- Running the Pre-load: [`migration-clients-matters.md`](specs/migration-clients-matters.md), "Running the Pre-load". Migration reports stay on the machine that ran them (git-ignored, ADR-0025).

## Analyses and decisions

[Analyses](analysis/README.md) written for the product owner: options, legacy research and recommendations, dated. Decisions themselves go into ADRs and Specs.

## Testing and quality

- What CI runs and when: the rules at the top of [`.github/workflows/ci.yml`](../.github/workflows/ci.yml); the same commands run locally (`make lint test e2e`, `make help`).
- [Query budgets](../tests/budgets.json): the database round trips each hot endpoint may make; they only go down (CLAUDE.md, "Query budgets").
- [Conformance cases](../tests/conformance/): shared JSON cases that the C# and TypeScript code both run (expressions, Layouts, durations, valuation, Pre-bill math, invoice series, due dates, monetary correction, Payor line shares).
- [Performance suites](../.github/workflows/performance.yml): synthetic data at the largest expected volume, nightly and weekly (`make test-performance`).
- [Mutation testing](testing/mutation.md) of the pure money code (Stryker.NET): whether the tests would notice a change to valuation, Pre-bill math, Payor splits, due dates, Edit Total or invoice numbering; monthly and `make mutation`.
- Golden billing scenarios: to be linked here once they land.
- Architecture tests: [`tests/Architecture.Tests`](../tests/Architecture.Tests) (module boundaries, registration order).

## Operations

- Local stack: [Onboarding](ONBOARDING.md) and `make help` (`up`, `down`, `logs`, `migrate`, `seed`, `reset`, `preview`).
- Infrastructure as code: [`infra/`](../infra/) (Keycloak realm and theme, SeaweedFS, the synthetic legacy Oracle). The cloud side (OpenTofu, Helm, Argo CD) is designed in ADR-0004, ADR-0012 and ADR-0018 and not built yet: see [Readiness](architecture/tech-stack.md#readiness-what-is-built-and-what-production-still-needs).
- Security and hardening: [ADR-0058](adr/0058-edge-security-and-platform-hardening.md).
