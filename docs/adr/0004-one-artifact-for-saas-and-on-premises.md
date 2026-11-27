# One container-based artifact for SaaS and on-premises

The same build runs everywhere as Linux containers: multi-Tenant SaaS on Kubernetes (TOTVS Cloud, AWS, OCI or any other cloud) and single-Tenant installs on a customer's own infrastructure via Docker Compose or single-node Kubernetes (k3s). Only configuration differs. There is no separate on-premises edition. This requires on-premises customers, who today run Windows/IIS and Delphi desktop clients, to host Linux containers.

## Consequences

- The on-premises package ships a preconfigured PostgreSQL with backup and monitoring, because customers' DBAs know Oracle, not PostgreSQL.
- An update tool pulls signed release containers and applies migrations with automatic rollback.
- On-premises gets a monthly stable release, SaaS releases continuously, and only the last 2 releases are supported.
