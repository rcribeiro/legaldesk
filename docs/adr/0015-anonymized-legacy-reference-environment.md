# A locked-down Oracle reference environment, with anonymized data only

For the whole programme we keep a SISJURI v11 reference environment on an existing TOTVS dev/test Oracle licence. Oracle XE's ~12 GB data cap is too small. It runs the legacy schemas against copies of real Tenant databases and is used by CI and AI agents for capturing behaviour and for Parity Runs (ADR-0014). It is retired after the last Cutover.

Every copy passes through an anonymization pipeline inside that environment before any use:

- Names, CPF/CNPJ, addresses, e-mails and Lawsuit numbers are replaced with consistent fakes.
- Amounts, dates, Exchange Rates and relationships are preserved, so billing results stay meaningful.

No AI agent or developer machine ever sees real Tenant data. Each Pilot Customer authorizes this use in its contract or DPA.

This is the only deliberate use of Oracle in the new programme, and the only place real customer data enters engineering.
