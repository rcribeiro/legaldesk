---
name: bootstrap
description: Set up a LegalDesk 2027 engineer's local environment and, on an empty repo, scaffold the agreed skeleton step by step. Use when a new engineer runs /bootstrap or asks to set up, verify or repair their dev environment.
disable-model-invocation: true
---

# Bootstrap a LegalDesk 2027 development environment

You are setting up the engineer's machine and, if the repository has no code yet, the project skeleton. Work in **phases**. After each phase, show a short result and wait for the engineer's go-ahead before the next one. Never use `sudo` or install system packages yourself: tell the engineer the exact command and wait. Never touch real customer data.

## Phase 0 — Context

Read `CLAUDE.md`, `GLOSSARY.md`, every file in `docs/adr/`, and the "Environments" and "First 2 weeks" sections of `docs/PLAN.en.md`. Summarize in 5 lines what you will build and which ADRs constrain it.

## Phase 1 — Prerequisites

Run `bash scripts/check-prereqs.sh`.

- For every MISSING item, give the engineer the exact install command from `docs/ONBOARDING.md` and wait for them to run it.
- User-level tools you may install yourself, after asking: `nvm` + Node LTS, and the devcontainer CLI (`npm i -g @devcontainers/cli`).

Re-run the script until nothing is MISSING.

## Phase 2 — Decide: verify or scaffold

- If `src/` and `compose.yaml` exist, go to Phase 4 (verify).
- Otherwise, show the skeleton below, ask the engineer to confirm or adjust it, then create a branch `bootstrap/skeleton` and go to Phase 3.

## Phase 3 — Scaffold (one commit per step; build and test after each)

Pin every version exactly: the latest stable at the time, written in `Directory.Packages.props`, `package.json` and the image tags.

1. **Dev container**: `.devcontainer/devcontainer.json` + `Dockerfile` with the .NET 10 SDK, Node LTS, Playwright browsers, Claude Code, `gh`, `make`.
2. **Local services**: a `compose.yaml` with:
    - PostgreSQL
    - Keycloak in dev mode, importing `infra/keycloak/realm-dev.json`, with a demo Tenant realm and test Users
    - Mailpit
    - MinIO

    Plus a `.env.example` (no secrets), and `.env.local` git-ignored.
3. **Backend**: `LegalDesk.sln` with:
    - `src/Host.Api` and `src/Host.Worker`
    - `src/Platform/{Tenancy,Identity,Configuration,Automation,Audit}`
    - `src/Modules/{Legal,TimeExpense,Billing,Finance,AccountingExport}`, each with Domain / Application / Infrastructure / Api folders, and no cross-module references except a `Contracts` project
    - `tests/` with xUnit and Testcontainers
    - `GET /health` and an EF Core migration per module that creates its schema per Tenant
4. **Front end**: `web/` with React + TypeScript + Vite + Tailwind + shadcn/ui, a placeholder theme in `web/src/theme/tokens.css` (to be replaced by the juriTIs DS Core export), sign-in through Keycloak (OIDC), and a home page that calls `/health`.
5. **Developer commands**: a `Makefile` with `up`, `down`, `logs`, `build`, `test`, `lint`, `seed`, `e2e`, `reset`. `make seed` creates an anonymized demo Tenant with **synthetic** data only.
6. **Quality**: Playwright smoke test (sign in → home page shows "healthy"), `dotnet format`, ESLint/Prettier, an architecture test that fails on a cross-module reference.
7. **CI**: `.github/workflows/ci.yml` running `make lint test e2e` with Testcontainers, plus a Feature Guide check stub (ADR-0013).
8. **Docs**: update `CLAUDE.md` "Getting started" with the real commands.

## Phase 4 — Verify

Run `make up seed`. Then check:

- API `/health` returns 200
- Keycloak login works with the seeded test User
- the web app loads and shows "healthy"
- Mailpit and MinIO consoles respond

Then run `make test e2e`. Fix anything that fails before moving on.

## Phase 5 — Finish

- Push the branch and open a PR with `gh pr create`, linking the Linear issue if the engineer gives one.
- Print a checklist: each service with its local URL, what was verified, and what is still open.
- Suggest the next tasks from "First 2 weeks" in `docs/PLAN.en.md`: the expression-language spike, the configuration engine core, then the golden module (Clients and Matters).

## Guardrails

- Follow the ADRs. If something in this skill conflicts with an ADR, the ADR wins; tell the engineer.
- Ask before adding any dependency whose licence is not OSI-approved (Telerik Reporting is the only pre-approved exception).
- Keep secrets out of Git.
- Use glossary terms for every name you create.
