# First pilot on Juritis's own data, without anonymization, under strict handling

The first Pilot Customer is LegalDesk/Juritis itself: the firm runs the Legacy Solution the way any law firm does. Its contract addendum is signed. For this Tenant only, the migration test uses a real copy without the anonymization step required by ADR-0015. A business partner who is also the programme's engineer, and so the data controller's representative, made that decision.

The data still contains third parties' personal data (Clients, opposing parties, staff), protected by the LGPD and professional confidentiality. So the copy is handled like this:

- **Who:** only that partner handles the copy and its credentials. Credentials never enter the repository, `.env.local`, CI or an AI session.
- **What AI agents see:**
  - Agents never read real records.
  - They build and test the migration tool on synthetic data shaped like the legacy schema (`infra/legacy-oracle/init/`, Oracle Database Free in the `legacy` compose profile).
  - The partner runs the tool on the real copy. Its reports and logs carry only aggregates and keys: counts, problem codes and legacy IDs, never names, tax IDs, addresses or free text. That is a requirement on the migration tool.
- **Where:** the real copy and the migrated Tenant live only on infrastructure the partner controls. They are deleted when the pilot ends, or kept as the Tenant's production data after Cutover.

Every other Pilot Customer and Tenant follows ADR-0015 unchanged: the copy is anonymized inside the reference environment before anyone uses it.
