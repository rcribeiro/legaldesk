# Spec: Finding a Matter (the Matter picker, at any volume)

The product owner, logging time, could not find a Matter without knowing its title, and asked what happens with hundreds of thousands or millions of Matters. This Spec designs the **Matter picker** used by the Timesheet (and every other screen that picks a Matter: Tenant Settings' Vacation Matter, later expenses and Billing Arrangements) and the server search behind it, with volumes and response-time targets.

Abbreviations: `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`, `SJ` = `/mnt/e/Projetos/sisjuriv11`, `DDL` = `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql`. Related: ADR-0026 (portable data code), ADR-0007 (modules), `docs/ux/list-parity.md` (search keys), `docs/specs/time-entries.md`, ADR-0049 (Matter Codes), `docs/legacy/field-gap-analysis.md` (Responsible Partner and the other people fields).

## How the legacy finds a Matter

**LegalDesk 12** (Timesheet, `LD/ViewModel/Cadastro/DefaultTimesheetView.cs`):
- **Client first, then Matter.** The Client combo (`:146-164`) searches name, trade name or code (contains, 2 characters, 300 ms delay), only open Clients that are not payer-only (`Situacao eq 'A'`, `SomentePagador neq 'S'`). The Matter combo (`:49-65`) is cascaded to the chosen Client (`Web/Areas/Timesheet/Scripts/edit.js:2612, 2746-2753`) and searches **title or Matter code only** (contains, 2 characters, 300 ms), open Matters or closed ones whose close date plus `QTD_DIAS_ENCERRAMENTO_CASO` is not before the entry's day (`Web/Scripts/modules/mixins/formClienteCaso.js:120-158`).
- **The combos only offer Recent and Favourite Matters.** `WebAPI/Controllers/OData/TSFavoritoViewsController.cs:34-90` limits the Matter combo to Matters the Professional logged time on in the **last 30 days**, plus their **favourites** (`FAT_CASO_FAVORITO(ID_CASO, ID_PROFISSIONAL)`, DDL:10965-10983, managed in `Web/Areas/Timesheet/Controllers/CasoFavorito.cs`), plus the selected one; the same for Clients (`TSClienteFavoritoViewsController.cs:37-93`). Recent and favourites are those of the **Professional whose timesheet is open** (a secretary recording for a lawyer sees the lawyer's), not of the signed-in User (`:38, :52-55`). Anything else needs the "Pesquisar" modal (`TSCasoViewsController.cs:15-18`: every Matter, `Codigo` or `Assunto` contains, 400 ms throttle, 8 rows, `Web/Scripts/modules/search.modal.js:21, 82, 629-693`).
- **Typing a code** matches it exactly (`Codigo eq`, `Web/Scripts/modules/code.autocomplete.js:117-130`; debounce preference `AUTOCOMPLETE_KEYUP_TIMEOUT`, default 1,000 ms).
- **Matching** is `LOWER(col) LIKE '%x%'` with no accent folding (`FrameworkDal/Util/DbConnectionUtil.cs:84-99`; the Oracle Text rewrite in `BuiltInFunctionsReplacerVisitor.cs:51-105` is used by no property). No index serves it (CAD_CASO and CAD_PESSOA have only B-tree indexes on codes and ids, DDL:6802-6860, 5725-5730). The recent-Matter id list is sent back as a large `IN` list (`TSFavoritoViewsController.cs:74, 87`).
- Blocked Matters are offered and refused only on save (the manual says otherwise; `.ia/manual-advogado/index.html` ~9738), and the combos have no page size (`data.source.js:1178`).
- **No "my Matters" or team filter** exists in either product's Timesheet.

**SISJURI v11** (`SJ/BCSFaturamento/Frames/TimeSheetFA.dfm:474-546`): Client is mandatory before Matter (`WHERE P.COD_CLIENTE = :COD_CLIENTE`); typing a code shows its description (`SJ/Repositorio/FrameWork/Componentes/DBLookupComboBoxPlus.pas:810-869`); F3 opens a search grid with `=` or `UPPER(field) LIKE '%VALUE%'` (`SearchGrid.pas:449-455, 986-995`), 50 rows per packet. No recent, favourites or team.

**What users therefore know how to do:** type the client code and the Matter code, pick from their recent and favourite Matters, or search a Client by name and then its Matter by title. Nobody could find a Matter by the Client's CNPJ, the Responsible Partner, or a word of the title across all Clients.

**Platform today** (`web/src/features/time-entries/matter-picker.tsx`, `MatterService.Filtered`): one box, 2 characters, 250 ms debounce, 8 results, `UPPER(title|number|client code|client name) LIKE '%X%'` over every active Matter. It finds a Matter by a word of its title or its Client's name, which LegalDesk 12 could not, but: no recent or favourites, no accents ignored (it reads `title`, not `title_search`), and a leading-wildcard `LIKE` on four columns across three tables, which no index serves: it reads every Matter on each keystroke.

## Decisions

1. **One box that understands what is typed, with Recent, Favourites and My Matters before typing.** No mandatory Client first; narrowing to a Client is one action away.
2. **Word-prefix search over a search-term table**, maintained by the application, the same on PostgreSQL and Oracle: no `LIKE '%x%'` scan, no database-specific full-text (reasons under *Considered options*).
3. **Bounded work per keystroke:** each typed word reads at most a fixed number of index entries; results are capped at 20; the database never sorts an unbounded set.
4. **Recent and favourites belong to the Professional whose time is being recorded**, as in LegalDesk 12.

## The picker (what the User sees)

| State | What it shows |
|---|---|
| Empty, focused | Three groups, each at most 10 rows: **Recentes** (Matters this Professional recorded time on in the last 60 days, newest first), **Favoritos** (starred, by title), **Meus casos** (Matters where the Professional is Responsible Partner, Matter Reviewer, Requesting or Originating Professional, by latest opening; appears once those fields exist, `field-gap-analysis.md` §4). Each row: Matter Code, title, Client name, a star toggle. |
| Typing (≥ 2 characters, 200 ms after the last keystroke) | Up to 20 Matters, best first (ranking below), then a row **"Clientes: n encontrados"** listing up to 5 Clients that match, each "Ver casos de …". |
| Client chosen ("Ver casos de …", or typing a client code followed by `/`, `-` or `.`) | A chip **Cliente: Code – Name ×** in the box; the list shows that Client's Matters (recent activity first, then highest Matter number first, a backward scan of `matter(client_id, number_sort)`, where `number_sort` is the number zero-padded to 20 digits (other numbers in upper case), written by the application and backfilled by the migration: the same order on both databases, without sorting a Client's whole set), 20 at a time with "Mostrar mais" up to 100; typing narrows within the Client. |
| A Matter that can't take this entry | Listed, **disabled**, with the reason: time entries blocked; closed on dd/mm/yyyy (when the entry's day is after the close date plus the tolerance); inactive is never listed. |
| Nothing found | "Nenhum caso encontrado para "…"". If the text looks like a court number (CNJ `NNNNNNN-DD.AAAA.J.TR.OOOO`): "Busca por número de processo chega com o módulo de Processos." |

Keyboard and accessibility: WAI-ARIA combobox with listbox (`aria-activedescendant`), arrows move, Enter picks, Escape closes, the star is a toggle button with `aria-pressed`, a `role="status"` line announces "n casos". Labels via `defineMessages` (pt-BR, en, es; es "asunto").

**What the box understands** (one input, parsed in this order):

| Typed | Meaning | How it is found |
|---|---|---|
| `123/45`, `123-45`, `123.45` (client code, separator, Matter number) or a full Matter Code in the Tenant's format (ADR-0049) | That exact Matter | Unique index `(client_id, number)` via the client code, or `matter.code_key` |
| `123/` | That Client's Matters | The Client chip |
| 8 or 14 digits, with or without CNPJ punctuation | CNPJ root or full CNPJ (all branches for a root); 11 digits a CPF | `person.tax_id` prefix, then the Clients' Matters |
| Words | Every word must start a word of the Matter (title, Matter Code, number) or of its Client (name, trade name, other names, code) | Search terms, below |

Accents and case are ignored (`ListText.SearchKey`); words of one letter and the stop words `de da do das dos e em a o para por com y del la las los el` are ignored unless they are the only word.

**Ranking** (ties by Matter number descending): exact code match → Recent → Favourite → My Matters → open before closed → title starts with the first word → all words found in the title (not only the Client) → newest opened.

## Server design

### Where things live (ADR-0007)

- **Legal** owns the search: `IMatterDirectory.SearchAsync(MatterSearch, ct)` (`Legal.Contracts`) and `GET /api/matters/lookup?q=&clientId=&limit=` for screens outside Time & Expense. It never reads time entries.
- **Time & Expense** owns Recent and Favourites and the Timesheet's endpoint `GET /api/time-entries/matter-lookup?professionalId=&workedOn=&q=&clientId=`: it asks Legal for candidates (`SearchAsync`, up to 50, with the ids to boost), merges its Recent and Favourites, applies the time-entry eligibility (blocked, closed tolerance) and returns 20. One request per keystroke from the browser.
- Favourites: table `favorite_matter(professional_id, matter_id, created_at)` in Time & Expense, unique `(professional_id, matter_id)`, at most 100 per Professional; foreign key to `matter` across modules (Legal is registered earlier, ADR-0031). `PUT/DELETE /api/professionals/{id}/favorite-matters/{matterId}`, allowed to whoever may record time for that Professional. Pre-load maps `FAT_CASO_FAVORITO` by legacy keys.
- Recent: no table. `SELECT matter_id, MAX(worked_on), MAX(created_at) FROM time_entry WHERE professional_id = :p AND worked_on >= :today - 60 GROUP BY matter_id ORDER BY 2 DESC, 3 DESC FETCH FIRST 10 ROWS ONLY`, served by the existing index `time_entry(professional_id, worked_on)`.

### Search terms

Two tables in Legal, written by the application in the same transaction as the record (ADR-0003: never by triggers):

| Table | Columns | Rows come from |
|---|---|---|
| `matter_search_term` | `term` (≤ 40), `matter_id`, `client_id`, `source` (title, code) | Each word of the title's search key; the Matter number and Matter Code (`ADR-0049`, also without separators) |
| `client_search_term` | `term` (≤ 40), `client_id` | Each word of the Person's name, trade name and Other Names (ADR-0035); the client code |

- **Terms** = `ListText.SearchKey` of the text, split on anything not a letter or digit, stop words and one-letter words removed, cut to 40 characters, distinct. One shared `SearchTerms.Of(text)` builds them; tests pin its cases.
- **Indexes:** primary keys `matter_search_term(matter_id, term)` and `client_search_term(client_id, term)` (to rewrite a record's rows), `matter_search_term(term, client_id, matter_id)` (a word across the Tenant) and `matter_search_term(client_id, term, matter_id)` (a word inside one Client, the chip), both covering so no table row is read, `client_search_term(term, client_id)`, and the existing `matter(client_id, number)`. Prefixes are compared as a range (`term >= :w AND term < :w'`), which both databases serve from the index whatever the parameter. On PostgreSQL the `term` column uses the `"C"` collation (the same byte order as Oracle's `BINARY`, list-parity.md), so a prefix `LIKE 'SIL%'` is an index range scan on both databases.
- **Maintenance:** a Matter's rows are rewritten when its title, number or Matter Code changes; a Client's when its Person's names or its code change. A Person rename rewrites only `client_search_term` (a few rows), never the Client's Matters: that is why Client words live in their own table. A Person merge (ADR-0028) moves the Client, whose rows follow by `client_id`.
- **Maintenance runs inside `LegalDbContext.SaveChangesAsync`** (`SearchTermsMaintenance`): every save of the module, whether from the API, the Pre-load or a Person merge, rewrites the terms of the Matters and Clients it changes, in the same transaction; only changed terms are written.
- **Tax IDs** (`person.tax_id`) use the `"C"` collation on PostgreSQL too, so a CNPJ root or CPF prefix is a byte-order range scan exactly as on Oracle (`BINARY`); a locale collation would misplace the range's upper bound for values ending in 9.
- **Building them for existing rows** is set-based SQL in the migration that adds the tables (`SearchTermsBackfill`, the same rule on PostgreSQL and Oracle: words of the stored search keys, split on anything outside `A-Z0-9`, stop words and one-letter words removed, cut to 40). A test (`MatterSearchApiTests`) checks that the backfill writes exactly the rows the application writes. A rare letter outside A-Z that survives `SearchKey` is split by the SQL and corrected on the record's next save. No reindex job or fallback is needed.

### The query, and why it stays fast

For a request with words `w1..wn` (at most 5 used) and optional `clientId`:

1. **Code and tax ID shortcuts** first (table above): unique-index lookups, at most a few rows.
2. **Candidates per word, capped.** For each word, read at most **2,000** Matter ids: `SELECT matter_id FROM matter_search_term WHERE term LIKE :w || '%' FETCH FIRST 2001 ROWS ONLY` union the Matters of up to **200** Clients from `client_search_term` (`term LIKE :w || '%'`, then `matter(client_id)`). With `clientId` both are restricted to that Client (`AND client_id = :c`, the term index then a filter, or `matter(client_id, number)` directly when the Client has few Matters).
3. **Drive from the smallest set.** Take the word with the fewest candidates; if even it has more than 2,000 (e.g. a single common word such as "silva" with many Clients), keep its first 2,000 and set `more = true`, so the picker says "Muitos resultados: digite mais uma palavra ou escolha o cliente".
4. **Check the other words** only against those candidates: `WHERE matter_id IN (:ids) AND term LIKE :w || '%'` per remaining word (batched `IN` lists of at most 1,000, the Oracle limit), and the Client words through `client_id IN (...)`.
5. **Rank the survivors** (at most 2,000, plus the boosted ids) on a few columns read by primary key (status, opening date, number, title search key), drop inactive ones, and fetch the Client and details of the 20 returned. A capped word keeps only its first 2,000 candidates, since the set is incomplete anyway.

Every step is an index range scan or primary-key lookup with a fixed upper bound, so the cost per keystroke does not grow with the number of Matters, only with how common the typed prefix is, and that is capped. No step sorts or counts the whole table.

### The Matters list's search box

The list (`GET /api/matters?search=`, and its export) applies the same matching as a filter (walkthrough I-06, 2026-12-02), so the list keeps its sort, status counts and paging: a whole Matter Code (one probe of `code_key`); a client code and separator with or without the number; a CNPJ prefix, or a CPF for Users with `persons.view-tax-ids` only (the picker's LGPD rule; at most 50 Persons and 200 Clients, then `client_id IN`); else up to five words. A word matches the start of a word of the Matter or its Client (as in the picker), not any part of it; single letters are ignored (two characters at least). No `LIKE '%…%'` over the table (the list used one before).

Each word is measured first with capped probes: at most `RawTermCap + 1` (4,001) Matter terms, `ClientCap + 1` (201) Clients and `CandidateCap + 1` (2,001) Matters of those Clients. A **narrow** word (within all three caps) filters by `matter.id IN (matter ids of its Matter terms UNION matter ids of the Matters of the Clients its terms find)`, a set of at most 6,000 Matters. A **broad** word (a common surname, or a Client name with thousands of Matters) is never refused, as the picker's "type another word" would be (owner decision 2026-11-30):

- with at least one narrow word, the narrow set bounds the filter and a broad word is an `EXISTS` probe of its term ranges over those Matters only;
- when every word is broad, the least common one seeds a bounded set: its first 4,000 Matter terms (`ORDER BY term, matter_id`, `FETCH FIRST`) and the first 2,000 Matters, in `(client_id, id)` order, of its first 200 Clients: the Client ids are read first (≤ 200), then `WHERE client_id IN (…) ORDER BY client_id, id FETCH FIRST 2000` is one bounded range scan of the index `matter(client_id, id)`, the same on both databases (a correlated per-Client `Take` was avoided: EF Core may rewrite it as `ROW_NUMBER() OVER (PARTITION BY client_id)` over every Matter); the other words are `EXISTS` probes over that set. The page says so (`partial`: counts shown with "+", a note asks for another word or a filter, review I-06 2026-12-02). A User who wants every Matter of a Client uses its code and a slash (`63/`) or the Client filter, both exact.
- The export never uses the seed: it filters every match, counts and writes in the worker (`ListExport.Background` with `CountLater`: the request only checks that one row matches).

## Volumes and performance

**Sizing basis** (one Tenant; the largest Brazilian firms run SISJURI with hundreds of thousands of Matters, and LD12's own index note measures 772,000 Dossiers, `LD/Banco de dados/Recomendados/Oracle - Índices de ordenação das grades.sql:238-243`):

| Size | Matters | Clients | `matter_search_term` rows (~7 per Matter) | `client_search_term` rows (~6 per Client) | Extra storage (tables + indexes) |
|---|---|---|---|---|---|
| Pilot | 50,000 | 10,000 | 350,000 | 60,000 | ~40 MB |
| Large | 500,000 | 100,000 | 3.5 million | 600,000 | ~400 MB |
| Design limit | 3,000,000 | 500,000 | 21 million | 3 million | ~2.4 GB |

**Targets** (server time inside the API, warm cache, measured on both databases in the performance job below):

| Request | p95 | p99 |
|---|---|---|
| Lookup by code or tax ID | 30 ms | 80 ms |
| Lookup by words, at the design limit | 150 ms | 400 ms |
| Recent + Favourites + My Matters (empty box) | 50 ms | 120 ms |
| Client's Matters (chip, a page of 20) | 50 ms | 120 ms |

In the browser: results appear within **400 ms after the last keystroke** on a normal connection (200 ms debounce + request). A new keystroke cancels the request in flight (`AbortController`), and an answer to an older query is ignored (the picker already keeps `results.query`).

**Why these numbers hold.** A word lookup reads ≤ 2,001 index entries per word plus ≤ 200 Clients' Matter ids (B-tree range scans: a few hundred 8 KB pages at most, cached after the first use), then ≤ 50 primary-key fetches. At 21 million term rows the term index is 4 levels deep on both databases, so each range scan starts in ~4 page reads. The current `LIKE '%X%'` design instead reads every Matter, its Client and Person per keystroke: at 500,000 Matters that is ~100-200 MB of rows per request, hundreds of milliseconds cold even with parallel scans, and it degrades linearly and under concurrency (twenty Users typing make twenty full scans).

**Measured** (PostgreSQL 18 in a container on a developer laptop, Release build, `make test-performance`; the weekly job adds the design limit and Oracle): pilot (50,000 Matters) p95 code 15 ms, tax ID 12 ms, words 42 ms, Client chip 6 ms; large (500,000 Matters) p95 code 18 ms, tax ID 11 ms, words 101 ms (the worst: a three-letter prefix shared by thousands of words, 98 ms at p50), Client chip 6 ms. Once a word is capped the work no longer grows with the Tenant, which is why the large and pilot numbers for capped words are close.

**The list's search box** (above). Every request is bounded whatever the data: per word at most three capped probes (≤ 4,001 Matter term entries, ≤ 201 Client term entries, ≤ 2,001 Matters by `matter(client_id, …)`), then the list's usual status counts, total and page over a set of at most 6,000 Matters per narrow word (the intersection when there are several), or, when every word is broad, over the seed set of at most about 6,000 Matters (4,000 from the term index, and at most 2,000 read in `(client_id, id)` order through `matter(client_id, id)`: never a read or sort of all the Matters of the Clients, e.g. the ~300,000 of 200 "Silva" Clients at the design limit) with `EXISTS` probes on the primary key `(matter_id, term)` and the Client term index. The counts and the page therefore read at most a few thousand rows however many Matters the Tenant has, and the default sort (Client name, Client code, number) sorts at most that set. Commands per request: the list's own (access, counts, total, page, Professionals' names, arrangements) plus 1-3 per word, at most five words; asserted by the query budgets `GET /api/matters?search= (words)` (two words: 10 commands), `(5 words)` (16) and `(broad)` (one common word: 8, one more than first measured: the seed's Client ids are read before its Matters), measured on PostgreSQL on 2026-12-02. The trade-off: a search of common words only shows the matches among the seed set, flagged `partial`; another word or a filter narrows it, and the export always has every match. Memory per request: the page (≤ 100 rows) and, for a tax ID, ≤ 200 Client ids. The export of a broad search does all its work in the worker: the count (`CountLater`), the Professionals' names and the rows. `make test-performance` measures `list-broad` (one common surname) and `list-broad-sparse` (two common surnames, Closed tab: few matches, the case that would walk the table without the seed); provisional targets p95 0.8 s / p99 1.5 s, set from the first weekly runs on both databases.

**Load assumption:** 1,000 Users of one Tenant at 9:00, 10% typing at once, ~3 lookups per Matter picked: ~100 lookups/s at peak, ~15 s of database time per second at the p95 → well within one database. Rate limit per User: 10 lookups/s (429 beyond, the picker just waits).

**Proof, not hope:** `tests/Performance.Tests` generates a synthetic Tenant set-based in SQL (`SyntheticVolume`: invented syllable words plus a few common ones, one Client in ten named SILVA, 100 Clients holding a tenth of the Matters; never legacy data), fills the terms with the migration's backfill, and measures each kind of request above with a new scope per request, failing when a target is missed. `make test-performance SIZE=pilot|large|limit [DB=oracle]` runs it locally; `.github/workflows/performance.yml` runs it weekly (Sundays) at the design limit on PostgreSQL and Oracle (and by hand on a branch). Its report goes to the PR that changes search code. The rate limit is the `lookup` policy of the API host (`LookupRateLimit`: 10 per second, burst 30, per Tenant and User).

## Considered options

- **Keep `UPPER(col) LIKE '%x%'`** (today, and LegalDesk 12). Rejected: a full scan per keystroke; fine for the demo Tenant, not for 500,000 Matters.
- **PostgreSQL `pg_trgm` + Oracle Text.** Rejected for now: two engines with different matching (trigram similarity vs. Oracle Text tokens), Oracle Text needs `CTXSYS` and index sync jobs (on-premises DBAs would have to run them), and results would differ by database, which ADR-0026 rules out. Revisit only if the performance job shows word-prefix terms miss the targets, with a new ADR.
- **An external search engine (OpenSearch).** Rejected for the MVP: new infrastructure for SaaS and for every on-premises install, and a second copy of the data to keep in sync.
- **Mandatory Client first** (SISJURI, LegalDesk 12). Rejected as the only way: users who remember a title word or a CNPJ would still need the Client. Kept as one action (the chip).
- **Search inside words** (`balhista` finds "Trabalhista"). Rejected: no portable index serves it, and people type the start of words.
- **Only Recent and Favourites in the box** (LegalDesk 12). Rejected: it is why Users needed the separate search modal.

## Acceptance Examples

Synthetic Tenant: Client 1023 "Construtora Ávila S.A." (CNPJ 12.345.678/0001-90), Matters 1023/1 "Reclamação trabalhista João Souza", 1023/2 "Contrato de locação sede"; Client 2001 "Silva Advogados Associados"; 400 Clients whose name contains "Silva"; Professional AR records time on 1023/2 yesterday and starred 2001/5.

1. AR focuses the empty box → Recentes: 1023/2; Favoritos: 2001/5.
2. Types `1023/2` → exactly 1023/2, first.
3. Types `1023/` → chip "Cliente: 1023 – Construtora Ávila S.A." and its two Matters, 1023/2 first (recent).
4. Types `avila trab` → 1023/1 (Client word "AVILA", title word "TRABALHISTA"); accents ignored.
5. Types `12345678` → the Matters of every Client whose CNPJ root is 12345678.
6. Types `silva` → 20 Matters, Favourite 2001/5 first, with "Muitos resultados: digite mais uma palavra ou escolha o cliente".
7. Types `locacao` with the chip of Client 1023 → 1023/2.
8. 1023/1 has time entries blocked → it is listed, disabled, "Lançamentos de horas bloqueados neste caso".
9. 1023/2 closed on 31/10 with tolerance 0; entry dated 05/11 → listed disabled "Encerrado em 31/10/2026"; entry dated 30/10 → selectable.
10. A secretary recording for AR sees AR's Recentes and Favoritos, not her own.
11. Renaming the Person of Client 1023 to "Ávila Engenharia" → `engenharia` finds its Matters at once; no Matter row is rewritten.
12. At the design limit (3 million Matters), the performance job's p95 for `avila trab` is ≤ 150 ms on PostgreSQL and on Oracle.

## Implementation plan (slices)

1. `SearchTerms`, the two term tables (both migrations), maintenance on save, the reindex job and Pre-load step. *(internal)*
2. `IMatterDirectory.SearchAsync`, `/api/matters/lookup`, `/api/time-entries/matter-lookup`, Recent. *(feature)*
3. Favourites (table, API, star in the picker and on the Matter page), Pre-load of `FAT_CASO_FAVORITO`. *(feature)*
4. The picker UI (groups, chip, disabled reasons) and the Time Entries Feature Guide section "Encontrar o caso". *(feature)*
5. Volume generator and weekly performance job. *(internal)*
6. My Matters, after the people fields of `field-gap-analysis.md` §4.

**Delivered together (slices 1-5):** terms, search, Recent, Favourites (with their Pre-load, `FavoriteMattersPreload`, order 310: every migrated favourite is kept, even beyond 100; the limit applies to new stars; one whose Matter or Professional wasn't migrated is reported as the problem `favorite-matter-not-migrated`, like that Matter's own), the picker in the time entry form (quick add, the Timesheet and edit) and on every other screen that picks a Matter (Tenant Settings, Reclassification Windows, through `/api/matters/lookup`), the Feature Guide section, and the performance suite. **My Matters** (`IMatterSearch.OfProfessionalAsync`) reads the ADR-0051 people fields: one indexed read per role, 10 each. **Seams for later:** the Matter Code (ADR-0049) joins the Matter's code terms in `SearchTermsMaintenance.CodesOf`; Other Names (ADR-0035) join `TermsOf(Client, Person)`.

## Decided

By the product owner on 2026-11-30: Recent covers **60 days** (LegalDesk 12: 30) and each group shows **10** Matters; court-number (CNJ) search waits for the Dossier module, where a Lawsuit's number lives. Searching by the Responsible Partner is a filter (the Matters list, and "Meus casos" in the picker), not a typed word: the Responsible Partner is a Professional in Time & Expense (ADR-0051), whose initials Legal's search terms can't follow when they change.

## Open questions

- **Product owner:** Favourites for Users without a Professional (they record no time, but pick Matters elsewhere)? Proposed: not now.
