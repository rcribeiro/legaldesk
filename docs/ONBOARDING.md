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

The records: Office "São Paulo (demonstração)"; Clients Construtora Horizonte and Distribuidora Aurora, two Matters each, Carla the Responsible Partner of three; Billing Arrangements with two Payors (60/40) on one Matter, one Matter's expenses billed by a separate arrangement, and two Matters' fees billed by one shared arrangement; the Work Group "Equipe da Carla (demonstração)" (Carla leads Bruno, Gabriela and Heitor); and Time Entries on the last four business days. `make seed` can run again: it finds what it made and adds nothing.

To add a demo User: one line in `Users` of `src/Host.Api/DemoTenant.cs` and its entry in `infra/keycloak/realm-dev.json`; then `make realm-sync seed` (`realm-sync` creates realm users that don't exist yet, with the same password, and never changes existing ones).

## Memory (an 11 GB laptop)

The stack, the dev container and agents' builds share one WSL machine. Development settings keep them inside it; production keeps the runtime defaults (nothing here reaches `src/Host.Api` settings or the deployment), and CI keeps its defaults too.

- **Compose (`compose.yaml`, takes effect on your next `make up`).** `api` and `worker` run with workstation GC (`DOTNET_gcServer=0`, `DOTNET_GCConserveMemory=5`) instead of one heap per core, for the app, `dotnet watch`, MSBuild and the compiler server; MSBuild nodes exit after each rebuild (`MSBUILDDISABLENODEREUSE=1`, a rebuild starts a second or so slower). Every service has a `mem_limit` (api and worker 2 GB, web 1 GB, PostgreSQL 1 GB, Keycloak 1 GB with its heap at half of that and a local cache, legacy Oracle 2.5 GB), so a runaway process is OOM-killed inside its own container, and `oom_score_adj` makes the kernel kill api/worker/web before PostgreSQL and Keycloak when the whole machine runs short. Both api and worker keep `dotnet watch`: the worker runs the same module code as the api (exports, jobs), and a worker that did not rebuild would run stale code silently. If memory is still short, `docker compose stop worker` while you don't need background jobs.
- **`make build test lint` (and the Oracle and performance targets) locally** set the same GC and node-reuse variables, build the solution with 4 MSBuild nodes instead of one per core (peak ~1.4 GB instead of ~3.5 GB on a 16-thread laptop, and no slower), and run `dotnet build-server shutdown` afterwards, even when tests fail, so no compiler server (VBCSCompiler runs server GC by default) stays resident. `Directory.Build.rsp` turns MSBuild node reuse off for every `dotnet build`/`test`, so nodes no longer linger for hours (they held ~3 GB). CI keeps its defaults (4-core runners). When you run `dotnet build`/`dotnet test` yourself in the dev container, finish with `dotnet build-server shutdown`. A rebuilt dev container gets these variables from `.devcontainer/devcontainer.json`; an older one only through `make`.
- **Tests.** Each Tenant schema has its own connection pool and every test creates a Tenant: the test PostgreSQL closes idle connections after 5 s (`DatabaseFixture`) instead of keeping hundreds of idle backends, and `Performance.Tests` starts its database only when the suite runs (`LEGALDESK_TEST_PERFORMANCE=1`). Test projects still run in parallel, each with its own database container (sharing one would let their platform-schema migrations race).
- **Dev container cap.** If you capped it (`docker update --memory`), keep it at 4.5 GB or more: a full `make test` peaks at about that with the stack running.

## Troubleshooting the local stack

- **Vite shows "Failed to resolve import" after pulling main.** A new web dependency was added and the `web` container's `node_modules` is stale. `make up` now compares `web/package-lock.json` with the hash stored in `web/node_modules/.lockhash`, runs `npm ci` when it differs and restarts `web`; the container does the same on every start (`scripts/web-deps.sh`). Run `make up` again.
- **The sign-in page, "remember me" or "forgot password" don't match `infra/keycloak/realm-dev.json`.** Keycloak imports that file only the first time. `make up` (or `make realm-sync` alone) applies it to the existing realm with `kcadm.sh` inside the Keycloak container, without deleting users or sessions. It syncs the realm-level settings (`loginTheme`, `rememberMe`, `resetPasswordAllowed`, locales, SMTP host, display name...), the User Profile attributes, and clients, realm roles and demo users that don't exist yet (a new demo user gets `DEMO_USER_PASSWORD`). It does not change existing users or their passwords, nor clients or roles that already exist (edit those in the admin console, or `make reset` to start over). Needs `python3` on the host.
