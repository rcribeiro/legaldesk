# Pre-bill Batches: run in the worker, one independent unit per Billing Arrangement, saved filters and schedules

> **Note (2026-12-01, ADR-0055, proposed):** milestone 2 runs emission on a minimal batch core (arrangement, Client or all; units on the worker queue; polling) and milestone 4 adds Batch Filters, schedules, SSE, notifications, check only and skip review: `docs/specs/prebill-emission.md` §3.10.

**Status:** Proposed 2026-11-29, from the product owner's request of the same day (below); amended the same day and on 2026-11-30 with the product owner's answers (performance target, Notifications with MailKit, own worker queue, overlap skipped with a link, `draftRequired` goes to draft, no foreign-Client filter) on replacing Pre-bills, skipping review, correcting fixed amounts and the Faturista's Permissions (§13a-13c, §14), after an exhaustive re-check of SISJURI's filters (research §2). Builds on ADR-0045 §11 (Billing Issues) and refines its last bullet (technical failures). Legacy research: `docs/legacy/prebill-batch-research.md` ("research"); behaviour, Acceptance Examples and plan: `docs/specs/prebill-batches.md`.

After the timesheet period closes, a billing operator (faturista) opens SISJURI v11's Pre-bill emission, applies many filters and starts a batch, then waits until all Pre-bills are generated or until an error interrupts the whole batch. The product owner asked that:

1. a Billing Issue never interrupts a batch; the operator is notified when Issues occur;
2. batches are fast: some firms generate thousands of Pre-bills at once;
3. a batch can be scheduled with a saved filter;
4. firms split billing among operators by filters such as billing attorney (Sócio responsável) or national (R$) vs international clients (the Billing Currency filter covers the latter, *product owner 2026-11-30*);
5. while it runs, progress is easy to follow: a progress bar with an estimated time to finish.

What the research found:

- SISJURI runs the batch **inside the operator's desktop session**, one Pre-bill at a time, and **stops on a modal dialog** at the first error until someone answers (research §3). Progress is per Client only, with no total or estimate. Its resume point is keyed by the text of the selection SQL, so any filter change loses it.
- Each SISJURI Pre-bill commits on its own (no explicit transaction), so the generated ones survive an error; the working tables are per user, and nothing stops two operators from selecting the same Casos.
- LegalDesk 12 BackOffice already emits **one Pre-bill per Regra**, idempotently (`idIntencao`), optionally queued on a Hangfire worker, and keeps a problem list with successor batches for retries (research §4.2). It still stops at the first technical failure, has no saved filters, schedules, progress or notifications, and its queued mode is off by default.

## Decision

1. **Every Pre-bill generation is a Pre-bill Batch** (glossary; pt-BR *Lote de pré-faturas*, es *Lote de prefacturas*), including a batch of one arrangement and the re-processing of Billing Issues. The batch stores the **parameters** it was started with (filter snapshot, Item Kinds and periods, options) and who started it, under which Profile. ADR-0045's "run" of a Billing Issue is the batch.

2. **It runs in the worker** (`Host.Worker`), never in the request or the browser. Starting a batch returns at once (202 with its id). Closing the browser, signing out or losing the connection changes nothing.

3. **One unit per Billing Arrangement, each independent.**
   - When the batch starts, the worker **expands** its filter into the arrangements that match at that moment and have something to bill, one **batch unit** per arrangement, written in chunks of 500 per transaction. The list is then fixed: arrangements created later are not added.
   - Each unit generates its arrangement's Pre-bill (or check result) **in one database transaction**: the Pre-bill, its lines, the items' link to it and the unit's outcome commit together or not at all. There is **no batch-wide transaction and no global lock**.
   - A unit ends in exactly one outcome: **Generated** (with the Pre-bill), **Nothing to bill**, **Billing Issues** (ADR-0045 §11: the arrangement's Pre-bill is not generated, its Issues are raised or reopened with the batch as their run), **Failed** (technical, after retries), **Skipped: in another batch**, or **Canceled**.
   - **No outcome of one unit affects another.** A Billing Issue is an outcome, never an exception that escapes the unit.

4. **Idempotent and resumable.**
   - Units are claimed with a **lease** (owner, expiry renewed every 15 s; expired after 60 s). A worker that dies leaves leases that expire, and another worker (or the same one after restart) claims those units again.
   - A unit is idempotent because its outcome and its Pre-bill commit in one transaction and the Pre-bill carries the unit's id under a unique index: a unit that committed is never generated twice, one that did not left nothing behind.
   - Claiming is a portable conditional update (`state = queued` → `running` with the lease, counting affected rows), the same SQL on PostgreSQL and Oracle (ADR-0026).

5. **Technical failures retry the unit, not the batch** (refines ADR-0045 §11, "the run reports them and can be retried"). A timeout, deadlock, lost connection or a concurrency conflict with a User's save rolls the unit back and retries it up to 3 times with backoff (5 s, 30 s, 2 min). After that the unit is **Failed** with the error code, and the batch goes on. Three Failed units in a row, or more than 20% Failed after 50 units, **pause** the batch automatically and notify its owner and Operations: something systemic is wrong, and a pause loses nothing.

6. **An arrangement is in at most one running batch.** Expansion claims each arrangement in `prebill_arrangement_claim` (primary key: arrangement), released when its unit ends. An arrangement already claimed by another running batch gets the outcome **Skipped: in another batch** with a link to it, so two operators with overlapping filters never generate twice nor wait on each other. A single "Generate Pre-bill" on an arrangement that is in a running batch is refused (409 `arrangement-in-batch`) with the same link.

7. **Concurrency with people editing.**
   - A unit reads the arrangement, its coverage and its items **when the unit runs**, not at expansion: a fix made after the batch started but before that unit ran is used, which is what an operator fixing a cause expects.
   - The items' link to the Pre-bill is written with each item's version (`IVersioned`), through the owning module's contract (Time & Expense for Time Entries and expenses), on the unit's connection and transaction. An item edited after the unit read it makes the unit's commit fail and retry (§5); an edit after the commit is refused because the item is on a Pre-bill (ADR-0042 §5, `entry-locked`). One of the two always wins, never both.
   - Arrangement changes follow ADR-0045: the Pre-bill keeps the snapshot it was generated with.
   - **Valuations are fresh** (ADR-0041 §6): during expansion the worker drains the pending revaluation messages of the batch's scope; each unit then drains any message for its own Matters that arrived since, before computing. A unit never uses a stale value.

8. **Fast by design, with a measured target.**
   - Units run **in parallel**, up to the Tenant Setting `billing.prebillBatchParallelism` (ADR-0044; 1 to 16, default 4), shared by all of the Tenant's running batches. Operations sets a ceiling per installation and a worker-wide cap; the worker serves Tenants and batches **round-robin**, so one firm's big batch never starves another.
   - Units are ordered **largest first** by their **weight** (the number of billable items counted at expansion), so the batch does not end waiting on one huge arrangement.
   - Each unit loads rate data, Professional Periods and Exchange Rates **once per batch** (a per-batch read cache invalidated by the revaluation messages of §7), reads items with set-based queries, and writes lines in batches. No per-item round trips.
   - **Target (to be confirmed on the staging environment):** 5,000 arrangements with 250,000 Time Entries and 25,000 expenses in **15 minutes or less** at parallelism 4; expansion of 10,000 arrangements in 30 s; the first Pre-bill within 30 s of the start; PLAN's 1,000-line Pre-bill in less than 5 s per unit; at most 20 statements and 64 MB of worker memory per unit (items streamed in pages, never loaded whole) and a size-capped per-batch cache. The browser only ever receives progress payloads of about 1 KB (SSE or polling) and paged lists; exports are built by the worker. Budgets per measure: Spec §15. A **performance suite** generates that volume of synthetic data deterministically and asserts the budgets nightly on PostgreSQL and weekly on Oracle; a regression fails the job.

9. **Progress that anyone allowed can follow.**
   - Counts by outcome (done, generated, nothing to bill, Billing Issues, failed, skipped, remaining), the **percentage by weight**, the current throughput and an **estimated time to finish**: remaining weight divided by the weight processed per second over the last 2 minutes (exponentially smoothed), shown as "calculando…" until 10 units or 30 s have passed.
   - Live updates by **Server-Sent Events** (`GET /api/prebill-batches/{id}/events`, an update at most every 2 s), with polling of `GET /api/prebill-batches/{id}` every 5 s as the fallback when a proxy buffers the stream (on-premises installs).
   - Progress is computed from the unit rows (indexed by batch and state), not from counters updated by every unit, so units never contend on one row.
   - A Home Dashboard **Widget** "Lotes de pré-faturas" (ADR-0040; Dataset `prebill-batches`, freshness Live) shows the User's running and recent batches with their progress bars.

10. **Notifications** (a new small platform capability, `Platform/Notifications`; the batch is its first user):
    - **In-app** (a bell in the header with unread count, kept 90 days) and **e-mail** (SMTP sender; Mailpit locally, Amazon SES in the SaaS, the customer's SMTP on-premises), each User choosing per event kind in their preferences.
    - Batch events: **finished** (summary by outcome, link to the batch); **Billing Issues found** (once at the first Issue of a batch, then at most one digest every 15 minutes while it runs, each linking to the batch's Billing Issues list filtered by the batch); **paused** automatically or **schedule skipped** (§11).
    - Recipients: the batch's owner and any User who chose to **follow** that batch. E-mail defaults: finished and paused on, Issues digest off (in-app only).

11. **Saved Batch Filters and Batch Schedules.**
    - A **Batch Filter** (glossary) is a named, saved filter with Item Kinds and relative periods, owned by an operator. The owner may **share** it with the Tenant (others see and copy it; only the owner or a User with `prebill-batches.manage-all` changes it). Every change is audited.
    - It holds every legacy filter (Spec §3): billing attorney (with "except" and active/inactive), Client (and "except"), corporate group, Matter (selects the arrangements that cover it), arrangement, billing office, billing cycle, Fee Type and billing method, Billing Currency, multiple Payors, expense types, and an **advanced Condition** in the translatable CEL subset over arrangement and Client fields, Custom Fields included (ADR-0023, as in ADR-0040's Custom Widgets). Firms split work among operators by giving each one a filter; a **coverage check** shows arrangements matched by more than one shared filter, or by none.
    - A **Batch Schedule** (glossary) runs a Batch Filter with options **once** at a date and time, or **monthly** on a calendar day or **N business days after the monthly Cut-off closes** (ADR-0042: the moment the last enabled period kind closes the month, Tenant calendar and time zone). Periods are relative ("the month that closed"), never fixed dates.
    - A scheduled batch runs **as the schedule's owner with the Profile stored on the schedule**. If at run time the owner no longer holds that Profile, or it no longer grants generation, the batch does not start; the schedule is suspended and the owner and Tenant Admins are notified. A run missed while the worker was down starts on recovery if less than 24 hours late, otherwise it is recorded as missed and notified.

12. **Pause, resume, cancel, re-run.**
    - **Pause** stops claiming new units; running units finish. **Resume** continues. **Cancel** stops claiming and marks the queued units Canceled; running units finish, so there is never half a Pre-bill. Pre-bills already generated stay; the batch page links to them, filtered, for the operator to cancel any by the Pre-bill's own action.
    - **Re-run failed** creates a **successor batch** with the same parameters, limited to the arrangements whose units ended with Billing Issues or Failed (the operator may untick some). Billing Issues' "Reprocessar" (ADR-0045 §11) does the same for the chosen Issues. The successor links to its parent.

13. **Check only** (SISJURI *Somente conferência*, LegalDesk 12's pre-check): a batch option that runs every unit to the end without saving Pre-bills or raising Billing Issues; each unit records the totals it would generate and the Issues it would raise. Operators run it before the real batch; it also replaces SISJURI's "categorias não cadastradas" prompt.

13a. **A batch never replaces an existing Pre-bill** (*decided by the product owner 2026-11-29*). It never cancels, replaces or changes a Pre-bill in any status, nor a Draft Invoice; items already on an open Pre-bill are not selected, and the arrangement's other pending items get a new Pre-bill. SISJURI's "Apagar / Substituir pré-faturas (minutas)", on by default, cancelled even reviewed Pre-bills and lost the review (research §2.1 rows 23-24); to redo a Pre-bill, someone cancels it and runs the batch again (Spec §3.4).

13b. **A batch may skip review** (*decided 2026-11-29*). Option *initial status*: *Em revisão* (default), *Encaminhada para minuta* or *Encaminhada para faturar* (SISJURI's "Situação da Pré-Fatura", LegalDesk 12 `P`/`EM`/`EF`). The last two need `prebill-batches.skip-review` (§14). An arrangement that requires a Draft Invoice (*minuta*, glossary) is forwarded for draft even when invoice was asked (Spec §3.3, §3.5).

13c. **Fixed amounts are corrected automatically** (*decided 2026-11-29*). There is no "Corrigir valor base" option: every fixed amount a unit bills is corrected from its base date by the arrangement's index or conversion table at each correction periodicity that falls in the period billed, with its trace on the line; a missing index value is a Billing Issue `missing-correction-index`. SISJURI corrected only when the operator ticked the box (research §2.1 row 26). Formula and parity: the fixed-fee Spec (Spec §3.6).

14. **Permissions** (ADR-0036; new family `prebill-batches.*`, **all five granted by migration to the built-in Faturista**; the Administrator has them all; every one is configurable per Profile):
    - `prebill-batches.run`: start, pause, resume and cancel **own** batches, re-run, save and share own Batch Filters. It is the "Pre-bill generation Permission" of ADR-0045 §11 (Billing Issues: re-process).
    - `prebill-batches.schedule`: create and change own Batch Schedules.
    - `prebill-batches.view-all`: see every batch of the Tenant (otherwise one's own and those one follows).
    - `prebill-batches.manage-all`: pause, resume, cancel or re-run anyone's batch; change, suspend or delete anyone's shared filter or schedule.
    - `prebill-batches.skip-review`: start or schedule a batch whose Pre-bills start forwarded for draft invoice or invoice (§13b).
    **Why the Faturista gets `manage-all`** (*product owner, 2026-11-29*, reversing the first draft, which kept it for Administrators): faturistas are the ones who generate the batches, split the work by filter and cover for each other. When one is away, another must be able to pause a colleague's batch that is failing, re-run its failures once the cause is fixed, or move a shared schedule, without waiting for an Administrator. Each such act is audited (§15) and notifies the batch's or filter's owner. A firm that wants operators limited to their own batches removes `manage-all` from its Faturista Profile or creates a narrower Profile; the platform imposes neither choice.
    Generating a Pre-bill is a firm-wide billing act: a batch sees every arrangement its filter matches, whatever the operator's own Matter visibility.

15. **Audit.** Each batch keeps its parameters, owner and Profile, every state change (started, paused, resumed, canceled; who and when) and each unit's outcome, attempts and error code. Batch Filters and Schedules keep a history row per change (who, when, before, after). Batches are never deleted; units of batches older than 24 months may be compacted to their counts by a retention job.

16. **Migration.** Batches are not migrated. SISJURI's `RCR.PRE_FATURA_ERRO` and LegalDesk 12 BackOffice's `FAT_PREFAT_LOTE_*` and `FAT_EMIS_*` are run logs: they are archived when the Billing Pre-load takes over those tables (ADR-0030), not mapped. Open LegalDesk 12 emission problems reappear as Billing Issues at the first batch that meets the same cause.

## Considered options

- **Keep SISJURI's model: a long request or desktop session.** Rejected: the browser would have to stay open for an hour, a lost connection ends the run, and a request timeout cuts any batch of real size.
- **One transaction for the whole batch.** Rejected: one Billing Issue or deadlock would roll back thousands of good Pre-bills, and long transactions lock what operators are editing.
- **A Matter or a Client as the unit.** Rejected: ADR-0045 §11 makes the arrangement the unit (a Pre-bill without one of its Matters is wrong); a Client unit would let one arrangement's Issue block the Client's others.
- **Hangfire or Quartz.NET as the job runtime.** Hangfire's Oracle storage is a third-party, non-OSS package, and both add a second scheduler beside the worker's dispatcher (ADR-0041). The units table is already the queue; leases on it need a few portable statements. Rejected (*confirmed by the product owner 2026-11-30*: the platform's own worker queue); revisit only if more job types need features the runner lacks.
- **A message broker (SQS, RabbitMQ) per unit.** Rejected: one more service for on-premises installs (ADR-0004, ADR-0007) and a second source of truth for a unit's state.
- **Lock the Tenant's billing while a batch runs.** Rejected: operators split work and run batches at the same time; the per-arrangement claim (§6) prevents the only real conflict.
- **Queue overlapping arrangements behind the other batch** instead of skipping them. Rejected: the second batch would wait on work the first one is already doing and then usually find nothing to bill; "Skipped: in another batch" with a link says what happened.
- **ETA from units per second.** Rejected: arrangements differ by orders of magnitude in size; weighting by items keeps the estimate honest.
- **Keep SISJURI's "Apagar / Substituir" options.** Rejected by the product owner: they cancel reviewed Pre-bills and lose the reviewer's work.
- **"Corrigir valor base" as a batch option.** Rejected by the product owner: forgetting it bills a stale amount; the terms already say when to correct.
- **Keep `manage-all` for Administrators only.** Rejected by the product owner: operators cover for each other, and a Profile can still remove it.
- **Notify every Billing Issue as it happens.** Rejected: a batch of thousands could send hundreds of messages; one first alert plus a digest is enough to act on.

## Consequences

- **Glossary:** new terms **Pre-bill Batch**, **Batch Filter**, **Batch Schedule** and **Draft Invoice** (*minuta*, §13b); Billing Issue's "run" is the batch. `docs/terminology.md` gets the terms and the two forwarded statuses.
- **ADR-0045 §11 / billing-arrangements Spec §13:** the "run" field is the batch; technical failures retry the unit and "Re-run failed" re-runs only those units; "Pre-bill generation Permission" is `prebill-batches.run`.
- **New platform pieces:** a lease-based unit runner in the worker (Tenant loop, round-robin, per-Tenant cap; reused by later job types) and `Platform/Notifications` (bell, preferences, e-mail sender abstraction). MailKit (MIT) is the SMTP library (*confirmed 2026-11-30*). A Tenant Admin screen to see and manage every job of the queue (batches, exports, other jobs: status, retry, cancel) is planned for later (Spec §17 step 14).
- **New tables** (Billing, both migrations): `prebill_batch`, `prebill_batch_unit`, `prebill_arrangement_claim`, `prebill_batch_filter` (+ `_history`), `prebill_batch_schedule` (+ `_history`); a unique index on the Pre-bill's `batch_unit_id`.
- **Billing Issue code** `missing-correction-index` (§13c) joins billing-arrangements Spec §13.
- **Tenant Setting** `billing.prebillBatchParallelism`. **Operations:** installation ceiling and worker cap; an alert when a batch pauses itself or a lease expires repeatedly.
- **Cross-module contract:** Time & Expense exposes a versioned "link items to a Pre-bill" operation usable inside the caller's transaction; the Pre-bill emission Spec (billing-arrangements plan step 9) builds on it.
- The batch runner can ship before Pre-bill amounts exist, driven by a test generator, so its guarantees (independence, resume, overlap, progress) are proven before billing methods land.
