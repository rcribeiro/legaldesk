# Spec: Exports (lists exported as files, small in the request, large in the worker)

**Status:** Accepted 2026-11-30 (ADR-0048); implemented (delivery steps 1-6; see §9 for what to confirm); the product owner decided the 10,000-row inline limit, the 1,000,000-row maximum, file retention of 7 days (Tenant Setting 1 to 30), record retention of 5 years, and that Tenant Admins see every Export's record but never download other Users' files. Wording follows `GLOSSARY.md` and `docs/terminology.md`. The list export rules it keeps (CSV format, CSV-injection guard, CPF masking) are in `docs/ux/list-parity.md`, "Export". Notifications are `Platform/Notifications` from ADR-0047 §10 (PR #75); the worker's unit runner is ADR-0047 §4.

**This Spec covers** exporting any list (Clients, Matters, Professionals, Time entries, Data Issues, and every later list) to a file, small or large; following, cancelling and downloading Exports; their audit and retention. **It does not cover** reports (Telerik Reporting), LEDES files (ADR-0038), or bulk extracts through the API or MCP.

**In plain words:** "Exportar" works as today for a list of up to 10,000 rows: the file downloads at once. For a larger list, the app says how many rows it has, the User confirms, and the file is prepared in the background while they keep working; a progress bar shows how far it is, and a notification says when it's ready. The file downloads straight to disk, so even a million rows don't weigh on the browser. Every Export is recorded: who exported which list with which filters, when, and how many rows.

## 1. Terms

| Term | pt-BR | en | es | Notes |
|---|---|---|---|---|
| Export (glossary) | Exportação | Export | Exportación | The record and its file. |
| My Exports (page) | Minhas exportações | My exports | Mis exportaciones | User menu and the toast link. |
| States | Na fila / Gerando / Pronta / Falhou / Cancelada / Expirada | Queued / Running / Ready / Failed / Canceled / Expired | En cola / Generando / Lista / Falló / Cancelada / Vencida | |
| Download | Baixar | Download | Descargar | |

## 2. Analysis of today's export (PR #52, measured from the code on 2026-11-29)

**How it works.** Each list has `GET /api/<list>/export` (`ClientEndpoints`, `MatterEndpoints`, `ProfessionalEndpoints`, `TimeEntryEndpoints`, `DataIssueEndpoints`). The service runs `COUNT(*)` over the filtered set; above `ListCsv.MaxRows` (50,000) it answers 422 `export-too-large` without reading rows (Data Issues has no limit). Otherwise `Results.Stream` writes the BOM, header and rows through `ListCsv.WriteAsync` (16 KB buffer, flush every 500 rows). Clients and Matters stream one ordered EF query (`AsAsyncEnumerable`, an open reader); Time Entries reads `Skip/Take` pages of 1,000 and Data Issues of 500, each page enriched by a second query; Professionals sorts its (small) list in memory. In the browser, `ExportButton` → `api.download` (`web/src/api/http.ts`) does `fetch` with the Bearer token, then `response.blob()`, an object URL and a click on a hidden link, and revokes the URL straight after the click.

**Row sizes** (CSV, estimated from the export columns with typical lengths: names 40 characters, titles 60, narratives 150): Client 140 bytes, Matter 185, Time Entry 380, Data Issue 300.

| | 50,000 Matters | 500,000 Matters | 50,000 Time Entries | 500,000 Time Entries (if the limit were lifted) |
|---|---|---|---|---|
| File | 9 MB | 93 MB | 19 MB | 190 MB |
| Database | 1 count + 1 sort of 50,000 rows joined to Client and Person: about 0.2 to 0.5 s | refused after the count (about 0.3 s); lifted: one 93 MB sort, spills to disk, 3 to 6 s | 1 count + 50 pages, each re-sorting up to 50,000 rows: about 1.3 million rows visited, 2 to 5 s | 500 pages, each re-sorting up to 500,000 rows: about 125 million rows visited, 4 to 8 min of database time |
| API memory | constant, under 1 MB (streamed) | same | about 1 MB per page of 1,000 | same |
| Request duration | download-bound: 1 s at 100 Mbit/s, 40 s at 2 Mbit/s | 8 s to 6 min | 2 s to 80 s | 20 s to 13 min |
| Database connection held | for the whole download (the reader feeds the response) | same | the pages run as the response drains | same |
| Proxy timeouts | idle timeouts (AWS ALB 60 s, nginx `proxy_read_timeout` 60 s) are not hit while bytes flow | a total-response timeout or a buffering antivirus gateway (on-premises) can cut it | same as left | same; one slow page late in the export can approach the idle timeout |
| Browser memory | about 9 MB held by the tab until the save; spinner, no progress | about 93 MB; Chromium pages large blobs to disk, mobile Safari can kill the tab | about 19 MB | about 190 MB |

**Findings.**

1. **Safe today within its limit for Clients, Matters and Professionals.** At 50,000 rows the database work is under a second and the server streams in constant memory.
2. **The browser buffers the whole file** (`fetch` + `blob`) with no progress; a navigation away loses it. Revoking the object URL right after `click()` can cancel the download in some browsers.
3. **The database connection lives as long as the download.** On slow links, a few simultaneous exports take connections the screens need.
4. **`OFFSET` paging is quadratic** (Time Entries, Data Issues) and its pages are separate snapshots, so a row saved during the export can be skipped or repeated. Data Issues has no limit: 300,000 issues after a Pre-load would be 600 queries each sorting up to 300,000 rows.
5. **User sorts are not index-backed.** Ordering uses `COLLATE "C"` (byte order, same as Oracle), which the default-collation indexes don't serve: every export sorts its filtered set. One sort is fine; one per page is not.
6. **No audit** of who exported what.
7. **The 50,000 limit will be too low** for the volumes in §3.

## 3. Volumes and performance

**Expected volumes per Tenant** (assumptions to confirm with each Pilot's Readiness Scan, which measures volume; PLAN, Week −8):

| Table | Typical firm now | Large or mass-litigation firm now | Large firm in 5 years |
|---|---|---|---|
| Clients (`client`) | 5,000 | 50,000 | 100,000 |
| Matters (`matter`) | 20,000 | 500,000 | 1,500,000 |
| Time Entries (`time_entry`, 200 / 1,000 Professionals × 8 a day × 220 days) | 350,000 a year | 1.8 million a year | 9 million |
| Data Issues after a Pre-load | 10,000 | 300,000 | (resolved) |
| Exports (`export`) | 2,000 a year | 20,000 a year | 100,000 |

**Queries and indexes.**
- Count: `SELECT COUNT(*)` with the list's filters, the same as the list page runs (no new cost).
- Rows: the list's filtered query in its order with the id last, in one read-only transaction (ADR-0048 §5): keyset pages of 2,000 when the leading sort key is indexed, otherwise one ordered query fetched 2,000 at a time. Never `OFFSET`.
- Each list's **default order** must be served by an index on its leading key, so keyset pages read only their 2,000 rows. Today: Clients sort by name then code (`person(name_search)` exists; its collation must be `"C"` on PostgreSQL to serve the byte order); Matters, Time Entries and Data Issues: their default orders are checked with the query plan in delivery step 3 and get an index, in both migrations, where none serves them. Sorts the User picks on other columns use the single ordered query (one sort, about 1 s per 500,000 rows).
- `export`: `(requested_by, requested_at desc)` for My Exports; `(state, queued_at)` for the runner; `(expires_at)` where Ready, for the cleanup job. `export_download`: `(export_id)`.

**Paging.** API lists: as today (page and page size; `OFFSET` is acceptable for screens because Users read the first pages). Exports: §5 of the ADR.

**Memory.**
- API, inline Export (≤ 10,000 rows): constant, under 2 MB (one 8 MB multipart part only above 8 MB, which 10,000 rows never reach: the file is written in a single put).
- Worker, per running Export: one page of 2,000 rows (about 1 MB) + one 8 MB upload part in flight + its buffer: **about 20 MB**, whatever the size. 8 Exports per worker: 160 MB.
- Browser: none for the file (a normal navigation to a signed link; the download manager writes to disk). The polling response is under 1 KB.

**Time** (PostgreSQL on the SaaS `db.r6g.large` class; to be confirmed by the performance suite):

| Export | Rows | File | Database | Total |
|---|---|---|---|---|
| Clients, inline | 10,000 | 1.4 MB | 0.1 s | under 1 s |
| Matters, background | 500,000 | 93 MB | 5 s | about 30 s |
| Time Entries, background | 1,000,000 | 380 MB | 20 s | about 3 min (upload-bound) |

**Timeouts.** The inline path ends within the request (under 2 s for 10,000 rows) and returns JSON, so no proxy timeout applies; the download is a direct GET to S3. The worker's Export stops at 30 minutes (`export-timeout`). On Oracle the read-only transaction needs `UNDO_RETENTION` ≥ the timeout (default 900 s: Operations sets 1,800 s for installations that export more than 1 million rows), or the read can fail with ORA-01555; the job then fails with `export-snapshot-too-old` and can be re-run.

**Load on others.** At most 2 running Exports per Tenant and 8 per worker, each one database connection, on the read replica where there is one. The screens' p95 < 300 ms (PLAN) is measured while the performance suite runs 8 Exports.

**How it is tested.**
- Unit: keyset predicate building with nulls and descending keys, on both databases (`make test`, `make test-oracle`); masking parity: the same source exported inline and in the worker gives byte-identical files.
- A **performance suite** (nightly on PostgreSQL, weekly on Oracle, as ADR-0047 §8) generates 500,000 Matters and 1,000,000 Time Entries deterministically (synthetic) and asserts: worker memory under 64 MB per Export, total times within 1.5× the table above, database time grows linearly (500,000 rows take less than 12× 50,000), and no `OFFSET` in the captured SQL.
- e2e: an inline Export downloads with the expected name; a background Export (inline limit lowered to 5 rows in the e2e environment) shows progress, notifies and downloads.

## 4. Behaviour

### 4.1 Starting an Export

"Exportar" on any list:

1. `POST /api/exports` `{ list, query, format, filters? }` (`query` is the list's own query string: filters, search, status tab, sort). The API checks the list's Permission, parses the query with the list's rules (400 with the usual problems if invalid), and counts.
2. **0 rows:** 422 `export-empty`; the button says "Nada para exportar com estes filtros."
3. **Up to 10,000 rows:** the file is written within the request; 201 with the Export (Ready). The browser navigates to `/api/exports/{id}/download` and the file saves. Message: "Arquivo exportado."
4. **More than 10,000 rows:** the browser first shows a dialog: "Esta lista tem 480.000 linhas. A exportação será gerada em segundo plano e avisaremos quando estiver pronta." [Exportar] [Cancelar]. The count comes from the list page already shown, so no extra call. On confirm, `POST` with `background: true`; 202 with the Export (Queued). A toast with a progress bar and "Ver em Minhas exportações" stays while it runs.
5. **More than 1,000,000 rows:** 422 `export-too-large`: "A lista tem mais de 1.000.000 linhas, o máximo que uma planilha abre. Use os filtros para reduzi-la."
6. **A fourth Export Queued or Running for the User:** 429 `too-many-exports`: "Você já tem 3 exportações em andamento. Aguarde uma terminar ou cancele-a."

The rows are those that match when the worker starts (a snapshot), not when the User clicked; the file name says the date and time it was read (`casos-2026-11-29-1432.csv`).

### 4.2 My Exports (`Minhas exportações`, user menu)

List per `docs/ux/reference-patterns.md`: status tabs with counts (Em andamento, Prontas, Todas), columns List, Filters (as chips: the labels the list's filter bar showed when the User exported, sent as `filters` with the request and kept in `export.filter_labels`, at most 20 labels of 200 characters, 2,000 in all, in the requester's language like the file; descriptive only, `list_query` stays what the file was made from; Exports without labels show their query read as chips, field keys and operators in words), Rows, Requested at, State with a progress bar while Running, Expires at. Row "Ações": **Baixar** (Ready), **Cancelar** (Queued or Running; confirm "Cancelar a exportação? O arquivo não será gerado."), **Excluir arquivo** (Ready; the record stays), **Exportar de novo** (any state; same list and filters, new snapshot). Empty state: "Você ainda não exportou nenhuma lista." A disabled **Baixar** says why ("O arquivo expirou em 06/12. Exporte de novo.").

**Administração › Exportações** (Permission `exports.view-all`): the same list for every User, with a User column and filters by User, list, date and "CPF completo". No **Baixar**: the record only. It can itself be exported (it is a list).

### 4.3 Progress

`GET /api/exports/{id}` returns state, rows expected (counted at start), rows written, percentage, started at, and an estimate (rows remaining ÷ rows per second over the last 10 s, after 5 s). The toast and the page poll every 3 s while visible, stopping in a final state.

### 4.4 Cancel

`POST /api/exports/{id}/cancel` by the requester (or a Tenant Admin with `exports.view-all`, recorded as who). Queued: Canceled at once. Running: the worker sees it after the current page, aborts the upload, marks Canceled. A Ready Export can't be canceled; its file can be deleted.

### 4.5 Download

`GET /api/exports/{id}/download`: 404 for someone else's Export; 409 `export-not-ready` / `export-expired`; 403 `permission-lost` if the User no longer holds the list's Permission or, for a file with full CPFs, `clients.export-tax-ids`. Otherwise records an `export_download` row and answers 303 to a 5-minute signed link (`Content-Disposition: attachment; filename=...`). A second download within the retention is allowed and recorded.

### 4.6 Notifications

Event kind `export.finished` (in-app on, e-mail off by default; `Preferências › Notificações`):

| Outcome | pt-BR |
|---|---|
| Ready | "Sua exportação de Casos está pronta: 480.000 linhas." Link to the Export in My Exports. |
| Failed | "Não foi possível gerar sua exportação de Casos. Tente de novo." |
| Canceled by someone else | "Sua exportação de Casos foi cancelada por um administrador." |

Never the file, a signed link or record data in the notification.

### 4.7 Permissions and masking

Exactly the list's: the same `IListExportSource` produces the rows for the screen's inline Export and the worker. Clients: CPF masked (`***.456.789-**`) unless the Active Profile has `clients.export-tax-ids`; the Export stores `full_tax_ids` and the audit shows it. The main e-mail, phone and Social Profile are columns only with `clients.export-contacts` (docs/specs/person-contacts-and-names.md); the Export stores `contacts`, the audit shows it, and the worker and the download check it again as for full CPFs. Professionals: never the CPF. Time Entries: own time only without `time-entries.view-all`. The worker re-checks the Profile when it starts (`permission-lost`).

### 4.8 Retention and cleanup

Files: 7 days after Ready (Tenant Setting `exports.fileRetentionDays`, 1 to 30), then deleted by the hourly cleanup job; the Export becomes Expired. Records: 5 years, then deleted (DPO to confirm). Failed or Canceled: the upload is aborted; S3 lifecycle aborts incomplete multipart uploads after 1 day as a safety net.

### 4.9 Language of the file

The file speaks the language of the User who asked for it (walkthrough I-20, 2026-12-02): their `locale` preference (`/api/me/preferences/locale`, which the web keeps in step with the language chosen on screen), pt-BR when they chose none. It is recorded on the Export when it is asked for (`export.language`, `pt-BR`/`en`/`es`), so a file written later in the worker speaks the language the User had then; Exports from before the column are written in pt-BR. It applies to:

- **Headers:** "Código", "Nome", "Situação de faturamento" (en "Code", "Name", "Billing status"; es "Código", "Nombre", "Estado de facturación").
- **Yes/no:** "Sim"/"Não", "Yes"/"No", "Sí"/"No".
- **Enum values:** the labels the screens show ("Em andamento", "Pendente", "Aguardando revisão", "Pronta para faturar", "Hora – limite geral"…); a list of them (a Work Group's modules) comma-separated.

What never changes with the language, so a program can read any file the same way: **the columns and their order** (a list's column order is part of its contract; a new column is added at the end), dates `yyyy-MM-dd`, instants `yyyy-MM-dd HH:mm`, numbers with a dot, codes, IDs and free text as stored. The words live in one table (`ListCsvLanguage`, Tenancy.Contracts); a header or value it lacks is written as its key (`worked_on`, `Active`), which is also what `ListCsvLanguage.Machine` writes for tests and tools. A program that needs keys should read by column position, or use the API.

Cost: one preference read per request to export and a dictionary lookup per header, boolean or enum cell, no query per row; the column keys still decide visibility and masking (an amount column is left out by its key), only the written words change. `ListCsvTests` checks every export column and every exported enum value has its words in the three languages.

## 5. Data

`export` (Platform/Exports, every Tenant schema, both migrations): `id`, `list_key`, `query` (text, the list's query string), `format` (`csv`, `xlsx`), `mode` (`inline`, `background`), `requested_by` (login), `profile_id`, `full_tax_ids` (bool), `language` (varchar(5), null: the file's language, §4.9), `state` (CHECK: queued, running, ready, failed, canceled, expired), `rows_expected`, `rows_written`, `bytes`, `file_key`, `file_name`, `error_code`, `requested_at`, `started_at`, `finished_at`, `expires_at`, `canceled_by`, lease columns (ADR-0047 §4), `version` (`IVersioned`). `export_download`: `id`, `export_id`, `downloaded_by`, `downloaded_at`.

## 6. Acceptance Examples

1. **Small export.** Bruno exports 312 Clients: the file downloads at once as `clientes-2026-11-29-1432.csv`; My Exports lists it Ready; Administração › Exportações shows Bruno, Clients, 312 rows, CPF masked.
2. **Large export.** Ana exports 480,000 Matters: she confirms the dialog, the toast shows 0% then progress; she opens Clients meanwhile; in about 30 s the bell shows "Sua exportação de Casos está pronta: 480.000 linhas"; Baixar saves a 90 MB file without the tab's memory growing.
3. **Snapshot.** During that export, Carla closes a Matter: the file has the Matter once, with the state it had when the export started.
4. **Cancel.** Ana cancels a running Time Entries export at 40%: it ends Canceled within a page, no file is left, the bell says nothing (she canceled it herself).
5. **Masking.** A User without `clients.export-tax-ids` exports 20,000 Clients in the background: CPFs are masked, CNPJs are not, identical to an inline export of the same rows.
6. **Permission lost.** Ana's Faturista Profile is removed after her export is Ready: Baixar answers "Você não tem mais permissão para baixar este arquivo."
7. **Expiry.** Seven days after Ready the file is gone, the Export shows Expired, and "Exportar de novo" starts a new one with the same filters.
8. **Too large.** 1,200,000 Time Entries: refused with the spreadsheet-limit message; nothing is queued.
9. **Concurrency.** Three Users of one Tenant start large exports: two run, the third waits Queued and starts when one ends; another Tenant's export starts at once.
10. **Worker restart.** The worker restarts at 60% of an export: the lease expires, the export starts again from the first row into a new file and ends Ready; the User sees progress go back to 0%.

## 7. Open items

- **DPO:** review of the 5-year record retention (decided by the product owner on 2026-11-30) and whether the filters text (`export.list_query` and `export.filter_labels`, which can contain a searched name or CPF) may be kept that long, or should be cut to the filter names after the file expires.
- **Operations (infrastructure code):** the bucket's lifecycle rule aborting incomplete multipart uploads after 1 day (§4.8) is to be added with the bucket's OpenTofu; the worker already aborts the uploads it stops.
- **Operations:** read-replica connection for the worker; `UNDO_RETENTION` for Oracle installations exporting more than 1 million rows.

## 8. Delivery plan (PR-sized, in order)

1. **Fix the quadratic exports** (`fix`): Time Entries and Data Issues read in one ordered query (or keyset) instead of `OFFSET`; revoke the object URL after the download starts. Small, independent of the rest.
2. **Exports module and inline path** (`feature`): `export`, `export_download`, `IListExportSource` for the five lists, `POST /api/exports` inline only, download by signed link, `IFileStore` additions; web `ExportButton` without `fetch` + `blob`; Feature Guide for the export section.
3. **Background Exports** (`feature`): worker runner (after ADR-0047's runner lands, or the minimal part of it), keyset reader, multipart upload, limits, progress, cancel, My Exports page and its guide.
4. **Notifications and audit page** (`feature`): `export.finished` through `Platform/Notifications`; Administração › Exportações; `exports.view-all`.
5. **Retention** (`feature`): Tenant Setting, cleanup job, lifecycle rule.
6. **Performance suite** (`internal`): volumes of §3, budgets asserted nightly and weekly.
7. **XLSX** (`feature`): streaming writer (OSS licence checked), localised headers.

## 9. Implementation notes (delivery steps 2-6; decisions to confirm)

- **Download call.** A browser navigation can't carry the Bearer token, so the API's download step is `POST /api/exports/{id}/download`, which checks the User again, records the `export_download` row and answers `{ url }`; the browser then opens that URL as a normal navigation (an anchor click), so its download manager writes the file to disk. The URL is the store's 5-minute presigned GET (`Content-Disposition: attachment`) where it signs (AWS S3; `Storage:PresignDownloads`), otherwise the API's `GET /api/exports/{id}/file?token=<tenant>.<secret>`, whose token is one-use and lasts 5 minutes (its SHA-256 is stored on the Export). ADR-0048 §4 described a `GET … 303`; the behaviour (re-check, audit, short link, no file in the page) is the same. Locally and in CI the API streams (SeaweedFS's address isn't the browser's).
- **Reading the rows.** Every source reads **one forward-only ordered query** inside the read-only snapshot (`ListSnapshot`: PostgreSQL `REPEATABLE READ` + `SET TRANSACTION READ ONLY`; Oracle `SERIALIZABLE`, the same transaction-level read consistency), described a page of 2,000 at a time (`ListPages`), with a 30-minute statement timeout. Keyset pages were not needed: the lookups a page needs go through other modules' contexts, so the reader can stay open; the database sorts once (or reads the default order's index), never with `OFFSET`. The performance suite asserts it.
- **Queue.** Exports are jobs of kind `export` in the shared `worker_job` table (`docs/specs/notifications-and-jobs.md`), which holds the lease columns once for every job type; `export.job_id` links to it. Per Tenant 2 running, per worker 8, per User 3 queued or running (`Exports:*`).
- **Lists exported.** Clients, Matters, Time entries, Professionals, Data Issues, the Migration Report's rows left behind (`migration-problems`, which replaces `GET /api/migration/runs/{id}/problems.csv`) and Administração › Exportações itself (`exports`, `exports.view-all`). The per-list `GET /api/<list>/export` endpoints and the web's `fetch` + Blob download are removed.
- **Administração › Exportações filters:** User, list, "CPF completo", rows and the status tabs; a filter by date is not offered yet (the request moment is sortable, not filterable, as in the other lists).
- **Filters as shown (`filter_labels`) is in the CSV but neither filterable nor sortable** (not in the list's `ListFields`, CLAUDE.md list rule): it is long free text (up to 20 labels, 2,000 characters) in the requester's language, so a filter over it would compare words in three languages and a sort would mean nothing; it is display only, and the list column and the CSV carry it so a reader sees what each file was made from. The query the file was made from (`list_query`) is what the Export is filtered by, through the list and "Exportar de novo".
- **Failures never leave a Running Export or a file.** An inline Export cut off by an error or the User closing the page is Failed (`failed` / `interrupted`) and its written part deleted; the hourly clean-up also fails inline Exports still running after 15 minutes and deletes any part left by a Failed or Canceled Export, each Export on its own and with conditional updates, so several workers may run it.
- **Cancel** of an Export that already ended answers 409 `export-not-running`; a cancel that arrives after the last page leaves it Ready, without `canceled_by`.
- **Downloads recorded:** `export_download.via` is `Api` when the API served the file (recorded then) or `SignedLink` when a presigned link was issued (recorded at issue; the link lasts 5 minutes).
- **Per-User limit:** checked again after the Export is saved, counting every other active Export of the User: of two simultaneous requests both may be refused, never both pass.
- **Never stuck, never unannounced:** once saved, a background Export's job is queued even if the User leaves (its id written without the version, so the worker's save never conflicts); one still without a job after 5 minutes gets one. Each Export is announced once (`notified_at` claimed first); a notification that failed is retried every minute by `ExportsNotifier`. A run's end reads the Export afresh, so an administrator's cancel is recorded as theirs and the requester told.
- **Exports lists page by keyset**, newest first (`after` cursor: the last row's moment and how many rows of that moment were shown), so the 5-year audit never re-reads earlier pages; they filter but don't re-sort.
- **Limits for the web:** `GET /api/exports/limits` (the button asks before a background Export from the server's inline limit).
- **Permissions in the worker.** The Export stores the Active Profile; the worker resolves the User's access with that Profile and their latest sign-in, `tenant-admin` bootstrap included (`IAccess.AsProfileAsync`), and fails with `permission-lost` when the Tenant doesn't know the User or the Profile no longer grants the list. `POST /api/exports` records the sign-in before it queues (`ISignIns`, as `/api/me/access` does), so an API client that never opened the web app is known, and a User whose previous sign-in lacked the `tenant-admin` role is checked as of the request. A masked request stays masked even if the Profile has since gained `clients.export-tax-ids`.
- **Read replica:** not used yet (Operations item, §7); the worker reads the primary with the limits above.
- **Performance suite:** `ExportPerformanceTests` (1,000,000 Time Entries, `LEGALDESK_PERF=1`), nightly on PostgreSQL and weekly on Oracle (`.github/workflows/performance.yml`). The screens' p95 under 8 running Exports is not measured yet.
