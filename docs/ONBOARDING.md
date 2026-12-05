# Onboarding: LegalDesk 2027 engineer

About an hour of setup, then Claude does the rest with `/bootstrap`.

## Requirements

Development happens in Linux (the dev container and CI are Linux): Windows 11 with WSL2 and Ubuntu 22.04/24.04 (recommended), Ubuntu 22.04/24.04 or another recent mainstream distro natively, or macOS with Docker Desktop (optional; works if the dev container does).

| | Minimum | Recommended |
| --- | --- | --- |
| CPU | 4 cores / 8 threads | 8 cores / 16 threads |
| Memory | 16 GB | 32 GB |
| Free disk (SSD) | 50 GB | 100 GB |

Software: Docker Engine or Docker Desktop 24+ (Docker Desktop with the WSL2 backend and WSL integration on Windows; free for Legal Desk), Docker Compose v2.24+, Git 2.34+, GNU Make, curl, jq, unzip, the GitHub CLI 2.40+, and the Dev Containers CLI 0.60+ (or VS Code with "Dev Containers"). .NET, Node and Playwright come inside the dev container: install none of them on the host. Where the numbers come from, how to run lean on 16 GB, and the planned cloud development environments with their cost: [LOCAL-DEV.md](LOCAL-DEV.md).

## Cloud development environments (planned)

For engineers whose PC is below the recommended spec. Estimates per developer per month at 8 vCPU / 32 GB, 8 h/day, 21 days (US East list prices, 2026-12-05); assumptions and sources in [LOCAL-DEV.md](LOCAL-DEV.md#cloud-development-environments-planned).

| Option | Estimate |
| --- | --- |
| GitHub Codespaces, 8-core | about US$125 |
| AWS EC2 dev VM (m7i.2xlarge, auto-stop) | about US$76 |
| Kubernetes dev namespaces with Tilt | about US$81 |

## 1. Windows only: WSL2 and Docker Desktop (admin, once)

`wsl --install -d Ubuntu-24.04` in an admin PowerShell, reboot, create your Linux user; then install Docker Desktop with "WSL integration" on for Ubuntu. Optional: VS Code with the "WSL" and "Dev Containers" extensions.

## 2. Inside Ubuntu

```bash
sudo apt update && sudo apt install -y git make curl unzip jq
# GitHub CLI: https://github.com/cli/cli/blob/trunk/docs/install_linux.md
gh auth login                                    # your Legal Desk GitHub account
curl -fsSL https://claude.ai/install.sh | bash   # Claude Code; your Legal Desk Claude account
mkdir -p ~/src && cd ~/src
gh repo clone <org>/legaldesk && cd legaldesk    # <org>: Legal Desk's GitHub organization
claude
```

Clone into the Linux filesystem (`~/src`), never under `/mnt/c/...`: Windows drives are slow from WSL.

## 3. In Claude Code

Type `/bootstrap`: it checks your prerequisites, builds the dev container, starts the stack (`make up seed`), runs the smoke tests and lists the next tasks. Everyday: `make up seed`, `make lint test e2e` (what CI runs), `make help`. Services and ports: the table in [CLAUDE.md](../CLAUDE.md).

## Optional: Tilt dashboard

`make tilt` (inside the dev container, which has Tilt) starts the same Compose stack as `make up` with a dashboard at http://localhost:10350: logs and restarts per service, grouped as infra (PostgreSQL, Keycloak, Mailpit, SeaweedFS) and app (api, worker, web), plus manual buttons for migrate, seed, realm-sync, lint and test. Use it instead of `make up`, not together. Stop with Ctrl+C, then `make down`. The `Tiltfile` can later point at a Kubernetes dev namespace.

## Accounts (ask the programme lead)

Membership of the GitHub organization and its team, a Legal Desk Claude Code seat, the Legal Desk Linear workspace, and AWS SSO for the dev account (week 2).

## Rules worth repeating

No real customer data on your machine, ever. No secrets in Git. Read `CLAUDE.md` once.

## Demo Users and more

`make up seed` creates a User per built-in Profile (`ana.admin`, `bruno.lawyer`, `carla.partner`, `diego.billing`, and more), all with the password `DEMO_USER_PASSWORD` in `.env.local`. Sign in and open Administração › Perfis to see each role's permissions. The full list, the seeded records, `make seed-volume`, memory and troubleshooting: [LOCAL-DEV.md](LOCAL-DEV.md). Everything else: [docs/README.md](README.md).
