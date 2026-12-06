# Spec: Notifications and the worker's job runner (shared by Exports and Pre-bill Batches)

**Status:** Implementation notes for ADR-0047 §4, §5, §10 and ADR-0048 §5-7 (both Accepted). This Spec only adds what those ADRs leave to the implementation: where the queue lives, its states and limits, and the numbers. Behaviour Users see is in the Feature Guide `web/src/features/notifications/guide/`.

**It covers** `src/Platform/Jobs` (the durable queue `worker_job` and the lease-based runner in `Host.Worker`) and `src/Platform/Notifications` (the bell, Preferências › Notificações, e-mail through MailKit). **It does not cover** the job queue screen for Tenant Admins (prebill-batches Spec §17 step 14, later).

## 1. Job runner

- **One queue table per Tenant schema**, `worker_job`: kind, subject (the record that holds the work's own state, e.g. the Export), requester, state (`Queued`, `Running`, `Succeeded`, `Failed`, `Canceled`; CHECK constraint), attempts, next attempt, lease owner and expiry, cancel requested, error code. The lease columns ADR-0047 §4 and the exports Spec §5 place on each job type's table live here once, for every kind; the Export (or a batch unit) links to its job. A later queue screen lists one table.
- **Per-Tenant cap is soft, with a bounded overshoot:** a worker counts the kind's running jobs, then claims; workers that count at the same instant may each start one, so a Tenant runs at most the cap plus (number of workers − 1) of a kind for one lease period. The cap protects the database from one firm's Exports, which that bound still does; a strict cap would need a lock row per Tenant and kind on every claim.
- **Kinds** register an `IJobHandler` (`Jobs.Contracts`): `RunAsync` does the work; `EndedAsync` records a final failure, timeout or cancel on the subject. Limits per kind: running per Tenant (soft cap across workers), timeout, attempts.
- **Claim:** a conditional `UPDATE` (queued and due, or running with an expired lease → running with a new lease token), counting affected rows: the same statement on PostgreSQL and Oracle. Lease times are the database server's (`now()` / `SYSTIMESTAMP`), so workers' clocks don't matter. Lease 60 s, renewed every 15 s; cancel requests are read every 3 s.
- **One run at a time:** each claim writes a new lease token; renewing and every final write test it, so a run whose lease expired can never change the job another run took, even in the same process. A failed renewal is tried again at each check; when 54 s pass without one (two checks before the lease runs out), or the token is someone else's, the run is stopped and writes nothing. A claim that fails half-way is undone (no attempt consumed) and its slot freed.
- **Delivery is at least once:** a run that did its work but died before recording it runs again; handlers are idempotent (an Export writes a new file; an e-mail checks it wasn't sent).
- **Outcome:** success; a technical exception retried after 5 s, 30 s, 2 min, then Failed; `JobFailedException(code)` fails at once; a timeout fails with `timeout`; a cancel ends Canceled; a worker that stops puts its job back in the queue without counting the attempt; a worker that dies lets the lease expire and another claims it (counted; after the last attempt it fails with `too-many-attempts`).
- **Fairness:** each pass visits the Tenants round-robin, starting one job per Tenant per round, until the worker's slots (8, `Jobs:WorkerConcurrency`) are full. Light kinds (`JobLimits.Light`: notification e-mails) also have 2 reserved slots (`Jobs:ReservedConcurrency`), so e-mails go out while long Exports fill the others.
- **Periodic jobs** (`IPeriodicJob`): clean-up work run for each Tenant at an interval, idempotent (several workers may run it), in a loop of their own so a slow clean-up never delays starting jobs.
- **Worker heartbeat (2026-12-05):** each worker instance stamps its own row of `platform.worker_heartbeat` (`worker_id`: host and process; `seen_at`: the database's clock) from its job-claim loop, after a pass of `StartDueAsync`, at most every 15 s: one upsert (PostgreSQL `ON CONFLICT`, Oracle `MERGE`) whatever the number of Tenants, so the stamp proves the queue is visited (a stuck claim loop stops stamping even if the periodic loop runs). About once an hour a worker deletes the rows of workers gone for a day. `IWorkerHeartbeat` (`Tenancy.Contracts`) reads, in one statement, the database's clock and `max(seen_at)`: a worker *responds* when the newest stamp is at most 2 min old. Screens that show a queued job read it to say truthfully that no worker is visiting the queue (the issue screens, invoices.md §3.4.5), instead of waiting; on 2026-12-05 the local worker sat on a failed rebuild and issues stayed queued for an hour while the screen said *Emitindo*. Diagnostics only: no job depends on it.

## 2. Notifications

- `INotifications.NotifyAsync(recipient, kind, values, link)`. A kind (`NotificationKind`) is registered by the module that raises it, with its e-mail default and its e-mail text in pt-BR, en and es; the web holds the in-app text (`features/notifications/kinds.ts`).
- Each User chooses per kind **in the bell** (default on) and **by e-mail** (the kind's default), stored in `notification_preference`; no row means the defaults.
- `notification`: recipient, kind, values (JSON), link (a page of the app), in-app or not, created, read, e-mailed. Kept **90 days** (daily clean-up job).
- **Outbox:** the notification is saved, then claimed (a conditional update of `email_queued_at` from null, so two workers never both queue it) and its e-mail job queued; a queue that fails gives the claim back; when queueing fails, the outbox (every minute) queues the notifications older than a minute that have none. Links are app paths only (one leading `/`), checked when the notification is created.
- **E-mail** is a job of kind `notification-email` (5 attempts, light): the address and name of the User's last sign-in (Identity), the language of their `locale` preference (the web saves it when the language changes; pt-BR otherwise), the app link (`Email:AppUrl`). SMTP settings `Email:*`; TLS required (implicit on port 465, STARTTLS otherwise, never opportunistic; off only for Mailpit locally). An e-mail never carries files, download links or record data (ADR-0048 §7).

## 3. Volumes and performance

**Expected volumes per Tenant** (assumptions; ADR-0048 §3 and ADR-0047 §8 give the job counts):

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| `worker_job` | 3,000 a year (Exports, e-mails) | 60,000 a year (+ batch units when they use it) | 1,000,000 rows (kept; a retention job is planned with the queue screen) |
| `notification` | 5,000 a year | 100,000 a year | 25,000 rows at any time per 100 Users (90-day retention) |
| `notification_preference` | Users × kinds (hundreds) | thousands | thousands |
| `platform.worker_heartbeat` (shared, not per Tenant) | 1 row per worker instance (1–2) | a handful (replicas; restarts kept a day) | tens (4 upserts a minute per worker, whatever the number of Tenants) |

**Queries and indexes.**
- Claim candidates: `state, next_attempt_at` (`IX_worker_job_state_next_attempt_at`), at most 20 rows; per-Tenant running count: `kind, state`; per-User active count: `requested_by, kind, state`; subject lookup: `subject_id`.
- Heartbeat: upsert by primary key `worker_id` every 15 s per worker; read as `now()` and `max(seen_at)` over the few rows in one statement, only when a screen following a queued or running issue asks (`GET /api/invoice-jobs/{id}?worker=true`, one request per poll; the Pre-bill's issue view while its issue is pending).
- Bell: `recipient, created_at` (newest 50; unread count on the same index). Clean-up: `created_at`.

**Pagination.** The bell shows the newest 50 only. The queue is read 20 candidates at a time.

**Memory.** Runner: one row per claim; the job's own work keeps its own budget (Exports: about 20 MB). Bell response under 20 KB; the unread count under 100 bytes, polled every 60 s while the page is visible.

**Time and timeouts.** A pass costs one candidate query per Tenant with work (two when a job starts), every 2 s per worker; 100 Tenants ≈ 50 small indexed queries a second per worker. E-mail jobs time out after 2 min. The web's polling is a normal request under 50 ms.

**Load on others.** One connection per running job plus one per pass; leases renewed every 15 s by a single-row update.

**How it is tested.** `JobRunnerTests` (claim, retry, permanent failure, timeout, cancel queued and running, per-Tenant cap with another Tenant not held up, expired lease reclaimed) and `NotificationApiTests` (bell isolation, read, preferences, e-mail through the worker in the User's language), on PostgreSQL and Oracle in CI; e2e `notifications.spec.ts`.
