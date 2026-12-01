# Spec: Contact Points, Other Names and Invoice Contacts

ADR-0035 decides the model, building on ADR-0024 (Persons and roles), ADR-0028 (merging) and ADR-0031 (foreign keys). The legacy research is `docs/legacy/person-roles-research.md`. The Person, Client and Matter fields this changes are in `docs/specs/clients-and-matters.md`; the migration is in `docs/specs/migration-clients-matters.md`. Wording is in `docs/terminology.md`.

Field names are the API and Condition names (`person.emails[0].address`).

## Contact Points (owned by the Person)

Every kind is a list. When a list is not empty, exactly one entry is **main**. Each entry has an id (kept for life), an optional **label** (text ≤ 60, e.g. "Financeiro") and an **archived** flag. An archived entry is hidden from screens and pickers and is never deleted (ADR-0035 §3).

| List | pt-BR | en | es | Fields | Rules |
|---|---|---|---|---|---|
| addresses | Endereços | Addresses | Direcciones | As today (`clients-and-matters.md`) + label | Removing one archives it |
| emails | E-mails | Emails | Correos electrónicos | address (≤ 200) | Valid format; stored trimmed, compared ignoring case; unique within the Person among non-archived ones |
| phones | Telefones | Phones | Teléfonos | number (≤ 30, as typed), kind (Mobile / Landline / Fax / Other), whatsApp (yes/no) | At least 8 digits; the digits are kept separately (`digits`) for search, duplicate checks and future integrations; unique within the Person by `digits` |
| socialProfiles | Redes sociais | Social profiles | Redes sociales | network (LinkedIn / Instagram / Facebook / X / YouTube / TikTok / Website / Other), handle or URL (≤ 300), externalId (read-only, filled by integrations) | A URL of a known network sets its network automatically; unique within the Person by network and normalised handle |

pt-BR labels follow LegalDesk 12: *Telefone*, *Celular* (Mobile), *Fax*, *E-mail*, *Rede social*.

**Removing and archiving.** When a User removes a contact point that a role uses, the screen names the roles ("used by Client 1234 as its preferred e-mail") and asks for a replacement or confirms the fallback to the main one. Archived entries can be shown ("Mostrar arquivados") and restored.

## Role choices

A role stores references to its Person's contact points. A blank choice means "the Person's main one". The server refuses a contact point of another Person or an archived one (`contact-point-not-of-person`, `contact-point-archived`).

| Role | Choices | Legacy |
|---|---|---|
| Client | mainAddress, preferredEmail, preferredPhone | `CAD_CLIENTE.ID_PESSOAENDERECO_PRINCIPAL` (and the phone and e-mail of that address) |
| Professional | workEmail, workPhone | none in LegalDesk 12 (Person-level) |
| Invoice Contact | email (required when the Person has one), deliveryAddress, phone | `CAD_CLIENTEPAGADOR.ID_PESSOAEND_CONTATO` |
| Client Contact (later) | email, phone, address | `CAD_CONTATO` + its `CAD_PESSOAENDERECO` |
| Party (later) | addressForService (endereço para citação), email, phone | none (Person-level, `DefaultEnvolvidoView.cs:216-220`) |
| Vendor (later) | address, email, phone | `CAD_FORNECEDOR_ENDERECO` |

`IPersonDirectory` (`Legal.Contracts`) gains a way to read a Person's contact points by id, so other modules show and validate their choices without reading Legal's tables. A cross-module foreign key to `person_email` / `person_phone` / `person_address` is allowed (ADR-0031, since they are never deleted).

## Other Names

| Field | pt-BR | en | es | Type | Rules |
|---|---|---|---|---|---|
| name | Nome | Name | Nombre | text ≤ 255 | Required; differs from the current name and from the Person's other Other Names, ignoring case and accents |
| kind | Tipo | Type | Tipo | Former name / Also known as | pt-BR *Nome anterior* / *Também conhecido como*; es *Nombre anterior* / *También conocido como* |
| until | Usado até | Used until | Usado hasta | date | Optional |
| source | Origem | Source | Origen | Rename / Merge / Migration / Typed | Set by the platform |

- Shown on the Person as "Outros nomes" under the name.
- The Person search and the duplicate check on create also match Other Names, and the result says which one matched.
- Editing and removing an Other Name is allowed. It is recorded in the Person's history, as everything else.

## Renaming a Person (ADR-0035 §4)

Changing `name` (or `tradeName`) asks: **"Correção do nome"** or **"Mudança de nome"**.

- **Correction:** the name is replaced. Parties whose Name as Filed equals the old name, ignoring case and spaces, get the new one. No Other Name is added; the history keeps the old value.
- **Change of name:** the old name becomes an Other Name (kind Former name, until = today, source Rename). The Parties keep their Names as Filed. The dialog lists them (Dossier, Name as Filed) with checkboxes, none ticked by default.

Until the Parties slice exists, the dialog asks only the first half (correction or change), which decides whether an Other Name is added.

## Name as Filed (Parties slice)

- `party.nameAsFiled`: text ≤ 255, required. It is the Person's current name when the Party is added; the User may change it on the Party.
- The Dossier shows it. The Person's page lists its Parties with their Names as Filed.
- Search by party name matches the Names as Filed and the Persons' current and Other Names. This replaces LegalDesk 12's `JUR_ENVOLVIDO.NOMES`, which was rebuilt from the current name only.

## Invoice Contacts (ADR-0035 §7)

Decided (product owner, 2026-11-29): each Payor of a Matter has one or more Invoice Contacts, each a Person, using the e-mail and address chosen for that role.

On each Payor of a Matter:

| Field | pt-BR | en | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| person | Contato | Contact | Contacto | Person | yes | Any active Person, including the Payor itself; a Person appears once per Payor |
| email | E-mail | Email | Correo electrónico | one of that Person's e-mails | when the Person has an e-mail | Blank means its main e-mail |
| deliveryAddress | Endereço de entrega | Mailing address | Dirección de envío | one of that Person's addresses | no | Blank means the Payor's billing address, where the invoice and the NFS-e go by default (ADR-0045 §4) |
| phone | Telefone | Phone | Teléfono | one of that Person's phones | no | |
| primary | Principal | Primary | Principal | yes/no | exactly one per Payor | The addressee (A/C) on the invoice; the others are copied |

- The Payor's **billing address** stays an address of the Payor itself: it is what the tax documents use.
- **Defaults.** A new Payor gets the Payor Person as its primary Invoice Contact. "Copiar pagadores de outro caso" on the Matter form copies Payors, shares and Invoice Contacts from another Matter of the same Client.
- **Creating a contact on the spot.** The picker can create a Person with just a name and an e-mail. A Person that is only an Invoice Contact or a Client Contact needs no CPF. *Built 2026-12-01:* `POST /api/persons/invoice-contacts` (`billing-arrangements.edit`; `{name, email?, taxId?, kind?}`, Individual by default) creates the Person with the CPF/CNPJ optional (a typed one is still checked and must be unique; a Foreign contact has none) and marks it `created_as_invoice_contact`; only Persons **without** a CPF/CNPJ are reused: the same name (search key) and e-mail (lower-case) return that Person (200) instead of a duplicate (201 when created), and with no e-mail a same-name Person without CPF/CNPJ is reported as the warning `same-name-exists`. The answer carries only id, kind, name, CPF/CNPJ (masked without `clients.export-tax-ids`), active e-mails, `created` and warnings (LGPD: never another Person's registrations, addresses or profiles). Two Users creating the same contact at the same instant may create two Persons: accepted, the Person merge joins them, as LegalDesk 12 refuses a second Person without CPF with the same name (`Rule/Faturamento/PessoaDuplicada.cs:48-56`; `CAD_PESSOA.CNPJCPF` is nullable, `Instalação LegalDesk 01 - Estrutura Dados.sql:5692-5700`). Only a Person created as an Invoice Contact stays editable without a CPF (other Persons, e.g. Professionals, keep it required); becoming a Client still requires one: `POST /api/clients` with such a `personId` answers 422 `tax-id-required` (Foreign Persons and migrated Persons, which carry their Data Issue, excepted). A **Payor** whose Person has no CPF/CNPJ (not Foreign) is saved with the warning `payor-without-tax-id` (the Payor is the NFS-e taker; the invoicing slices will refuse to issue without it), never blocked, since migrated Persons may lack it (ADR-0028). *Volumes and performance:* one insert per contact created; the duplicate lookup reads Persons by the indexed search key of the name (`ix_person_name_search`; accents and case ignored) with an e-mail sub-query (a Tenant has ≤ 1,000,000 Persons; a name matches a handful); the Payor warning reads the Payors' Persons in the same `IPersonDirectory.GetAsync` call batch (IN lists of 500).
- **Changing jobs.** Replacing Maria with João on every Payor where she is the Invoice Contact is a bulk action on Maria's Person page ("Substituir como contato de faturamento"), listing the Matters first.

## Merge (ADR-0028 §5, ADR-0035 §6)

The merge screen shows, before confirming:

- the identity values chosen field by field (as today);
- **"Nomes que serão mantidos como outros nomes"**: every distinct name and trade name of the merged Persons, with an option to mark each as Former name instead of Also known as;
- every contact point, flagged when it duplicates one of the kept Person;
- every role that moves, per module (Clients, Payors, Invoice Contacts, Professionals, Parties…), with the Names as Filed of the Parties.

On confirm, in one transaction:

1. contact points and Other Names move to the kept Person with their ids;
2. names become Other Names (source Merge);
3. every `IPersonsMergedHandler` moves its role;
4. duplicated contact points are listed afterwards as a notice on the kept Person, with "Arquivar duplicados". Roles that used an archived duplicate are re-pointed to the identical survivor in that action.

### Definition of done for any new role of a Person

A PR that adds an entity with a foreign key to `person` (directly or through an Invoice Contact-like child) must:

1. implement `IPersonsMergedHandler`, moving the role and keeping any name it stores;
2. test a merge where the role is on the merged Person;
3. store contact-point choices as references (never copies) and handle archived ones;
4. list the role on the merge screen (`MergeCandidate` roles);
5. map the legacy role's Person and contact choice in its Pre-load step.

`tests/Architecture.Tests` checks item 1.

## Volumes and performance

Written before slice 1 (2026-11-30). Rows per Person are assumptions from LegalDesk 12's model (one `CAD_PESSOA` e-mail and phone, plus up to four phone/e-mail columns per `CAD_PESSOAENDERECO` row), to be confirmed by the Readiness Scan of slice 2.

**Expected volumes per Tenant:**
| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| person (Clients, Payors, Professionals; Parties later) | 20,000 | 500,000 | 3,000,000 (with Parties) |
| person_address | 25,000 | 600,000 | 3,500,000 |
| person_email (≈ 1.2 per Person) | 25,000 | 600,000 | 3,600,000 |
| person_phone (≈ 1.5 per Person) | 30,000 | 750,000 | 4,500,000 |
| person_social_profile (≈ 0.1 per Person) | 2,000 | 50,000 | 300,000 |
| person_other_name (slice 4; ≈ 0.05 per Person) | 1,000 | 25,000 | 150,000 |

**Queries and indexes:**
- Reading one Person (Client screen, Person endpoints): one query per list by `person_id`, served by the unique `(person_id, id)` index of each table (also the index the roles' references use in slice 3). Persons, their addresses, e-mails, phones and Social Profiles are mapped as owned lists, so EF loads them with the Person; at a handful of rows per Person this is a few rows per request.
- Reading many Persons as entities (the Pre-load's existing Persons, the directory's addresses in chunks of 500, the search-term maintenance) uses split queries (`AsSplitQuery`), one query per list, so the lists never multiply into a Cartesian product.
- Lists and exports never load Contact Points: the Clients list keeps projecting from `person`, and its `email` and `phone` filters read the main values that the application keeps on `person` (no join). The phone filter compares digits only: the typed value keeps its digits, and it reads `person.phone_digits` (the main phone's digits, indexed on both providers), so the index serves "starts with" and "is" only; "contains" and "does not contain" are `LIKE '%x%'` and scan the Persons the list's other filters leave (like the e-mail filter), acceptable at 500,000 rows within the list's budget. A phone filter value without any digit is refused (`phone-filter-no-digits`, 400) rather than matching nothing. Main phone only, on purpose: one indexed column, no join. A search by any e-mail or phone of a Person comes with slice 3 and uses `person_phone.digits` (indexed now) and an index on the e-mail's lower-case address.
- Saving: the Person row (version check) and only the changed Contact Point rows; uniqueness of a value within a Person is checked in memory on the few rows loaded, not with a database index (archived rows may repeat a value). "At most one main among the active entries" is also guarded by the database, per table, checked at commit (PostgreSQL: a deferred exclusion constraint on `person_id` where main and not archived; Oracle: a deferred unique constraint on a virtual column holding `person_id` for that row only), so the Pre-load, the merge or a manual SQL fix can't leave two; a save refused by it returns 409 (another writer changed the Person).
- The data migration of slice 1 copies `person.email` / `person.phone` with one `INSERT … SELECT` per table: 500,000 Persons in a few seconds on both providers, inside the migration's transaction.
- Merge: `UPDATE … WHERE person_id = ?` per table and merged Person, served by the `(person_id, id)` index.

**Pagination:** none needed in slice 1: a Person's Contact Points are a few rows. The screens never list Contact Points across Persons. A later bulk screen ("Substituir como contato de faturamento") pages with keyset.

**Memory per request:** server, one Person and its Contact Points (tens of rows at worst). Browser, the same lists on the Person screen.

**Time and timeouts:** saving or reading a Person stays well under the 300 ms p95 of the screens; nothing runs in the worker.

**Load on others:** one more row lock per changed Contact Point, inside the Person's save transaction; no new locks on the lists.

**How it is tested:** API tests on PostgreSQL and Oracle (`ContactPointApiTests`, `PersonMergeApiTests`), validator unit tests (`PersonValidatorTests`), e2e (`clients.spec.ts`). The list performance case keeps covering the Clients list, whose queries this slice does not change.

**In the lists and the export.** The Clients list filters by the main e-mail and the main phone; neither is sortable (a contact is not an order users need). The other entries of each list and the Social Profiles are not list fields.

**Export of contacts (decided by the product owner, 2026-11-30).** The Clients CSV export has three more columns, `email`, `phone` and `social_profile` (the main ones), only when the requester's Active Profile has **`clients.export-contacts`** (pt-BR *Exportar e-mail, telefone e rede social na lista de clientes*; es *Exportar correo, teléfono y red social de la lista de clientes*). Without it the file has no contact columns at all: they are personal data of individuals (LGPD, Lei 13.709/2018, art. 6º, III, data minimisation). It works exactly like `clients.export-tax-ids` (ADR-0036 §8, ADR-0048 §8): the Export records whether it has contacts (`contacts`, shown in the audit); the worker checks the Profile again when it starts and fails with `permission-lost` if the Permission is gone; a request without contacts stays without them even if the Profile gains the Permission meanwhile; downloading a file with contacts needs the Permission still. The Administrator has every Permission; an Identity migration grants it to the built-in Administrador de faturamento. Cost: the main e-mail and phone are read from `person` (no join); the main Social Profile is one lookup per row on `person_social_profile (person_id, id)`.

**Archived contacts are visible (decided by the product owner, 2026-11-30).** Archived e-mails, phones, Social Profiles and addresses are shown ("Mostrar arquivados") to everyone who can read the Client, as the active ones are; no separate Permission.

## Acceptance Examples

1. **Two e-mails, two roles.** Ana has `ana@empresa.com.br` (main) and `ana.pessoal@email.com`. As a Client she uses the main one; as a Professional (former associate) she uses the personal one. Correcting the personal address on the Person changes the Professional's work e-mail, and the Client is unchanged.
2. **Fallback.** A Client with no preferred e-mail shows and uses the Person's main e-mail. When a User archives the e-mail a Client prefers, the screen first names the Client and offers another; if the User confirms, the Client falls back to the main one with a notice.
3. **Duplicate in the Person.** Adding `ANA@empresa.com.br` again to the same Person is refused (same address, ignoring case). Adding the phone "(11) 98765-4321" twice, typed differently, is refused (same digits).
4. **Social Profile.** Pasting `https://www.linkedin.com/in/ana-exemplo` sets the network to LinkedIn. `@ana.exemplo` with network Instagram is accepted. The external ID is empty and can't be typed.
5. **Change of name.** Maria Souza, a Party in Dossier A as "Maria Souza", is renamed "Maria Souza Lima" as a change of name. "Maria Souza" becomes a Former Name. Dossier A still shows "Maria Souza". Searching "Maria Souza" finds her and says it matched a Former Name.
6. **Correction.** Renaming "Jose Silva" to "José Silva" as a correction updates every Party filed as "Jose Silva", and adds no Other Name.
7. **Merge keeps names.** Persons P1 "Maria Souza" and P2 "Maria Souza Lima" (same CPF, a LegalDesk 12 fork) are merged, keeping P2. P2 gets Other Name "Maria Souza" (Also known as, source Merge). P1's Parties move to P2 and still read "Maria Souza". P1's e-mail moves to P2 with the same id, so the role that used it is unchanged.
8. **Invoice Contact of another company.** The Payor is ACME Ltda. The primary Invoice Contact is Maria (a Person with no CPF) at `maria@contabil.com.br`, and ACME itself is copied at its main e-mail. The Payor's billing address is still ACME's own. Choosing an e-mail of ACME as Maria's e-mail is refused (`contact-point-not-of-person`).
9. **Exactly one primary.** A Payor with two Invoice Contacts, both primary or neither, is refused.
10. **Contact changes jobs.** Replacing Maria with João from Maria's page updates the 12 Payors listed, and the history of each Matter shows who did it and when.

## Implementation plan (PR-sized slices)

Each slice ships its PostgreSQL and Oracle migrations, tests on both providers, its UI text in three languages and its Feature Guide update. Slices 1 to 7 are in Legal (and Time & Expense for slice 3); slices 8 to 10 come with their modules.

1. **Contact points on the Person.** *Delivered 2026-11-30.* A screen sends each list whole: an entry left out (or sent with `archived: true`) is archived, an archived one sent again is restored. A caller that sends no list keeps using `email` / `phone`, which then set the main entry (correcting it in place). Removing an address a Payor bills to stays refused until slice 3 gives roles their fallback. The merge moves e-mails, phones and Social Profiles with their ids and archives the moved ones the kept Person already has (e-mail ignoring case, phone by digits, profile by network and handle), keeping the kept Person's; the e-mail and phone chosen on the merge screen become the main ones when the kept Person has them, and a blank choice, or a value neither Person has (only possible through the API: the screen offers the candidates' values), changes nothing: the kept Person's main stays main, or the first active one becomes main. Social Profiles have no choice on the merge screen and follow the same fallback. The rest of slice 5 still applies. Archiving keeps an entry exactly as saved (values sent with it are ignored); a new entry can't be sent as archived (`contact-point-not-saved`); a restored entry is validated like a new one. A Social Profile is a handle or an http(s) address (`invalid-social-profile` otherwise). Social Profiles are a Layout field (`socialProfiles`, the main handle for Conditions), like `email` and `phone`.
   - Tables `person_email`, `person_phone`, `person_social_profile`, with id, person_id, main, label, archived_at and legacy_id; `person_address` gains label and archived_at.
   - A data migration copies `person.email` / `person.phone` into main entries.
   - `Person.Update` archives instead of deleting.
   - API: `PersonData` gains the lists, while `email` / `phone` stay as the main values for compatibility. `PersonSummary.Email` = main e-mail.
   - Person form: the lists and the archive/restore flow.
   - Tests: Acceptance Examples 1 (Person half), 3 and 4.
2. **Pre-load of contact points.** Map `CAD_PESSOA.EMAIL`, `TELEFONE`, `REDE_SOCIAL` and `CAD_PESSOAENDERECO.TELEFONE`, `CELULAR`, `FAX`, `EMAIL` (`migration-clients-matters.md`), with de-duplication and Data Issues `invalid-email` / `invalid-phone`; update `MappedColumns` and the synthetic legacy data.
3. **Role choices.**
   - Client: main address, preferred e-mail and phone, with pickers and fallback. The Pre-load fills them from `ID_PESSOAENDERECO_PRINCIPAL`.
   - Professional: work e-mail and phone. Cross-module foreign keys, raw SQL in Time & Expense.
   - The `IPersonDirectory` contact read; refusing other Persons' and archived contact points.
   - Tests: Acceptance Examples 1 and 2.
4. **Other Names and renaming.** Table `person_other_name`; the correction / change-of-name dialog (its first half); search and duplicate check by Other Names. Acceptance Example 5, without the Party part.
5. **Merge keeps names and contact points.**
   - Merged names become Other Names; contact points move with their ids (SQL, like addresses today).
   - The merge screen sections; the duplicates notice and "Arquivar duplicados".
   - The Architecture test for `IPersonsMergedHandler`.
   - Acceptance Example 7, without the Party part.
6. **Invoice Contacts.**
   - Table `matter_payor_contact`, with the payor, contact `person_id`, email / address / phone ids and primary.
   - The tax ID becomes optional for Persons that are only contacts.
   - Payor UI, "Copiar pagadores de outro caso", "Substituir como contato de faturamento"; merge handling.
   - Tests: Acceptance Examples 8 to 10.
7. **Pre-load of Invoice Contacts.**
   - SISJURI v11 stand-in contact Persons become an Invoice Contact Person, or the Payor itself.
   - LegalDesk 12 payor contacts at another real Person: that Person is migrated as an Invoice Contact.
   - The `payor-contact-address-of-other-person` Data Issue is retired.
   - `migration-clients-matters.md`, "Invoice Contacts".
8. **Client Contacts** (`CAD_CONTATO`, `CAD_CLIENTE_CONTATO`, `SSJR.CAD_CLIENTE_CONTATO`): their own Spec and Mapping Spec first, then the role with its contact choices and merge handler.
9. **Parties with Name as Filed** (legal-work module):
   - the Party role with `nameAsFiled` and the second half of the rename dialog;
   - the Pre-load from `JUR_ENVOLVIDO`, where the name as filed is the `CAD_PESSOA.NOME` of the linked Person and fork Persons arrive as `possible-duplicate`;
   - the merge handler;
   - Acceptance Examples 5 to 7 in full.
10. **Every later role** (Vendor, Judge, Preposto, Correspondent, Company, opportunity contacts, origination shares) follows the definition of done above.

Slices 1, 4 and 6 can start in parallel. Slice 2 needs 1, slice 3 needs 1, slice 5 needs 1 and 4, and slice 7 needs 2 and 6.
