# Everything as code, deployed by GitOps, with OpenTofu for infrastructure

Everything from a developer's machine to production is defined in Git and applied automatically:

- the dev container and the Compose stack
- the AI agent setup (`CLAUDE.md`, `.claude/`)
- CI/CD workflows
- cloud infrastructure (OpenTofu)
- cluster and app deployment (Helm + Argo CD; the on-premises package is generated from the same charts)
- database migrations
- the Keycloak realms
- Grafana dashboards and alerts
- policy and security scanning
- per-PR preview environments

Nothing in production is changed by hand. Secrets never enter Git: AWS Secrets Manager + External Secrets in SaaS, SOPS in the on-premises package.

We chose OpenTofu over Terraform. Terraform moved to the vendor-controlled Business Source License in 2023, while OpenTofu stays MPL 2.0, which is simpler for modules we also ship to customers. OpenTofu also encrypts the state file client-side at no cost.

## Exceptions

- Tenant data and per-Tenant configuration (provisioning, plan, flag toggles, settings) are runtime operations, done through the audited Operations Console, not IaC. Feature flag definitions remain code.
- Dedicated-database Tenants get their own OpenTofu module instance.
- The root AWS organization and account are created once by hand and documented.
