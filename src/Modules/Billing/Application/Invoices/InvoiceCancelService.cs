using System.Globalization;
using System.Text.Json;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>
/// <i>Reemitir</i>, <i>Cancelar e corrigir</i> and <i>Cancelar e liberar lançamentos</i> (docs/specs/invoices.md §3.7, §3.7.5): one request
/// transaction each, in the global lock order of prebill-review §3.8.8 (<i>Reemitir</i>: 2, 2a, 9; the cancels: 1, 2, 2a, 3, 8). Every
/// <see cref="IInvoiceCancelGuard"/> is asked holding level 2a, the Invoices' rows. The Time Entries' status follows after the commit
/// through the item-status generation (§3.4.1). Every refusal keeps nothing and no number.
/// </summary>
internal sealed class InvoiceCancelService(
    BillingDbContext db, IPersonDirectory persons, IBusinessDays businessDays, ITenantSettings settings, BillingClock clock, IIssueCheckpoints checkpoints,
    IDatabaseClock databaseClock, IEnumerable<IInvoiceCancelGuard> guards, InvoiceService invoices, DraftInvoiceService drafts, ILogger<InvoiceCancelService> log)
{
    public const string PayorRemoved = "payor-removed";
    public const string PayorPersonChanged = "payor-person-changed";
    public const string PayorWithoutAddress = "payor-without-address";
    public const string DueDateBeforeIssue = "due-date-before-issue";
    public const string CarriedBalanceUsed = "carried-balance-used";

    /// <summary>
    /// Every code the three acts answer with (409 or 422) that the screens word (<c>web/src/features/invoices/cancel-messages.ts</c>, checked by
    /// <c>InvoiceCancelMessagesTests</c>); field codes (<c>required</c>, <c>too-long</c>) are the dialog's own.
    /// </summary>
    public static readonly IReadOnlyList<string> Codes =
    [
        PayorRemoved, PayorPersonChanged, PayorWithoutAddress, DueDateBeforeIssue, CarriedBalanceUsed, DraftInvoiceIssuer.ItemsStillMarking,
        "invalid-state", PrebillBusyException.Code, "stale", DraftInvoiceIssuer.ClockAhead, DraftInvoiceIssuer.IssueDateChanged, "no-series",
        DraftInvoiceIssuer.InvoiceExists, "invoice-has-receipts", "invoice-has-service-tax-invoice",
    ];

    // ---- Reemitir ---------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// <b>Reemitir</b> (§3.7.1, §3.7.5): the Invoice → <i>Cancelada</i> (<c>reissued</c>) and a new one of the same Issuance and Payor
    /// position with the next number of its office's series, dated today, with the Payor's current data (<see cref="ReissueAddressee"/>), the
    /// typed texts and the typed (or recomputed) due date. Nothing else changes. Returns the new Invoice's page.
    /// </summary>
    public async Task<Outcome<InvoiceView>> ReissueAsync(
        Guid invoiceId, int version, string? reason, string? texts, DateOnly? dueDate, Actor actor, CancellationToken ct, ReissueSeen? seen = null)
    {
        reason = reason?.Trim();
        texts = string.IsNullOrWhiteSpace(texts) ? null : texts.Trim();
        var problems = new List<FieldProblem>();
        if (TextProblem("reason", reason) is { } reasonProblem)
        {
            problems.Add(reasonProblem);
        }

        if (texts is { Length: > Invoice.TextMaxLength })
        {
            problems.Add(new FieldProblem("texts", "too-long", $"At most {Invoice.TextMaxLength} characters."));
        }

        if (problems.Count > 0)
        {
            return Outcome<InvoiceView>.Invalid(problems);
        }

        var planned = await PlanAsync(invoiceId, ct);
        if (planned.Value is not { } plan)
        {
            return new Outcome<InvoiceView>(default, planned.Problems, planned.NotFound, planned.Stale);
        }

        var (old, choice, tenantCalendar, terms, payor, contacts, found, person, address) =
            (plan.Old, plan.Choice, plan.Calendar, plan.Terms, plan.Payor, plan.Contacts, plan.Found, plan.Person, plan.Address);
        var issueDate = plan.IssueDate;
        // What the dialog showed (§3.7.5 (iii)): the Payor's tax ID now; another one since is refused stale, never issued unseen.
        if (seen?.TaxId is { } seenTaxId && !string.Equals(seenTaxId, person.TaxId, StringComparison.Ordinal))
        {
            return Refused<InvoiceView>("stale", "The payor's data changed since the dialog opened; open it again.");
        }

        if (old.Version != version)
        {
            return Outcome<InvoiceView>.Conflict();
        }

        if (dueDate is { } early && early < issueDate)
        {
            return Outcome<InvoiceView>.Invalid("dueDate", DueDateBeforeIssue, "The due date can't be before the invoice date.");
        }

        var now = clock.Now;
        Guid reissuedId;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            // Level 2, then 2a (this Invoice), then 9 (one series row).
            await PrebillLocks.HeaderAsync(db, old.PrebillId, ct);
            var locked = await db.Prebills.AsNoTracking().FirstAsync(p => p.Id == old.PrebillId, ct);
            if (PrebillProblem(locked) is { } lockedRefusal)
            {
                return Refused<InvoiceView>(lockedRefusal.Code, lockedRefusal.Message);
            }

            await LockInvoicesAsync(old.PrebillId, invoiceId, ct);
            var invoice = await db.Invoices.FirstAsync(i => i.Id == invoiceId, ct);
            if (invoice.Version != version)
            {
                return Outcome<InvoiceView>.Conflict();
            }

            if (invoice.State != InvoiceState.Issued)
            {
                return Refused<InvoiceView>("invalid-state", "Only an issued invoice can be reissued.");
            }

            if (await GuardsAsync([invoiceId], InvoiceCancelWays.Reissued, ct) is { } guarded)
            {
                return Refused<InvoiceView>(guarded, "Another module refuses to cancel this invoice.");
            }

            var (numbers, series, refusal) = await PrebillLocks.GuardAsync(() => InvoiceNumbering.TakeAsync(db, invoice.OfficeId, choice, 1, actor.Login, now, ct));
            if (refusal is not null || series is null)
            {
                return Refused<InvoiceView>(refusal?.Code ?? "no-series", "This billing office has no invoice number series to reissue it with.");
            }

            await checkpoints.AtAsync(IssueCheckpoint.ReissueAfterTake, invoice.PrebillId);

            // The commit's date rule, holding the series row, the database clock read after the take: dated forward within the month (the
            // series numbered a later day meanwhile, or midnight passed), refused into another month (§7 Q1 (b)) or past the clocks.
            var databaseNow = await databaseClock.NowAsync(db, ct);
            var (dateRefusal, required) = IssueDating.Check(issueDate, [series.LastIssueDate], tenantCalendar.DayOf(clock.Now),
                tenantCalendar.DayOf(databaseNow), tenantCalendar.DayOf(databaseNow + DraftInvoiceIssuer.ClockAheadTolerance));
            if (dateRefusal == DraftInvoiceIssuer.ClockAhead)
            {
                log.LogError("Reissue of Invoice {Invoice}: dated past the database's day 5 minutes from now.", invoiceId);
                return Refused<InvoiceView>(DraftInvoiceIssuer.ClockAhead, "This server's clock is ahead of the database's; the invoice was not reissued.");
            }

            if (dateRefusal == DraftInvoiceIssuer.IssueDateChanged)
            {
                if (!IssueDateRule.MayRedate(SeriesDocument.Invoice, issueDate, required) || dueDate is { } typed && typed < required)
                {
                    return Refused<InvoiceView>(DraftInvoiceIssuer.IssueDateChanged, "The invoice date changed while reissuing; try again.");
                }

                issueDate = required;
            }

            // The due date (§3.7.5 (iv), owner decision B2 (c), 5 Dec): typed, else the arrangement's current Payment Terms on the new issue date.
            var rule = terms.For(old.PayorId, old.PayorCurrency ?? old.Currency, old.OfficeId, issueDate);
            if (dueDate is null && seen?.DueDate is { } seenDue && seenDue != rule.DueDate)
            {
                // The computed due date differs from the one the dialog showed (the terms changed, or the date moved): open it again.
                return Refused<InvoiceView>("stale", "The due date changed since the dialog opened; open it again.");
            }

            var (due, origin) = dueDate is { } chosenDue ? (chosenDue, "Typed") : (rule.DueDate, rule.Origin);
            var addressee = ReissueAddressee.Build(invoice.Addressee, payor, contacts, person, address, found, rule, origin, texts);
            series.Dated(issueDate);

            var reissued = Invoice.Reissue(invoice, numbers[0], series.Prefix, series.Id, series.Kind, issueDate, due, person.Name, addressee, actor.Login, now);
            invoice.Cancel(InvoiceCancelWay.Reissued, reason!, actor.Login, now);
            try
            {
                // The old row leaves UX_INVOICE_LIVE_PAYOR before the new one enters it: the index is checked per statement on both
                // databases and EF cannot order an update before an insert for a filtered (or, on Oracle, unmapped) index.
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Outcome<InvoiceView>.Conflict();
            }

            db.Invoices.Add(reissued);
            db.InvoiceEvents.Add(InvoiceEvent.Record(invoice.Id, SeriesDocument.Invoice, InvoiceEventKind.Canceled, actor.Login, now, reason,
                JsonSerializer.Serialize(new { way = InvoiceCancelWays.Reissued, prebillId = invoice.PrebillId, replacedBy = reissued.Id, number = Display(reissued) })));
            db.InvoiceEvents.Add(InvoiceEvent.Record(reissued.Id, SeriesDocument.Invoice, InvoiceEventKind.Reissued, actor.Login, now, reason,
                JsonSerializer.Serialize(new { replaces = invoice.Id, number = Display(invoice), issuanceId = invoice.IssuanceId, issueDate, dueDate = due, previousDueDate = invoice.DueDate })));
            db.PrebillEvents.Add(PrebillEvent.Record(invoice.PrebillId, PrebillEventKind.InvoiceReissued, actor.Login, now, locked.Version, reason,
                JsonSerializer.Serialize(new { invoiceId = invoice.Id, number = Display(invoice), replacedBy = reissued.Id, newNumber = Display(reissued) })));
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (DbErrors.UniqueIndexOf(e) is { } index && index.Contains(Invoice.LiveIndex, StringComparison.OrdinalIgnoreCase))
            {
                log.LogError(e, "Reissue of Invoice {Invoice}: a live Invoice of its Payor already exists.", invoiceId);
                return Refused<InvoiceView>(DraftInvoiceIssuer.InvoiceExists, "This payor already has a live invoice for this prebill.");
            }

            await checkpoints.AtAsync(IssueCheckpoint.ReissueAfterSave, invoice.PrebillId);
            await transaction.CommitAsync(ct);
            reissuedId = reissued.Id;
        }

        db.ChangeTracker.Clear();
        return Outcome<InvoiceView>.Ok((await invoices.GetAsync(reissuedId, actor, ct))!);
    }

    /// <summary>
    /// What a <i>Reemitir</i> of this Invoice would issue now, without locks or writes: the dialog shows it (§3.7.5 (iii)-(iv); owner
    /// decisions B1 and B2, 5 Dec): the issue date, the due date the current Payment Terms give on it beside the original one, and the
    /// Payor's name and tax ID before (as issued) and after (now). A refusal it already sees comes back as <c>refusal</c>.
    /// </summary>
    public async Task<Outcome<ReissuePreview>> PreviewAsync(Guid invoiceId, Actor actor, CancellationToken ct)
    {
        // As GET /api/invoices/{id} (§3.13): an Invoice the User can't see is 404 before any Permission says 403; it carries a tax ID.
        if (!await (await invoices.VisibleAsync(actor, ct)).AnyAsync(i => i.Id == invoiceId, ct))
        {
            return Outcome<ReissuePreview>.Missing();
        }

        if (actor.Permissions?.Contains(Platform.Identity.Contracts.Permissions.InvoicesReissue) != true)
        {
            return Outcome<ReissuePreview>.Forbid();
        }

        var planned = await PlanAsync(invoiceId, ct);
        if (planned.NotFound)
        {
            return Outcome<ReissuePreview>.Missing();
        }

        var issued = await db.Invoices.AsNoTracking().Where(i => i.Id == invoiceId).Select(i => new { i.DueDate, i.Addressee }).FirstAsync(ct);
        var before = (System.Text.Json.Nodes.JsonNode.Parse(issued.Addressee) as System.Text.Json.Nodes.JsonObject)?["person"];
        var (nameBefore, taxIdBefore) = ((string?)before?["name"], (string?)before?["taxId"]);
        if (planned.Value is not { } plan)
        {
            return Outcome<ReissuePreview>.Ok(new ReissuePreview(null, null, issued.DueDate, null, nameBefore, null, taxIdBefore, null, planned.Problems.FirstOrDefault()?.Code ?? "stale"));
        }

        // The act's date rule on the series as it is now (no lock): a raise within the month dates it forward, into a new month refuses.
        var (dateRefusal, required) = IssueDating.Check(plan.IssueDate, [plan.SeriesDate], plan.Calendar.DayOf(clock.Now), plan.Calendar.DayOf(plan.DatabaseNow),
            plan.Calendar.DayOf(plan.DatabaseNow + DraftInvoiceIssuer.ClockAheadTolerance));
        var refusal = plan.Kind is null ? "no-series"
            : dateRefusal == DraftInvoiceIssuer.IssueDateChanged && !IssueDateRule.MayRedate(SeriesDocument.Invoice, plan.IssueDate, required) ? dateRefusal
            : dateRefusal == DraftInvoiceIssuer.ClockAhead ? dateRefusal
            : null;
        if (refusal is not null)
        {
            return Outcome<ReissuePreview>.Ok(new ReissuePreview(null, null, issued.DueDate, null, nameBefore, plan.Person.Name, taxIdBefore, plan.Person.TaxId, refusal));
        }

        var issueDate = dateRefusal is null ? plan.IssueDate : required;
        var rule = plan.Terms.For(plan.Old.PayorId, plan.Old.PayorCurrency ?? plan.Old.Currency, plan.Old.OfficeId, issueDate);
        return Outcome<ReissuePreview>.Ok(new ReissuePreview(
            issueDate, rule.DueDate, issued.DueDate, plan.Kind, nameBefore, plan.Person.Name, taxIdBefore, plan.Person.TaxId, null));
    }

    /// <summary>The pre-lock part of <i>Reemitir</i>, shared with <see cref="PreviewAsync"/>: state, issue date, series kind, the Payor now.</summary>
    private async Task<Outcome<ReissuePlan>> PlanAsync(Guid invoiceId, CancellationToken ct)
    {
        var old = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (old is null)
        {
            return Outcome<ReissuePlan>.Missing();
        }

        if (old.State != InvoiceState.Issued || old.LegacyKey is not null)
        {
            return Refused<ReissuePlan>("invalid-state", "Only an issued invoice can be reissued.");
        }

        var prebill = await db.Prebills.AsNoTracking().FirstAsync(p => p.Id == old.PrebillId, ct);
        if (PrebillProblem(prebill) is { } prebillRefusal)
        {
            return Refused<ReissuePlan>(prebillRefusal.Code, prebillRefusal.Message);
        }

        // The issue date fixed before the locks (§3.7.5 (vi)), checked again holding the series row by IssueDating, the issue commit's rule.
        // The series kind as the issue commit chooses it today (§3.7.5 (v)): document Invoice, the Pre-bill's currency (the Invoice's)
        // against the Functional Currency, fees; read without tracking, so the take reads the row it locks (InvoiceNumbering.TakeAsync).
        var tenantCalendar = await businessDays.GetAsync(ct);
        var choice = new SeriesChoiceInput(SeriesDocument.Invoice, old.Currency, BillingArrangement.DefaultCurrency, true, false, []);
        var kinds = await db.InvoiceSeries.AsNoTracking().Where(s => s.OfficeId == old.OfficeId && s.Document == SeriesDocument.Invoice && s.Active)
            .Select(s => new { s.Kind, s.LastIssueDate }).ToListAsync(ct);
        var chosen = InvoiceSeries.Choose(choice with { ActiveKinds = kinds.Select(k => k.Kind).ToList() });
        var seriesDate = kinds.FirstOrDefault(k => k.Kind == chosen)?.LastIssueDate;
        // Today only, the later of this host's day and the database's (B3): never the original Invoice's date, and never raised to the
        // series' date here; that raise goes through IssueDating.Check, holding the series, so a raise into a new month is refused.
        var databaseNow = await databaseClock.NowAsync(db, ct);
        var issueDate = new[] { tenantCalendar.DayOf(clock.Now), tenantCalendar.DayOf(databaseNow) }.Max();

        // The Payor's current data (§3.7.5 (iii)): the arrangement's Payor with the same id, the same Person. Another debtor is another
        // Invoice of a new Pre-bill: Cancelar e liberar lançamentos (Cancelar e corrigir keeps the Pre-bill's frozen Payors).
        var terms = await IssueTerms.LoadAsync(db, businessDays, settings, prebill, [old.OfficeId], clock.Now, ct, issueDate);
        var payor = terms.CurrentPayor(old.PayorId);
        if (payor is null)
        {
            return Outcome<ReissuePlan>.Invalid("", PayorRemoved, "This payor is no longer on the billing arrangement; use Cancel and release entries.");
        }

        if (payor.PersonId != old.PersonId)
        {
            return Outcome<ReissuePlan>.Invalid("", PayorPersonChanged, "The payor is now another person; use Cancel and release entries.");
        }

        var contacts = payor.Contacts.OrderBy(c => c.SortOrder).ToList();
        var found = await persons.GetAsync([.. contacts.Select(c => c.PersonId).Append(payor.PersonId).Distinct()], ct);
        var own = (await persons.AddressesAsync([payor.PersonId], ct)).GetValueOrDefault(payor.PersonId) ?? [];
        var address = own.FirstOrDefault(a => a.Id == payor.AddressId) ?? own.FirstOrDefault(a => a.Main) ?? own.FirstOrDefault();
        if (!found.TryGetValue(payor.PersonId, out var person) || address is null)
        {
            return Outcome<ReissuePlan>.Invalid("", PayorWithoutAddress, "The payor has no address.");
        }

        return Outcome<ReissuePlan>.Ok(new ReissuePlan(old, choice, chosen, seriesDate, databaseNow, tenantCalendar, issueDate, terms, payor, contacts, found, person, address));
    }

    private sealed record ReissuePlan(
        Invoice Old, SeriesChoiceInput Choice, SeriesKind? Kind, DateOnly? SeriesDate, DateTimeOffset DatabaseNow, BusinessCalendar Calendar, DateOnly IssueDate, IssueTerms Terms, ArrangementPayor Payor,
        List<InvoiceContact> Contacts, IReadOnlyDictionary<Guid, PersonSummary> Found, PersonSummary Person, PersonAddressSummary Address);

    // ---- Cancelar e corrigir / Cancelar e liberar lançamentos ------------------------------------------------------------------------

    /// <summary>
    /// <b>Cancelar e corrigir</b> (§3.7.2) or <b>Cancelar e liberar lançamentos</b> (§3.7.3), as §3.7.5 binds them: every <i>Emitida</i>
    /// Invoice of the Pre-bill → <i>Cancelada</i>, and the Pre-bill → <i>Em ajuste</i> (items stay) or <i>Cancelada</i> (items released),
    /// with the instalments, periods and Cap Ledger rows to match; the Time Entries follow after the commit (§3.4.1).
    /// <paramref name="invoiceIds"/> are the Invoices the User saw: any other set issued now is refused <c>stale</c> (a <i>Reemitir</i> since).
    /// </summary>
    public async Task<Outcome<PrebillIssueView>> CancelAsync(
        Guid prebillId, InvoiceCancelWay way, int version, IReadOnlyList<Guid>? invoiceIds, string? reason, string? instruction, Actor actor, CancellationToken ct)
    {
        reason = reason?.Trim();
        instruction = instruction?.Trim();
        var problems = new List<FieldProblem>();
        if (TextProblem("reason", reason) is { } reasonProblem)
        {
            problems.Add(reasonProblem);
        }

        if (way == InvoiceCancelWay.Corrected && TextProblem("instruction", instruction) is { } instructionProblem)
        {
            problems.Add(instructionProblem);
        }

        if (invoiceIds is not { Count: > 0 })
        {
            problems.Add(new FieldProblem("invoiceIds", "required", "Send the invoices you are cancelling."));
        }

        if (problems.Count > 0)
        {
            return Outcome<PrebillIssueView>.Invalid(problems);
        }

        var arrangementId = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => (Guid?)p.ArrangementId).FirstOrDefaultAsync(ct);
        if (arrangementId is null)
        {
            return Outcome<PrebillIssueView>.Missing();
        }

        var wayCode = way == InvoiceCancelWay.Corrected ? InvoiceCancelWays.Corrected : InvoiceCancelWays.Released;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            // Levels 1 (the arrangement: no emission unit or re-spread of it interleaves with the ledger read and writes), 2, 2a, 3, 8.
            await PrebillLocks.ArrangementAsync(db, arrangementId.Value, ct);
            await PrebillLocks.HeaderAsync(db, prebillId, ct);
            var prebill = await db.Prebills.FirstAsync(p => p.Id == prebillId, ct);
            if (prebill.Version != version)
            {
                return Outcome<PrebillIssueView>.Conflict();
            }

            if (PrebillProblem(prebill) is { } refusal)
            {
                return Refused<PrebillIssueView>(refusal.Code, refusal.Message);
            }

            await LockInvoicesAsync(prebillId, null, ct);
            var issued = await db.Invoices.Where(i => i.PrebillId == prebillId && i.State == InvoiceState.Issued).OrderBy(i => i.Number).ThenBy(i => i.Id).ToListAsync(ct);
            if (issued.Count == 0)
            {
                return Refused<PrebillIssueView>("invalid-state", "This prebill has no issued invoice to cancel.");
            }

            if (!issued.Select(i => i.Id).ToHashSet().SetEquals(invoiceIds!))
            {
                return Refused<PrebillIssueView>("stale", "This prebill's invoices changed since you opened the page; reload it and try again.");
            }

            if (await GuardsAsync([.. issued.Select(i => i.Id)], wayCode, ct) is { } guarded)
            {
                return Refused<PrebillIssueView>(guarded, "Another module refuses to cancel these invoices.");
            }

            await PrebillLocks.SectionsAsync(db, prebillId, await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).Select(s => s.Position).ToListAsync(ct), ct);
            await PrebillLocks.TotalsAsync(db, prebillId, ct);
            await checkpoints.AtAsync(IssueCheckpoint.CancelLocked, prebillId);

            var moved = await db.CapLedger.AsNoTracking().Where(e => e.PrebillId == prebillId).ToListAsync(ct);
            if (await CarriedBalanceRule.RefusedByAsync(db, prebill, moved, way, ct) is { Refused: true } carried)
            {
                var named = string.Join(", ", carried.Named.Select(n => n.ToString(CultureInfo.InvariantCulture)));
                var more = carried.More.ToString(CultureInfo.InvariantCulture);
                return new(default, [new FieldProblem("", CarriedBalanceUsed,
                    $"Other prebills already drew the balance this one carried forward ({named}); cancel them first.",
                    new Dictionary<string, string> { ["prebills"] = named, ["more"] = more })], Stale: true);
            }

            var now = clock.Now;
            var before = prebill.State;
            foreach (var invoice in issued)
            {
                invoice.Cancel(way, reason!, actor.Login, now);
                db.InvoiceEvents.Add(InvoiceEvent.Record(invoice.Id, SeriesDocument.Invoice, InvoiceEventKind.Canceled, actor.Login, now, reason,
                    JsonSerializer.Serialize(new { way = wayCode, prebillId })));
            }

            // Its consumption back to a reservation (§3.7.5 "Effects"): an Unconsume of minus what Consume and Unconsume add up to, per
            // arrangement and currency, for both cancels; liberar then releases the reservation, so every kind nets to zero for it.
            foreach (var group in moved.Where(e => e.Kind is CapLedgerKind.Consume or CapLedgerKind.Unconsume)
                         .GroupBy(e => (e.ArrangementId, e.Currency)).OrderBy(g => g.Key.ArrangementId).ThenBy(g => g.Key.Currency, StringComparer.Ordinal))
            {
                var consumed = group.Sum(e => e.Amount);
                if (consumed != 0m)
                {
                    db.CapLedger.Add(CapLedgerEntry.Create(group.Key.ArrangementId, prebillId, CapLedgerKind.Unconsume, -consumed, group.Key.Currency, actor.Login, now));
                }
            }

            var instalments = await db.Instalments.Where(i => i.BilledPrebillId == prebillId && i.Status == InstalmentStatus.Billed).ToListAsync(ct);
            var periods = await db.BillingPeriods.Where(p => p.PrebillId == prebillId && p.State == BillingPeriodState.Billed).ToListAsync(ct);
            string target;
            if (way == InvoiceCancelWay.Corrected)
            {
                // Items stay on the Pre-bill (§3.7.2): instalments and periods back on it.
                foreach (var instalment in instalments)
                {
                    instalment.Unbill(prebillId, actor.Login, now);
                }

                foreach (var period in periods)
                {
                    period.Unbill(now);
                }

                prebill.Adjust(instruction!, actor.Login, now);
                target = PrebillItemTargets.OnPrebill;
            }
            else
            {
                // Released (§3.7.3): instalments pending again (their corrected value given back, as the Pre-bill cancel does), periods open,
                // the reservation released and the carry and draw reversed (Reversal skips Consume and Unconsume).
                var lines = instalments.Count == 0 ? [] : await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebillId && l.Kind == PrebillLineKind.Instalment)
                    .Select(l => new { l.SourceId, l.Instalment }).ToListAsync(ct);
                var written = lines.GroupBy(l => l.SourceId).ToDictionary(g => g.Key, g => PrebillService.CorrectionWritten(g.First().Instalment));
                foreach (var instalment in instalments)
                {
                    instalment.Unbill(prebillId, actor.Login, now);
                    instalment.Release(actor.Login, now, written.GetValueOrDefault(instalment.Id));
                }

                foreach (var period in periods)
                {
                    period.Reopen(now);
                }

                await CapLedgerWrites.ApplyAsync(db, prebill.ArrangementId, CapLedgerWrites.Reversal(prebillId, moved, actor.Login, now), ct);
                prebill.Cancel(reason!, actor.Login, now);
                target = PrebillItemTargets.Released;
            }

            // The Time Entries follow after the commit, one generation at a time (§3.4.1): back on the Pre-bill, or released; both clear
            // invoice_ref (the Time & Expense consumer writes it only for billed).
            var generation = prebill.StartItemStatus();
            db.Outbox.Add(OutboxMessage.Create(PrebillItemStatus.Kind, new PrebillItemStatus(prebillId, generation, target, null).ToJson(), now));
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Outcome<PrebillIssueView>.Conflict();
            }

            db.PrebillEvents.Add(PrebillEvent.Record(prebillId, PrebillEventKind.InvoicesCanceled, actor.Login, now, prebill.Version, reason,
                JsonSerializer.Serialize(new
                {
                    way = wayCode,
                    numbers = issued.Select(Display),
                    before = before.ToString(),
                    after = prebill.State.ToString(),
                    instruction,
                    instalments = instalments.Count,
                    periods = periods.Count,
                })));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        db.ChangeTracker.Clear();
        return Outcome<PrebillIssueView>.Ok((await drafts.PrebillAsync(prebillId, actor, ct))!);
    }

    // ---- Shared -----------------------------------------------------------------------------------------------------------------------

    /// <summary>Level 2a: the Pre-bill's <i>Emitida</i> Invoices in number order, or only <paramref name="invoiceId"/>, waiting at most 5 s.</summary>
    private Task<int> LockInvoicesAsync(Guid prebillId, Guid? invoiceId, CancellationToken ct) =>
        PrebillLocks.GuardAsync(async () =>
        {
            await PrebillLocks.LockTimeoutAsync(db, ct);
            return invoiceId is { } one
                ? await db.Database.ExecuteSqlRawAsync(db.IsOracle()
                    ? "SELECT ID FROM INVOICE WHERE ID = {0} FOR UPDATE WAIT 5"
                    : "SELECT id FROM invoice WHERE id = {0} FOR UPDATE", [one], ct)
                : await db.Database.ExecuteSqlRawAsync(db.IsOracle()
                    ? "SELECT ID FROM INVOICE WHERE PREBILL_ID = {0} AND STATE = 'Issued' ORDER BY INVOICE_NUMBER, ID FOR UPDATE WAIT 5"
                    : "SELECT id FROM invoice WHERE prebill_id = {0} AND state = 'Issued' ORDER BY invoice_number, id FOR UPDATE", [prebillId], ct);
        });

    /// <summary>The Pre-bill every act needs: <i>Faturada</i>, and the last item-status generation applied (§3.4.1).</summary>
    private static (string Code, string Message)? PrebillProblem(Prebill prebill) =>
        prebill.State != PrebillState.Invoiced ? ("invalid-state", "Only the invoices of an invoiced prebill can be reissued or cancelled.")
        : prebill.ItemsMarking ? (DraftInvoiceIssuer.ItemsStillMarking, "This prebill's entries are still being updated; try again in a few minutes.")
        : null;

    /// <summary>
    /// Every registered <see cref="IInvoiceCancelGuard"/>, holding level 2a (the Invoices' rows): a receipt or an NFS-e recorded by its owner
    /// under the same row lock cannot slip between the guard and the commit. The first refusal wins.
    /// </summary>
    private async Task<string?> GuardsAsync(IReadOnlyList<Guid> invoiceIds, string way, CancellationToken ct)
    {
        foreach (var guard in guards)
        {
            if (await guard.RefuseAsync(invoiceIds, way, ct) is { } code)
            {
                return code;
            }
        }

        return null;
    }

    private static FieldProblem? TextProblem(string path, string? text) =>
        string.IsNullOrEmpty(text) ? new FieldProblem(path, "required", "Required.")
        : text.Length > Invoice.TextMaxLength ? new FieldProblem(path, "too-long", $"At most {Invoice.TextMaxLength} characters.")
        : null;

    private static string Display(Invoice invoice) => (invoice.Prefix ?? "") + invoice.Number.ToString(CultureInfo.InvariantCulture);

    private static Outcome<T> Refused<T>(string code, string message) => new(default, [new FieldProblem("", code, message)], Stale: true);
}

/// <summary>What a <i>Reemitir</i> would issue now (§3.7.5 (iii)-(iv)): null dates and <paramref name="Refusal"/> when it would be refused.</summary>
public sealed record ReissuePreview(
    DateOnly? IssueDate, DateOnly? DueDate, DateOnly OriginalDueDate, SeriesKind? SeriesKind, string? NameBefore, string? NameAfter, string? TaxIdBefore, string? TaxIdAfter, string? Refusal);

/// <summary>What the <i>Reemitir</i> dialog showed from the preview: a different value at the act is refused <c>stale</c> (§3.7.5 (iii)).</summary>
public sealed record ReissueSeen(string? TaxId, DateOnly? DueDate);
