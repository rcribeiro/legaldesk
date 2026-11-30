# Exports: every list export is an audited Export; large ones run in the worker; the browser downloads by a short-lived signed link

**Status:** Accepted 2026-11-30. The product owner decided the thresholds (10,000 rows in the request, 1,000,000 at most), the retention (files 7 days, Tenant Setting 1 to 30; records 5 years, DPO note kept) and that Tenant Admins see every Export's record but cannot download other Users' files. Raised by the product owner's question of 2026-11-29 (below). Supersedes the row limit and the download path of the list export (`docs/ux/list-parity.md`, "Export"; PR #52); keeps its CSV format, masking and CSV-injection rules. Reuses the worker's unit runner and `Platform/Notifications` proposed by ADR-0047 (PR #75). Behaviour, numbers, Acceptance Examples and plan: `docs/specs/exports.md`.

The product owner asked: what happens if someone exports tens of thousands of Clients or hundreds of thousands of Matters? Does it degrade the system or the User's browser? The analysis (Spec §2) found that today's export is safe up to its 50,000-row limit for Clients and Matters, but:

- **The browser holds the whole file.** `ExportButton` calls `api.download`, which `fetch`es the file with the Bearer token and calls `response.blob()`: the file is downloaded into the tab's memory before the save starts, with a spinner and no progress. About 9 MB for 50,000 Matters, 190 MB for 500,000 Time Entries. A navigation away loses it.
- **A slow download holds a database connection.** The rows stream from an open database reader straight into the response, so the reader (and its connection and snapshot) stays open for as long as the User's network takes: 50,000 Matters on a 2 Mbit/s office link keep a connection for about 40 s. Ten such Users take ten connections from the pool the screens need.
- **Two exports page with OFFSET.** Time Entries and Data Issues read 1,000 and 500 rows at a time with `Skip/Take`: every page re-sorts the filtered set, so the cost grows with the square of the rows. Data Issues has no row limit: 300,000 Data Issues after a Pre-load would be 600 queries each sorting up to 300,000 rows. The pages are separate queries, so rows saved during the export can be skipped or repeated.
- **Firms will need more than 50,000 rows.** Mass-litigation firms keep hundreds of thousands of Matters; five years of Time Entries for 200 Professionals is about 1.8 million rows (Spec §3). The limit forces them to export in slices and join the files by hand.
- **No record of who exported what.** A bulk file of Clients with CPFs is the largest personal-data disclosure a User can make; LGPD (Lei 13.709/2018, art. 37) asks the controller to keep records of processing, and nothing records exports today.

## Decision

1. **Every list export is an Export** (glossary; pt-BR *Exportação*, es *Exportación*): a record in the Tenant's schema (`export`) with the list, the filters and sort as the User had them, the format, the Active Profile, whether CPFs were unmasked, the state, the row count, the file and its expiry. Small and large exports alike create one; it is the audit record (§9).

2. **One export definition per list, shared by the screen and the worker.** Each module registers an `IListExportSource` (`Exports.Contracts`) per list: its key (`clients`, `matters`, `time-entries`, `professionals`, `data-issues`), the Permission to see the list, how it parses the list's query string, and a method that, for an actor, returns the count and the rows in the list's order with the export columns. It is today's `ExportAsync` of each list service, moved behind the interface, so **the filters, visibility (own time only without `time-entries.view-all`; Work Groups, ADR-0043) and CPF masking (`clients.export-tax-ids`, ADR-0036 §8) are the same code for the screen, a small export and a background one.**

3. **Small exports run in the request; large ones run in the worker.**
   - `POST /api/exports` with the list key, query string and format counts the rows first.
   - **Up to 10,000 rows** (the Tenant-independent setting `Exports:InlineRowLimit`): the API writes the file to the file store within the request (about 2 MB and under 2 s for Matters) and answers 201 with the Export, already **Ready**.
   - **Above it:** the API answers 202 with the Export **Queued**; the worker writes it (§5) and notifies the User (§7). The browser can be closed.
   - Above the **safety limit of 1,000,000 rows** the API refuses with 422 `export-too-large`. No spreadsheet opens more (Excel and LibreOffice stop at 1,048,576 rows), and a larger extract belongs to the API, MCP or a report. LegalDesk 12 refused above 15,000 rows (`mixin.grid.js:1600-1617`).

4. **The browser never holds the file.** Every download goes through `GET /api/exports/{id}/download`, authenticated as usual, which checks the User again (§8) and answers **303 to a signed link valid for 5 minutes** (an S3 presigned GET with `Content-Disposition: attachment`; SeaweedFS locally). The browser follows it as a normal navigation, so its download manager writes the file to disk with its own progress and resume. Where the store cannot sign (a customer's storage without presigning), the API streams the file from `IFileStore` itself with a 64 KB buffer, behind a one-use token in the link, so no Bearer header is needed. `api.download` (`fetch` + `blob`) is removed.

5. **How the worker writes a large Export.**
   - Exports are units of the worker's lease-based runner (ADR-0047 §4; Tenant loop, round-robin): a worker that dies leaves an expired lease, and the Export starts again from the first row into a new file (an export is cheap to redo; no partial file is ever offered).
   - It reads in **one read-only transaction**, so the file is a consistent snapshot even while Users keep saving: PostgreSQL `REPEATABLE READ READ ONLY`; Oracle `SET TRANSACTION READ ONLY` (transaction-level read consistency).
   - Inside it, rows come in **pages of 2,000 by keyset** on the list's order plus the id (`WHERE (keys, id) > (last keys, last id)`, expanded into portable `OR` predicates with explicit null branches, ADR-0026) when the leading sort key has an index, which every list's default order must have. For a sort the User picked on a column with no index, it uses **one forward-only ordered query** fetched 2,000 rows at a time: one sort in the database instead of one per page. **Never `OFFSET`.** Lookups a page needs (names from another module's contract) run between pages on the same transaction.
   - Rows are written as they are read to a **multipart upload** (`IFileStore.OpenWriteAsync`, a new method; 8 MB parts) under `tenants/{slug}/exports/{export id}/{file name}`, so memory per Export stays at about 20 MB whatever the size. `IFileStore` and keys follow ADR-0012.
   - Formats: **CSV** now, written by today's `ListCsv` (BOM, semicolons, CSV-injection guard). **XLSX** later through a streaming OSS writer (MIT or similar, approved when added), with localised headers; it uses the same sources.

6. **Limits so exports never slow the screens.**
   - At most **2 Exports running per Tenant** and **8 per worker** (Operations settings); more wait Queued, served round-robin across Tenants. Each User may have **3 Exports Queued or Running**; a fourth is refused with 429 `too-many-exports`.
   - The worker reads from the **read replica** where the installation has one (the SaaS has, PLAN "Environments"), so the primary that serves saves is not touched; otherwise from the primary with the same limits.
   - A running Export stops with **Failed** (`export-timeout`) after 30 minutes. With the volumes of Spec §3, the largest expected Export (1,000,000 Time Entries) takes about 3 minutes.

7. **Progress, cancel and notification.**
   - The Export stores the count taken when it starts and the rows written, updated after each page. The Exports page and the confirmation toast poll `GET /api/exports/{id}` every 3 s while visible and show a progress bar with the percentage and rows.
   - The User may **cancel** a Queued or Running Export: the worker stops after the current page, aborts the multipart upload and marks it **Canceled**.
   - When it ends (Ready, Failed, Canceled by someone else), the User gets an in-app notification through `Platform/Notifications` (ADR-0047 §10), event kind `export.finished`, e-mail off by default. **The notification and the e-mail link to the Export in the app, never to the file**, and say only the list name and the row count.

8. **The file is the requester's alone.**
   - The worker runs as the requester with the Active Profile stored on the Export. When it starts, it checks that the User is still active and that the Profile still grants the list's Permission (and `clients.export-tax-ids` if the request asked for full CPFs); otherwise the Export is **Failed** (`permission-lost`), as ADR-0047 §11 does for schedules.
   - Only the requester may download, and only while they still hold the list's Permission and, for a file with unmasked CPFs, `clients.export-tax-ids`. Tenant Admins see the record of every Export (§9) but cannot download other Users' files.

9. **Audit (LGPD).** The Export row is the record: who, Active Profile, when requested, started and finished, list, filters and sort, format, rows written, whether CPFs were unmasked, outcome. Each download adds a row to `export_download` (who, when). Users with the new Permission **`exports.view-all`** (granted to the Administrator; ADR-0036 families) see every Export of the Tenant at **Administração › Exportações** and may export that list. Export records are kept for **5 years** (decided by the product owner on 2026-11-30), then deleted by the cleanup job; the DPO reviews the period and the filters text it keeps (Spec, open item).

10. **Retention of files.** A file is kept **7 days** after it is Ready (Tenant Setting `exports.fileRetentionDays`, 1 to 30; ADR-0044), then the hourly cleanup job deletes it and marks the Export **Expired** (the record stays). Failed and Canceled Exports leave no file: the worker aborts the upload, and an S3 lifecycle rule aborts incomplete multipart uploads after 1 day. The User may delete their own file earlier.

11. **The analysis is mandatory before building.** Every Spec gets a "Volumes and performance" section (`docs/specs/README.md`) with expected volumes, queries and indexes, paging, memory, timeouts and tests, and this one is the first example. A new list must declare an index for its default order before its export is accepted.

## Considered options

- **Keep the synchronous export and raise the limit.** Rejected: the browser would hold 100 MB to 400 MB, a database connection would stay open as long as the slowest download, and proxies with a total response timeout (some on-premises proxies, antivirus gateways that buffer downloads) would cut the file.
- **Stream the synchronous export to the browser with the File System Access API or a service worker.** Removes the browser's memory problem in Chromium only (not Firefox or Safari), and keeps the request and the database connection open for the whole download.
- **Every export in the worker, even 20 rows.** Rejected: a User exporting one page of Clients would wait for a queue and a notification. Small exports in the request keep today's speed; they still go through the file store, the signed link and the audit.
- **Generate the file in the browser from paged API calls.** Rejected: the file is in memory again, and masking would rely on the client.
- **`OFFSET` pages, as Time Entries and Data Issues do today.** Rejected: each page sorts the whole filtered set again (500 pages × 500,000 rows for 500,000 Time Entries) and separate snapshots skip or repeat rows.
- **Keyset only, for every sort.** Rejected: with no index for the sort, each page scans and sorts the whole set again, the same quadratic cost as `OFFSET`. Indexing every sortable column costs every save. One ordered query covers those sorts with one sort.
- **E-mail the file or a link that downloads without signing in.** Rejected: a forwarded e-mail would disclose personal data; the link in the notification opens the app, which checks the User.
- **Hangfire or a broker.** Rejected for the reasons in ADR-0047 (Oracle storage not OSS, a second scheduler or service for on-premises installs).

## Consequences

- **Glossary:** new term **Export**; `docs/terminology.md` gets its row.
- **New module** `src/Platform/Exports` (+ `Exports.Contracts`): tables `export` and `export_download` in every Tenant schema (both migrations, ADR-0026; enum CHECK constraints), endpoints `POST /api/exports`, `GET /api/exports` (own, or all with `exports.view-all`), `GET /api/exports/{id}`, `POST /api/exports/{id}/cancel`, `DELETE /api/exports/{id}/file`, `GET /api/exports/{id}/download`. The per-list `GET /api/<list>/export` endpoints are removed once the web uses `POST /api/exports`.
- **`IFileStore`** gains `OpenWriteAsync` (multipart), `DeleteAsync` and `GetDownloadLinkAsync(key, fileName, lifetime)` (null when the store cannot sign).
- **Lists:** `IListExportSource` per list; Time Entries and Data Issues stop paging with `OFFSET`; each list's default order gets an index if it lacks one.
- **Web:** `ExportButton` posts the Export, confirms it with the row count, navigates to the download for a Ready one or shows the toast with progress and a link to **Minhas exportações**; `api.download` is removed.
- **Permission** `exports.view-all` (Administrator). **Tenant Setting** `exports.fileRetentionDays`. **Operations settings:** inline row limit, safety limit, per-Tenant and per-worker concurrency, timeout.
- **Infrastructure:** S3 lifecycle rule for incomplete multipart uploads; the worker's connection string to the read replica.
- **Feature Guide:** a guide for Minhas exportações and the export section of every list guide, in pt-BR, en and es.

## Amendment (implementation, 2026-11-30; for the product owner to confirm)

Decided while building it (`docs/specs/exports.md` §9), within this ADR's goals:

- **§4, download call.** A browser navigation can't carry the Bearer token, so the API's step is `POST /api/exports/{id}/download`, which checks the User again and answers the 5-minute link; the browser opens it as a navigation, as §4 intends. The download is recorded when the API serves the file (its one-use link); a presigned link is recorded when issued, since the store can't tell the API it was used.
- **§5, reading.** One forward-only ordered query inside the read-only snapshot, described a page at a time, instead of keyset pages: it sorts once and never uses `OFFSET`. **Accepted:** the names a page needs from other modules (a Client's name for a Matter, a Professional's for a Time Entry) are read through those modules' contracts, on their own connections, outside the snapshot. The rows, their filters, visibility and masking come from the snapshot; only a name changed during the export can be newer than its row.
- **§5, queue.** The lease columns live once on the shared `worker_job` table (`docs/specs/notifications-and-jobs.md`); the Export links to its job. Delivery is at least once: a run that died is written again from the first row.
- **§8, Permission check.** The worker resolves the requester's access with the stored Profile and their latest sign-in (the `tenant-admin` bootstrap included); a User the Tenant doesn't know fails with `permission-lost`. A User disabled in Keycloak but not in the Tenant isn't detected until the Identity module tracks it.

