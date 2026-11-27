# SaaS data stays in Brazil

All SaaS Tenant data, including backups, logs and AI-feature requests that carry Tenant data where avoidable, is stored and processed in Brazil: AWS `sa-east-1` for the SaaS (ADR-0012). For a dedicated install on a customer's own cloud, the customer picks the provider, and we recommend a Brazilian region. This is cheaper elsewhere, but LGPD and law firms' duty of professional confidentiality make in-country residency a selling requirement that the code alone will not reveal.

## Consequences

- The documentation-only level of the Help Assistant is on by default, because it sends only the documentation and the User's question, never Tenant data.
- Every other AI feature (Claude) is opt-in per Tenant, behind an interface that can be switched off, and need the Tenant's explicit consent because data leaves the platform boundary.
