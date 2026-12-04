# Spec: Clients and Matters (golden module, slice 1)

The model is decided in ADR-0024 and the wording in `docs/terminology.md`; the legacy reference is `docs/legacy/client-matter-mapping.md`. This slice covers Person, Client, Matter and Payors. Billing settings come in a later slice (ADR-0024, "Next slices"); Professionals are in `docs/specs/professionals.md` (ADR-0033). Contact points, Other Names and Invoice Contacts (ADR-0035) are specified in `docs/specs/person-contacts-and-names.md`; the rows below marked ADR-0035 arrive with its slices.

Field names are the API and Condition names (`matter.title`). Every Custom Field a Tenant adds lives under `custom` (`matter.custom.courtRegion`).

## Person

| Field | pt-BR | en | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| kind | Tipo de pessoa | Type | Tipo de persona | Individual / Company / Foreign | yes | Decides which tax ID applies |
| name | Nome / Razão social | Name / Legal name | Nombre / Razón social | text ≤ 255 | yes | Label depends on the kind |
| tradeName | Nome fantasia | Trade name | Nombre comercial | text ≤ 200 | no | |
| taxId | CPF / CNPJ | CPF / CNPJ | CPF / CNPJ | digits | Individual and Company that are a Client or Payor (ADR-0035: not for a Person that is only a contact) | Check digits valid; unique per Tenant on create and change (ADR-0028); stored without punctuation; none for Foreign |
| stateRegistration | Inscrição estadual | State registration (IE) | Inscripción estadual (IE) | text ≤ 30 | no | |
| municipalRegistration | Inscrição municipal | Municipal registration (IM) | Inscripción municipal (IM) | text ≤ 30 | no | Needed for NFS-e |
| email | E-mail | Email | Correo electrónico | email ≤ 200 | no | Valid format. ADR-0035: becomes the main entry of `emails` |
| phone | Telefone | Phone | Teléfono | text ≤ 60 | no | ADR-0035: becomes the main entry of `phones` |
| emails, phones, socialProfiles | E-mails, Telefones, Redes sociais | Emails, Phones, Social profiles | Correos electrónicos, Teléfonos, Redes sociales | lists | no | ADR-0035 contact points: one main per kind, label, archived instead of deleted |
| otherNames | Outros nomes | Other names | Otros nombres | list | no | ADR-0035: Former name / Also known as; added by renames (change of name) and merges; searchable |
| addresses | Endereços | Addresses | Direcciones | list | no | ADR-0035: removing one archives it, and each may carry a label. Each address: street, number, complement, district, postal code, country (ISO code, default BR), main (exactly one main when there are any). **Brazilian address:** its IBGE Municipality (`municipalityCode`, 7 digits), required when the address is new or changed; city and state are the Municipality's, not stored (ADR-0032). **Foreign address:** free-text city and state/region |

## Client

| Field | pt-BR | en | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| code | Código | Client number | Código | text | generated | Sequential per Tenant for new Clients; legacy code kept on migration; unique |
| person | Pessoa | Person | Persona | Person | yes | Created with the Client, or an existing Person (a branch) |
| stage | Etapa | Stage | Etapa | Lead / Prospect / Active | yes, default Active | |
| status | Situação | Status | Estado | Open / Closed | yes, default Open | Change only through close and reopen |
| openedOn | Data de abertura | Open date | Fecha de apertura | date | yes, default today | Not in the future |
| closedOn | Data de encerramento | Close date | Fecha de cierre | date | when Closed | ≥ openedOn, not in the future |
| acceptsNewMatters | Aceita novos casos | Accepts new matters | Acepta nuevos asuntos | yes/no | yes, default yes | |
| confidential | Confidencial | Confidential | Confidencial | yes/no | yes, default no | |
| notes | Observações | Notes | Observaciones | long text | no | |
| mainAddress, preferredEmail, preferredPhone | Endereço principal, E-mail preferencial, Telefone preferencial | Main address, Preferred email, Preferred phone | Dirección principal, Correo preferido, Teléfono preferido | contact points of the Client's Person | no | ADR-0035: blank means the Person's main one; another Person's or an archived one is refused |

Operations:
- **Create** and **edit**.
- **Close:** needs a reason. It refuses a Client that still has open Matters. *Open question for the Domain Expert: should it close them instead?*
- **Reopen:** needs a reason.

Every operation is recorded in the status history.

## Matter

| Field | pt-BR | en | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| client | Cliente | Client | Cliente | Client | yes | The Client must be Open and accept new Matters (on create) |
| number | Número | Matter number | Número | text | generated | Next in the Tenant's numbering scope (per Client by default, or Tenant-wide, ADR-0049); legacy number kept on migration; unique per Client, and its Matter Code unique per Tenant |
| title | Título | Title | Título | text ≤ 200 | yes | Unique per Client, ignoring case and surrounding spaces |
| description | Descrição | Description | Descripción | long text | no | |
| parentMatter | Caso principal | Parent matter | Asunto principal | Matter | no | Same Client; no cycles |
| status | Situação | Status | Estado | Open / Closed | yes, default Open | Change only through close and reopen |
| openedOn | Data de abertura | Open date | Fecha de apertura | date | yes, default today | Not in the future |
| closedOn | Data de encerramento | Close date | Fecha de cierre | date | when Closed | ≥ openedOn, not in the future |
| timeEntriesBlocked | Bloquear lançamentos de horas | Block time entries | Bloquear registro de horas | yes/no | default no | Needs a reason when turned on |
| expensesBlocked | Bloquear despesas | Block expenses | Bloquear gastos | yes/no | default no | Needs a reason when turned on |
| active | Ativo | Active | Activo | yes/no | default yes | Inactive is hidden from pickers only |
| confidential | Confidencial | Confidential | Confidencial | yes/no | default no | |
| payors | Pagadores | Payors | Pagadores | list | at least one | Each: Person, billing address (of that Person), share % with two decimals > 0; shares add up to exactly 100.00; a Person appears once. Default: the Client's Person, 100%. ADR-0035: each Payor has one or more **Invoice Contacts** (a Person, the Payor itself or another, with the e-mail, delivery address and phone used), exactly one primary |

Operations:
- **Create** and **edit**.
- **Close:** needs a reason. It sets `closedOn` (default today).
- **Reopen:** needs a reason. It clears `closedOn`.
- **Block and unblock** time entries and expenses.
- **Deactivate and reactivate.**

Every operation is recorded in the status history.

## Configuration and Conditions

- **Entities:** the Legal module registers `client` and `matter` as configurable entities, with the standard fields above (lists excluded). Conditions can read `client.stage`, `matter.status`, `matter.custom.x` and so on.
- **Default Layouts:** with no published Layout, the screens use a built-in default with all standard fields.
- **Required fields:** on save, the server refuses visible required fields that are empty (`ILayoutRules.MissingRequired`), as well as invalid Custom Field values.

## Volumes and performance

Added with the keyset lists (ADR-0048); the search itself is in `matter-search.md`, contacts in `person-contacts-and-names.md`.

**Expected volumes per Tenant** (assumption from LegalDesk 12 / SISJURI firms; confirmed by the Readiness Scan):
| Table | Typical now | Largest now | Largest in 5 years |
| --- | --- | --- | --- |
| client (person) | 2,000 | 60,000 | 150,000 |
| matter | 20,000 | 600,000 | 2,000,000 |

**Queries and indexes:** the first page is three queries: counts per status (grouped), the total, and the page; the next pages only read their rows (the browser keeps the first page's counts; `count=true` asks again, for a page opened from a link). The page orders by the requested keys plus the id and reads `pageSize + 1` rows after the previous page's last row (`ListCriteria.PageAsync`: `(keys, id) > (last keys, last id)` as portable `OR`/`AND` predicates with null branches, ANDed with a one-parameter inclusive range on the leading key, `k >= @c` or `k <= @c`, which the database uses as an index condition). The default orders lead with indexed columns: `person.name_search` (Clients, and Matters by Client name), `matter.title_search`, `opened_on`, `code_key`, `number`. Text is compared in byte order (`COLLATE "C"` on PostgreSQL) as the `ORDER BY` is, so a text-led page is a top-N sort of the filtered set rather than an index range scan until those indexes are rebuilt in the "C" collation (follow-up); it never re-sorts the skipped rows as `OFFSET` did. Counts are one grouped query and one count, on the first page only.

**Pagination:** keyset only, 10 to 100 rows a page (default 25); the cursor is opaque, carries the sort it was read in, and is refused (400 `invalid-cursor`) in another order; the browser then goes back to the first page and says so. No jump to a page number; *Anterior* returns through the cursors kept in the browser's history entry.

**Memory per request:** one page of rows (≤ 101) and its Professionals' names on the server; one page in the browser.

**Time and timeouts:** each page costs at most one top-N sort of the filtered set, the same at page 1 and page 1,000 (with `OFFSET`, page N sorted and skipped N × 25 rows); requests stay in the request (target under 2 s; the Matters search performance suite measures the list at volume). Exports run as ADR-0048 says.

**Load on others:** no locks; one connection per request.

**How it is tested:** `ListQueryApiTests` walks every order 3 rows a page across ties and nulls and compares with one page of all (PostgreSQL and Oracle in CI); the query budgets of the Matters search requests are unchanged, and `GET /api/clients` and `GET /api/matters` have budgets for the first and the next pages; a test reads the page query's SQL and checks the leading key's single range; e2e `list-sort-filter.spec.ts` pages forward, reloads, goes back and resorts.

## Acceptance Examples

1. **New Client from a new company.** Creating a Client with kind Company, a valid CNPJ and a name creates the Person and the Client. The Client gets the next code, stage Active and status Open.
2. **Bad CNPJ.** A CNPJ with wrong check digits is refused with a message on the CNPJ field.
3. **Duplicate CNPJ.** A CNPJ already used by another Person in the Tenant is refused. The message offers that Person, which can be used as a branch.
4. **Matter on a closed Client.** Creating a Matter for a Closed Client, or one that doesn't accept new Matters, is refused.
5. **Duplicate title.** A second Matter titled "Ação Trabalhista" for the same Client is refused, also with different case or extra spaces. The same title for another Client is fine.
6. **Payor shares.** Payors at 60% and 40% are accepted. 60% and 30% is refused (90%). The same Person twice is refused.
7. **Closing.** Closing without a reason is refused. With a reason, the status becomes Closed, `closedOn` is set and the history shows who and why. Reopening clears `closedOn` and adds to the history.
8. **Blocks.** Blocking time entries without a reason is refused. A blocked Matter stays Open.
9. **Required by Layout.** A published Layout makes `custom.courtRegion` required when `matter.status == 'Open'`. Saving an open Matter without it is refused and names the field.
10. **Municipality.** A new Brazilian address without a Municipality is refused on the Municipality field; an unknown IBGE code is refused (`unknown-municipality`), and the database refuses it too. With São Paulo (3550308) it is saved and shows "São Paulo"/"SP" as city and state. A migrated address that matched no Municipality can be saved unchanged; once edited, it needs one, and picking one resolves its Data Issue `unknown-municipality`. A foreign address keeps free-text city and region.
