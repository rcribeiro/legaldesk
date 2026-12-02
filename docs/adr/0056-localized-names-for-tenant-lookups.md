# Localized Names for the lookups a Tenant keeps

**Status:** Proposed 2026-12-02. Generalises what Fee Types (ADR-0045 §8) and Reference Lists (`docs/specs/pilot-fields.md` §1) already do. Builds on ADR-0008 (three languages), ADR-0003 (no business logic in the database), ADR-0026 (portable data code), ADR-0036 §5 (built-in Profiles, amended here), ADR-0044 (Tenant Settings), ADR-0045 (invoice and cover-letter language), ADR-0048 (exports), ADR-0055 (the Pre-bill snapshot). Entity list, columns, screens, API, migrations, Volumes and performance and plan: `docs/specs/localized-names.md`.

## Context

The screens speak pt-BR, en and es (ADR-0008) and a Client can be billed in any currency and in its own invoice language (ADR-0045). But most names a User reads come from records the Tenant keeps: the Activity Type on a Time Entry, the Category (English UI: Classification) on a Pre-bill summary, the Rejection Reason a reviewer picks. Those records hold one name, typed in Portuguese, so an English-speaking User or an English invoice shows Portuguese words.

Two lookups already solve it, each its own way:

- `FeeType` (`src/Modules/Billing/Domain/FeeType.cs`): `Name` (pt-BR, required), `NameEn`, `NameEs` (optional), `NameSearch`; the web picks the name with `feeTypeName()` (`web/src/features/billing-arrangements/api.ts:32`).
- `ReferenceListEntry` (`src/Modules/Legal/Domain/ReferenceLists.cs`): the same columns plus `NameIn(language)`, and the web's own `entryName()` (`web/src/features/reference-lists/reference-lists.ts:35`).

Both sort and search by the Portuguese key only, whatever the User's language, and each has its own copy of the fallback in C# and TypeScript. Custom Field labels and Choice options use a third shape, `LocalizedText` (`src/Platform/Configuration.Contracts/ConfigurationDocument.cs:19`), whose validator requires all three languages. `ArrangementDiscount` has a fourth (`Label`, `LabelEn`, `LabelEs`, picked by the invoice language in `EmissionGenerator.Label`).

The legacy systems keep names per language for some lookups and print them in the document's language: SISJURI v11 prints a Category's name in the pre-bill's language (`RCR.VW_TOTADVTPREFAT`, `sisjuriv11/BCSFaturamento/Scripts/Atualizacao/02 - Objetos BCSFaturamento Versao Atual.sql:86-117`, `ic.idioma = d.idioma`, from `SSJR.CAD_IDIOMA_CATADVG`); LegalDesk 12 keeps Activity Type names per language (`CAD_IDIOMA_ATIVIDADE`, `_trunk/LegalDesk/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql:4205-4222`, one row per `CAD_IDIOMA` whose `ISO` names the language, :3981-3993), Category names (`CAD_IDIOMA_CATEGORIA`, BackOffice) and expense and service names (`CAD_IDIOMA_DESPESA` :4150, `CAD_IDIOMA_SERVICO` :5302). Today the Pre-load archives all of them.

## Decision

1. **A lookup a User sees has a Localized Name** (glossary). Every record a Tenant creates or renames, and whose name a User reads in a picker, list, report, Pre-bill, Invoice or e-mail, keeps its name as a Localized Name: the name in the Tenant's **Primary Language** (required) and an optional name in each other supported language. A name shows in a language as that language's name when there is one, else the Primary Language name; never another translation. Records that are not lookups keep their single text: names of people and organisations, a Matter's title, a Billing Arrangement's name, narratives, reasons and notes typed on one record, instalment descriptions (the firm types them in the document's language). The spec lists every entity in and out, with the reason.

2. **One shared type, from what Fee Types and Reference Lists already store.** `LocalizedName` is a value object in `Tenancy.Contracts` (namespace `LegalDesk.Platform.Tenancy.Contracts.Localization`), next to `ListText`, mapped as an EF Core complex property with one builder, `HasLocalizedName(e => e.Names, maxLength)`, which names the columns the same way everywhere:

   | Column | Meaning | Null |
   |---|---|---|
   | `name` | the Primary Language name (today's column, kept) | no |
   | `name_search` | its search key, `ListText.SearchKey` (today's column, kept) | no |
   | `name_pt_br`, `name_en`, `name_es` | the name typed for that language; the Primary Language's own column stays null | yes |
   | `name_search_pt_br`, `name_search_en`, `name_search_es` | the search key of the name shown in that language (its own name, else `name`) | no |

   `name`, `name_en`, `name_es` and `name_search` are exactly what `fee_type` and the Reference List tables already have, so they keep every query, index and raw SQL that reads them. `LocalizedName` normalises spaces and blanks like `FeeType.Clean`, computes every search key when it changes (written by the application, never the database, ADR-0003), and offers `In(language)`, `Translation(language)` and `SearchKeyIn(language)`. The web has one twin, `web/src/i18n/localized-name.ts`, and both run `tests/conformance/localized-names.json` (fallback, blanks, search keys), like `durations.json`. `ReferenceListEntry.NameIn`, `feeTypeName()` and `entryName()` are replaced by it. Configuration's `LocalizedText` keeps its JSON shape and gets the same rule: the Primary Language required, the others optional (empty means "fall back").

3. **The Primary Language is a Tenant Setting**, `platform.primaryLanguage` (ADR-0044), set when the Tenant is created; pt-BR for every Tenant during the programme (ADR-0008). Nothing in the model assumes pt-BR: `name` holds the Primary Language name, whichever it is. The setting can't be changed from the screens once the Tenant has records (changing it would move every `name` into its language column, a worker job the spec leaves for when a non-Brazilian Tenant is sold). The edit forms label the required field with the Primary Language ("Nome (português)") and the others as optional translations.

4. **Which language a name is shown in.**
   - **Screens** follow the User's language: the web sends its UI language as `Accept-Language` on every API call, and the server resolves it to a supported language, else the Primary Language (`RequestLanguage`, `Tenancy.Contracts`).
   - **Documents for a Client** follow the language of the document: a Pre-bill and its Invoice, their PDF and their e-mail, the arrangement's (or Payor's) effective **invoice language**; a cover letter, the effective cover-letter language (ADR-0045, per-Payor overrides). The Pre-bill screen shows the lookups inside the document (Activity Types, Categories, discount labels) in the invoice language, because it previews what will print; its own labels follow the User. An Invoice copies the names it prints, in its language, when it is issued, so a later rename never changes an issued document (ADR-0055).
   - **Notifications to Users** follow the recipient's language preference, else the Primary Language.
   - **Exports and jobs** run outside the request, so the Export (and any job that writes names) records the requesting User's language when it is queued, and the worker writes names in it.

5. **Search and sort in the User's language.** A list's `name` field sorts by `name_search_<language>` and its text filter matches the name shown in the User's language or the Primary Language name (a User in the English UI who types the Portuguese name still finds the record). `ListFields` gets a `LocalizedText("name", e => e.Names)` field that picks the column from the request's language. Uniqueness, where a lookup has it, is checked per language: two active entries of one list may not show the same name in any supported language. The application checks it; the unique indexes that exist on `name_search` stay. A cache that holds lookups keeps the `LocalizedName`, never a resolved string, so one entry serves every language (CLAUDE.md, bounded caches).

6. **API.** A lookup's own endpoints return `name` (Primary Language), `names` (an object with one key per supported language other than the Primary Language, null when not typed) and `displayName` (in the request's language), and take `name` and `names` on create and change. A reference to a lookup inside another record's response (a Time Entry's Activity Type) carries only the name in the request's language. A fourth language is a new key in `names`, not a breaking change. Fee Types and Reference Lists move from `nameEn`/`nameEs` to `names` in the same PR as their web screens.

7. **CSV export.** A lookup's own list exports `name` and one column per other language (`name_en`, `name_es`, as Fee Types already do), so the file holds every name. Any other list exports a lookup's name in the requesting User's language.

8. **Pre-load.** The legacy name goes to `name` (pt-BR). Where the legacy keeps names per language, the Pre-load maps the rows whose `CAD_IDIOMA.ISO` (SISJURI: its language code, mapped by the same table the invoice-language mapping uses) is English or Spanish to `name_en` / `name_es`; a row in any other language stays in the Legacy Archive (it is archived already, ADR-0030). Every other translation starts empty. Mapped columns are declared in `MappedColumns` as usual. Platform-seeded rows (built-in Profiles, curated holidays, official Code Sets, BCB currencies and indexes) are seeded in all three languages; a seed migration fills the translations of a built-in row only while its `name` is still the seeded one (amends ADR-0036 §5: built-in Profiles get English and Spanish names).

9. **A coverage test keeps it complete.** `LocalizedNameCoverageTests` (Host.Api.Tests) builds every module's Tenant model and fails when an entity that is `IVersioned` and has a string property `Name` (or maps a column `name`) has no `LocalizedName`, unless it is listed in `LocalizedNames.Exempt` with its reason (people, Matters, arrangements, narratives…). The same test checks that every `LocalizedName` has a column per language in `SupportedLanguages`. A web unit test checks that no feature picks a name by comparing a locale with `"en"` or `"es"` outside `localized-name.ts`.

10. **Adding a fourth language.** Add it to `SupportedLanguages` (server) and to the web's locales (where TypeScript already requires every message in it). `HasLocalizedName` then maps two more columns per lookup, so one generated migration per module context and provider adds `name_<xx>` (null) and `name_search_<xx>` (backfilled from `name_search`); the coverage test fails until each exists. No table is redesigned, no API breaks (§6), and nothing needs translating before the first Tenant uses it: every name falls back to the Primary Language.

## Considered options

- **A translations table** (`entity, id, language, name`): one schema for every lookup and no migration for a new language, but every list, picker and sort needs a join, the search keys move away from the row they sort, and both providers must agree on its keyset paging. The lookups are small and few; columns are simpler and match the two that exist.
- **A JSON column of translations** (`JsonColumn`): no migration for a new language, but filtering and sorting by a JSON member is not portable between PostgreSQL and Oracle (ADR-0026) without generated columns, which bring the migration back.
- **Columns only for the languages other than pt-BR** (today's `name_en`, `name_es`): fewer columns, but it hard-wires pt-BR as the primary. The extra `name_pt_br` column stays null for every Brazilian Tenant and costs nothing.
- **All three languages required** (as Custom Fields today): forces a Portuguese-only firm to invent translations it never shows, and blocks the Pre-load, whose legacy rows mostly have one name.
- **Resolve names only in the browser** (send all names, let the web pick): pickers would carry every translation, and server-side sort, search, CSV and documents would still need the rule. The server resolves; the web resolves only on the lookup's own admin screen.

## Consequences

- Each lookup in the spec gets the columns (both migrations, ADR-0026), its edit form gets the optional names, its list sorts in the User's language, and its Feature Guide explains, in pt-BR, en and es, which name shows where (field help on the translation fields, and a Help Reference Rule Note "Nomes em outros idiomas" shared by every lookup, ADR-0046).
- New in `Tenancy.Contracts`: `LocalizedName`, `SupportedLanguages`, `RequestLanguage`, `HasLocalizedName`, the `LocalizedText` list field; new in the web: `localized-name.ts` and the `Accept-Language` header in `api/http.ts`; new conformance file `tests/conformance/localized-names.json`.
- New Tenant Setting `platform.primaryLanguage`. The Export records the requesting User's language.
- The Pre-load maps `CAD_IDIOMA_ATIVIDADE`, `CAD_IDIOMA_CATEGORIA` and `SSJR.CAD_IDIOMA_CATADVG` names where they are English or Spanish; Expense Types and Services, when built, map `CAD_IDIOMA_DESPESA` and `CAD_IDIOMA_SERVICO` the same way.
- Every new lookup is born with a `LocalizedName`, enforced by the coverage test; the golden module's template says so.
- Glossary: **Localized Name**, **Primary Language**.
