# Company data from the CNPJ via BrasilAPI, also on-premises

> **Note (2026-12-05):** a mention of another product as a UX reference was removed from this ADR. The decision is unchanged; the interaction patterns are now described as LegalDesk's own in `docs/ux/reference-patterns.md`.

When a User registers a company, a **"Buscar dados"** button next to the CNPJ fills the legal name, trade name, address and contacts from the Receita Federal's public registry. We use **BrasilAPI** (`https://brasilapi.com.br/api/cnpj/v1/{cnpj}`): MIT-licensed, free, and fed by the Receita's open CNPJ data. On-premises installs may make this outbound call too. This follows docs/ux/reference-patterns.md: filling a company from its CNPJ is one of the biggest time-savers in registration.

- **The server calls it,** never the browser, through `ICompanyRegistry` in the Legal module. Only the CNPJ is sent; no Tenant or User data.
- **Only company fields are used:** names, address, phone, e-mail and registration status. The partners' list (`qsa`, personal data) is ignored. CPFs are never looked up.
- **It is optional and never blocks the User.** There is a 5-second timeout. "Not found" asks the User to fill the data in by hand; "service unavailable" says to try again later or keep typing. Results are cached (24 h when found, 1 h when not found).
- **Configuration:** `CompanyRegistry:Enabled` (default true) and `CompanyRegistry:BaseUrl`. An on-premises customer whose network forbids outbound calls can switch it off, or point it at an internal mirror.
- **No SLA:** BrasilAPI is a community service. If it becomes unreliable, we swap the implementation behind `ICompanyRegistry` (a paid provider or the Receita's own service) without touching screens.
