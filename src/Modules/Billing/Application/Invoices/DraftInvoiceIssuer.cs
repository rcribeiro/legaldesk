using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Documents;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>
/// The <c>invoice-issue</c> job (docs/specs/invoices.md §3.4, §3.4.2, §3.4.4): runs an <see cref="IssueRequest"/>'s units in order, one
/// Pre-bill each, each succeeding or failing alone. A unit, for Draft Invoices (plan step 3a) or Invoices (step 4b) with the Pre-bill's
/// rates kept:
/// <list type="number">
/// <item><b>Start</b> (levels 2, 3): the Pre-bill <i>Emitindo</i> and an Issuance <c>preparing</c>.</item>
/// <item><b>Materialise</b> (no Pre-bill lock: nothing edits an <i>Emitindo</i> Pre-bill): each section split over the Payors with
/// <see cref="PrebillPayorSplit.Itemised"/>, checked against the stored Payor totals to the cent, written in chunks.</item>
/// <item><b>Due dates</b> per Payor on the billing office's calendar (§3.5).</item>
/// <item><b>Commit</b> (levels 2, 3, 8, 9): state and generation re-checked, numbers taken from the office's draft or invoice series
/// (<see cref="InvoiceNumbering.TakeAsync"/>), the documents inserted with them, the Pre-bill <i>Minuta emitida</i> or <i>Faturada</i>;
/// for Invoices also its Fixed-fee Instalments and Billing Periods <i>Billed</i> and the Cap Ledger <c>Consume</c>.</item>
/// </list>
/// A refusal or a lock timeout (<c>busy</c>) sets the Pre-bill back to its <i>Encaminhada</i> state and keeps no number; any other
/// exception is technical: the unit is started again (its <c>preparing</c> rows are deleted and written again), at most
/// <see cref="IssueRequestUnit.MaxAttempts"/> times, then refused <c>failed</c> while the request's other units run (§3.4.3 item vi).
/// An issued unit's outcome is written in the commit transaction itself, so a run that dies after the commit is never reported refused
/// or not run. Every write of a unit is fenced by the job attempt stamped on its Issuance (§3.4.3 item i), and the commit takes the
/// numbers only on the day the Issuance is dated (item ii).
/// </summary>
internal sealed class DraftInvoiceIssuer(
    BillingDbContext db, IPersonDirectory persons, IBusinessDays businessDays, ITenantSettings settings, BillingClock clock,
    IIssueCheckpoints checkpoints, IDatabaseClock databaseClock, IAccess access, IOfficeLocations officeLocations, IJobQueue jobs,
    ILogger<DraftInvoiceIssuer> log) : IJobHandler
{
    public const string Kind = "invoice-issue";

    /// <summary>Issuance rows saved per <c>SaveChanges</c> (the change tracker is cleared after each; §4 "transactions of ≤ 20,000 rows").</summary>
    public const int RowBatch = 5000;

    /// <summary>The commit found the day changed since the Issuance was dated (§3.4.3 item ii): re-dated and run again, at most twice.</summary>
    public const string IssueDateChanged = "issue-date-changed";

    /// <summary>
    /// The unit's date is past the database's day 5 minutes from now (§3.4.4, review of 4a): a worker whose clock runs ahead would
    /// otherwise move its series' last issue date forward for good, and every later document of that series would wait for that day.
    /// </summary>
    public const string ClockAhead = "clock-ahead";

    /// <summary>How far a worker's clock (or a series' last date) may run ahead of the database's clock across midnight (§3.4.4).</summary>
    internal static readonly TimeSpan ClockAheadTolerance = TimeSpan.FromMinutes(5);

    /// <summary>The arrangement's snapshot asks for a Draft Invoice before the Invoice (§3.1): <i>Emitir fatura</i> from the Pre-bill is refused.</summary>
    public const string DraftRequired = "draft-required";

    /// <summary>A unit started more than <see cref="IssueRequestUnit.MaxAttempts"/> times, each ending in a technical failure.</summary>
    public const string Failed = "failed";

    /// <summary>The previous act's item-status generation is still being applied to the Pre-bill's Time Entries (§3.4.1).</summary>
    public const string ItemsStillMarking = "items-still-marking";

    /// <summary>
    /// The office's other series already used the number this series gives next (two series of one office whose ranges overlap, e.g.
    /// both created at the same instant, §3.3, §6.6): the office's unique index refused it, nothing was kept and no number used.
    /// </summary>
    public const string NumberTaken = "number-taken";

    /// <summary>
    /// Invoices from Draft Invoices (plan step 4d) when <c>billing.draftApprovalRequired</c> is on and a Draft is not <i>Aprovada</i> under
    /// its lock at the commit (its approval was undone since the request): nothing issued, no number used (§3.4 step 6, level 2a).
    /// </summary>
    public const string DraftNotApproved = "draft-not-approved";

    /// <summary>
    /// <i>Emitir mesmo assim</i> (§3.4.6): at the commit the issuer no longer holds <c>invoices.issue</c> and <c>invoices.issue-unapproved</c>
    /// with the Active Profile of the request (revoked, or the Profile taken away): nothing issued, no number used.
    /// </summary>
    public const string PermissionLost = "permission-lost";

    /// <summary>The Pre-bill event's detail holds at most 2,000 characters; the Drafts it names beyond that are counted only.</summary>
    private const int PrebillEventDetailMax = 2000;

    /// <summary>
    /// The Pre-bill already has an <i>Emitida</i> Invoice for one of these Payors (one live Invoice per Pre-bill and Payor, §8): the
    /// unique index refused the commit; nothing kept. Never expected while the Pre-bill's states hold.
    /// </summary>
    public const string InvoiceExists = "invoice-exists";

    /// <summary>The unique index of one live Invoice per Pre-bill and Payor (§8), as both databases name it.</summary>
    internal const string LiveInvoiceIndex = Invoice.LiveIndex;

    /// <summary>A job's end (<see cref="EndedAsync"/>) may fail any unit's Issuance: no run of the job is left to own it.</summary>
    private const int AnyRun = int.MaxValue;

    private Task AtAsync(string point, Guid prebillId) => checkpoints.AtAsync(point, prebillId);

    string IJobHandler.Kind => Kind;

    /// <summary>
    /// Five runs, more than a unit's <see cref="IssueRequestUnit.MaxAttempts"/> starts: a unit that kills its worker on every start is
    /// refused <c>failed</c> on the job's fourth run and the request's other units still run (§3.4.3 item vi).
    /// </summary>
    public JobLimits Limits => new(2, TimeSpan.FromHours(2), MaxAttempts: 5);

    public async Task RunAsync(JobRun run, CancellationToken ct)
    {
        var request = await db.IssueRequests.FirstOrDefaultAsync(r => r.Id == run.SubjectId, ct);
        if (request is null || request.State is IssueRequestState.Done or IssueRequestState.Ended)
        {
            return;
        }

        request.Running();
        await db.SaveChangesAsync(ct);
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
        var seqs = await db.IssueRequestUnits.AsNoTracking().Where(u => u.RequestId == request.Id && u.Outcome == IssueUnitOutcome.Pending)
            .OrderBy(u => u.Seq).Select(u => u.Seq).ToListAsync(ct);
        var fromDrafts = request.FromDrafts;
        foreach (var seq in seqs)
        {
            ct.ThrowIfCancellationRequested();
            var (issuanceId, refusal, numbers) = await RunCountedAsync(request.Id, request.RequestedBy, request.Document, fromDrafts, seq, run.Attempt, ct);
            db.ChangeTracker.Clear();
            // Written only while the unit is still pending: an issued unit's commit wrote its own outcome, and a refusal never overwrites
            // it (§3.4.3 item vi, "bookkeeping").
            if (refusal is null && numbers.Count > 0)
            {
                var (first, last) = InvoiceNumbering.Range(numbers);
                await OutcomeAsync(request.Id, seq, IssueUnitOutcome.Issued, null, issuanceId, first, last, ct);
            }
            else
            {
                await OutcomeAsync(request.Id, seq, IssueUnitOutcome.Refused, refusal ?? Failed, issuanceId, null, null, ct);
            }

            await RecountAsync(request.Id, ct);
        }

        db.ChangeTracker.Clear();
        await RecountAsync(request.Id, ct);
        var done = await db.IssueRequests.FirstAsync(r => r.Id == request.Id, ct);
        done.Finish(clock.Now);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>A unit's outcome, written only while it is still pending (a conditional update: never over an issued unit).</summary>
    private Task<int> OutcomeAsync(Guid requestId, int seq, IssueUnitOutcome outcome, string? code, Guid? issuanceId, long? first, long? last, CancellationToken ct)
    {
        var stored = code is { Length: > Issuance.CodeMaxLength } ? code[..Issuance.CodeMaxLength] : code;
        return db.IssueRequestUnits.Where(u => u.RequestId == requestId && u.Seq == seq && u.Outcome == IssueUnitOutcome.Pending)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.Outcome, outcome).SetProperty(x => x.Code, stored).SetProperty(x => x.IssuanceId, issuanceId)
                .SetProperty(x => x.FirstNumber, first).SetProperty(x => x.LastNumber, last), ct);
    }

    /// <summary>
    /// The request's issued and refused counts, computed from its units (≤ 500 rows by primary key) instead of incremented in memory, so
    /// two runs writing at once (one that outlived its lease) never lose a count.
    /// </summary>
    private async Task RecountAsync(Guid requestId, CancellationToken ct)
    {
        var issued = await db.IssueRequestUnits.CountAsync(u => u.RequestId == requestId && u.Outcome == IssueUnitOutcome.Issued, ct);
        var refused = await db.IssueRequestUnits.CountAsync(u => u.RequestId == requestId && u.Outcome == IssueUnitOutcome.Refused, ct);
        await db.IssueRequests.Where(r => r.Id == requestId).ExecuteUpdateAsync(u => u.SetProperty(r => r.Issued, issued).SetProperty(r => r.Refused, refused), ct);
    }

    /// <summary>
    /// The job ended without finishing (timed out, cancelled, failed after its retries): a unit it left <i>Emitindo</i> goes back with
    /// nothing issued, and every unit not run says so.
    /// </summary>
    public async Task EndedAsync(JobEnd end, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var request = await db.IssueRequests.FirstOrDefaultAsync(r => r.Id == end.SubjectId, ct);
        if (request is null || request.State is IssueRequestState.Done or IssueRequestState.Ended)
        {
            return;
        }

        var (requestId, user) = (request.Id, request.RequestedBy);
        var pending = await db.IssueRequestUnits.AsNoTracking().Where(u => u.RequestId == requestId && u.Outcome == IssueUnitOutcome.Pending)
            .OrderBy(u => u.Seq).Select(u => new { u.Seq, u.PrebillId }).ToListAsync(ct);
        foreach (var unit in pending)
        {
            var preparing = await db.Issuances.AsNoTracking()
                .Where(i => i.PrebillId == unit.PrebillId && i.RequestId == requestId && i.State == IssuanceState.Preparing).Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct);
            if (preparing is { } id)
            {
                await FailEndedAsync(requestId, unit.PrebillId, id, user, ct);
            }

            // FailAsync cleared the tracker: written by a conditional update, which also leaves a unit a late commit issued as issued.
            await OutcomeAsync(requestId, unit.Seq, IssueUnitOutcome.Refused, "not-run", preparing, null, null, ct);
        }

        db.ChangeTracker.Clear();
        await RecountAsync(requestId, ct);
        var ended = await db.IssueRequests.FirstAsync(r => r.Id == requestId, ct);
        ended.End(end.ErrorCode, clock.Now);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Fails a unit's <c>preparing</c> Issuance at the job's end. The job has already ended for good, so nothing would retry it: a
    /// <c>busy</c> (a commit holding the header or the Issuance row past 5 s each, so a try waits up to about 10 s) is tried again a
    /// few times, a second apart and more,
    /// before it escapes to the runner's log with the Pre-bill still <i>Emitindo</i> (invoices.md §3.4.3, "Bookkeeping").
    /// </summary>
    private async Task FailEndedAsync(Guid requestId, Guid prebillId, Guid issuanceId, string user, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await FailAsync(prebillId, issuanceId, "not-finished", user, AnyRun, ct);
                return;
            }
            catch (PrebillBusyException) when (attempt < EndedBusyAttempts)
            {
                log.LogWarning("Issue request {RequestId}: Pre-bill {PrebillId} busy while its job ended, try {Attempt} of {Attempts}",
                    requestId, prebillId, attempt, EndedBusyAttempts);
                await Task.Delay(TimeSpan.FromSeconds(attempt), ct);
            }
        }
    }

    /// <summary>How many times the job's end tries to fail a unit's Issuance that stays locked (each try waits up to 5 s).</summary>
    internal const int EndedBusyAttempts = 4;

    /// <summary>
    /// One unit, counted (§3.4.3 item vi): each start is counted in its own transaction first, so a unit whose run keeps failing, even by
    /// killing its worker, is refused <c>failed</c> on its next start after <see cref="IssueRequestUnit.MaxAttempts"/>, keeping no
    /// number, and the request goes on with its other units. A technical exception starts the unit again at once (it resumes: its
    /// <c>preparing</c> rows are written again). Cancellation, a lost lease (<see cref="IssueFencedException"/>) and a database that can't
    /// even count the start end the run, as before: the job runs again later.
    /// </summary>
    private async Task<(Guid? Issuance, string? Refusal, IReadOnlyList<(long Number, Guid SeriesId)> Numbers)> RunCountedAsync(
        Guid requestId, string user, SeriesDocument document, bool fromDrafts, int seq, int attempt, CancellationToken ct)
    {
        while (true)
        {
            db.ChangeTracker.Clear();
            // Counted atomically, and only while pending: two runs counting at once never lose a start.
            if (await db.IssueRequestUnits.Where(u => u.RequestId == requestId && u.Seq == seq && u.Outcome == IssueUnitOutcome.Pending)
                    .ExecuteUpdateAsync(u => u.SetProperty(x => x.Attempts, x => x.Attempts + 1), ct) == 0)
            {
                var done = await db.IssueRequestUnits.AsNoTracking().FirstAsync(u => u.RequestId == requestId && u.Seq == seq, ct);
                return (done.IssuanceId, done.Code, []);
            }

            var unit = await db.IssueRequestUnits.AsNoTracking().FirstAsync(u => u.RequestId == requestId && u.Seq == seq, ct);
            if (unit.Attempts > IssueRequestUnit.MaxAttempts)
            {
                var preparing = await db.Issuances.AsNoTracking()
                    .Where(i => i.PrebillId == unit.PrebillId && i.RequestId == requestId && i.State == IssuanceState.Preparing).Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct);
                if (preparing is { } id)
                {
                    await FailAsync(unit.PrebillId, id, Failed, user, attempt, ct);
                }

                return (preparing, Failed, []);
            }

            try
            {
                return await RunUnitAsync(requestId, user, document, unit, fromDrafts, attempt, ct);
            }
            catch (Exception e) when (e is not IssueFencedException && !ct.IsCancellationRequested)
            {
                log.LogError(e, "Issue request {Request}: unit {Seq} (Pre-bill {Prebill}) failed on its start {Attempt} of {Max}.",
                    requestId, seq, unit.PrebillId, unit.Attempts, IssueRequestUnit.MaxAttempts);
                await Task.Delay(TimeSpan.FromSeconds(unit.Attempts), ct);
            }
        }
    }

    /// <summary>
    /// One Pre-bill. Returns its Issuance, the refusal code (null when issued) and the numbers taken. <paramref name="fromDrafts"/> is the
    /// request's <see cref="IssueRequest.FromDrafts"/>: required, so no caller runs a unit from Drafts as a direct issue by default.
    /// </summary>
    internal async Task<(Guid? Issuance, string? Refusal, IReadOnlyList<(long Number, Guid SeriesId)> Numbers)> RunUnitAsync(
        Guid requestId, string user, SeriesDocument document, IssueRequestUnit unit, bool fromDrafts, int attempt, CancellationToken ct)
    {
        Guid? issuanceId = null;
        try
        {
            var started = await StartAsync(requestId, unit, document, fromDrafts, user, attempt, ct);
            if (started.Refusal is { } refused)
            {
                if (started.IssuanceId is { } resumedId)
                {
                    // A resumed unit refused before it writes again (an Invoice resumed in the next month): failed, no number kept.
                    issuanceId = resumedId;
                    await FailAsync(unit.PrebillId, resumedId, refused, user, attempt, ct);
                    return (resumedId, refused, []);
                }

                return (null, refused, []);
            }

            if (started.Issued)
            {
                // A run that died after its commit: the documents of this request's Issuance are the unit's result, in Payor order, as
                // the commit took them (numbers of several series do not sort together).
                var done = started.IssuanceId!.Value;
                var amounts = await db.Issuances.AsNoTracking().Where(i => i.Id == done).Select(i => i.AmountsIssuanceId ?? i.Id).FirstAsync(ct);
                var taken = document == SeriesDocument.Invoice
                    ? await db.Invoices.AsNoTracking().Where(d => d.IssuanceId == amounts).OrderBy(d => d.PayorPosition).Select(d => new { d.Number, d.SeriesId }).ToListAsync(ct)
                    : await db.DraftInvoices.AsNoTracking().Where(d => d.IssuanceId == done).OrderBy(d => d.PayorPosition).Select(d => new { d.Number, d.SeriesId }).ToListAsync(ct);
                return (done, null, taken.Select(d => (d.Number, d.SeriesId)).ToList());
            }

            var startedId = started.IssuanceId!.Value;
            issuanceId = startedId;
            for (var redates = 0; ; redates++)
            {
                var prepared = await MaterialiseAsync(startedId, unit, attempt, ct);
                if (prepared.Refusal is { } code)
                {
                    await FailAsync(unit.PrebillId, startedId, code, user, attempt, ct);
                    return (issuanceId, code, []);
                }

                var committed = await CommitAsync(unit, startedId, prepared, user, attempt, ct);
                if (committed.Refusal == IssueDateChanged && redates < 2 && committed.RedateTo is { } target
                    && IssueDateRule.MayRedate(document, committed.DatedOn!.Value, target))
                {
                    // Past midnight since the start, or the series already numbered a later day: dated forward and materialised again,
                    // due dates included (§3.4.3 item ii); an Invoice never into another month (IssueDateRule, §7 Q1).
                    await RedateAsync(unit.PrebillId, startedId, target, attempt, ct);
                    continue;
                }

                if (committed.Refusal is { } refusal)
                {
                    await FailAsync(unit.PrebillId, startedId, refusal, user, attempt, ct);
                    return (issuanceId, refusal, []);
                }

                return (issuanceId, null, committed.Numbers);
            }
        }
        catch (PrebillBusyException)
        {
            // A lock waited longer than 5 s (§3.4: like every Pre-bill lock): nothing of this step was saved; the unit is refused "busy".
            db.ChangeTracker.Clear();
            if (issuanceId is { } id)
            {
                await FailAsync(unit.PrebillId, id, PrebillBusyException.Code, user, attempt, ct);
            }

            return (issuanceId, PrebillBusyException.Code, []);
        }
        catch (DbUpdateException e) when (DbErrors.UniqueIndexOf(e) is { } live && live.Contains(LiveInvoiceIndex, StringComparison.Ordinal))
        {
            db.ChangeTracker.Clear();
            log.LogError("Issue request {Request}: unit {Seq} (Pre-bill {Prebill}) refused: one of its Payors already has a live Invoice.", requestId, unit.Seq, unit.PrebillId);
            if (issuanceId is { } id)
            {
                await FailAsync(unit.PrebillId, id, InvoiceExists, user, attempt, ct);
            }

            return (issuanceId, InvoiceExists, []);
        }
        catch (DbUpdateException e) when (DbErrors.UniqueIndexOf(e) is { } index && index.Contains("OFFICE_ID_INVOICE_NUMBER", StringComparison.Ordinal))
        {
            // The commit rolled back: the unit is refused by name, not retried into "failed" (the overlap stays until the series is fixed).
            db.ChangeTracker.Clear();
            log.LogWarning("Issue request {Request}: unit {Seq} (Pre-bill {Prebill}) refused: another series of its office already used the next number.",
                requestId, unit.Seq, unit.PrebillId);
            if (issuanceId is { } id)
            {
                await FailAsync(unit.PrebillId, id, NumberTaken, user, attempt, ct);
            }

            return (issuanceId, NumberTaken, []);
        }
    }

    private sealed record Started(Guid? IssuanceId, string? Refusal, bool Issued = false);

    /// <summary>
    /// Step 1 (levels 2, 3): the state, version and generation checked, every section locked, <i>Emitindo</i> and the Issuance written.
    /// </summary>
    private async Task<Started> StartAsync(Guid requestId, IssueRequestUnit unit, SeriesDocument document, bool fromDrafts, string user, int attempt, CancellationToken ct)
    {
        var prebillId = unit.PrebillId;
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await PrebillLocks.HeaderAsync(db, prebillId, ct) == 0)
        {
            return new(null, "not-found");
        }

        var prebill = await db.Prebills.FirstAsync(p => p.Id == prebillId, ct);
        var now = clock.Now;
        if (prebill.State == PrebillState.Issuing)
        {
            // A unit of this request that a dead worker left: resume it from step 3 (its rows are rewritten). Any other issue holds it.
            var resumed = await db.Issuances.FirstOrDefaultAsync(i => i.PrebillId == prebillId && i.RequestId == requestId && i.State == IssuanceState.Preparing, ct);
            if (resumed is null)
            {
                return new(null, "invalid-state");
            }

            if (resumed.RunAttempt > attempt)
            {
                throw new IssueFencedException(resumed.Id, attempt);
            }

            // Stamped first, by an UPDATE that always runs (even with the same attempt): it waits for a chunk an older run may still be
            // writing under its fence, and fences every later one (§3.4.3 item i). Deliberately not guarded as "busy": a wait past 5 s
            // here is a technical failure, so the unit's start is counted and it is started again, resuming; refusing it "busy" with no
            // Issuance of its own would leave the Pre-bill Emitindo.
            await PrebillLocks.OracleWaitAsync(db, "ISSUANCE", resumed.Id, ct);
            await db.Issuances.Where(i => i.Id == resumed.Id).ExecuteUpdateAsync(u => u.SetProperty(i => i.RunAttempt, attempt), ct);
            await DeleteRowsAsync(resumed.Id, ct);
            var resumedOn = (await businessDays.GetAsync(ct)).DayOf(now);
            if (resumedOn > resumed.IssueDate && !IssueDateRule.MayRedate(document, resumed.IssueDate, resumedOn))
            {
                // An Invoice resumed in the next month: refused here, before its rows are written again only for the commit to refuse
                // it (IssueDateRule, §7 Q1); the caller fails it, no number kept.
                await transaction.CommitAsync(ct);
                return new(resumed.Id, IssueDateChanged);
            }

            if (resumedOn > resumed.IssueDate)
            {
                // Resumed on a later day: dated today now rather than materialised twice (the commit would re-date it anyway). Never back.
                await db.Issuances.Where(i => i.Id == resumed.Id)
                    .ExecuteUpdateAsync(u => u.SetProperty(i => i.IssueDate, resumedOn).SetProperty(i => i.RedatedAt, (DateTimeOffset?)now), ct);
            }

            await transaction.CommitAsync(ct);
            return new(resumed.Id, null);
        }

        if (prebill.State == (document == SeriesDocument.Invoice ? PrebillState.Invoiced : PrebillState.DraftIssued)
            && await db.Issuances.AsNoTracking().Where(i => i.PrebillId == prebillId && i.RequestId == requestId && i.State == IssuanceState.Done)
                .Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct) is { } done)
        {
            return new(done, null, Issued: true);
        }

        if (prebill.State != (fromDrafts ? PrebillState.DraftIssued : PrebillStates.ForwardedFor(document)))
        {
            return new(null, "invalid-state");
        }

        // Invoices from Draft Invoices (plan step 4d): the live Drafts' Issuance, whose amounts the Invoices reuse (one per Pre-bill).
        Guid? amountsFrom = null;
        if (fromDrafts)
        {
            var live = await db.DraftInvoices.AsNoTracking()
                .Where(d => d.PrebillId == prebillId && (d.State == DraftInvoiceState.AwaitingApproval || d.State == DraftInvoiceState.Approved))
                .Select(d => new { d.Id, d.IssuanceId, d.State }).ToListAsync(ct);
            var sources = live.Select(d => d.IssuanceId).Distinct().ToList();
            if (sources.Count != 1)
            {
                return new(null, "invalid-state");
            }

            // Unlocked, before the Pre-bill goes Emitindo: a bulk request refuses an unapproved Pre-bill here, without an Issuance or a
            // trip through Emitindo; the commit checks again under the Drafts' locks and stays the authority. A Draft the issuer confirmed
            // issuing without approval (Emitir mesmo assim, §3.4.6) does not refuse it.
            var confirmed = unit.ConfirmedUnapproved();
            if (live.Any(d => d.State != DraftInvoiceState.Approved && !confirmed.Contains(d.Id)) && (await settings.GetAsync(ct)).Boolean(InvoiceSettings.DraftApprovalRequired))
            {
                return new(null, DraftNotApproved);
            }

            amountsFrom = sources[0];
        }

        if (prebill.Version != unit.PrebillVersion)
        {
            return new(null, "stale"); // recalled, edited or forwarded again since the issue was asked
        }

        var totals = await db.PrebillTotals.AsNoTracking().FirstOrDefaultAsync(t => t.PrebillId == prebillId, ct);
        if (totals is { Recalculating: true })
        {
            return new(null, "recalculating");
        }

        if (await db.PrebillPayorTotals.AnyAsync(t => t.PrebillId == prebillId && t.SplitStored, ct))
        {
            return new(null, "legacy-split");
        }

        if (document == SeriesDocument.Invoice && !fromDrafts && PrebillSnapshot.DraftRequired(prebill.Snapshot))
        {
            return new(null, DraftRequired); // its arrangement asks for a Draft Invoice first (§3.1; written by plan step 3c)
        }

        await PrebillLocks.SectionsAsync(db, prebillId, await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).Select(s => s.Position).ToListAsync(ct), ct);
        var issueDate = (await businessDays.GetAsync(ct)).DayOf(now);
        var issuance = Issuance.Start(prebillId, requestId, document, issueDate, user, now, attempt, amountsFrom);
        db.Issuances.Add(issuance);
        prebill.StartIssue(document, fromDrafts);
        await db.SaveChangesAsync(ct);
        db.PrebillEvents.Add(PrebillEvent.Record(prebillId, PrebillEventKind.Issuing, user, now, prebill.Version, null,
            JsonSerializer.Serialize(new { issuanceId = issuance.Id, requestId, document = document.ToString(), fromDrafts })));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(issuance.Id, null);
    }

    /// <summary>The Pre-bill's <c>ApprovalSkipped</c> detail: the Issuance and the Drafts' numbers that fit, then how many more.</summary>
    internal static string SkippedDetail(Guid issuanceId, IReadOnlyList<string> drafts)
    {
        for (var kept = drafts.Count; ; kept--)
        {
            var json = JsonSerializer.Serialize(new { issuanceId, drafts = drafts.Take(kept), more = drafts.Count - kept });
            if (json.Length <= PrebillEventDetailMax || kept == 0)
            {
                return json;
            }
        }
    }

    /// <summary>What the commit writes: one per Payor, in Payor order, each with its billing office, and the series choice.</summary>
    private sealed record Prepared(string? Refusal, string Currency, IReadOnlyList<DraftInvoiceData> Drafts, string? Detail = null)
    {
        public static Prepared Refused(string code, string? detail = null) => new(code, "", [], detail);
    }

    /// <summary>Steps 3-5: the Issuance's rows written (chunks of <see cref="RowBatch"/>), then each Payor's document data with its due date.</summary>
    private async Task<Prepared> MaterialiseAsync(Guid issuanceId, IssueRequestUnit unit, int attempt, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var prebillId = unit.PrebillId;
        var prebill = await db.Prebills.AsNoTracking().FirstAsync(p => p.Id == prebillId, ct);
        var issuance = await db.Issuances.AsNoTracking().FirstAsync(i => i.Id == issuanceId, ct);
        if (issuance.AmountsIssuanceId is { } source)
        {
            return await FromDraftsAsync(issuance, source, prebill, unit, ct);
        }

        var now = clock.Now;
        var payors = await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == prebillId).OrderBy(t => t.PayorPosition).ToListAsync(ct);
        if (payors.Count == 0)
        {
            return Prepared.Refused("no-payors");
        }

        var sections = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).OrderBy(s => s.Position)
            .Select(s => new { s.MatterId, s.Position, s.FeesGross, s.Discounts, s.Expenses }).ToListAsync(ct);
        if (sections.Any(s => s.Expenses != 0m))
        {
            return Prepared.Refused("expenses-not-supported"); // expenses are designed in, not built (prebill-review §3.12)
        }

        var lines = (await db.PrebillDiscounts.AsNoTracking().Where(d => d.PrebillId == prebillId).ToListAsync(ct)).ToLookup(d => d.MatterId);
        var gross = new decimal[payors.Count];
        var discounts = new decimal[payors.Count];
        var pending = 0;
        foreach (var section in sections)
        {
            var parts = PrebillPayorSplit.Itemised(section.FeesGross, [.. lines[section.MatterId]], payors);
            for (var p = 0; p < payors.Count; p++)
            {
                var (g, ds) = parts[p];
                var d = ds.Sum(x => x.Amount);
                gross[p] += g;
                discounts[p] += d;
                if (g == 0m && d == 0m && ds.Count == 0)
                {
                    continue;
                }

                db.IssuanceAmounts.Add(IssuanceAmount.Create(issuanceId, payors[p].PayorId, payors[p].PayorPosition, section.MatterId, section.Position, nameof(LegalDesk.Modules.Billing.Contracts.ItemKind.Fees), g, d, now));
                foreach (var (line, amount) in ds)
                {
                    db.IssuanceDiscounts.Add(IssuanceDiscount.Create(issuanceId, payors[p].PayorPosition, section.Position, line, amount, now));
                    pending++;
                }

                if (++pending >= RowBatch)
                {
                    await SaveRowsAsync(issuanceId, prebillId, attempt, ct);
                    pending = 0;
                }
            }
        }

        foreach (var rate in await db.PrebillExchangeRates.AsNoTracking().Where(r => r.PrebillId == prebillId).ToListAsync(ct))
        {
            db.IssuanceExchangeRates.Add(IssuanceExchangeRate.Kept(issuanceId, rate, now));
        }

        await SaveRowsAsync(issuanceId, prebillId, attempt, ct);

        // The Issuance must say what the Pre-bill says, to the cent: both are SplitSection of the same stored rows (§3.4.2).
        for (var p = 0; p < payors.Count; p++)
        {
            var net = gross[p] - discounts[p];
            if (gross[p] != payors[p].Gross || discounts[p] != payors[p].Discounts
                || (payors[p].PayorRate is { } rate ? PrebillConversion.PayorNet(net, rate) : (decimal?)null) != payors[p].NetInPayorCurrency)
            {
                log.LogError("Issuance {Issuance} of Pre-bill {Prebill}: Payor {Position} splits to {Gross}/{Discounts}, its stored total is {StoredGross}/{StoredDiscounts}.",
                    issuanceId, prebillId, payors[p].PayorPosition, gross[p], discounts[p], payors[p].Gross, payors[p].Discounts);
                return Prepared.Refused("amounts-mismatch");
            }

            if (net < 0m)
            {
                return Prepared.Refused("net-not-positive"); // O7 (a): zero is issued, a negative net never
            }
        }

        // Each Payor's billing office (frozen per Payor at generation, §3.3), its calendar and the Payment Terms (§3.5 "For Issuance");
        // the dialog's preview reads the same.
        var offices = payors.Select(p => IssueTerms.OfficeOf(p, prebill)).ToList();
        if (offices.Any(o => o is null))
        {
            return Prepared.Refused(IssueTerms.NoBillingOffice);
        }

        var dates = await IssueTerms.LoadAsync(db, businessDays, settings, prebill, offices, issuance.DatedAt, ct);

        var typed = ReadDueDates(unit.DueDates);

        // The Payors' data frozen at issue (§3.2): the snapshot's Payor, the Person as of today, its address and contacts.
        var people = payors.Select(p => p.PersonId).OfType<Guid>().ToList();
        var snapshotPayors = payors.ToDictionary(p => p.PayorPosition, p => PrebillSnapshot.PayorAt(prebill.Snapshot, p.PayorPosition));
        var contactPeople = snapshotPayors.Values.SelectMany(ContactPeople).ToList();
        var found = await persons.GetAsync([.. people.Concat(contactPeople).Distinct()], ct);
        var addresses = await persons.AddressesAsync(people, ct);
        var drafts = new List<DraftInvoiceData>(payors.Count);
        for (var p = 0; p < payors.Count; p++)
        {
            var payor = payors[p];
            var snap = snapshotPayors[payor.PayorPosition];
            if (payor.PersonId is not { } personId || !found.TryGetValue(personId, out var person))
            {
                return Prepared.Refused("payor-without-address");
            }

            var own = addresses.GetValueOrDefault(personId) ?? [];
            var addressId = GuidOf(snap?["addressId"]);
            var address = own.FirstOrDefault(a => a.Id == addressId) ?? own.FirstOrDefault(a => a.Main) ?? own.FirstOrDefault();
            if (address is null)
            {
                return Prepared.Refused("payor-without-address");
            }

            var officeId = offices[p]!.Value;
            var rule = dates.For(payor.PayorId, payor.PayorCurrency ?? prebill.Currency, officeId);
            var (due, terms, origin, days) = (rule.DueDate, rule.Terms, rule.Origin, rule.DefaultDays);
            if (typed.TryGetValue(payor.PayorPosition, out var chosen))
            {
                if (chosen < issuance.IssueDate)
                {
                    return Prepared.Refused("due-date-before-issue");
                }

                due = chosen;
                origin = "Typed";
            }

            var addressee = new JsonObject
            {
                ["payor"] = snap,
                ["person"] = new JsonObject { ["id"] = person.Id, ["kind"] = person.Kind, ["name"] = person.Name, ["taxId"] = person.TaxId },
                ["address"] = new JsonObject { ["id"] = address.Id, ["label"] = address.Label },
                ["contacts"] = new JsonArray([.. ContactPeople(snap).Take(20).Select(c => (JsonNode)new JsonObject
                {
                    ["personId"] = c,
                    ["name"] = found.GetValueOrDefault(c)?.Name,
                    ["email"] = found.GetValueOrDefault(c)?.Email,
                })]),
                ["paymentTerms"] = new JsonObject
                {
                    ["origin"] = origin,
                    ["summary"] = PaymentTermsCodec.Summary(terms),
                    ["defaultDays"] = days,
                },
            };
            var json = addressee.ToJsonString();
            if (json.Length > DraftInvoice.AddresseeMaxLength)
            {
                addressee.Remove("contacts");
                json = addressee.ToJsonString();
            }

            drafts.Add(new DraftInvoiceData(issuanceId, prebillId, prebill.Number, prebill.ArrangementId, prebill.ClientId, officeId, payor.PayorId, payor.PayorPosition,
                personId, person.Name, prebill.BillingAttorneyId, issuance.IssueDate, due, null, prebill.Currency, gross[p], discounts[p], payor.PayorCurrency,
                payor.PayorRate, json));
        }

        return new Prepared(null, prebill.Currency, drafts);
    }

    /// <summary>
    /// Steps 4-5 for Invoices from Draft Invoices with the rates kept (§3.4, plan step 4d): no amount is computed or written; each live
    /// Draft gives its Payor's Invoice its office, amounts, Payor currency and rate and frozen addressee, under the Drafts' Issuance
    /// (<paramref name="source"/>), and a due date computed again from the unit's issue date (§3.5).
    /// </summary>
    private async Task<Prepared> FromDraftsAsync(Issuance issuance, Guid source, Prebill prebill, IssueRequestUnit unit, CancellationToken ct)
    {
        var drafts = await db.DraftInvoices.AsNoTracking()
            .Where(d => d.PrebillId == prebill.Id && (d.State == DraftInvoiceState.AwaitingApproval || d.State == DraftInvoiceState.Approved))
            .OrderBy(d => d.PayorPosition).ToListAsync(ct);
        if (drafts.Count == 0 || drafts.Any(d => d.IssuanceId != source))
        {
            return Prepared.Refused("invalid-state");
        }

        var dates = await IssueTerms.LoadAsync(db, businessDays, settings, prebill, drafts.Select(d => (Guid?)d.OfficeId), issuance.DatedAt, ct);
        var typed = ReadDueDates(unit.DueDates);
        var data = new List<DraftInvoiceData>(drafts.Count);
        foreach (var d in drafts)
        {
            var rule = dates.For(d.PayorId, d.PayorCurrency ?? d.Currency, d.OfficeId);
            var (due, origin) = (rule.DueDate, rule.Origin);
            if (typed.TryGetValue(d.PayorPosition, out var chosen))
            {
                if (chosen < issuance.IssueDate)
                {
                    return Prepared.Refused("due-date-before-issue");
                }

                (due, origin) = (chosen, "Typed");
            }

            // The Draft's frozen Payor data, as approved; only its payment terms follow the Invoice's own due date.
            var addressee = JsonNode.Parse(d.Addressee) as JsonObject ?? [];
            addressee["paymentTerms"] = new JsonObject
            {
                ["origin"] = origin,
                ["summary"] = PaymentTermsCodec.Summary(rule.Terms),
                ["defaultDays"] = rule.DefaultDays,
            };
            // The new terms' summary may be longer than the Draft's: the same guard as at the Draft's issue (contacts go first).
            var json = addressee.ToJsonString();
            if (json.Length > DraftInvoice.AddresseeMaxLength)
            {
                addressee.Remove("contacts");
                json = addressee.ToJsonString();
            }

            data.Add(new DraftInvoiceData(source, prebill.Id, d.PrebillNumber, d.ArrangementId, d.ClientId, d.OfficeId, d.PayorId, d.PayorPosition, d.PersonId,
                d.PayorName, d.BillingAttorneyId, issuance.IssueDate, due, null, d.Currency, d.Gross, d.Discounts, d.PayorCurrency, d.PayorRate, json));
        }

        return new Prepared(null, drafts[0].Currency, data);
    }

    /// <param name="RedateTo">With <see cref="IssueDateChanged"/>: the day the unit must be dated to commit (never earlier than its date).</param>
    /// <param name="DatedOn">With <see cref="IssueDateChanged"/>: the day the unit is dated now.</param>
    private sealed record Committed(string? Refusal, IReadOnlyList<(long Number, Guid SeriesId)> Numbers, DateOnly? RedateTo = null, DateOnly? DatedOn = null);

    /// <summary>
    /// Step 6, the only transaction that matters (levels 2, 3, 8, 9 in that order; ≤ 1 s): the state and generation checked again under
    /// their locks, the numbers taken, the documents inserted with them. A refusal rolls back the counter with everything else.
    /// </summary>
    private async Task<Committed> CommitAsync(IssueRequestUnit unit, Guid issuanceId, Prepared prepared, string user, int attempt, CancellationToken ct)
    {
        var prebillId = unit.PrebillId;
        await AtAsync(IssueCheckpoint.BeforeCommit, prebillId);
        // Emitir mesmo assim (§3.4.6): whether the issuer still holds both Permissions with the request's Active Profile, read before any
        // lock (an Identity read, like an Export's, ADR-0048 §8) and decided under the Drafts' locks, only if a Draft is actually skipped.
        var mayStillSkip = true;
        if (unit.UnapprovedConfirmed is not null)
        {
            var snapshot = unit.IssuerProfileId is { } profileId ? await access.AsProfileAsync(user, profileId, ct) : null;
            mayStillSkip = snapshot is not null && snapshot.Has(Permissions.InvoicesIssue) && snapshot.Has(Permissions.InvoicesIssueUnapproved);
        }

        db.ChangeTracker.Clear();
        var tenantCalendar = await businessDays.GetAsync(ct); // before any lock: cached, but never read while the series is held
        var approvalRequired = (await settings.GetAsync(ct)).Boolean(InvoiceSettings.DraftApprovalRequired);
        // The billing offices as printed (invoices.md §3.8.2 Issuer), read before any lock and frozen on each document in this commit.
        var officeById = (await officeLocations.ListOfficesAsync(ct)).ToDictionary(o => o.Id);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await PrebillLocks.HeaderAsync(db, prebillId, ct);
        var prebill = await db.Prebills.FirstAsync(p => p.Id == prebillId, ct);
        var issuance = await db.Issuances.FirstAsync(i => i.Id == issuanceId, ct);
        if (issuance.RunAttempt > attempt)
        {
            // A newer run resumed this unit (its stamp is written under the header, which this transaction now holds): stop before any
            // state check, whatever the newer run has done since (§3.4.3 item i).
            throw new IssueFencedException(issuanceId, attempt);
        }

        if (prebill.State != PrebillState.Issuing || issuance.State != IssuanceState.Preparing)
        {
            return new("invalid-state", []);
        }

        // The previous act's item status must be applied before this one starts the next generation (§3.4.1). Nothing issues a Pre-bill
        // twice today, so this only guards the order once the Invoice cancels (step 7) start generations of their own.
        if (prebill.ItemsMarking)
        {
            return new(ItemsStillMarking, []);
        }

        // Level 2a (§3.4 step 6, plan step 4d): the live Draft Invoices it issues from, in number order, each re-checked under its lock,
        // which closes the race with Desfazer aprovação (PR §3.8.8 "Approval against issue").
        List<DraftInvoice> sourceDrafts = [];
        List<DraftInvoice> skipped = []; // invoiced still awaiting the approval the Tenant requires: confirmed by the issuer (§3.4.6)
        if (issuance.AmountsIssuanceId is not null)
        {
            await PrebillLocks.DraftsAsync(db, prebillId, ct);
            sourceDrafts = await db.DraftInvoices.Where(d => d.PrebillId == prebillId && d.State != DraftInvoiceState.Canceled && d.State != DraftInvoiceState.Invoiced)
                .OrderBy(d => d.PayorPosition).ToListAsync(ct);
            // Structural, not only by the state machine: every Draft is of the Issuance whose amounts it issues.
            if (sourceDrafts.Count != prepared.Drafts.Count || sourceDrafts.Any(d => d.IssuanceId != issuance.AmountsIssuanceId)
                || sourceDrafts.Select(d => d.PayorPosition).Order().SequenceEqual(prepared.Drafts.Select(d => d.PayorPosition).Order()) is false)
            {
                return new("invalid-state", []);
            }

            if (approvalRequired)
            {
                // Every Draft not Aprovada under its lock must be one the issuer confirmed (Emitir mesmo assim, §3.4.6); a Draft whose
                // approval was undone after the confirmation was never shown to them, so it refuses the unit.
                var confirmed = unit.ConfirmedUnapproved();
                skipped = sourceDrafts.Where(d => d.State != DraftInvoiceState.Approved).ToList();
                if (skipped.Any(d => !confirmed.Contains(d.Id)))
                {
                    return new(DraftNotApproved, []);
                }

                // The confirmed list alone never skips approval: the issuer must still hold the Permission. Nothing skipped (every named
                // Draft approved since), nothing to check.
                if (skipped.Count > 0 && !mayStillSkip)
                {
                    return new(PermissionLost, []);
                }
            }
        }

        await PrebillLocks.SectionsAsync(db, prebillId, await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).Select(s => s.Position).ToListAsync(ct), ct);
        await PrebillLocks.TotalsAsync(db, prebillId, ct);
        if (await db.PrebillTotals.AsNoTracking().AnyAsync(t => t.PrebillId == prebillId && t.RespreadGeneration != t.CleanGeneration, ct))
        {
            return new("recalculating", []);
        }

        // The Issuance's row, after the totals and before the series (§3.4.3 item i): only the run stamped on it commits, and an older
        // run's chunk of rows waits for this transaction, then finds the Issuance no longer preparing.
        await FenceAsync(issuanceId, attempt, ct);

        if (!await RowsMatchAsync(prebillId, issuance.AmountsId, prepared, ct, everyPayor: issuance.AmountsIssuanceId is not null))
        {
            return new("amounts-mismatch", []);
        }

        await AtAsync(IssueCheckpoint.BeforeTake, prebillId);
        var now = clock.Now;
        var document = issuance.Document;
        // The Series Kind (§3.3): for an Invoice by the Pre-bill's currency against the Functional Currency, then fees (expenses are refused
        // before this, expenses-not-supported); every Payor of the unit takes the same kind, so each office locks one series row.
        var choice = new SeriesChoiceInput(document, prepared.Currency, BillingArrangement.DefaultCurrency, true, false, []);
        // Each Payor's document in its own office's series (§3.3; SISJURI pd_multipayer numbers a Payor billed from another office in that
        // office's series): one take per office, consecutive numbers in Payor order within it, the series rows locked in office order (level
        // 9, "(office, document, kind)"), all in this one transaction, so a refusal of any office rolls back every counter.
        var (numbers, seriesOf, refusal) = await PrebillLocks.GuardAsync(() =>
            InvoiceNumbering.TakeManyAsync(db, prepared.Drafts.Select(d => d.OfficeId).ToList(), choice, user, now, ct));
        if (refusal is not null)
        {
            return new(refusal.Code, []);
        }

        await AtAsync(IssueCheckpoint.AfterTake, prebillId);

        // Chronological per series (§3.3, §3.4.3 item ii), whatever each worker's clock says: holding every series row this unit numbers
        // in, the unit's date must be at least the latest date any of them was numbered on (written by the take, below), today by this
        // worker's clock and today by the database's clock (one clock for every worker, so a worker running behind never dates an
        // Invoice into the previous month, §3.4.4). Earlier: rolled back (no number kept), re-dated forward and run again. A date ahead
        // of the clocks (a faster worker's start) is kept: never dated back.
        var databaseNow = await databaseClock.NowAsync(db, ct);
        var databaseToday = tenantCalendar.DayOf(databaseNow);
        var required = seriesOf.Select(x => x.LastIssueDate).Append(tenantCalendar.DayOf(clock.Now)).Append(databaseToday).OfType<DateOnly>().Max();
        var dated = issuance.IssueDate > required ? issuance.IssueDate : required;
        // Bounded above by the database's clock too (§3.4.4): a date later than the database's day a few minutes from now (a worker or
        // series slightly ahead just before midnight) never reaches a series, so a fast worker can't push an office's series into
        // tomorrow, or into the next month, while the database is still on today.
        if (dated > tenantCalendar.DayOf(databaseNow + ClockAheadTolerance))
        {
            log.LogError("Issuance {Issuance} of Pre-bill {Prebill}: dated {Dated}, past the database's day 5 minutes from now (this worker's clock runs ahead).", issuanceId, prebillId, dated);
            return new(ClockAhead, []);
        }

        if (issuance.IssueDate < required)
        {
            return new(IssueDateChanged, [], required, issuance.IssueDate);
        }

        foreach (var series in seriesOf.Distinct())
        {
            series.Dated(issuance.IssueDate);
        }

        // The day the unit was first dated (its start), when a re-date moved it: shown in the Pre-bill's history (§3.4.3 item ii).
        DateOnly? redatedFrom = issuance.RedatedAt is null ? null : tenantCalendar.DayOf(issuance.CreatedAt);

        var documents = new List<(Guid Id, long Number)>(prepared.Drafts.Count);
        var printed = new List<(Guid Owner, string Addressee, DateOnly IssueDate)>(prepared.Drafts.Count);
        if (document == SeriesDocument.Invoice)
        {
            var invoices = prepared.Drafts.Select((d, i) => Invoice.Issue(d, numbers[i], seriesOf[i].Prefix, seriesOf[i].Id, seriesOf[i].Kind, user, now)).ToList();
            foreach (var invoice in invoices)
            {
                invoice.FreezeIssuer(InvoicePrintModelBuilder.IssuerJson(officeById.GetValueOrDefault(invoice.OfficeId), invoice.OfficeId));
                printed.Add((invoice.Id, invoice.Addressee, invoice.IssueDate));
            }

            db.Invoices.AddRange(invoices);
            documents.AddRange(invoices.Select(x => (x.Id, x.Number)));
            var byPosition = invoices.ToDictionary(x => x.PayorPosition);
            foreach (var draft in sourceDrafts)
            {
                // Faturada, pointing to its Payor's Invoice (plan step 4d).
                var replacing = byPosition[draft.PayorPosition];
                draft.Invoiced(replacing.Id);
                db.InvoiceEvents.Add(InvoiceEvent.Record(draft.Id, SeriesDocument.Draft, InvoiceEventKind.Invoiced, user, now, null,
                    JsonSerializer.Serialize(new { issuanceId, invoiceId = replacing.Id, number = replacing.Number })));
                if (skipped.Contains(draft))
                {
                    db.InvoiceEvents.Add(InvoiceEvent.Record(draft.Id, SeriesDocument.Draft, InvoiceEventKind.ApprovalSkipped, user, now, null,
                        JsonSerializer.Serialize(new { issuanceId, invoiceId = replacing.Id, number = replacing.Number })));
                }
            }
            await InvoicedEffectsAsync(prebill, user, now, ct);
            prebill.InvoicesIssued();
            // Its Time Entries → Billed after the commit, by Time & Expense (§3.4 step 7, §3.4.1): the next generation and its message,
            // in this transaction. They point to the Issuance's first Invoice by number (SISJURI TIME_SHEET_FATURA keeps one per Payor).
            var generation = prebill.StartItemStatus();
            var first = invoices.MinBy(x => x.Number)!;
            db.Outbox.Add(OutboxMessage.Create(PrebillItemStatus.Kind,
                new PrebillItemStatus(prebillId, generation, PrebillItemTargets.Billed, first.Id).ToJson(), now));
        }
        else
        {
            var drafts = prepared.Drafts.Select((d, i) => DraftInvoice.Issue(d, numbers[i], seriesOf[i].Prefix, seriesOf[i].Id, user, now)).ToList();
            foreach (var draft in drafts)
            {
                draft.FreezeIssuer(InvoicePrintModelBuilder.IssuerJson(officeById.GetValueOrDefault(draft.OfficeId), draft.OfficeId));
                printed.Add((draft.Id, draft.Addressee, draft.IssueDate));
            }

            db.DraftInvoices.AddRange(drafts);
            documents.AddRange(drafts.Select(x => (x.Id, x.Number)));
            prebill.DraftsIssued();
        }

        foreach (var (id, number) in documents)
        {
            db.InvoiceEvents.Add(InvoiceEvent.Record(id, document, InvoiceEventKind.Issued, user, now, null,
                JsonSerializer.Serialize(new { issuanceId, prebillId, number, ratesUpdated = false, fromDrafts = issuance.AmountsIssuanceId is not null })));
        }

        issuance.Done(now);

        // The unit's outcome and the request's counts go with the Drafts: committed together or not at all. Issued wins over a refusal
        // another run may have written meanwhile (the numbers exist); the counts are recomputed from the units.
        var issuedUnit = await db.IssueRequestUnits.FirstAsync(u => u.RequestId == unit.RequestId && u.Seq == unit.Seq, ct);
        var taken = numbers.Select((n, i) => (n, seriesOf[i].Id)).ToList();
        var (firstNumber, lastNumber) = InvoiceNumbering.Range(taken);
        issuedUnit.Issued(issuanceId, firstNumber, lastNumber);
        await db.SaveChangesAsync(ct);
        await PrebillLocks.GuardAsync(async () =>
        {
            await PrebillLocks.OracleWaitAsync(db, "ISSUE_REQUEST", unit.RequestId, ct); // §3.4.3 item v: a wait here is busy after 5 s
            await RecountAsync(unit.RequestId, ct);
            return 0;
        });
        var kind = document == SeriesDocument.Invoice ? PrebillEventKind.InvoicesIssued : PrebillEventKind.DraftsIssued;
        db.PrebillEvents.Add(PrebillEvent.Record(prebillId, kind, user, now, prebill.Version, null,
            JsonSerializer.Serialize(new
            {
                issuanceId,
                numbers,
                seriesId = seriesOf[0].Id,
                seriesIds = seriesOf.Select(x => x.Id).Distinct(),
                ratesUpdated = false,
                issueDate = issuance.IssueDate,
                redatedFrom,
            })));
        if (skipped.Count > 0)
        {
            // Who issued without the Client's approval, and which Drafts (§3.4.6), as the confirmation names them (prefix and number);
            // each Draft's own ApprovalSkipped event has its id. Past the detail's 2,000 characters the rest is counted (`more`).
            db.PrebillEvents.Add(PrebillEvent.Record(prebillId, PrebillEventKind.ApprovalSkipped, user, now, prebill.Version, null,
                SkippedDetail(issuanceId, skipped.Select(d => (d.Prefix ?? "") + d.Number.ToString(CultureInfo.InvariantCulture)).ToList())));
        }

        await db.SaveChangesAsync(ct);
        // Each document's files and their jobs, in this transaction (invoices.md §3.8.4 "Rows first"): committed with the numbers or not at all.
        await InvoiceDocumentService.QueueAtIssueAsync(db, jobs, transaction, printed, document, user, now, ct);
        await AtAsync(IssueCheckpoint.AfterSave, prebillId);
        await transaction.CommitAsync(ct);
        await AtAsync(IssueCheckpoint.AfterCommit, prebillId);
        return new(null, taken);
    }

    /// <summary>
    /// What invoicing a Pre-bill settles, in the commit (§3.4 step 6): its Fixed-fee Instalments and its Minimum and Excess Periods →
    /// <i>Billed</i>, and one Cap Ledger <c>Consume</c> per arrangement and currency for its net reservation (billing-methods-m3.md §7 q4
    /// (a): it moves neither the reserved amount nor the remaining). No arrangement lock (level 1): while the Pre-bill is <i>Emitindo</i>
    /// only it changes these rows (an instalment on a Pre-bill is locked, a period on one is not offered, its ledger rows are its own),
    /// and the instalments' version makes a stale arrangement save conflict. A handful of rows, by index.
    /// </summary>
    private async Task InvoicedEffectsAsync(Prebill prebill, string user, DateTimeOffset now, CancellationToken ct)
    {
        var prebillId = prebill.Id;
        // Its instalments are those its lines hold (unique (prebill_id, source_id)), among its arrangement's few on a Pre-bill (emission puts
        // only the Pre-bill's own arrangement's instalments on it).
        var instalments = await db.Instalments
            .Where(i => i.ArrangementId == prebill.ArrangementId && i.Status == InstalmentStatus.OnPrebill
                && db.PrebillLines.Any(l => l.PrebillId == prebillId && l.SourceId == i.Id))
            .ToListAsync(ct);
        foreach (var instalment in instalments)
        {
            instalment.MarkBilled(prebill.Id, user, now);
        }

        foreach (var period in await db.BillingPeriods.Where(p => p.PrebillId == prebillId && p.State == BillingPeriodState.OnPrebill).ToListAsync(ct))
        {
            period.MarkBilled(now);
        }

        var reserved = await db.CapLedger.AsNoTracking()
            .Where(e => e.PrebillId == prebillId && (e.Kind == CapLedgerKind.Reserve || e.Kind == CapLedgerKind.Release))
            .GroupBy(e => new { e.ArrangementId, e.Currency }).Select(g => new { g.Key.ArrangementId, g.Key.Currency, Net = g.Sum(e => e.Amount) })
            .ToListAsync(ct);
        foreach (var group in reserved.Where(g => g.Net != 0m).OrderBy(g => g.ArrangementId).ThenBy(g => g.Currency, StringComparer.Ordinal))
        {
            db.CapLedger.Add(CapLedgerEntry.Create(group.ArrangementId, prebillId, CapLedgerKind.Consume, group.Net, group.Currency, user, now));
        }
    }

    /// <summary>
    /// Under the Pre-bill's locks, the Issuance's stored rows say what the Drafts will: per Payor, the sums of its amounts and of its
    /// discount lines equal the Draft's gross and discounts, and there is one rate row per Pre-bill rate. A run that outlived its lease and
    /// wrote over a resumed one's rows is refused here instead of issuing totals its rows don't back (§3.4.2). Four short queries.
    /// </summary>
    private async Task<bool> RowsMatchAsync(Guid prebillId, Guid issuanceId, Prepared prepared, CancellationToken ct, bool everyPayor = false)
    {
        var amounts = (await db.IssuanceAmounts.AsNoTracking().Where(a => a.IssuanceId == issuanceId).GroupBy(a => a.PayorPosition)
            .Select(g => new { Position = g.Key, Gross = g.Sum(a => a.Gross), Discounts = g.Sum(a => a.Discounts) }).ToListAsync(ct)).ToDictionary(a => a.Position);
        var lines = (await db.IssuanceDiscounts.AsNoTracking().Where(d => d.IssuanceId == issuanceId).GroupBy(d => d.PayorPosition)
            .Select(g => new { Position = g.Key, Amount = g.Sum(d => d.Amount) }).ToListAsync(ct)).ToDictionary(d => d.Position, d => d.Amount);
        var rates = await db.IssuanceExchangeRates.AsNoTracking().CountAsync(r => r.IssuanceId == issuanceId, ct);
        var expectedRates = await db.PrebillExchangeRates.AsNoTracking().CountAsync(r => r.PrebillId == prebillId, ct);
        // Each issued Payor's totals are its rows'; from Drafts (everyPayor), also no Payor with rows in the Drafts' Issuance is left
        // without its live Draft.
        var positions = prepared.Drafts.Select(d => d.PayorPosition).ToHashSet();
        var match = rates == expectedRates && (!everyPayor || amounts.Keys.All(positions.Contains)) && prepared.Drafts.All(d =>
            (amounts.TryGetValue(d.PayorPosition, out var a) ? (a.Gross, a.Discounts) : (0m, 0m)) == (d.Gross, d.Discounts)
            && lines.GetValueOrDefault(d.PayorPosition) == d.Discounts);
        if (!match)
        {
            log.LogError("Issuance {Issuance} of Pre-bill {Prebill}: its stored rows don't match the Drafts' totals at commit.", issuanceId, prebillId);
        }

        return match;
    }

    /// <summary>
    /// A refused or failed unit: the Pre-bill back to <i>Encaminhada para minuta</i>, the Issuance <c>failed</c> without its rows; no
    /// number. A run older than the one stamped on the Issuance stops instead (<see cref="IssueFencedException"/>): the newer run owns it.
    /// The Issuance's row is taken before its rows are deleted (as the resume does): a chunk another run is still writing commits first,
    /// and its rows are deleted with the others, so a failed Issuance never keeps rows. Oracle waits at most 5 s there (<c>busy</c>).
    /// </summary>
    private async Task FailAsync(Guid prebillId, Guid issuanceId, string code, string user, int attempt, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await PrebillLocks.HeaderAsync(db, prebillId, ct);
        await PrebillLocks.GuardAsync(async () =>
        {
            await PrebillLocks.OracleWaitAsync(db, "ISSUANCE", issuanceId, ct);
            return await db.Issuances.Where(i => i.Id == issuanceId).ExecuteUpdateAsync(u => u.SetProperty(i => i.RunAttempt, i => i.RunAttempt), ct);
        });
        await AtAsync(IssueCheckpoint.FailLocked, prebillId);
        var prebill = await db.Prebills.FirstAsync(p => p.Id == prebillId, ct);
        var issuance = await db.Issuances.FirstAsync(i => i.Id == issuanceId, ct);
        if (issuance.State != IssuanceState.Preparing)
        {
            return;
        }

        if (issuance.RunAttempt > attempt)
        {
            throw new IssueFencedException(issuanceId, attempt);
        }

        await DeleteRowsAsync(issuanceId, ct);
        var now = clock.Now;
        issuance.Fail(code, now);
        if (prebill.State == PrebillState.Issuing)
        {
            prebill.IssueFailed(issuance.Document, issuance.AmountsIssuanceId is not null);
        }

        await db.SaveChangesAsync(ct);
        db.PrebillEvents.Add(PrebillEvent.Record(prebillId, PrebillEventKind.IssueFailed, user, now, prebill.Version, code,
            JsonSerializer.Serialize(new { issuanceId, code })));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>
    /// Locks the Issuance's row if this run still owns it and it is still being prepared; else this run is an older one that outlived its
    /// lease, and it stops (<see cref="IssueFencedException"/>). Oracle waits at most 5 s (<c>busy</c>), as every lock of the job.
    /// </summary>
    private async Task FenceAsync(Guid issuanceId, int attempt, CancellationToken ct)
    {
        var owned = await PrebillLocks.GuardAsync(async () =>
        {
            await PrebillLocks.LockTimeoutAsync(db, ct);
            await PrebillLocks.OracleWaitAsync(db, "ISSUANCE", issuanceId, ct);
            return await db.Issuances.Where(i => i.Id == issuanceId && i.RunAttempt == attempt && i.State == IssuanceState.Preparing)
                .ExecuteUpdateAsync(u => u.SetProperty(i => i.RunAttempt, i => i.RunAttempt), ct);
        });
        if (owned == 0)
        {
            throw new IssueFencedException(issuanceId, attempt);
        }
    }

    /// <summary>
    /// Step 3's pending rows, in one transaction with the fence (<see cref="FenceAsync"/>): an older run never adds rows to an Issuance a
    /// newer run resumed, and none after its commit.
    /// </summary>
    private async Task SaveRowsAsync(Guid issuanceId, Guid prebillId, int attempt, CancellationToken ct)
    {
        await AtAsync(IssueCheckpoint.BeforeRows, prebillId);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await FenceAsync(issuanceId, attempt, ct);
        await db.SaveChangesAsync(ct);
        await AtAsync(IssueCheckpoint.InRows, prebillId);
        await transaction.CommitAsync(ct);
        db.ChangeTracker.Clear();
    }

    /// <summary>
    /// The commit found the unit dated before <paramref name="target"/> (§3.4.3 item ii): under the header and the fence, the Issuance's
    /// rows are deleted and it is dated forward to <paramref name="target"/>, or this worker's today when later; never back. The unit
    /// materialises again, so its due dates follow the new date.
    /// </summary>
    private async Task RedateAsync(Guid prebillId, Guid issuanceId, DateOnly target, int attempt, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var own = (await businessDays.GetAsync(ct)).DayOf(clock.Now);
        var today = own > target ? own : target;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await PrebillLocks.HeaderAsync(db, prebillId, ct);
        await FenceAsync(issuanceId, attempt, ct);
        var issuance = await db.Issuances.FirstAsync(i => i.Id == issuanceId, ct);
        var from = issuance.IssueDate;
        if (today <= from)
        {
            // The commit asks for a later day only (never back); materialising again over the kept rows would double them.
            throw new InvalidOperationException($"Issuance {issuanceId} would be re-dated from {from} to {today}, not later.");
        }

        await DeleteRowsAsync(issuanceId, ct);
        issuance.Redate(today, clock.Now);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        log.LogInformation("Issuance {Issuance} of Pre-bill {Prebill} re-dated from {From} to {To} at its commit.", issuanceId, prebillId, from, today);
    }

    private async Task DeleteRowsAsync(Guid issuanceId, CancellationToken ct)
    {
        await db.IssuanceAmounts.Where(a => a.IssuanceId == issuanceId).ExecuteDeleteAsync(ct);
        await db.IssuanceDiscounts.Where(a => a.IssuanceId == issuanceId).ExecuteDeleteAsync(ct);
        await db.IssuanceExchangeRates.Where(a => a.IssuanceId == issuanceId).ExecuteDeleteAsync(ct);
    }

    /// <summary>The Invoice Contacts' Persons of a snapshot Payor, primary first, as the snapshot lists them.</summary>
    private static IEnumerable<Guid> ContactPeople(JsonNode? payor) =>
        payor?["invoiceContacts"] is JsonArray contacts
            ? contacts.OfType<JsonObject>().OrderByDescending(c => c["primary"]?.GetValue<bool>() == true)
                .Select(c => GuidOf(c["personId"])).OfType<Guid>()
            : [];

    private static Guid? GuidOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && Guid.TryParse(text, out var id) ? id : null;

    /// <summary>The due dates typed per Payor position (<c>{"1":"2027-01-15"}</c>).</summary>
    internal static IReadOnlyDictionary<int, DateOnly> ReadDueDates(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return new Dictionary<int, DateOnly>();
        }

        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
        return map.ToDictionary(e => int.Parse(e.Key, CultureInfo.InvariantCulture), e => DateOnly.ParseExact(e.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture));
    }
}
