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
