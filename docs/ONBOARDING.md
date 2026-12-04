# Onboarding — LegalDesk 2027 engineer

About 1 hour of manual setup, then Claude does the rest with `/bootstrap`.

## 1. Install on Windows (needs admin; do once)

1. **WSL2 + Ubuntu.** In an admin PowerShell, run `wsl --install -d Ubuntu`, reboot, then create your Linux user. All development happens inside WSL: it is faster for containers and identical to CI.
2. **Docker Desktop**, with the WSL2 backend and "WSL integration" enabled for Ubuntu (Settings → Resources → WSL integration). It is free for Legal Desk (under 250 people and US$10M revenue).
3. **Optional:** VS Code with the "WSL" extension, for debugging and browsing code.

## 2. Inside Ubuntu (WSL)

```bash
sudo apt update && sudo apt install -y git make curl unzip jq libatomic1
# GitHub CLI: https://github.com/cli/cli/blob/trunk/docs/install_linux.md
gh auth login                      # use your Legal Desk GitHub account
curl -fsSL https://claude.ai/install.sh | bash   # Claude Code; sign in with your Legal Desk Claude account
mkdir -p ~/src && cd ~/src
gh repo clone rcribeiro/legaldesk   # moves to Legal Desk's GitHub Enterprise later
cd legaldesk
claude
```

Clone into the Linux filesystem (`~/src`), **not** under `/mnt/c/...`: Windows drives are slow from WSL.

## 3. In Claude Code

Type `/bootstrap`. Claude will:

1. Check your prerequisites and tell you exactly what's missing.
2. Read the glossary, the ADRs and the plan.
3. Build the local environment (dev container + Docker Compose: PostgreSQL, Keycloak, Mailpit, MinIO), or check it if it already exists.
4. On an empty repository, scaffold the agreed skeleton step by step, asking you to confirm before each step.
5. Start everything and run the smoke tests.
6. Finish with a checklist of what works and the next tasks.

## Accounts you need (ask the programme lead)

- GitHub: collaborator on `rcribeiro/legaldesk` (moves to Legal Desk's GitHub Enterprise later)
- Claude: a Legal Desk Claude Code seat
- Linear: Legal Desk workspace
- AWS: SSO access to the dev account (week 2, for the dev cluster)

## Rules worth repeating

No real customer data on your machine, ever. No secrets in Git. Read `CLAUDE.md` once.

## Demo Users (synthetic)

`make up seed` gives the `demo` Tenant one User per built-in Profile, all with the password `DEMO_USER_PASSWORD` from `.env.local`, and a small set of synthetic records to test each role with (made-up names, "Exemplo"; never real data):

| Login | Profile | Professional |
| --- | --- | --- |
| `ana.admin` | Administrador (Tenant Admin) | |
| `bruno.lawyer` | Advogado | BRU, Advogado |
| `carla.partner` | Sócio revisor | CAR, Sócio, partner and reviewer |
| `diego.billing` | Faturista | |
| `elisa.billingadmin` | Administrador de faturamento | |
| `fabio.finance` | Administrador financeiro | |
| `gabi.paralegal` | Paralegal | GAB, Paralegal |
| `heitor.trainee` | Estagiário | HEI, Estagiário |
| `iris.secretary` | Secretariado (records Carla's time) | |
| `joao.readonly` | Somente consulta | |
| `lucas.coordinator` | Coordenador (leads Gabriela and Heitor) | LUC, Advogado |
| `marina.manager` | Gerente jurídico (approves anyone's time, no billing data) | MAR, Sócio, partner |

The records: Office "São Paulo (demonstração)"; Clients Construtora Horizonte and Distribuidora Aurora, two Matters each, Carla the Responsible Partner of three; Billing Arrangements with two Payors (60/40) on one Matter, one Matter's expenses billed by a separate arrangement, and two Matters' fees billed by one shared arrangement; the Work Groups "Equipe da Carla (demonstração)" (Carla leads Bruno, Gabriela and Heitor) and "Equipe do Lucas (demonstração)" (Lucas leads Gabriela and Heitor); Time Entries on the last four business days, one of Gabriela's open entries billed as Bruno (the billed-as marker on the review screens; a re-run picks or records another when that one went onto a Pre-bill); the Rate Table `DEMO-BRL` (BRL, from 01/2026, a rate for every Category of the Tenant: a Category added later gets the Advogado's rate on the next `make seed`), the default of both Clients and on every one of their Matters' Rate Terms, so hourly pre-bills value their time; one more Matter each billed with a minimum (Horizonte, "Consultoria tributária – valor mínimo", R$ 3.000,00 a month from 11/2026) and with an overall cap (Aurora, "Auditoria trabalhista – limite geral", R$ 5.000,00, with 14 hours of Bruno's last month, so that month's batch shows the cap line); the vacation settings (Complementary Time Client "Escritório Demonstração – tempo interno", its Vacation Matter "Férias", billed as no charge, and the Activity Type "Férias"); the Activity Type "Reunião" with a Default Narrative; and the national holidays of 2026 and 2027, as Feriados do escritório › Importar feriados adds them.

One custom Profile, **Faturista sem valores** (the Faturista's Permissions without `billing.view-amounts`), is given to nobody: to see the screens without amounts, sign in as `ana.admin` and give it to a User (Administração › Usuários), e.g. `joao.readonly`. `make seed` never takes a Profile away from a User, so once given it stays (and may be the Active Profile, chosen at the top right): if `joao.readonly` no longer acts as Somente consulta, switch his Profile back or remove the extra one in Administração › Usuários.

`make seed` can run again on an existing Tenant: it finds what it made and adds only what is missing; what a User changed (a Rate Table's rates, a Matter's Rate Terms, a vacation setting, a holiday, an arrangement's method) stays as it is. It finds its Time Entries by Professional and Matter: a seeded entry you delete comes back on the next `make seed` when that Professional has no other time on the Matter. A Default Narrative is added only to an Activity Type no User has saved, so one you clear stays cleared.

**Pre-bills at volume: `make seed-volume`.** Opt-in, after `make seed` and with the worker up (`make up`): it adds large synthetic Pre-bills to the `demo` Tenant to try the Pre-bill review at volume (`docs/specs/prebill-review.md` §8 step 12). It bills last month's fees through a real Pre-bill Batch (requested by `diego.billing`, so it shows under Pré-faturas › Lotes) and prints each Pre-bill's link:

- **Volume:** "Contrato global – volume (demonstração)" of Grupo Industrial Volume Exemplo S.A.: many Matters and Payors under one arrangement with a 10 % discount, two or three Matters with tens of thousands of entries;
- **Deep:** "Ação civil pública – volume (demonstração)", one Matter alone with many entries;
- smaller ones of Exemplo Trading International Inc.: a USD arrangement with its own USD Rate Table and two Payors (70/30), a per-invoice cap of R$ 20.000,00 that binds, a Valor mínimo of R$ 80.000,00 above the month's time, and a Matter with deferred entries (120 deferred from the month before into this one, 40 still deferred to next month).

`PROFILE` sets the size: `small` (≈ 10,000 entries, 30 Matters, 10 Payors), `medium`, the default (≈ 100,000 entries: 200 Matters, 50 Payors, Matters of 20,000 and 10,000 entries, a deep Pre-bill of 10,000), or `large` (≈ 1,000,000 entries: 500 Matters, 300 Payors, Matters of 50,000, 30,000 and 20,000, a deep Pre-bill of 50,000). Measured on the 11 GB laptop: `medium` 1.5 min, `large` 8 min (most of it creating the Matters and Payors one by one through the services, then ≈ 2 min of entries and 3.5 min of emission). The entries are written set-based (`INSERT … SELECT` over `generate_series`) and valued by the engine itself, once per distinct input, so the nightly revaluation finds nothing to change. Synthetic Professionals ("Profissional Volume NN Exemplo", no User) record them, so at volume each has hundreds of hours a day, and the Professionals tab and team widgets show it: don't use them to try the timesheet. Section Reviewers come from the Matters: Carla, Marina and Lucas each review some sections, and one in ten has none (*Sem revisor*); Bruno is on some routes but doesn't review, since Advogado lacks "Revisar pré-faturas dos meus casos" (`docs/specs/prebill-review.md` §7 O11). It can run again: it keeps what it made, adds missing entries, and skips an arrangement that already has an open Pre-bill; `make seed-volume RESET=1` cancels those Pre-bills first and generates them again (going from `large` back to `medium` keeps the extra entries: `make reset seed` starts over). PostgreSQL only, and only in the Development environment (as `make seed`).

On Vite's dev server (`make up`, http://localhost:5173) the page before sign-in lists these Users with what to test with each; a click opens the Keycloak sign-in page with the login filled in, and you type `DEMO_USER_PASSWORD`. The list is local development only: it loads under `import.meta.env.DEV`, and `npm run lint` fails if a production build contains it.

To add a demo User: one line in `Users` of `src/Host.Api/DemoTenant.cs`, its entry in `infra/keycloak/realm-dev.json` and in `web/src/dev/demo-users.ts` (with its "what to test" line in `demo-users-panel.tsx`; `demo-users.test.ts` checks the three agree); then `make realm-sync seed` (`realm-sync` creates realm users that don't exist yet, with the same password, and never changes existing ones).

## Memory (an 11 GB laptop)

The stack, the dev container and agents' builds share one WSL machine. Development settings keep them inside it; production keeps the runtime defaults (nothing here reaches `src/Host.Api` settings or the deployment), and CI keeps its defaults too.

- **Compose (`compose.yaml`, takes effect on your next `make up`).** `api` and `worker` run with workstation GC (`DOTNET_gcServer=0`, `DOTNET_GCConserveMemory=5`) instead of one heap per core, for the app, `dotnet watch`, MSBuild and the compiler server; MSBuild nodes exit after each rebuild (`MSBUILDDISABLENODEREUSE=1`, a rebuild starts a second or so slower). Every service has a `mem_limit` (api and worker 3 GB, web 1 GB, PostgreSQL 1 GB, Keycloak 1 GB with its heap at half of that and a local cache, SeaweedFS 512 MB, Mailpit 256 MB, legacy Oracle 3 GB), so a runaway process is OOM-killed inside its own container, and `oom_score_adj` makes the kernel kill api/worker/web before PostgreSQL and Keycloak when the whole machine runs short. Both api and worker keep `dotnet watch`: the worker runs the same module code as the api (exports, jobs), and a worker that did not rebuild would run stale code silently. If memory is still short, `docker compose stop worker` while you don't need background jobs.
- **`make build test lint` (and the Oracle and performance targets) locally** set the same GC and node-reuse variables, build the solution with 4 MSBuild nodes instead of one per core (peak ~1.4 GB instead of ~3.5 GB on a 16-thread laptop, and no slower), and run `dotnet build-server shutdown` afterwards, even when tests fail, so no compiler server (VBCSCompiler runs server GC by default) stays resident. `Directory.Build.rsp` turns MSBuild node reuse off for every `dotnet build`/`test`, so nodes no longer linger for hours (they held ~3 GB). CI keeps its defaults (4-core runners). When you run `dotnet build`/`dotnet test` yourself in the dev container, finish with `dotnet build-server shutdown`. A rebuilt dev container gets these variables from `.devcontainer/devcontainer.json`; an older one only through `make`.
- **Tests.** Each Tenant schema has its own connection pool and every test creates a Tenant: the test PostgreSQL closes idle connections after 5 s (`DatabaseFixture`) instead of keeping hundreds of idle backends, and `Performance.Tests` starts its database only when the suite runs (`LEGALDESK_TEST_PERFORMANCE=1`). Test projects still run in parallel, each with its own database container (sharing one would let their platform-schema migrations race).
- **Dev container cap.** If you capped it (`docker update --memory`), keep it at 4.5 GB or more: a full `make test` peaks at about that with the stack running.

## Troubleshooting the local stack

- **Vite shows "Failed to resolve import" after pulling main.** A new web dependency was added and the `web` container's `node_modules` is stale. `make up` now compares `web/package-lock.json` with the hash stored in `web/node_modules/.lockhash`, runs `npm ci` when it differs and restarts `web`; the container does the same on every start (`scripts/web-deps.sh`). Run `make up` again.
- **An e2e test passes locally and fails in CI (or the other way round).** Locally `make e2e` runs against Vite's dev server (hot reload); CI runs the same specs against the production build served by `vite preview` (`WEB_SCRIPT=preview` in `compose.yaml`), with the same `/api` proxy on the same port. To reproduce CI, run `make preview` (builds `web/dist` and restarts only the `web` container in that mode), then `make e2e`; `make up` goes back to the dev server. When e2e fails in CI, the `e2e-failure` artifact has every service's full log (`compose-logs/`) next to the Playwright report.
- **The sign-in page, "remember me" or "forgot password" don't match `infra/keycloak/realm-dev.json`.** Keycloak imports that file only the first time. `make up` (or `make realm-sync` alone) applies it to the existing realm with `kcadm.sh` inside the Keycloak container, without deleting users or sessions. It syncs the realm-level settings (`loginTheme`, `rememberMe`, `resetPasswordAllowed`, locales, SMTP host, display name...), the User Profile attributes, and clients, realm roles and demo users that don't exist yet (a new demo user gets `DEMO_USER_PASSWORD`). It does not change existing users or their passwords, nor clients or roles that already exist (edit those in the admin console, or `make reset` to start over). Needs `python3` on the host.
