# A remote MCP server from the MVP, on top of the public API

LegalDesk exposes a remote MCP server so Users can work from Claude or other AI clients: list their Deadlines, look up a Matter's billing status, record time. It is a thin layer over the public REST API:

- **Sign-in:** OAuth through Keycloak, acting with the User's own permissions.
- **Audit:** every call is audited.
- **Opt-in:** the Tenant Admin must enable it, because data then flows to the AI client the User chose (LGPD, professional confidentiality).
- **MVP scope:** read tools, plus a few safe writes (time entry, expense, agenda appointment) with confirmation.
- **Not in the MVP:** issuing Invoices or NFS-e, deletions, payments.

We chose to include it in the MVP rather than later because it costs little once the API exists, it differentiates the product, and the same tools later power Help Assistant level 2.
