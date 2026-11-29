# Brazilian addresses reference IBGE Municipalities

Addresses keep city and state as free text today (`person_address.city`, `state`), so the same city can be spelled many ways, and an address can't prove which municipality it is in. The national NFS-e, municipal service tax (ISS) rules and the 2026 IBS/CBS fields all identify a place by its **IBGE municipality code**. Billing will need it, so addresses should carry it from the start.

## Decision

1. **Reference data from IBGE**, in a new Platform module, **Localities** (`Localities.Contracts`):
   - **country**: ISO 3166-1 alpha-2 code and name in pt-BR, en and es;
   - **state** (UF): two-letter code (`SP`), IBGE code (`35`), name;
   - **municipality** (Município): 7-digit IBGE code (`3550308` São Paulo), name, UF.
2. **The source is IBGE's official territorial division** (DTB, through the open `servicodados.ibge.gov.br/api/v1/localidades` API). It's kept as a versioned CSV in the repository with its reference date, and loaded into each Tenant schema by a migration. IBGE data is public, and its source is cited in the file. A new IBGE release means a new CSV and a migration; municipalities are never deleted, so a split or merged municipality keeps its old row, marked inactive.
3. **Brazilian addresses reference the municipality:**
   - `person_address.municipality_code` is a foreign key to the municipality (ADR-0031: reference data is never deleted);
   - the state comes from the municipality, so it isn't stored twice;
   - the city name shown is the municipality's.

   **Foreign addresses** keep free-text city and region, with the country as a foreign key to country. A check constraint allows a municipality code only on Brazilian addresses. "Brazilian ⇒ municipality code" is enforced by the application for new or changed addresses, not by the database: a migrated address that matches no municipality keeps its text with a Data Issue (item 4), so the database must accept it.

   _Corrected while implementing (2026-11-29): this item first said a check constraint enforced "BR ⇒ municipality code", which contradicted item 4. The country foreign key comes in a later change, once a Pre-load rerun has turned any unknown legacy country into `unknown-country`; until then the application checks the country._
4. **Filling it in:**
   - **Screens:** pick the municipality from a search (name, filtered by UF). "Buscar dados" (ADR-0027) fills it from the IBGE code it returns; a CEP lookup, when one is added later, will do the same.
   - **Pre-load:** LegalDesk 12's `CAD_CIDADE` is matched by IBGE code when it has one, otherwise by name and UF, ignoring case and accents. An address that matches no municipality keeps its text and gets the Data Issue `unknown-municipality` (ADR-0028); its row is still migrated.
5. **Scope of the first slice:** the Localities module and data, `person_address`, the Client screen and the Pre-load. Other modules (Billing's place of service, Professionals' addresses) reference the same tables when they're built.

## Considered options

- **Keep free text and validate names.** Rejected: invoices need the code, and text drifts.
- **One shared copy in the `platform` schema.** Rejected: on Oracle, foreign keys from every Tenant's schema would need cross-schema grants (ADR-0026). About 5,600 rows per Tenant is negligible.
- **A commercial address database.** Rejected: not needed for municipality-level data, and against the open-source rule for dependencies.

## Consequences

- **Required for Brazilian addresses:** a new or changed Brazilian address can't be saved without a municipality. Migrated addresses that matched none keep their text, with a Data Issue, until someone picks one (item 3).
- **Migration findings:** the Pre-load reports how many legacy cities matched. Unmatched ones are Data Issues the firm fixes by picking the municipality.
- **Data refresh:** keeping the IBGE file current becomes a small, recurring task, tracked like a dependency update.
