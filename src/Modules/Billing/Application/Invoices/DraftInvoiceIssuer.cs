using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>
/// The <c>invoice-issue</c> job (docs/specs/invoices.md §3.4, §3.4.2): runs an <see cref="IssueRequest"/>'s units in order, one Pre-bill
/// each, each succeeding or failing alone. A unit, for Draft Invoices with the Pre-bill's rates kept (plan step 3a):
/// <list type="number">
/// <item><b>Start</b> (levels 2, 3): the Pre-bill <i>Emitindo</i> and an Issuance <c>preparing</c>.</item>
/// <item><b>Materialise</b> (no Pre-bill lock: nothing edits an <i>Emitindo</i> Pre-bill): each section split over the Payors with
/// <see cref="PrebillPayorSplit.Itemised"/>, checked against the stored Payor totals to the cent, written in chunks.</item>
/// <item><b>Due dates</b> per Payor on the billing office's calendar (§3.5).</item>
/// <item><b>Commit</b> (levels 2, 3, 8, 9): state and generation re-checked, numbers taken from the office's draft series
/// (<see cref="InvoiceNumbering.TakeAsync"/>), the Draft Invoices inserted with them, the Pre-bill <i>Minuta emitida</i>.</item>
/// </list>
/// A refusal or a lock timeout (<c>busy</c>) sets the Pre-bill back to <i>Encaminhada para minuta</i> and keeps no number; any other
/// exception is technical and the job runs again, resuming the unit (its <c>preparing</c> rows are deleted and written again). An issued
/// unit's outcome is written in the commit transaction itself, so a run that dies after the commit is never reported refused or not run.
/// </summary>
internal sealed class DraftInvoiceIssuer(
    BillingDbContext db, IPersonDirectory persons, IBusinessDays businessDays, ITenantSettings settings, BillingClock clock,
    ILogger<DraftInvoiceIssuer> log) : IJobHandler
{
    public const string Kind = "invoice-issue";

    /// <summary>Issuance rows saved per <c>SaveChanges</c> (the change tracker is cleared after each; §4 "transactions of ≤ 20,000 rows").</summary>
    public const int RowBatch = 5000;

    /// <summary>The points of the commit a test can hold or fail at (<see cref="AtForTests"/>).</summary>
    internal static class TestPoint
    {
        /// <summary>In the commit transaction, under the Pre-bill's locks, before the series is locked.</summary>
        public const string BeforeTake = "before-take";

        /// <summary>The numbers taken: the series row is locked until the transaction ends.</summary>
        public const string AfterTake = "after-take";

        /// <summary>The counter, the Drafts and the unit's outcome written, not yet committed (a failure here must keep no number).</summary>
        public const string AfterSave = "after-save";

        /// <summary>Committed (a failure here is a run that died after the commit: the retry must report the unit issued).</summary>
        public const string AfterCommit = "after-commit";
    }

    /// <summary>Tests only: called at each <see cref="TestPoint"/> with the Pre-bill's id (filter on it: the hook is process-wide).</summary>
    internal static Func<string, Guid, Task>? AtForTests { get; set; }

    private static Task AtAsync(string point, Guid prebillId) => AtForTests is { } hook ? hook(point, prebillId) : Task.CompletedTask;

    string IJobHandler.Kind => Kind;

    public JobLimits Limits => new(2, TimeSpan.FromHours(2));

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
        foreach (var seq in seqs)
        {
            ct.ThrowIfCancellationRequested();
            db.ChangeTracker.Clear();
            var unit = await db.IssueRequestUnits.FirstAsync(u => u.RequestId == request.Id && u.Seq == seq, ct);
            var (issuanceId, refusal, numbers) = await RunUnitAsync(request.Id, request.RequestedBy, unit, ct);
            db.ChangeTracker.Clear();
            unit = await db.IssueRequestUnits.FirstAsync(u => u.RequestId == request.Id && u.Seq == seq, ct);
            if (unit.Outcome != IssueUnitOutcome.Pending)
            {
                continue; // issued: the commit wrote the outcome and the count with the Drafts
            }

            var current = await db.IssueRequests.FirstAsync(r => r.Id == request.Id, ct);
            if (refusal is null && numbers is [var first, ..])
            {
                unit.Issued(issuanceId!.Value, first, numbers[^1]);
            }
            else
            {
                unit.Refuse(refusal ?? "failed", issuanceId);
            }

            current.Count(unit.Outcome);
            await db.SaveChangesAsync(ct);
        }

        db.ChangeTracker.Clear();
        var done = await db.IssueRequests.FirstAsync(r => r.Id == request.Id, ct);
        done.Finish(clock.Now);
        await db.SaveChangesAsync(ct);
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

        foreach (var unit in await db.IssueRequestUnits.Where(u => u.RequestId == request.Id && u.Outcome == IssueUnitOutcome.Pending).OrderBy(u => u.Seq).ToListAsync(ct))
        {
            var preparing = await db.Issuances.AsNoTracking()
                .Where(i => i.PrebillId == unit.PrebillId && i.RequestId == request.Id && i.State == IssuanceState.Preparing).Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct);
            if (preparing is { } id)
            {
                await FailAsync(unit.PrebillId, id, "not-finished", request.RequestedBy, ct);
            }

            unit.Refuse("not-run", preparing);
            request.Count(IssueUnitOutcome.Refused);
        }

        request.End(end.ErrorCode, clock.Now);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>One Pre-bill. Returns its Issuance, the refusal code (null when issued) and the numbers taken.</summary>
    internal async Task<(Guid? Issuance, string? Refusal, IReadOnlyList<long> Numbers)> RunUnitAsync(Guid requestId, string user, IssueRequestUnit unit, CancellationToken ct)
    {
        Guid? issuanceId = null;
        try
        {
            var started = await StartAsync(requestId, unit, user, ct);
            if (started.Refusal is { } refused)
            {
                return (null, refused, []);
            }

            if (started.Issued)
            {
                // A run that died after its commit: the Drafts of this request's Issuance are the unit's result.
                var done = started.IssuanceId!.Value;
                return (done, null, await db.DraftInvoices.AsNoTracking().Where(d => d.IssuanceId == done).OrderBy(d => d.Number).Select(d => d.Number).ToListAsync(ct));
            }

            var startedId = started.IssuanceId!.Value;
            issuanceId = startedId;
            var prepared = await MaterialiseAsync(startedId, unit, ct);
            if (prepared.Refusal is { } code)
            {
                await FailAsync(unit.PrebillId, startedId, code, user, ct);
                return (issuanceId, code, []);
            }

            var committed = await CommitAsync(unit, startedId, prepared, user, ct);
            if (committed.Refusal is { } refusal)
            {
                await FailAsync(unit.PrebillId, startedId, refusal, user, ct);
                return (issuanceId, refusal, []);
            }

            return (issuanceId, null, committed.Numbers);
        }
        catch (PrebillBusyException)
        {
            // A lock waited longer than 5 s (§3.4: like every Pre-bill lock): nothing of this step was saved; the unit is refused "busy".
            db.ChangeTracker.Clear();
            if (issuanceId is { } id)
            {
                await FailAsync(unit.PrebillId, id, PrebillBusyException.Code, user, ct);
            }

            return (issuanceId, PrebillBusyException.Code, []);
        }
    }

    private sealed record Started(Guid? IssuanceId, string? Refusal, bool Issued = false);

    /// <summary>
    /// Step 1 (levels 2, 3): the state, version and generation checked, every section locked, <i>Emitindo</i> and the Issuance written.
    /// </summary>
    private async Task<Started> StartAsync(Guid requestId, IssueRequestUnit unit, string user, CancellationToken ct)
    {
        var prebillId = unit.PrebillId;
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await PrebillLocks.LockTimeoutAsync(db, ct);
        if (await PrebillLocks.GuardAsync(() => db.Prebills.Where(p => p.Id == prebillId).ExecuteUpdateAsync(u => u.SetProperty(p => p.Version, p => p.Version), ct)) == 0)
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

            await DeleteRowsAsync(resumed.Id, ct);
            await transaction.CommitAsync(ct);
            return new(resumed.Id, null);
        }

        if (prebill.State == PrebillState.DraftIssued
            && await db.Issuances.AsNoTracking().Where(i => i.PrebillId == prebillId && i.RequestId == requestId && i.State == IssuanceState.Done)
                .Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct) is { } done)
        {
            return new(done, null, Issued: true);
        }

        if (prebill.State != PrebillState.ForwardedDraft)
        {
            return new(null, "invalid-state");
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

        await PrebillLocks.SectionsAsync(db, prebillId, await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).Select(s => s.Position).ToListAsync(ct), ct);
        var issueDate = (await businessDays.GetAsync(ct)).DayOf(now);
        var issuance = Issuance.Start(prebillId, requestId, SeriesDocument.Draft, issueDate, user, now);
        db.Issuances.Add(issuance);
        prebill.StartIssue();
        await db.SaveChangesAsync(ct);
        db.PrebillEvents.Add(PrebillEvent.Record(prebillId, PrebillEventKind.Issuing, user, now, prebill.Version, null,
            JsonSerializer.Serialize(new { issuanceId = issuance.Id, requestId, document = nameof(SeriesDocument.Draft) })));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(issuance.Id, null);
    }

    /// <summary>What the commit writes: one per Payor, in Payor order, each with its billing office, and the series choice.</summary>
    private sealed record Prepared(string? Refusal, string Currency, IReadOnlyList<DraftInvoiceData> Drafts, string? Detail = null)
    {
        public static Prepared Refused(string code, string? detail = null) => new(code, "", [], detail);
    }

    /// <summary>Steps 3-5: the Issuance's rows written (chunks of <see cref="RowBatch"/>), then each Payor's document data with its due date.</summary>
    private async Task<Prepared> MaterialiseAsync(Guid issuanceId, IssueRequestUnit unit, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var prebillId = unit.PrebillId;
        var prebill = await db.Prebills.AsNoTracking().FirstAsync(p => p.Id == prebillId, ct);
        var issuance = await db.Issuances.AsNoTracking().FirstAsync(i => i.Id == issuanceId, ct);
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
                    await db.SaveChangesAsync(ct);
                    db.ChangeTracker.Clear();
                    pending = 0;
                }
            }
        }

        foreach (var rate in await db.PrebillExchangeRates.AsNoTracking().Where(r => r.PrebillId == prebillId).ToListAsync(ct))
        {
            db.IssuanceExchangeRates.Add(IssuanceExchangeRate.Kept(issuanceId, rate, now));
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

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

        var dates = await IssueTerms.LoadAsync(db, businessDays, settings, prebill, offices, issuance.CreatedAt, ct);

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

    private sealed record Committed(string? Refusal, IReadOnlyList<long> Numbers);

    /// <summary>
    /// Step 6, the only transaction that matters (levels 2, 3, 8, 9 in that order; ≤ 1 s): the state and generation checked again under
    /// their locks, the numbers taken, the documents inserted with them. A refusal rolls back the counter with everything else.
    /// </summary>
    private async Task<Committed> CommitAsync(IssueRequestUnit unit, Guid issuanceId, Prepared prepared, string user, CancellationToken ct)
    {
        var prebillId = unit.PrebillId;
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await PrebillLocks.LockTimeoutAsync(db, ct);
        await PrebillLocks.GuardAsync(() => db.Prebills.Where(p => p.Id == prebillId).ExecuteUpdateAsync(u => u.SetProperty(p => p.Version, p => p.Version), ct));
        var prebill = await db.Prebills.FirstAsync(p => p.Id == prebillId, ct);
        var issuance = await db.Issuances.FirstAsync(i => i.Id == issuanceId, ct);
        if (prebill.State != PrebillState.Issuing || issuance.State != IssuanceState.Preparing)
        {
            return new("invalid-state", []);
        }

        await PrebillLocks.SectionsAsync(db, prebillId, await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).Select(s => s.Position).ToListAsync(ct), ct);
        await PrebillLocks.GuardAsync(() => db.PrebillTotals.Where(t => t.PrebillId == prebillId).ExecuteUpdateAsync(u => u.SetProperty(t => t.CleanGeneration, t => t.CleanGeneration), ct));
        if (await db.PrebillTotals.AsNoTracking().AnyAsync(t => t.PrebillId == prebillId && t.RespreadGeneration != t.CleanGeneration, ct))
        {
            return new("recalculating", []);
        }

        if (!await RowsMatchAsync(prebillId, issuanceId, prepared, ct))
        {
            return new("amounts-mismatch", []);
        }

        await AtAsync(TestPoint.BeforeTake, prebillId);
        var now = clock.Now;
        var choice = new SeriesChoiceInput(SeriesDocument.Draft, prepared.Currency, BillingArrangement.DefaultCurrency, true, false, []);
        // Each Payor's Draft in its own office's series (§3.3; SISJURI pd_multipayer numbers a Payor billed from another office in that
        // office's series): one take per office, consecutive numbers in Payor order within it, the series rows locked in office order (level
        // 9, "(office, document, kind)"), all in this one transaction, so a refusal of any office rolls back every counter.
        var numbers = new long[prepared.Drafts.Count];
        var seriesOf = new InvoiceNumberingSeries[prepared.Drafts.Count];
        foreach (var office in prepared.Drafts.Select(d => d.OfficeId).Distinct().Order())
        {
            var positions = Enumerable.Range(0, prepared.Drafts.Count).Where(i => prepared.Drafts[i].OfficeId == office).ToList();
            var (taken, series, refusal) = await PrebillLocks.GuardAsync(() => InvoiceNumbering.TakeAsync(db, office, choice, positions.Count, user, now, ct));
            if (refusal is not null || series is null)
            {
                return new(refusal?.Code ?? "no-series", []);
            }

            for (var k = 0; k < positions.Count; k++)
            {
                numbers[positions[k]] = taken[k];
                seriesOf[positions[k]] = series;
            }
        }

        await AtAsync(TestPoint.AfterTake, prebillId);

        var issued = prepared.Drafts.Select((d, i) => DraftInvoice.Issue(d, numbers[i], seriesOf[i].Prefix, seriesOf[i].Id, user, now)).ToList();
        db.DraftInvoices.AddRange(issued);
        foreach (var draft in issued)
        {
            db.InvoiceEvents.Add(InvoiceEvent.Record(draft.Id, SeriesDocument.Draft, InvoiceEventKind.Issued, user, now, null,
                JsonSerializer.Serialize(new { issuanceId, prebillId, number = draft.Number, ratesUpdated = false })));
        }

        issuance.Done(now);
        prebill.DraftsIssued();

        // The unit's outcome and the request's count go with the Drafts: committed together or not at all.
        var issuedUnit = await db.IssueRequestUnits.FirstAsync(u => u.RequestId == unit.RequestId && u.Seq == unit.Seq, ct);
        var request = await db.IssueRequests.FirstAsync(r => r.Id == unit.RequestId, ct);
        issuedUnit.Issued(issuanceId, numbers[0], seriesOf.Select(x => x.Id).Distinct().Count() == 1 ? numbers[^1] : null);
        request.Count(IssueUnitOutcome.Issued);
        await db.SaveChangesAsync(ct);
        db.PrebillEvents.Add(PrebillEvent.Record(prebillId, PrebillEventKind.DraftsIssued, user, now, prebill.Version, null,
            JsonSerializer.Serialize(new { issuanceId, numbers, seriesId = seriesOf[0].Id, seriesIds = seriesOf.Select(x => x.Id).Distinct(), ratesUpdated = false })));
        await db.SaveChangesAsync(ct);
        await AtAsync(TestPoint.AfterSave, prebillId);
        await transaction.CommitAsync(ct);
        await AtAsync(TestPoint.AfterCommit, prebillId);
        return new(null, numbers);
    }

    /// <summary>
    /// Under the Pre-bill's locks, the Issuance's stored rows say what the Drafts will: per Payor, the sums of its amounts and of its
    /// discount lines equal the Draft's gross and discounts, and there is one rate row per Pre-bill rate. A run that outlived its lease and
    /// wrote over a resumed one's rows is refused here instead of issuing totals its rows don't back (§3.4.2). Four short queries.
    /// </summary>
    private async Task<bool> RowsMatchAsync(Guid prebillId, Guid issuanceId, Prepared prepared, CancellationToken ct)
    {
        var amounts = (await db.IssuanceAmounts.AsNoTracking().Where(a => a.IssuanceId == issuanceId).GroupBy(a => a.PayorPosition)
            .Select(g => new { Position = g.Key, Gross = g.Sum(a => a.Gross), Discounts = g.Sum(a => a.Discounts) }).ToListAsync(ct)).ToDictionary(a => a.Position);
        var lines = (await db.IssuanceDiscounts.AsNoTracking().Where(d => d.IssuanceId == issuanceId).GroupBy(d => d.PayorPosition)
            .Select(g => new { Position = g.Key, Amount = g.Sum(d => d.Amount) }).ToListAsync(ct)).ToDictionary(d => d.Position, d => d.Amount);
        var rates = await db.IssuanceExchangeRates.AsNoTracking().CountAsync(r => r.IssuanceId == issuanceId, ct);
        var expectedRates = await db.PrebillExchangeRates.AsNoTracking().CountAsync(r => r.PrebillId == prebillId, ct);
        var match = rates == expectedRates && prepared.Drafts.All(d =>
            (amounts.TryGetValue(d.PayorPosition, out var a) ? (a.Gross, a.Discounts) : (0m, 0m)) == (d.Gross, d.Discounts)
            && lines.GetValueOrDefault(d.PayorPosition) == d.Discounts);
        if (!match)
        {
            log.LogError("Issuance {Issuance} of Pre-bill {Prebill}: its stored rows don't match the Drafts' totals at commit.", issuanceId, prebillId);
        }

        return match;
    }

    /// <summary>A refused or failed unit: the Pre-bill back to <i>Encaminhada para minuta</i>, the Issuance <c>failed</c> without its rows; no number.</summary>
    private async Task FailAsync(Guid prebillId, Guid issuanceId, string code, string user, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await PrebillLocks.LockTimeoutAsync(db, ct);
        await PrebillLocks.GuardAsync(() => db.Prebills.Where(p => p.Id == prebillId).ExecuteUpdateAsync(u => u.SetProperty(p => p.Version, p => p.Version), ct));
        var prebill = await db.Prebills.FirstAsync(p => p.Id == prebillId, ct);
        var issuance = await db.Issuances.FirstAsync(i => i.Id == issuanceId, ct);
        if (issuance.State != IssuanceState.Preparing)
        {
            return;
        }

        await DeleteRowsAsync(issuanceId, ct);
        var now = clock.Now;
        issuance.Fail(code, now);
        if (prebill.State == PrebillState.Issuing)
        {
            prebill.IssueFailed();
        }

        await db.SaveChangesAsync(ct);
        db.PrebillEvents.Add(PrebillEvent.Record(prebillId, PrebillEventKind.IssueFailed, user, now, prebill.Version, code,
            JsonSerializer.Serialize(new { issuanceId, code })));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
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
