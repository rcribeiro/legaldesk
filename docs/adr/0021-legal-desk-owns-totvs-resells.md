# Legal Desk owns LegalDesk; TOTVS resells it to the existing base

The new platform is LegalDesk, owned and built by the Development Partner (Legal Desk). Legal Desk owns:

- the code and the `legaldesk` repository
- the development tooling: GitHub, Linear, Claude, Telerik seats
- the AWS SaaS accounts

TOTVS owns SISJURI v11 and its brand. TOTVS **resells** LegalDesk 2027 to the existing SISJURI customers, so each Cutover is a product upgrade under the customer's existing TOTVS contract, not a change of supplier. Legal Desk may also sell directly to new firms.

We rejected moving existing customers to direct Legal Desk contracts at Cutover, because it would add a commercial decision to every migration and raise churn risk.

## Consequences

- A **written agreement with TOTVS is a week-1 blocker**. It must grant the right to analyse SISJURI v11 code and derive Specs from it (ADR-0014), to run it in the reference environment (ADR-0015), and TOTVS's cooperation on customer data migration.
- LGPD chain for resold customers: the customer is controller, TOTVS is processor and Legal Desk is sub-processor, each step covered by a DPA.
- UI identity is LegalDesk / juriTIs (juriTIs DS Core), shown as "distributed by TOTVS" where TOTVS resells; there is no TOTVS co-branding otherwise.
