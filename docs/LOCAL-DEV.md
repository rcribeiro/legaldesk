# Local development reference

Details behind [ONBOARDING](ONBOARDING.md): what the demo Tenant contains, how to seed it at volume, how memory is kept low and how to fix common local-stack problems.

## Hardware: where the numbers come from

Measured on 2026-12-05 on a 16-thread WSL2 machine with the stack up (`docker stats --no-stream`, `docker system df`):

- **The stack at rest** (`make up seed`): api 1.5 GB, worker 0.9 GB, Keycloak 0.7 GB, PostgreSQL 0.2 GB, web 0.2 GB, SeaweedFS 0.15 GB, Mailpit 0.03 GB: **about 3.6 GB**, under 5% CPU when idle. The limits in `compose.yaml` cap the sum at 10 GB.
- **A build or test run** in the dev container peaks at about 1.5 GB for a build (four MSBuild nodes) and about 4.5 GB for a full `make test`, using 3 to 4 cores for the minutes it runs. The minimum is the stack plus one such job at a time with the repo's lean settings ([how](#running-on-a-machine-with-16-gb)). The recommended size also runs `make e2e` (Chromium, about 1 GB more) and a second job, such as a reviewer's, with the editor and Claude Code open.
- **On Windows**, WSL2's VM shares the PC with Windows (4 to 6 GB of its own): set `memory=` in `%UserProfile%\.wslconfig` to about 75% of the PC's RAM.
- **Disk:** images 7 GB (the dev container 4.5 GB; PostgreSQL, Keycloak, SeaweedFS, Node and the .NET SDK 3 GB), volumes about 1 GB (the legacy Oracle for the migration tool, `make legacy`, adds 6.5 GB of image and 3 GB of data), NuGet cache 0.6 GB, `node_modules` 0.3 GB, Playwright's browser 0.7 GB, the repository 0.6 GB, builds 0.4 GB per worktree.

## Cloud development environments (planned)

A cloud workstation per engineer is planned for those whose PC is below the recommended spec. Nothing is built yet. Estimates from list prices on 2026-12-05, US East, before taxes and discounts, for the recommended size (8 vCPU, 32 GB RAM) at 8 hours a day for 21 days (168 hours a month):

| Option | Compute | Storage | Per developer per month |
| --- | --- | --- | --- |
| [GitHub Codespaces](https://docs.github.com/en/billing/concepts/product-billing/github-codespaces) 8-core (32 GB), US$0.72/h | US$121 | 64 GB at US$0.07/GB-month = US$4.5 (billed while stopped too) | about US$125 |
| AWS EC2 dev VM, m7i.2xlarge (8 vCPU, 32 GiB), US$0.4032/h on demand ([EC2 pricing](https://aws.amazon.com/ec2/pricing/on-demand/)), auto-stopped outside working hours | US$68 | 100 GB gp3 at US$0.08/GB-month = US$8 ([EBS pricing](https://aws.amazon.com/ebs/pricing/)) | about US$76 |
| Kubernetes dev namespaces with [Tilt](https://tilt.dev), a shared EKS cluster that scales to zero off-hours, one 8 vCPU / 32 GiB node per developer | US$68 + EKS control plane at US$0.10/h shared by eight = US$9 ([EKS pricing](https://aws.amazon.com/eks/pricing/)) | 50 GB of volumes = US$4 | about US$81 (about US$47 if two developers share a node, at 4 vCPU / 16 GB each) |

The EKS control plane costs US$0.60/h for a Kubernetes version in extended support. Reserved instances or Savings Plans lower EC2 and EKS compute by 30% or more. The Kubernetes option needs the Helm charts and the cluster (ADR-0004, ADR-0018), which are not built yet.

## Demo Users

`make up seed` gives the `demo` Tenant one User per built-in Profile, all with the password `DEMO_USER_PASSWORD` from `.env.local`.

| Login | Profile | Use it to |
| --- | --- | --- |
| `ana.admin` | Administrador | configure the Tenant, Users and Profiles |
| `bruno.lawyer` | Advogado | record time as a lawyer |
| `carla.partner` | Sócio revisor | review as a Responsible Partner |
| `diego.billing` | Faturista | prepare Pre-bills and Invoices |
| `elisa.billingadmin` | Administrador de faturamento | administer billing |
| `fabio.finance` | Administrador financeiro | see the finance side |
| `gabi.paralegal` | Paralegal | record time as a paralegal |
| `heitor.trainee` | Estagiário | record time as a trainee |
| `iris.secretary` | Secretariado | record time for Carla |
| `joao.readonly` | Somente consulta | see what a read-only User sees |
| `lucas.coordinator` | Coordenador | lead a Work Group |
| `marina.manager` | Gerente jurídico | approve time, with no billing data |

Sign in and open Administração › Perfis to see what each Profile allows.

## Optional: Tilt dashboard

`make tilt` starts the same Compose stack as `make up` under [Tilt](https://tilt.dev) (Apache-2.0, `Tiltfile`), with a dashboard at http://localhost:10350: logs and restarts per service, grouped as infra (PostgreSQL, Keycloak, Mailpit, SeaweedFS) and app (api, worker, web), plus manual buttons for migrate, seed, realm-sync, lint and test (the same `make` targets). It runs inside the dev container like `make build` and `make test`, which publishes port 10350 on 127.0.0.1 (rebuild the dev container once to pick that up). Use it instead of `make up`, not together; stop with Ctrl+C, then `make down`. The `Tiltfile` can later point at a Kubernetes dev namespace.

## Demo Tenant records

The records: Office "São Paulo (demonstração)"; Clients Construtora Horizonte and Distribuidora Aurora, two Matters each, Carla the Responsible Partner of three; Billing Arrangements with two Payors (60/40) on one Matter, one Matter's expenses billed by a separate arrangement, and two Matters' fees billed by one shared arrangement; the Work Groups "Equipe da Carla (demonstração)" (Carla leads Bruno, Gabriela and Heitor) and "Equipe do Lucas (demonstração)" (Lucas leads Gabriela and Heitor); Time Entries on the last four business days, one of Gabriela's open entries billed as Bruno (the billed-as marker on the review screens; a re-run picks or records another when that one went onto a Pre-bill); the Rate Table `DEMO-BRL` (BRL, from 01/2026, a rate for every Category of the Tenant: a Category added later gets the Advogado's rate on the next `make seed`), the default of both Clients and on every one of their Matters' Rate Terms, so hourly pre-bills value their time; one more Matter each billed with a minimum (Horizonte, "Consultoria tributária – valor mínimo", R$ 3.000,00 a month from 11/2026) and with an overall cap (Aurora, "Auditoria trabalhista – limite geral", R$ 5.000,00, with 14 hours of Bruno's last month, so that month's batch shows the cap line); the vacation settings (Complementary Time Client "Escritório Demonstração – tempo interno", its Vacation Matter "Férias", billed as no charge, and the Activity Type "Férias"); the Activity Type "Reunião" with a Default Narrative; and the national holidays of 2026 and 2027, as Feriados do escritório › Importar feriados adds them.

One custom Profile, **Faturista sem valores** (the Faturista's Permissions without `billing.view-amounts`), is given to nobody: to see the screens without amounts, sign in as `ana.admin` and give it to a User (Administração › Usuários), e.g. `joao.readonly`. `make seed` never takes a Profile away from a User, so once given it stays (and may be the Active Profile, chosen at the top right): if `joao.readonly` no longer acts as Somente consulta, switch his Profile back or remove the extra one in Administração › Usuários.

`make seed` can run again on an existing Tenant: it finds what it made and adds only what is missing; what a User changed (a Rate Table's rates, a Matter's Rate Terms, a vacation setting, a holiday, an arrangement's method) stays as it is. It finds its Time Entries by Professional and Matter: a seeded entry you delete comes back on the next `make seed` when that Professional has no other time on the Matter. A Default Narrative is added only to an Activity Type no User has saved, so one you clear stays cleared.

**Pre-bills at volume: `make seed-volume`.** Opt-in, after `make seed` and with the worker up (`make up`): it adds large synthetic Pre-bills to the `demo` Tenant to try the Pre-bill review at volume (`docs/specs/prebill-review.md` §8 step 12). It bills last month's fees through a real Pre-bill Batch (requested by `diego.billing`, so it shows under Pré-faturas › Lotes) and prints each Pre-bill's link:

- **Volume:** "Contrato global – volume (demonstração)" of Grupo Industrial Volume Exemplo S.A.: many Matters and Payors under one arrangement with a 10 % discount, two or three Matters with tens of thousands of entries;
- **Deep:** "Ação civil pública – volume (demonstração)", one Matter alone with many entries;
- smaller ones of Exemplo Trading International Inc.: a USD arrangement with its own USD Rate Table and two Payors (70/30), a per-invoice cap of R$ 20.000,00 that binds, a Valor mínimo of R$ 80.000,00 above the month's time, and a Matter with deferred entries (120 deferred from the month before into this one, 40 still deferred to next month).

`PROFILE` sets the size: `small` (≈ 10,000 entries, 30 Matters, 10 Payors), `medium`, the default (≈ 100,000 entries: 200 Matters, 50 Payors, Matters of 20,000 and 10,000 entries, a deep Pre-bill of 10,000), or `large` (≈ 1,000,000 entries: 500 Matters, 300 Payors, Matters of 50,000, 30,000 and 20,000, a deep Pre-bill of 50,000). Measured on a 16 GB WSL machine: `medium` 1.5 min, `large` 8 min (most of it creating the Matters and Payors one by one through the services, then ≈ 2 min of entries and 3.5 min of emission). The entries are written set-based (`INSERT … SELECT` over `generate_series`) and valued by the engine itself, once per distinct input, so the nightly revaluation finds nothing to change. Synthetic Professionals ("Profissional Volume NN Exemplo", no User) record them, so at volume each has hundreds of hours a day, and the Professionals tab and team widgets show it: don't use them to try the timesheet. Section Reviewers come from the Matters: Carla, Marina and Lucas each review some sections, and one in ten has none (*Sem revisor*); Bruno is on some routes but doesn't review, since Advogado lacks "Revisar pré-faturas dos meus casos" (`docs/specs/prebill-review.md` §7 O11). It can run again: it keeps what it made, adds missing entries, and skips an arrangement that already has an open Pre-bill; `make seed-volume RESET=1` cancels those Pre-bills first and generates them again (going from `large` back to `medium` keeps the extra entries: `make reset seed` starts over). PostgreSQL only, and only in the Development environment (as `make seed`).

On Vite's dev server (`make up`, http://localhost:5173) the page before sign-in lists these Users with what to test with each; a click opens the Keycloak sign-in page with the login filled in, and you type `DEMO_USER_PASSWORD`. The list is local development only: it loads under `import.meta.env.DEV`, and `npm run lint` fails if a production build contains it.

To add a demo User: one line in `Users` of `src/Host.Api/DemoTenant.cs`, its entry in `infra/keycloak/realm-dev.json` and in `web/src/dev/demo-users.ts` (with its "what to test" line in `demo-users-panel.tsx`; `demo-users.test.ts` checks the three agree); then `make realm-sync seed` (`realm-sync` creates realm users that don't exist yet, with the same password, and never changes existing ones).

## Running on a machine with 16 GB

The stack, the dev container and agents' builds share one machine (one WSL2 VM on Windows). Development settings keep them inside it; production keeps the runtime defaults (nothing here reaches `src/Host.Api` settings or the deployment), and CI keeps its defaults too. Measured numbers: [ONBOARDING, Requirements](ONBOARDING.md#requirements).

**The rule: run one heavy job at a time** (a build, `make test`, `make test-oracle`, `make e2e`, `make seed-volume`), and prefer the `make` targets over raw `dotnet` commands.

- **Compose (`compose.yaml`, takes effect on your next `make up`).** `api` and `worker` run with workstation GC (`DOTNET_gcServer=0`, `DOTNET_GCConserveMemory=5`) instead of one heap per core, for the app, `dotnet watch`, MSBuild and the compiler server; MSBuild nodes exit after each rebuild (`MSBUILDDISABLENODEREUSE=1`, a rebuild starts a second or so slower). Every service has a `mem_limit` (api and worker 3 GB, web 1 GB, PostgreSQL 1 GB, Keycloak 1 GB with its heap at half of that and a local cache, SeaweedFS 512 MB, Mailpit 256 MB, legacy Oracle 3 GB), so a runaway process is OOM-killed inside its own container, and `oom_score_adj` makes the kernel kill api/worker/web before PostgreSQL and Keycloak when the whole machine runs short. Both api and worker keep `dotnet watch`: the worker runs the same module code as the api (exports, jobs), and a worker that did not rebuild would run stale code silently. If memory is still short, `docker compose stop worker` while you don't need background jobs. The two containers build into their own folders, `.build/api` and `.build/worker` (`LEGALDESK_BUILD_DIR`, `Directory.Build.props`), never the projects' `bin/obj` that your own `make build/test` uses: two rebuilds on one folder raced (MSB3027) and left the worker waiting on "Fix the error to continue" while every background job stayed queued. If a screen says background processing isn't responding, `docker compose logs worker --tail 50` shows why and `docker compose restart worker` starts it again. The first `make up` after this change builds both from scratch (a few minutes).
- **`make build test lint` (and the Oracle and performance targets) locally** set the same GC and node-reuse variables, build the solution with 4 MSBuild nodes instead of one per core (peak ~1.4 GB instead of ~3.5 GB on a 16-thread machine, and no slower), and run `dotnet build-server shutdown` afterwards, even when tests fail, so no compiler server (VBCSCompiler runs server GC by default) stays resident. `Directory.Build.rsp` turns MSBuild node reuse off for every `dotnet build`/`test`, so nodes no longer linger for hours (they held ~3 GB). CI keeps its defaults (4-core runners). When you run `dotnet build`/`dotnet test` yourself in the dev container, finish with `dotnet build-server shutdown`. A rebuilt dev container gets these variables from `.devcontainer/devcontainer.json`; an older one only through `make`.
- **Tests.** Each Tenant schema has its own connection pool and every test creates a Tenant: the test PostgreSQL closes idle connections after 5 s (`DatabaseFixture`) instead of keeping hundreds of idle backends, and `Performance.Tests` starts its database only when the suite runs (`LEGALDESK_TEST_PERFORMANCE=1`). Test projects still run in parallel, each with its own database container (sharing one would let their platform-schema migrations race).
- **Dev container cap.** If you capped it (`docker update --memory`), keep it at 4.5 GB or more: a full `make test` peaks at about that with the stack running.

## Troubleshooting the local stack

- **Vite shows "Failed to resolve import" after pulling main.** A new web dependency was added and the `web` container's `node_modules` is stale. `make up` now compares `web/package-lock.json` with the hash stored in `web/node_modules/.lockhash`, runs `npm ci` when it differs and restarts `web`; the container does the same on every start (`scripts/web-deps.sh`). Run `make up` again.
- **An e2e test passes locally and fails in CI (or the other way round).** Locally `make e2e` runs against Vite's dev server (hot reload); CI runs the same specs against the production build served by `vite preview` (`WEB_SCRIPT=preview` in `compose.yaml`), with the same `/api` proxy on the same port. To reproduce CI, run `make preview` (builds `web/dist` and restarts only the `web` container in that mode), then `make e2e`; `make up` goes back to the dev server. When e2e fails in CI, the `e2e-failure` artifact has every service's full log (`compose-logs/`) next to the Playwright report.
- **The sign-in page, "remember me" or "forgot password" don't match `infra/keycloak/realm-dev.json`.** Keycloak imports that file only the first time. `make up` (or `make realm-sync` alone) applies it to the existing realm with `kcadm.sh` inside the Keycloak container, without deleting users or sessions. It syncs the realm-level settings (`loginTheme`, `rememberMe`, `resetPasswordAllowed`, locales, SMTP host, display name...), the User Profile attributes, and clients, realm roles and demo users that don't exist yet (a new demo user gets `DEMO_USER_PASSWORD`). It does not change existing users or their passwords, nor clients or roles that already exist (edit those in the admin console, or `make reset` to start over). Needs `python3` on the host.
