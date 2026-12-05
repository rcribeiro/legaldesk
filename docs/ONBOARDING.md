# Onboarding: LegalDesk 2027 engineer

About an hour of setup, then Claude does the rest with `/bootstrap`.

## Requirements

**Operating system** (all development happens in Linux, because the dev container and CI are Linux):

- Windows 11 with WSL2 and Ubuntu 22.04 or 24.04 (the recommended setup), or
- Ubuntu 22.04/24.04 (or another recent mainstream distro) natively, or
- macOS with Docker Desktop: optional and untested; it works if the dev container does.

**Software** (minimum versions; the team uses the newer ones in brackets):

| Tool | Minimum | Notes |
| --- | --- | --- |
| Docker Engine / Docker Desktop | 24 [29.x] | Docker Desktop with the WSL2 backend and WSL integration on Windows; free for Legal Desk (under 250 people and US$10M revenue) |
| Docker Compose | v2.24 [v5.7] | The `docker compose` plugin, not `docker-compose` v1 |
| Git | 2.34 | |
| GNU Make, curl, jq, unzip | any | `make` runs every command |
| Dev Containers CLI or VS Code with "Dev Containers" | CLI 0.60 (needs Node 18+) | .NET 10, Node 26 and Playwright come inside the dev container: install none of them on the host |
| GitHub CLI (`gh`) | 2.40 | |

**Hardware** (measured on a 16-thread, 15 GB WSL2 machine with the stack up, 2026-12-05):

| | Minimum | Recommended |
| --- | --- | --- |
| CPU | 4 cores / 8 threads | 8 cores / 16 threads (at least 8 threads) |
| Memory for the Linux side (WSL2 VM or the machine) | 12 GB (16 GB machine) | 24 GB (32 GB machine) |
| Free disk (SSD) | 50 GB | 100 GB |

Where the numbers come from:

- **The stack at rest** (`make up seed`, `docker stats`): api 1.5 GB, worker 0.9 GB, Keycloak 0.7 GB, PostgreSQL 0.2 GB, web 0.2 GB, SeaweedFS 0.15 GB, Mailpit 0.03 GB: **about 3.6 GB**, under 5% CPU when idle. The limits in `compose.yaml` cap the sum at 10 GB.
- **A build or test run** in the dev container peaks at about 1.5 GB for a build (four MSBuild nodes) and about 4.5 GB for a full `make test`, using 3 to 4 cores for the minutes it runs. The minimum is the stack plus one such job at a time, with the repo's lean settings ([how](LOCAL-DEV.md#running-on-a-machine-with-16-gb)). The recommended size also runs `make e2e` (Chromium, about 1 GB more) and a second job, such as a reviewer's, next to them, with the editor and Claude Code open.
- **Windows needs its own 4 to 6 GB** besides the WSL2 VM: on a 16 GB PC set `memory=12GB` in `%UserProfile%\.wslconfig`; on 32 GB, `memory=24GB`.
- **Disk:** images 7 GB (the dev container 4.5 GB, PostgreSQL, Keycloak, SeaweedFS, Node and the .NET SDK 3 GB), the volumes about 1 GB (the legacy Oracle for the migration tool, `make legacy`, adds 6.5 GB of image and 3 GB of data), the NuGet cache 0.6 GB, `node_modules` 0.3 GB, Playwright's browser 0.7 GB, the repository 0.6 GB, builds 0.4 GB per worktree. Add about 1 GB per extra worktree.

## Cloud development environments (planned)

A cloud workstation per engineer is planned for those whose PC is below the recommended spec. Nothing is built yet: the options below are priced for the recommended size (8 vCPU, 32 GB RAM, 8 hours a day, 21 days a month = 168 hours), and the figures are **estimates** from list prices on 2026-12-05, for the US East region, before taxes and discounts.

| Option | Compute | Storage | Per developer per month |
| --- | --- | --- | --- |
| [GitHub Codespaces](https://docs.github.com/en/billing/concepts/product-billing/github-codespaces) 8-core (32 GB), US$0.72/h | 168 h = US$121 | 64 GB at US$0.07/GB-month = US$4.5 (billed while stopped too) | **about US$125** |
| AWS EC2 dev VM, m7i.2xlarge (8 vCPU, 32 GiB), US$0.4032/h on demand ([price](https://www.doit.com/compute/spot/us-east-1/m7i.2xlarge)), auto-stopped outside working hours | 168 h = US$68 | 100 GB gp3 at US$0.08/GB-month = US$8 ([EBS pricing](https://aws.amazon.com/ebs/pricing)) | **about US$76** |
| Kubernetes dev namespaces with Tilt ([Tilt](https://tilt.dev)), on a shared EKS cluster that scales to zero off-hours: one m7i.2xlarge node per two developers, plus the EKS control plane at US$0.10/h ([EKS pricing](https://aws.amazon.com/eks/pricing/)) shared by eight, plus 50 GB of volumes | US$34 + US$9 | US$4 | **about US$47** |

The Kubernetes option is the cheapest per developer but needs the Helm charts and the cluster (ADR-0004, ADR-0018), which are not built yet, and the dev container still compiles on the developer's side or in a build pod. Reserved instances or Savings Plans lower the EC2 and EKS compute by 30% or more.

## 1. Install (Windows 11; admin needed once)

1. **WSL2 + Ubuntu.** In an admin PowerShell: `wsl --install -d Ubuntu-24.04`, reboot, create your Linux user. Set the memory in `.wslconfig` as above.
2. **Docker Desktop** with the WSL2 backend and "WSL integration" on for Ubuntu (Settings, Resources, WSL integration).
3. **Optional:** VS Code with the "WSL" and "Dev Containers" extensions.

## 2. Inside Ubuntu

```bash
sudo apt update && sudo apt install -y git make curl unzip jq
# GitHub CLI: https://github.com/cli/cli/blob/trunk/docs/install_linux.md
gh auth login                                    # your Legal Desk GitHub account
curl -fsSL https://claude.ai/install.sh | bash   # Claude Code; your Legal Desk Claude account
mkdir -p ~/src && cd ~/src
gh repo clone rcribeiro/legaldesk && cd legaldesk
claude
```

Clone into the Linux filesystem (`~/src`), never under `/mnt/c/...`: Windows drives are slow from WSL.

## 3. In Claude Code

Type `/bootstrap`. Claude checks your prerequisites, reads the glossary, ADRs and plan, builds the dev container, starts the stack (`make up seed`) and runs the smoke tests, then lists what works and the next tasks.

Everyday commands: `make up seed` (start and provision the demo Tenant), `make lint test e2e` (what CI runs), `make help` (all of them). Services and ports: the table in [CLAUDE.md](../CLAUDE.md).

## Accounts (ask the programme lead)

GitHub (collaborator on the repository), a Legal Desk Claude Code seat, the Legal Desk Linear workspace, and AWS SSO for the dev account (week 2).

## Rules worth repeating

No real customer data on your machine, ever. No secrets in Git. Read `CLAUDE.md` once.

## Demo Users (synthetic)

`make up seed` gives the `demo` Tenant one User per built-in Profile. The password is `DEMO_USER_PASSWORD` in `.env.local`.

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

Sign in and open Administração › Perfis to see what each Profile allows. The records the seed creates, and `make seed-volume` for large Pre-bills: [LOCAL-DEV.md](LOCAL-DEV.md#demo-tenant-records).

## Problems

Memory, a stale web container, e2e passing locally and failing in CI, Keycloak settings out of date: [LOCAL-DEV.md](LOCAL-DEV.md#troubleshooting-the-local-stack). Everything else: [docs/README.md](README.md).
