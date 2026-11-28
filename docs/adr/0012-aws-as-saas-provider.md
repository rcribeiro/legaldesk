# AWS is the official SaaS provider, not TOTVS Cloud

The multi-Tenant SaaS runs on AWS in `sa-east-1` (São Paulo). TOTVS Cloud was rejected even though it is TOTVS's own cloud and already hosts several customers' SISJURI v11 + LegalDesk 12 Oracle schemas: it is only cost-effective when Protheus is the back-office, which is not the case here.

## Consequences

- Portability (ADR-0004) is preserved by using only services with portable equivalents: EKS (Kubernetes), RDS for PostgreSQL, S3-compatible object storage. No AWS-only services (Lambda, DynamoDB, etc.) in the core platform.
- Customers currently on TOTVS Cloud cut over to the AWS SaaS.
