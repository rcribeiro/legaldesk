# Spec: Nightly billing integrity check

**Status:** Proposed 2026-12-05. Owner: billing. Related: `docs/specs/prebill-review.md` §3.8 (stored layers, nightly layer
check), `docs/specs/invoices.md` §3.3 (numbering), §3.4 (issue, Issuance, items billed), ADR-0003 (no business logic in the database),
ADR-0028 (Data Issues), ADR-0047, ADR-0055.

## 1. Purpose

The billing code keeps several stored copies of the same facts so that screens and jobs stay fast at volume: the Pre-bill's totals row,
its sections and its Payor totals; the series' highest issued number and the Invoices themselves; the Issuance and the Draft Invoices
and Invoices made from it; the Time Entries' billing status and the Invoices that billed them. Each write path keeps them in step in
one transaction, and tests prove it (the golden billing scenarios, `docs/testing/golden-billing.md`). This check is the last line: once
a night, per Tenant, it reads those copies against each other and **records** every disagreement as an **Integrity Finding**. It never
repairs anything (the layer check of prebill-review §3.8.4 repairs layers it owns; this one only reports), never blocks a User, and
never fires when the code is right.

## 2. What it checks

Each check has a code. A finding carries the code, the subject (kind and id) and a detail of ids, numbers and amounts only: no names,
no Narratives, no tax ids (ADR-0025's rule for reports applies).

| Code | Holds when | Subjects read |
|---|---|---|
| `prebill-totals-sections` | `prebill_totals` gross, discounts and net equal the sums of the Pre-bill's `prebill_matter` rows | open Pre-bills; Pre-bills with an Invoice or Draft Invoice issued or cancelled since the last run |
| `prebill-totals-payors` | the sums of `prebill_payor_total` gross, discounts and net equal `prebill_totals`, when no re-spread is pending (the Payor totals are the re-spread's to write, prebill-review §3.8.4) | same |
| `prebill-header-totals` *(planned, not built: arrives with fix/prebill-header-totals, which drops the header's dead total columns)* | the totals the Pre-bill's page shows (`GET /api/prebills/{id}`) equal `prebill_totals`, read through the same query the page uses | same |
| `invoice-number-gap` | the series' numbers above its start are consecutive, except numbers inside a reserved range of the series, numbers a Tenant Admin skipped by moving the next number up (history action `changed`, `next X → Y`: X to Y − 1), numbers at or below the series' *floor*, and a gap that ends at a legacy number (the legacy system's history). The floor is the first number − 1, raised to each Pre-load's *legacy last* (history action `preloaded`, `legacy last N, next M`; never its next number, which a Pre-load run after the platform issued sets to the platform's next and would hide its gaps; between the two lie only reserved numbers) and, on the first run, to the highest legacy Invoice number. The start is the previous run's mark (the last number it read), the floor on the first run, and the first missing number of an open gap finding, so every missing number is read again until explained | every series |
| `invoice-highest-issued` | when the series' largest number is a platform document, it equals `highest_issued` (a number taken with no document written is the fault gapless numbering prevents); when it is a legacy one, it is not above `highest_issued` (the legacy history may stop below); and the next number is above `highest_issued` | every series |
| `invoice-live-duplicate` | no two *Emitida* platform Invoices of one Pre-bill and Payor | Pre-bills with documents issued or Invoices cancelled since the last run |
| `issuance-amounts` | each Invoice's and each Draft Invoice's gross, discounts and net equal the sums of its Payor's `issuance_amount` rows (of the Issuance that holds its amounts), and net = gross − discounts | the documents of the Issuances that ended since the last run, read by the Issuance that holds their amounts (an Invoice issued from approved Drafts keeps the Drafts' Issuance, invoices.md §3.4, so the Drafts and their Invoices are read whenever the Drafts were issued) |
| `draft-invoice-mismatch` | a *Faturada* Draft Invoice points to an Invoice of the same Pre-bill and Payor, with the same amounts when the Invoice kept the Drafts' Issuance. Subject: always the Draft (the Invoice id in the detail), so a finding resolves once the Draft agrees | same |
| `entries-not-billed` | with at least one live (*Emitida*) Invoice, every Time line of the Pre-bill (billable or not: the item-status consumer marks them all) has its Time Entry *Billed* by one of the Pre-bill's Invoices, or *Written off* | Pre-bills with an Invoice issued or cancelled since the last run, whose item status is done |
| `entries-billed-by-canceled` | no Time Entry of the Pre-bill's time lines is *Billed* by one of its *Cancelada* Invoices, unless a live Invoice shares that Invoice's `issuance_id` and `payor_position`: *Reemitir* keeps both and touches no item (invoices.md §3.7.5 (i)), so entries keep pointing to the reissued Invoice; both cancels clear the entries' reference | same |
| `entries-still-marking` | a Pre-bill whose items were still being marked on the previous run (`itemStatus.done` < generation, invoices.md §3.4.1) has finished that generation | Pre-bills carried from the previous run |

A Pre-bill whose items are still being marked is not compared that night: it is **carried** in the run row (`carry`: Pre-bill id and
generation) and read again by the next run whatever its window. If the same generation is still not done then, `entries-still-marking`
records it (a marking that never finishes is a fault in itself). A finding found again keeps its first date and updates its last; a
finding whose subject is checked again and holds is **resolved** (with the date), whether it was pending or confirmed. Open findings'
subjects are re-checked every run, whatever the window.

Not covered yet, by design: numbers deleted below a series' mark (the gap check reads only above it), and the gap check of Draft
Invoice series once a Pre-load brings legacy Draft Invoices (they have no legacy key today); both are decided with the Pre-load of
legacy Invoices (invoices.md plan step 9). *Atualizar câmbio* (plan step 3b) is checked against this table when it is built; *Reemitir* and
the cancels (step 7) are, above.

**Why a new table, not Data Issues or Billing Issues.** Data Issues (ADR-0028) belong to the Pre-load: rows migrated from a legacy
system with the legacy value, resolved by the owning module after a valid save. Billing Issues are work for the billing team on an
arrangement (a missing rate, an instalment to approve) and appear in their queue. An Integrity Finding is neither: it is a platform
fault that no User caused and no User can fix from a screen; it goes to the Tenant Admin and to support. So it gets its own table,
`integrity_finding`, in Billing (the module that owns every row it reads), plus an error log line and a metric for the Operations
alert.

## 3. Storage and API

- `integrity_finding`: `id`, `check_code` (≤ 60), `subject_kind` (≤ 20: `prebill`, `invoice`, `draft-invoice`, `series`, `issuance`),
  `subject_id`, `detail` (JSON, ≤ 4 KB: ids, numbers, amounts), `first_seen_at`, `last_seen_at`, `resolved_at` (null while open),
  `occurrences`. Indexes: `(check_code, subject_id, resolved_at)` (find the open finding of a subject), `(resolved_at, last_seen_at, id)`
  (the admin page's keyset by tab).
- `integrity_check_run`: one row per run: `id`, `started_at`, `ended_at`, `window_from`, `checked` (subjects read), `found`, `resolved`,
  `dropped` (findings over the caps, counted not stored), `skipped` (Pre-bills carried), `carry` (JSON: the carried Pre-bills and their
  generation) and per series the checked mark (`marks`, JSON: series id → last number read, ≤ a few hundred series).
- New indexes (both migrations): `issuance (ended_at)` (the window's Issuances; their documents are read through the Issuance that holds
  their amounts) and `invoice (canceled_at)` (the window's cancellations).
- The window starts one hour before the previous run started (a write committing during that run is read again); the first run reads
  the last 31 days. Each series' gap check starts as §2 says.
- A detail is ≤ 4 KB by construction (at most 20 sample ids, at most 50 ranges with a total count and `truncated`); one over the limit
  would be replaced by `{"truncated": true, "length": n}`, never cut, so it always parses. The page shows an unreadable detail as such
  and never fails on it; the gap check ignores one and starts from its mark.
- Two runs at once (`make integrity-check` during the nightly run) may store the same finding twice; the next run keeps the oldest
  open one and resolves the copy.
- `GET /api/billing/integrity-findings?tab=open|pending|resolved&after=&pageSize=` (25–100, keyset on `(last_seen_at desc, id)`; *open* = confirmed on two runs in a row, *pending* = seen once), with counts per tab and the
  last run's summary on the first page. Permission `configuration.manage` (Tenant Admin), as the other Administração pages.
- Web: Administração › Integridade do faturamento (`features/billing-integrity`), the list with its tabs, each finding's check
  explained in user words, what to do (contact support, with the finding's code), the last run. No actions.
- `make integrity-check [TENANT=slug]` runs it now on the local stack (`Host.Api -- integrity-check`).

## 4. Volumes and performance

**Expected volumes per Tenant** (the largest firm: Juritis-sized; invoices.md §4 and prebill-review §4 numbers):

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| `prebill` open at once | 200 | 3,000 | 5,000 |
| `prebill_matter` (all) | 50,000 | 500,000 | 3,000,000 |
| `prebill_payor_total` (all) | 20,000 | 300,000 | 2,000,000 |
| `invoice` | 30,000 | 330,000 (legacy history to 3,000,000) | 1,600,000 platform + legacy |
| `draft_invoice` | 20,000 | 200,000 | 1,000,000 |
| `issuance_amount` | 100,000 | 1,000,000 | 8,000,000 |
| `time_entry` | 2,000,000 | 15,000,000 | 40,000,000 |
| `invoice_series` | 3 | 60 | 200 |
| Invoices issued per night (window) | 50 | 2,000 | 5,000 (a month-end bulk) |
| `integrity_finding` | 0 | 0 (expected) | ≤ 12,000 open (12 checks × 1,000) plus 180 days of resolved ones |

**Queries and indexes** (one Tenant; every query is by key or by an existing ordered index; none scans a whole table):

1. *Window.* Issuances ended *Done* since the window's start, keyset on `issuance (ended_at)` (new) in pages of 500; per page, the
   Issuances that hold their amounts by key, then their documents by `invoice (issuance_id, payor_position)` and
   `draft_invoice (issuance_id)`; cancellations by `invoice (canceled_at)` (new). Pre-bills to check: the window's `prebill_id`s ∪ open
   Pre-bills by state, keyset on id (≤ 5,000) ∪ open findings' subjects ∪ the carried Pre-bills.
2. *Totals:* per page of 500 Pre-bills, one grouped query over `prebill_matter` by `(prebill_id, state)` index prefix, one over
   `prebill_payor_total` by `(prebill_id, …)`, one read of `prebill_totals` by key: three statements per page.
3. *Series:* one statement for every series' row with its largest number and largest platform number (`MAX` over
   `invoice (series_id, number)`, the unique index: index probes), one for the reserved ranges, one for the `changed` and `preloaded`
   history rows; then, per series with numbers above its start, those numbers in order (bounded by the night's issues, ≤ 5,000). The
   gaps are walked as intervals minus the explained intervals (merged, sorted), so the cost follows the numbers read, not the size of a
   gap or of a next-number move.
4. *Duplicates:* the window's Invoices grouped by `(prebill_id, payor_position)` where *Emitida* (the unique partial index
   `UX_INVOICE_LIVE_PAYOR` makes it impossible; the check is cheap and catches an index dropped by hand).
5. *Issuance:* per page of 500 window Issuances, one grouped sum of `issuance_amount` by `(issuance_id, payor_position)` (its unique
   index prefix), over the Issuance that holds the amounts (an Invoice from approved Draft Invoices reuses its Drafts' rows).
6. *Drafts:* the window's *Faturada* Drafts joined to `invoice` by key.
7. *Entries:* per window Pre-bill, its billable Time lines by `prebill_line (prebill_id, …)` in pages of 1,000 source ids, and their
   billing state through `IPrebillItems.BillingStatesAsync` (Time & Expense, `time_entry` by primary key, ≤ 1,000 ids per call, IN
   lists of 500).
   At 5,000 invoices a night over Pre-bills of ≤ 1,000 lines on average: ≤ 5,000,000 key lookups in pages, ≈ 5,000 statements. The
   largest single Pre-bill (1,000,000 lines) is read in 1,000 pages; it is checked only the night it is issued.

**Pagination:** keyset pages of 500 Pre-bills or documents and 1,000 entries; never OFFSET.

**Memory per request:** the job holds one page (≤ 1,000 ids and their amounts, < 1 MB) and the open findings of the subjects in the page;
findings are written in batches of 100. The admin page reads ≤ 100 findings (≤ 400 KB with details).

**Time and timeouts:** a typical night < 5 s per Tenant; the largest (5,000 Invoices, a 1,000,000-line Pre-bill) ≈ 2–4 min, in the
Worker (an `IPeriodicJob`, once per Tenant day after 02:00, the counter `integrity-check:<date>` as the layer check). Each statement
is short (≤ 1 s); no transaction spans pages (read committed: a write committing meanwhile is seen whole or not at all per statement;
a Pre-bill that changes between two statements may differ for one night and is re-read the next, so a finding needs to be seen on
**two consecutive runs** before it counts as open and alerts; the first sighting is kept as `pending`). Locks: none (read only; the
finding writes touch only `integrity_finding` and `integrity_check_run`). The API page ≤ 200 ms.

**Load on others:** one connection, read-only statements by index, at night; no lock on billing rows; no effect on the screens' p95.

**Bounds** (`IntegrityCheckOptions`): at most 1,000 new findings per check code per run and 1,000 open (pending or confirmed) per
check code; past either, a finding is counted in the run's `dropped` (shown on the page), logged as an error, not stored. Open findings
are therefore ≤ 12,000, and so are the subjects re-checked each night beyond the window. Resolved findings are deleted after 180 days
(in pages of 500 by id at the start of each run), so the page's counts read a bounded table.

**How it is tested:** `BillingIntegrityCheckTests` (PostgreSQL in `make test`, Oracle in its shard): a clean Tenant with Pre-bills,
Drafts and Invoices issued through the API gives no finding; each check is then made to fail by corrupting one stored copy behind the
API (synthetic data) and must report exactly its code and subject, twice-seen before open; a corrected row resolves it; the check
writes nothing else (row counts of the billing tables unchanged). Cases: Invoices issued from Drafts whose Issuance ended two runs
before; a Pre-bill carried across runs past its window; the first number of a new series lost; a gap explained in part by a real
next-number move and then by reserved ranges; a cap reached (counted in `dropped`); a detail over the limit. `invoice-live-duplicate`
is not produced in a test: two unique indexes forbid the row it looks for. The statements are those §4 lists: a fixed few per page of 500 Pre-bills or Issuances, per window Pre-bill for its entries (one per 1,000 lines) and per series for its numbers. The volume case (a
1,000,000-line Pre-bill) is added to the weekly performance suite when that suite gains an invoice issue.

## 5. Acceptance Examples

1. **Clean.** Two Pre-bills issued (one to Drafts and then Invoices, one straight to Invoice): the run reads them and finds nothing.
2. **Totals drift.** `prebill_totals.fees_gross` of an open Pre-bill is set 0,01 above the sum of its sections: run 1 records it as
   pending; run 2 opens `prebill-totals-sections` with subject the Pre-bill and detail `{ "against": "sections", "field": "gross", "stored": …, "sum": … }`,
   logs an error and counts the metric `billing.integrity_findings`; the row is corrected; run 3 resolves it.
3. **Gap.** Invoices 1001 and 1003 in a series, 1002 never issued and not reserved: `invoice-number-gap` with
   `{ "first": 1002, "count": 1, "ranges": [[1002, 1002]] }`. A reserved range 1002–1002 instead: nothing. A new series whose first
   Invoice is 1002 (first number 1001): the same finding for 1001.
4. **Highest issued.** The series says `highest_issued` 1004 while 1003, a platform Invoice, is the largest: `invoice-highest-issued`
   (number 1004 was taken with no document). If 1003 were a legacy Invoice, nothing.
5. **Entries.** An Invoice issued and its items marked; one entry set back to Unbilled behind the API: `entries-not-billed` naming the
   Pre-bill and the entry id.
6. **Draft.** A *Faturada* Draft whose net differs from its Invoice's: `draft-invoice-mismatch`.

## 6. Delivery plan

1. This Spec, the tables and both migrations, the job, the tests, the API, the admin page with its Feature Guide and Guided Tour, and
   `make integrity-check` *(internal)*.
