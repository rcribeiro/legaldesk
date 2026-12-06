using System.Diagnostics.Metrics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Modules.Billing.Application.Integrity;

/// <summary>Bounds of the integrity check (docs/specs/billing-integrity-check.md §4 "Bounds"); tests lower them.</summary>
public sealed class IntegrityCheckOptions
{
    /// <summary>New findings stored per check and run; the rest are counted in the run's <c>dropped</c>.</summary>
    public int NewPerCheck { get; set; } = 1_000;

    /// <summary>Open findings (pending or confirmed) per check; past it new ones are counted, not stored.</summary>
    public int OpenPerCheck { get; set; } = 1_000;

    /// <summary>Resolved findings are deleted after this long.</summary>
    public TimeSpan ResolvedKept { get; set; } = TimeSpan.FromDays(180);
}

/// <summary>
/// The nightly billing integrity check (docs/specs/billing-integrity-check.md): once a Tenant day, after 02:00 in Brasília, it reads the
/// stored copies of each billing fact against each other and records every disagreement as an <see cref="IntegrityFinding"/>. Read-only
/// over billing data: it writes only its findings and its run. Every read is by key or by an ordered index, in pages (§4); the sums of
/// one Pre-bill are read in one statement, and so are the series' numbers, so each comes from one snapshot. It never repairs and never
/// blocks a User: a finding confirmed on a second run logs an error and counts the metric <c>billing.integrity_findings</c> (the
/// Operations alert).
/// </summary>
internal sealed partial class BillingIntegrityCheck(
    BillingDbContext db, IPrebillItems items, BillingClock clock, IntegrityCheckOptions options, ILogger<BillingIntegrityCheck> logger) : IPeriodicJob
{
    public const int Page = 500;
    public const int EntryPage = 1_000;

    /// <summary>The first run, with no previous one, reads this far back.</summary>
    public static readonly TimeSpan FirstWindow = TimeSpan.FromDays(31);

    /// <summary>The window starts this long before the previous run started, so a write committing during that run is read again.</summary>
    public static readonly TimeSpan Overlap = TimeSpan.FromHours(1);

    private const int Sample = 20;
    private const int Ranges = 50;
    private static readonly Meter Meter = new("LegalDesk.Billing");
    private static readonly Counter<long> Confirmed = Meter.CreateCounter<long>("billing.integrity_findings", description: "Integrity Findings confirmed by the nightly check");
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Name => "billing-integrity-check";

    public TimeSpan Interval => TimeSpan.FromMinutes(30);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (TimeZoneInfo.ConvertTime(clock.Now, Zone).Hour < 2)
        {
            return; // after the day's last issues and the layer check's first pass
        }

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            if (await db.NextAsync($"integrity-check:{clock.Today:yyyy-MM-dd}", cancellationToken) != 1)
            {
                return; // already run today (rolled back on dispose)
            }

            await transaction.CommitAsync(cancellationToken);
        }

        await RunNowAsync(cancellationToken);
    }

    /// <summary>The check itself, whatever the day or hour (tests and <c>make integrity-check</c> call it).</summary>
    public async Task<IntegrityCheckRun> RunNowAsync(CancellationToken ct)
    {
        var now = clock.Now;
        await PurgeResolvedAsync(now - options.ResolvedKept, ct);
        var last = await db.IntegrityCheckRuns.AsNoTracking().Where(r => r.EndedAt != null).OrderByDescending(r => r.StartedAt).FirstOrDefaultAsync(ct);
        var run = IntegrityCheckRun.Start(last is null ? now - FirstWindow : last.StartedAt - Overlap, last?.ReadMarks() ?? new Dictionary<Guid, long>(), now);
        var state = new RunState(await OpenFindingsAsync(now, ct), last?.ReadCarry() ?? []);

        // The window: documents issued (their Issuance ended) and Invoices cancelled since the last run, the Pre-bills the last run left
        // while their entries were being marked, and the subjects of open findings.
        var touched = new HashSet<Guid>(state.Open.Values.Where(f => f.SubjectKind == "prebill").Select(f => f.SubjectId));
        touched.UnionWith(state.Carried.Keys);
        var issuances = new HashSet<Guid>();
        await foreach (var page in WindowIssuancesAsync(run.WindowFrom, ct))
        {
            issuances.UnionWith(page);
        }

        var reopen = state.Open.Values.Where(f => f.SubjectKind is "invoice" or "draft-invoice").Select(f => f.SubjectId).ToList();
        foreach (var chunk in reopen.Chunk(Page))
        {
            issuances.UnionWith(await db.Invoices.AsNoTracking().Where(i => chunk.Contains(i.Id)).Select(i => i.IssuanceId).ToListAsync(ct));
            issuances.UnionWith(await db.DraftInvoices.AsNoTracking().Where(d => chunk.Contains(d.Id)).Select(d => d.IssuanceId).ToListAsync(ct));
        }

        foreach (var chunk in issuances.Chunk(Page))
        {
            touched.UnionWith(await CheckDocumentsAsync(chunk, state, ct));
        }

        touched.UnionWith(await CanceledSinceAsync(run.WindowFrom, ct));

        // Totals of every open Pre-bill and of every Pre-bill the window touched.
        var totals = new HashSet<Guid>(touched);
        Guid? after = null;
        while (true)
        {
            var open = await db.Prebills.AsNoTracking().Where(p => PrebillStates.Open.Contains(p.State) && (after == null || p.Id.CompareTo(after.Value) > 0))
                .OrderBy(p => p.Id).Select(p => p.Id).Take(Page).ToListAsync(ct);
            if (open.Count == 0)
            {
                break;
            }

            totals.UnionWith(open);
            after = open[^1];
        }

        foreach (var chunk in totals.Chunk(Page))
        {
            await CheckTotalsAsync(chunk, state, ct);
        }

        foreach (var chunk in touched.Chunk(Page))
        {
            await CheckDuplicatesAsync(chunk, state, ct);
        }

        foreach (var prebill in touched)
        {
            await CheckEntriesAsync(prebill, state, ct);
        }

        var marks = await CheckSeriesAsync(run.ReadMarks(), state, ct);

        var (found, resolved) = Apply(state, now);
        run.End(state.Checked, found, resolved, state.Dropped, state.CarryNext, marks, clock.Now);
        db.IntegrityCheckRuns.Add(run);
        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "Billing integrity check: {Checked} subjects read, {Found} findings seen, {Resolved} resolved, {Dropped} over the caps, {Skipped} Pre-bills left for the next run.",
            state.Checked, found, resolved, state.Dropped, state.CarryNext.Count);
        return run;
    }

    // ------------------------------------------------------------------------------------------------------------ housekeeping

    private async Task PurgeResolvedAsync(DateTimeOffset cutoff, CancellationToken ct)
    {
        while (true)
        {
            // By id, 500 at a time (a DELETE with ORDER BY … FETCH isn't portable to Oracle through EF).
            var old = await db.IntegrityFindings.Where(f => f.ResolvedAt != null && f.ResolvedAt < cutoff).Select(f => f.Id).Take(Page).ToListAsync(ct);
            if (old.Count == 0)
            {
                return;
            }

            await db.IntegrityFindings.Where(f => old.Contains(f.Id)).ExecuteDeleteAsync(ct);
        }
    }

    /// <summary>
    /// The open findings, one per check and subject. Two runs at once (<c>make integrity-check</c> during the nightly one) can each add
    /// the same finding: the later copies are resolved here, so the key stays unique and no run fails on it.
    /// </summary>
    private async Task<Dictionary<(string Code, Guid Subject), IntegrityFinding>> OpenFindingsAsync(DateTimeOffset now, CancellationToken ct)
    {
        var open = new Dictionary<(string Code, Guid Subject), IntegrityFinding>();
        foreach (var finding in await db.IntegrityFindings.Where(f => f.ResolvedAt == null).OrderBy(f => f.FirstSeenAt).ThenBy(f => f.Id).ToListAsync(ct))
        {
            if (!open.TryAdd((finding.CheckCode, finding.SubjectId), finding))
            {
                finding.Resolve(now);
            }
        }

        return open;
    }

    // ------------------------------------------------------------------------------------------------------------ the window

    private async IAsyncEnumerable<List<Guid>> WindowIssuancesAsync(DateTimeOffset from, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        (DateTimeOffset At, Guid Id)? after = null;
        while (true)
        {
            var query = db.Issuances.AsNoTracking().Where(i => i.EndedAt >= from && i.State == IssuanceState.Done);
            if (after is { } a)
            {
                query = query.Where(i => i.EndedAt > a.At || (i.EndedAt == a.At && i.Id.CompareTo(a.Id) > 0));
            }

            var page = await query.OrderBy(i => i.EndedAt).ThenBy(i => i.Id).Select(i => new { i.Id, EndedAt = i.EndedAt!.Value }).Take(Page).ToListAsync(ct);
            if (page.Count == 0)
            {
                yield break;
            }

            yield return [.. page.Select(p => p.Id)];
            after = (page[^1].EndedAt, page[^1].Id);
        }
    }

    private async Task<HashSet<Guid>> CanceledSinceAsync(DateTimeOffset from, CancellationToken ct)
    {
        var prebills = new HashSet<Guid>();
        (DateTimeOffset At, Guid Id)? after = null;
        while (true)
        {
            var query = db.Invoices.AsNoTracking().Where(i => i.CanceledAt >= from && i.LegacyKey == null);
            if (after is { } a)
            {
                query = query.Where(i => i.CanceledAt > a.At || (i.CanceledAt == a.At && i.Id.CompareTo(a.Id) > 0));
            }

            var page = await query.OrderBy(i => i.CanceledAt).ThenBy(i => i.Id).Select(i => new { i.Id, At = i.CanceledAt!.Value, i.PrebillId }).Take(Page).ToListAsync(ct);
            if (page.Count == 0)
            {
                return prebills;
            }

            prebills.UnionWith(page.Select(p => p.PrebillId));
            after = (page[^1].At, page[^1].Id);
        }
    }

    // ------------------------------------------------------------------------------------------------------------ the checks

    /// <summary>
    /// <c>prebill-totals-sections</c> and <c>prebill-totals-payors</c>: the totals row against the sums of its sections and of its Payor
    /// totals, all in one statement per page. The Payor totals are compared only when no re-spread is pending (they are the re-spread's
    /// to write, prebill-review.md §3.8.4).
    /// </summary>
    private async Task CheckTotalsAsync(Guid[] ids, RunState state, CancellationToken ct)
    {
        var rows = await db.PrebillTotals.AsNoTracking().Where(t => ids.Contains(t.PrebillId)).Select(t => new
        {
            t.PrebillId,
            t.FeesGross,
            t.Discounts,
            t.FeesNet,
            Clean = t.RespreadGeneration == t.CleanGeneration,
            SectionGross = db.PrebillMatters.Where(m => m.PrebillId == t.PrebillId).Sum(m => (decimal?)m.FeesGross) ?? 0m,
            SectionDiscounts = db.PrebillMatters.Where(m => m.PrebillId == t.PrebillId).Sum(m => (decimal?)m.Discounts) ?? 0m,
            SectionNet = db.PrebillMatters.Where(m => m.PrebillId == t.PrebillId).Sum(m => (decimal?)m.FeesNet) ?? 0m,
            Payors = db.PrebillPayorTotals.Count(p => p.PrebillId == t.PrebillId),
            PayorGross = db.PrebillPayorTotals.Where(p => p.PrebillId == t.PrebillId).Sum(p => (decimal?)p.Gross) ?? 0m,
            PayorDiscounts = db.PrebillPayorTotals.Where(p => p.PrebillId == t.PrebillId).Sum(p => (decimal?)p.Discounts) ?? 0m,
            PayorNet = db.PrebillPayorTotals.Where(p => p.PrebillId == t.PrebillId).Sum(p => (decimal?)p.Net) ?? 0m,
        }).ToListAsync(ct);

        foreach (var r in rows)
        {
            state.Checked++;
            var stored = new Amounts(r.FeesGross, r.Discounts, r.FeesNet);
            state.Check(IntegrityChecks.PrebillTotalsSections, "prebill", r.PrebillId,
                Differ(stored, new Amounts(r.SectionGross, r.SectionDiscounts, r.SectionNet), "sections"));
            if (r.Clean && r.Payors > 0)
            {
                state.Check(IntegrityChecks.PrebillTotalsPayors, "prebill", r.PrebillId,
                    Differ(stored, new Amounts(r.PayorGross, r.PayorDiscounts, r.PayorNet), "payors"));
            }
        }
    }

    /// <summary>
    /// For the documents of these Issuances: <c>issuance-amounts</c> (each Invoice's and Draft Invoice's amounts are the sums of its Payor's
    /// rows in the Issuance that holds its amounts) and <c>draft-invoice-mismatch</c> (a <i>Faturada</i> Draft Invoice points to an
    /// Invoice of the same Pre-bill and Payor, with the same amounts when the Invoice kept them). An Invoice issued from approved Drafts
    /// keeps the Drafts' Issuance (invoices.md §3.4 step 6): the Issuance that ended in the window has no documents of its own, so the
    /// documents are read by the Issuance whose amounts it uses, whenever the Drafts were issued. Returns the Pre-bills read.
    /// </summary>
    private async Task<IEnumerable<Guid>> CheckDocumentsAsync(Guid[] issuanceIds, RunState state, CancellationToken ct)
    {
        var window = await db.Issuances.AsNoTracking().Where(i => issuanceIds.Contains(i.Id))
            .Select(i => new { i.Id, i.PrebillId, i.AmountsIssuanceId }).ToListAsync(ct);
        var holders = window.Select(i => i.AmountsIssuanceId ?? i.Id).Concat(issuanceIds).Distinct().ToArray();
        var amountsOf = await db.Issuances.AsNoTracking().Where(i => holders.Contains(i.Id))
            .Select(i => new { i.Id, AmountsId = i.AmountsIssuanceId ?? i.Id }).ToDictionaryAsync(i => i.Id, i => i.AmountsId, ct);
        var invoices = await db.Invoices.AsNoTracking().Where(i => holders.Contains(i.IssuanceId) && i.LegacyKey == null)
            .Select(i => new Document(i.Id, i.IssuanceId, i.PrebillId, i.PayorPosition, i.Gross, i.Discounts, i.Net, false, null)).ToListAsync(ct);
        var drafts = await db.DraftInvoices.AsNoTracking().Where(d => holders.Contains(d.IssuanceId))
            .Select(d => new Document(d.Id, d.IssuanceId, d.PrebillId, d.PayorPosition, d.Gross, d.Discounts, d.Net, d.State == DraftInvoiceState.Invoiced, d.InvoiceId))
            .ToListAsync(ct);
        var amountIds = amountsOf.Values.Distinct().ToArray();
        var sums = (await db.IssuanceAmounts.AsNoTracking().Where(a => amountIds.Contains(a.IssuanceId))
                .GroupBy(a => new { a.IssuanceId, a.PayorPosition })
                .Select(g => new { g.Key.IssuanceId, g.Key.PayorPosition, Gross = g.Sum(a => a.Gross), Discounts = g.Sum(a => a.Discounts), Net = g.Sum(a => a.Net) })
                .ToListAsync(ct))
            .ToDictionary(s => (s.IssuanceId, s.PayorPosition), s => new Amounts(s.Gross, s.Discounts, s.Net));

        foreach (var (document, kind) in invoices.Select(i => (i, "invoice")).Concat(drafts.Select(d => (d, "draft-invoice"))))
        {
            state.Checked++;
            var rows = sums.GetValueOrDefault((amountsOf.GetValueOrDefault(document.IssuanceId, document.IssuanceId), document.PayorPosition), new Amounts(0m, 0m, 0m));
            var problem = Differ(new Amounts(document.Gross, document.Discounts, document.Net), rows, "issuanceAmounts")
                ?? (document.Net != document.Gross - document.Discounts ? Detail(new { field = "net", gross = document.Gross, discounts = document.Discounts, net = document.Net }) : null);
            state.Check(IntegrityChecks.IssuanceAmounts, kind, document.Id, problem);
        }

        // Keyed by the Draft (Spec §2), whatever the outcome, so a finding resolves once the Draft agrees with its Invoice.
        var targets = drafts.Where(d => d.Invoiced && d.InvoiceId != null).Select(d => d.InvoiceId!.Value).Distinct().ToArray();
        var byId = (await db.Invoices.AsNoTracking().Where(i => targets.Contains(i.Id))
                .Select(i => new Document(i.Id, i.IssuanceId, i.PrebillId, i.PayorPosition, i.Gross, i.Discounts, i.Net, false, null)).ToListAsync(ct))
            .ToDictionary(i => i.Id);
        foreach (var draft in drafts)
        {
            string? problem = null;
            if (draft.Invoiced)
            {
                problem = draft.InvoiceId is not { } target || !byId.TryGetValue(target, out var invoice)
                    ? Detail(new { problem = "no-invoice", invoiceId = draft.InvoiceId })
                    : invoice.PrebillId != draft.PrebillId || invoice.PayorPosition != draft.PayorPosition
                        ? Detail(new { problem = "other-prebill-or-payor", invoiceId = invoice.Id, draft.PayorPosition, invoicePayorPosition = invoice.PayorPosition })
                        // The Invoice kept the Drafts' amounts (same Issuance); with the rates updated it has its own, and they may differ.
                        : invoice.IssuanceId == draft.IssuanceId
                            ? DifferWith(new Amounts(invoice.Gross, invoice.Discounts, invoice.Net), new Amounts(draft.Gross, draft.Discounts, draft.Net), "draft", invoice.Id)
                            : null;
            }

            state.Check(IntegrityChecks.DraftInvoiceMismatch, "draft-invoice", draft.Id, problem);
        }

        return window.Select(i => i.PrebillId).Concat(invoices.Select(i => i.PrebillId)).Concat(drafts.Select(d => d.PrebillId));
    }

    /// <summary><c>invoice-live-duplicate</c>: two <i>Emitida</i> platform Invoices of one Pre-bill and Payor (the live index forbids it).</summary>
    private async Task CheckDuplicatesAsync(Guid[] prebills, RunState state, CancellationToken ct)
    {
        var duplicated = await db.Invoices.AsNoTracking()
            .Where(i => prebills.Contains(i.PrebillId) && i.State == InvoiceState.Issued && i.LegacyKey == null)
            .GroupBy(i => new { i.PrebillId, i.PayorPosition }).Where(g => g.Count() > 1)
            .Select(g => new { g.Key.PrebillId, g.Key.PayorPosition, Count = g.Count() }).ToListAsync(ct);
        foreach (var prebill in prebills)
        {
            var mine = duplicated.Where(d => d.PrebillId == prebill).ToList();
            state.Check(IntegrityChecks.InvoiceLiveDuplicate, "prebill", prebill,
                mine.Count == 0 ? null : Detail(new { payors = mine.Select(d => new { d.PayorPosition, d.Count }) }));
        }
    }

    /// <summary>
    /// The Pre-bill's Time Entries against its Invoices (invoices.md §3.4.1, §3.7). With live Invoices, every entry of its time lines is
    /// Billed by one of the Pre-bill's Invoices, or Written off (<c>entries-not-billed</c>). No entry stays Billed by a cancelled Invoice
    /// (<c>entries-billed-by-canceled</c>) unless that Invoice was reissued: a live Invoice shares its Issuance and Payor position
    /// (§3.7.5 (i): Reemitir keeps both and touches no item); the cancels clear the entries' reference. A Pre-bill whose entries are still being marked is carried to the next run; the same
    /// generation still not done then is <c>entries-still-marking</c>.
    /// </summary>
    private async Task CheckEntriesAsync(Guid prebill, RunState state, CancellationToken ct)
    {
        var header = await db.Prebills.AsNoTracking().Where(p => p.Id == prebill)
            .Select(p => new { p.ItemStatusGeneration, p.ItemStatusDone }).SingleOrDefaultAsync(ct);
        if (header is null)
        {
            return;
        }

        if (header.ItemStatusDone < header.ItemStatusGeneration)
        {
            state.CarryNext.Add(new CarriedPrebill(prebill, header.ItemStatusGeneration));
            if (state.Carried.TryGetValue(prebill, out var generation) && generation == header.ItemStatusGeneration)
            {
                state.Check(IntegrityChecks.EntriesStillMarking, "prebill", prebill,
                    Detail(new { generation = header.ItemStatusGeneration, done = header.ItemStatusDone }));
            }

            return;
        }

        state.Check(IntegrityChecks.EntriesStillMarking, "prebill", prebill, null);
        var invoices = await db.Invoices.AsNoTracking().Where(i => i.PrebillId == prebill && i.LegacyKey == null)
            .Select(i => new { i.Id, i.State, i.IssuanceId, i.PayorPosition }).ToListAsync(ct);
        var all = invoices.Select(i => i.Id).ToHashSet();
        var live = invoices.Count(i => i.State == InvoiceState.Issued);
        var reissuedFrom = invoices.Where(i => i.State == InvoiceState.Issued).Select(i => (i.IssuanceId, i.PayorPosition)).ToHashSet();
        var canceledNotReissued = invoices.Where(i => i.State == InvoiceState.Canceled && !reissuedFrom.Contains((i.IssuanceId, i.PayorPosition)))
            .Select(i => i.Id).ToHashSet();
        var notBilled = new List<Guid>();
        var billedByCanceled = new List<Guid>();
        var (notBilledCount, billedByCanceledCount) = (0, 0);
        if (invoices.Count > 0)
        {
            Guid? after = null;
            while (true)
            {
                var query = db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebill && l.Kind == PrebillLineKind.Time);
                if (after is { } a)
                {
                    query = query.Where(l => l.SourceId.CompareTo(a) > 0);
                }

                var ids = await query.OrderBy(l => l.SourceId).Select(l => l.SourceId).Take(EntryPage).ToListAsync(ct);
                if (ids.Count == 0)
                {
                    break;
                }

                foreach (var entry in await items.BillingStatesAsync(ids, ct))
                {
                    var billed = entry.Status == PrebillEntryBilling.Billed;
                    if (live > 0 && entry.Status != PrebillEntryBilling.WrittenOff && (!billed || entry.InvoiceRef is not { } r || !all.Contains(r)))
                    {
                        notBilledCount++;
                        if (notBilled.Count < Sample)
                        {
                            notBilled.Add(entry.Id);
                        }
                    }

                    if (billed && entry.InvoiceRef is { } c && canceledNotReissued.Contains(c))
                    {
                        billedByCanceledCount++;
                        if (billedByCanceled.Count < Sample)
                        {
                            billedByCanceled.Add(entry.Id);
                        }
                    }
                }

                after = ids[^1];
            }
        }

        // Each check holds when it has nothing to compare (no Invoice, none live, none cancelled), so a finding resolves once that is so.
        state.Checked++;
        state.Check(IntegrityChecks.EntriesNotBilled, "prebill", prebill,
            notBilledCount == 0 ? null : Detail(new { count = notBilledCount, entries = notBilled }));
        state.Check(IntegrityChecks.EntriesBilledByCanceled, "prebill", prebill,
            billedByCanceledCount == 0 ? null : Detail(new { count = billedByCanceledCount, entries = billedByCanceled }));
    }

    /// <summary>
    /// Per series (one statement for every series' row and largest numbers): <c>invoice-highest-issued</c> and <c>invoice-number-gap</c>.
    /// Highest issued: when the series' largest number is a platform document it equals <c>highest_issued</c> (a number taken with no
    /// document is the fault gapless numbering exists to prevent); a legacy history may stop below it, so then it is only not above it;
    /// and the next number is above it. Gaps: the numbers above the start are consecutive, except numbers in a reserved range, numbers a
    /// Tenant Admin skipped by moving the next number up, and numbers at or below the series' floor (its first number, the legacy last a
    /// Pre-load recorded, the highest legacy number): those are the legacy system's. The start is the previous run's mark, the floor on the
    /// first run, and the first missing number of an open gap finding, which is read again until explained. Gaps are walked as intervals,
    /// so their cost follows the numbers issued, not the size of a gap. Returns the new marks.
    /// </summary>
    private async Task<Dictionary<Guid, long>> CheckSeriesAsync(IReadOnlyDictionary<Guid, long> marks, RunState state, CancellationToken ct)
    {
        var next = new Dictionary<Guid, long>(marks);
        var series = await db.InvoiceSeries.AsNoTracking().Select(s => new
        {
            s.Id,
            s.Document,
            s.FirstNumber,
            s.NextNumber,
            s.HighestIssued,
            Largest = s.Document == SeriesDocument.Invoice
                ? db.Invoices.Where(i => i.SeriesId == s.Id).Max(i => (long?)i.Number)
                : db.DraftInvoices.Where(d => d.SeriesId == s.Id).Max(d => (long?)d.Number),
            LargestPlatform = s.Document == SeriesDocument.Invoice
                ? db.Invoices.Where(i => i.SeriesId == s.Id && i.LegacyKey == null).Max(i => (long?)i.Number)
                : db.DraftInvoices.Where(d => d.SeriesId == s.Id).Max(d => (long?)d.Number),
        }).ToListAsync(ct);
        var ids = series.Select(s => s.Id).ToArray();
        var reserved = (await db.InvoiceSeriesReserved.AsNoTracking().Where(r => ids.Contains(r.SeriesId)).Select(r => new { r.SeriesId, r.From, r.To }).ToListAsync(ct))
            .ToLookup(r => r.SeriesId, r => (r.From, r.To));
        var history = (await db.InvoiceSeriesChanges.AsNoTracking()
                .Where(c => ids.Contains(c.SeriesId) && (c.Action == "changed" || c.Action == "preloaded") && c.Detail != null)
                .Select(c => new { c.SeriesId, c.Action, c.Detail }).ToListAsync(ct))
            .ToLookup(c => c.SeriesId);

        foreach (var s in series)
        {
            state.Checked++;
            var invoice = s.Document == SeriesDocument.Invoice;
            var platformTop = s.Largest is { } top && s.LargestPlatform == top;
            state.Check(IntegrityChecks.InvoiceHighestIssued, "series", s.Id,
                (s.Largest is { } m && (s.HighestIssued is not { } h0 || (platformTop ? m != h0 : m > h0))) || (s.HighestIssued is { } h && s.NextNumber <= h)
                    ? Detail(new { highestIssued = s.HighestIssued, largestNumber = s.Largest, largestIsLegacy = !platformTop && s.Largest != null, nextNumber = s.NextNumber })
                    : null);

            // The floor: the first number, the legacy last of every Pre-load, the highest legacy number (read on the first run only). Never
            // a Pre-load's next number: a Pre-load run after the platform issued records the platform's next, which would hide its gaps;
            // between the legacy last and the next it set lie only reserved numbers (InvoiceSeriesPreload.Next), already explained.
            var floor = s.FirstNumber - 1;
            var explained = reserved[s.Id].ToList();
            foreach (var change in history[s.Id])
            {
                if (change.Action == "preloaded" && PreloadedLegacyLast().Match(change.Detail!) is { Success: true } p)
                {
                    floor = Math.Max(floor, long.Parse(p.Groups[1].Value, CultureInfo.InvariantCulture));
                }
                else if (change.Action == "changed")
                {
                    foreach (var part in change.Detail!.Split("; "))
                    {
                        if (NextMoved().Match(part) is { Success: true } j)
                        {
                            explained.Add((long.Parse(j.Groups[1].Value, CultureInfo.InvariantCulture), long.Parse(j.Groups[2].Value, CultureInfo.InvariantCulture) - 1));
                        }
                    }
                }
            }

            var hasMark = marks.TryGetValue(s.Id, out var mark);
            if (!hasMark && invoice && await db.Invoices.AsNoTracking().Where(i => i.SeriesId == s.Id && i.LegacyKey != null).MaxAsync(i => (long?)i.Number, ct) is { } legacy)
            {
                floor = Math.Max(floor, legacy);
            }

            var start = hasMark ? mark : floor;
            if (state.Open.TryGetValue((IntegrityChecks.InvoiceNumberGap, s.Id), out var open) && FirstMissing(open.Detail) is { } first)
            {
                start = Math.Min(start, first - 1);
            }

            start = Math.Max(start, floor);
            // Legacy numbers loaded after the first run count as present, and a gap that ends at one is the legacy system's.
            var numbers = s.Largest is { } largest && largest > start
                ? invoice
                    ? await db.Invoices.AsNoTracking().Where(i => i.SeriesId == s.Id && i.Number > start).OrderBy(i => i.Number)
                        .Select(i => new SeriesNumber(i.Number, i.LegacyKey != null)).ToListAsync(ct)
                    : await db.DraftInvoices.AsNoTracking().Where(d => d.SeriesId == s.Id && d.Number > start).OrderBy(d => d.Number)
                        .Select(d => new SeriesNumber(d.Number, false)).ToListAsync(ct)
                : [];

            var gaps = new Gaps(Merge(explained));
            var previous = start;
            foreach (var (n, legacyNumber) in numbers)
            {
                if (n > previous + 1 && !legacyNumber)
                {
                    gaps.Add(previous + 1, n - 1);
                }

                previous = Math.Max(previous, n);
            }

            // Every number above the start was read, so the mark is the last; with none, the start stands (never below the floor).
            next[s.Id] = numbers.Count > 0 ? numbers[^1].Number : Math.Max(hasMark ? mark : floor, floor);
            state.Check(IntegrityChecks.InvoiceNumberGap, "series", s.Id,
                gaps.Count == 0 ? null : Detail(new { first = gaps.First, count = gaps.Count, ranges = gaps.Kept, truncated = gaps.Truncated }));
        }

        return next;
    }

    private static long? FirstMissing(string detail)
    {
        try
        {
            return JsonNode.Parse(detail)?["first"]?.GetValue<long>();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return null; // an unreadable detail never stops the run: the gap is found again from the mark
        }
    }

    /// <summary>Reserved ranges and skipped numbers, sorted and merged into disjoint intervals.</summary>
    private static List<(long From, long To)> Merge(List<(long From, long To)> intervals)
    {
        var merged = new List<(long From, long To)>();
        foreach (var (from, to) in intervals.Where(i => i.From <= i.To).OrderBy(i => i.From))
        {
            if (merged.Count > 0 && from <= merged[^1].To + 1)
            {
                merged[^1] = (merged[^1].From, Math.Max(merged[^1].To, to));
            }
            else
            {
                merged.Add((from, to));
            }
        }

        return merged;
    }

    /// <summary>The missing numbers as ranges, each gap minus the explained intervals: the first <see cref="Ranges"/> kept, all counted.</summary>
    private sealed class Gaps(List<(long From, long To)> explained)
    {
        public List<long[]> Kept { get; } = [];

        public long Count { get; private set; }

        public long? First { get; private set; }

        public bool Truncated { get; private set; }

        public void Add(long from, long to)
        {
            var cursor = from;
            // The explained intervals are few (ranges and moves of one series); a binary search would save nothing here.
            foreach (var (eFrom, eTo) in explained)
            {
                if (eTo < cursor)
                {
                    continue;
                }

                if (eFrom > to)
                {
                    break;
                }

                if (eFrom > cursor)
                {
                    Missing(cursor, eFrom - 1);
                }

                cursor = Math.Max(cursor, eTo + 1);
                if (cursor > to)
                {
                    return;
                }
            }

            Missing(cursor, to);
        }

        private void Missing(long from, long to)
        {
            First ??= from;
            Count += to - from + 1;
            if (Kept.Count < Ranges)
            {
                Kept.Add([from, to]);
            }
            else
            {
                Truncated = true;
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------ findings

    private (int Found, int Resolved) Apply(RunState state, DateTimeOffset now)
    {
        var added = new Dictionary<string, int>();
        var open = state.Open.Values.GroupBy(f => f.CheckCode).ToDictionary(g => g.Key, g => g.Count());
        var found = 0;
        foreach (var (key, detail) in state.Seen)
        {
            if (state.Open.TryGetValue(key, out var finding))
            {
                found++;
                if (finding.SeenAgain(detail, now))
                {
                    Confirmed.Add(1, new KeyValuePair<string, object?>("check", key.Code));
                    logger.LogError("Billing integrity: {Check} confirmed on {Kind} {Subject}: {Detail}", key.Code, finding.SubjectKind, key.Subject, finding.Detail);
                }

                continue;
            }

            var count = added.GetValueOrDefault(key.Code);
            if (count >= options.NewPerCheck || open.GetValueOrDefault(key.Code) + count >= options.OpenPerCheck)
            {
                state.Dropped++;
                continue;
            }

            found++;
            added[key.Code] = count + 1;
            db.IntegrityFindings.Add(IntegrityFinding.Found(key.Code, state.Kinds[key], key.Subject, detail, now));
            logger.LogWarning("Billing integrity: {Check} on {Kind} {Subject} (to confirm on the next run): {Detail}", key.Code, state.Kinds[key], key.Subject, detail);
        }

        var resolved = 0;
        foreach (var (key, finding) in state.Open)
        {
            if (state.Held.Contains(key))
            {
                finding.Resolve(now);
                resolved++;
            }
        }

        if (state.Dropped > 0)
        {
            logger.LogError("Billing integrity: {Dropped} findings over the caps were counted, not stored.", state.Dropped);
        }

        return (found, resolved);
    }

    private static string? Differ(Amounts stored, Amounts sum, string against) => DifferWith(stored, sum, against, null);

    private static string? DifferWith(Amounts stored, Amounts sum, string against, Guid? invoiceId)
    {
        if (stored == sum)
        {
            return null;
        }

        var field = stored.Gross != sum.Gross ? "gross" : stored.Discounts != sum.Discounts ? "discounts" : "net";
        return invoiceId is { } id ? Detail(new { against, field, stored, sum, invoiceId = id }) : Detail(new { against, field, stored, sum });
    }

    private static string Detail(object value) => JsonSerializer.Serialize(value, Json);

    /// <summary>One change of a Tenant Admin's series edit (<c>InvoiceNumberingSeries.Change</c>, history action <c>changed</c>).</summary>
    [GeneratedRegex(@"^next (\d+) → (\d+)$")]
    private static partial Regex NextMoved();

    /// <summary>The Pre-load's series history (<c>InvoiceSeriesPreload.Detail</c>, action <c>preloaded</c>): the legacy system's last number (none: "—").</summary>
    [GeneratedRegex(@"^legacy last (\d+), next \d+$")]
    private static partial Regex PreloadedLegacyLast();

    private sealed record Amounts(decimal Gross, decimal Discounts, decimal Net);

    private sealed record SeriesNumber(long Number, bool Legacy);

    private sealed record Document(Guid Id, Guid IssuanceId, Guid PrebillId, int PayorPosition, decimal Gross, decimal Discounts, decimal Net, bool Invoiced, Guid? InvoiceId);

    private sealed class RunState(Dictionary<(string Code, Guid Subject), IntegrityFinding> open, IReadOnlyList<CarriedPrebill> carried)
    {
        public Dictionary<(string Code, Guid Subject), IntegrityFinding> Open { get; } = open;

        /// <summary>The Pre-bills the previous run carried, with the generation it saw being marked.</summary>
        public Dictionary<Guid, int> Carried { get; } = carried.GroupBy(c => c.PrebillId).ToDictionary(g => g.Key, g => g.Max(c => c.Generation));

        public List<CarriedPrebill> CarryNext { get; } = [];

        public Dictionary<(string Code, Guid Subject), string> Seen { get; } = [];

        public Dictionary<(string Code, Guid Subject), string> Kinds { get; } = [];

        /// <summary>Checked this run and found to hold.</summary>
        public HashSet<(string Code, Guid Subject)> Held { get; } = [];

        public int Checked { get; set; }

        public int Dropped { get; set; }

        public void Check(string code, string kind, Guid subject, string? problem)
        {
            var key = (code, subject);
            if (problem is null)
            {
                if (!Seen.ContainsKey(key))
                {
                    Held.Add(key);
                }

                return;
            }

            Held.Remove(key);
            Seen[key] = problem;
            Kinds[key] = kind;
        }
    }
}
