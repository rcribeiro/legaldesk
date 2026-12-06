using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using P = LegalDesk.Platform.Identity.Contracts.Permissions;

namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>
/// Draft Invoices through the API (docs/specs/invoices.md §3.1, §3.4, §3.4.2, §3.14): the Pre-bill's way to them (forward, recall, back to
/// review), the issue request and its dialog's preview, the Minutas list and page, approval and its undo, and cancelling a Pre-bill's
/// Draft Invoices to adjust it (O2). Reads are no-tracking projections paged by keyset; without <c>billing.view-amounts</c> every money
/// field is null. Every write takes the Pre-bill locks in the one global order (prebill-review §3.8.8, levels 2, 2a, 3).
/// </summary>
internal sealed class DraftInvoiceService(
    BillingDbContext db, IJobQueue jobs, IClientDirectory clients, IMatterDirectory matters, IPersonDirectory persons, IProfessionalDirectory professionals,
    IBusinessDays businessDays, ITenantSettings settings, IReferenceLists referenceLists, BillingClock clock, InvoiceLimits limits, IWorkerHeartbeat heartbeat)
{
    public const int InstructionMaxLength = Prebill.ReasonMaxLength;

    /// <summary>Sees every Draft Invoice: <c>invoices.view</c>, or a Draft Invoice Permission ("view follows edit").</summary>
    public static bool MaySeeAll(Actor actor) =>
        actor.Can(P.InvoicesView) || actor.Can(P.DraftInvoicesIssue) || actor.Can(P.DraftInvoicesApprove) || actor.Can(P.DraftInvoicesCancel)
        || actor.Can(P.InvoicesIssue);

    // ---- The Pre-bill's way to its Draft Invoices -------------------------------------------------------------------------------------

    /// <summary>The issue panel of a Pre-bill's page: why it is where it is, its last issue and its documents.</summary>
    /// <param name="offices">Also its billing offices and their series (the page's read; an act's answer leaves them out, the page reads again).</param>
    public async Task<PrebillIssueView?> PrebillAsync(Guid prebillId, Actor actor, CancellationToken ct, bool offices = false)
    {
        var prebill = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId)
            .Select(p => new { p.State, p.ForwardedBy, p.ForwardedAt, p.AdjustInstruction, p.AdjustedBy, p.AdjustedAt, p.Version, p.BillingOfficeId, p.Currency })
            .FirstOrDefaultAsync(ct);
        if (prebill is null)
        {
            return null;
        }

        var last = await (from u in db.IssueRequestUnits.AsNoTracking()
                          join r in db.IssueRequests.AsNoTracking() on u.RequestId equals r.Id
                          where u.PrebillId == prebillId
                          orderby r.CreatedAt descending
                          select new IssueUnitView(r.Id, r.State, u.Outcome, u.Code, u.FirstNumber, u.LastNumber, r.RequestedBy, r.CreatedAt)).FirstOrDefaultAsync(ct);
        var amounts = actor.Can(PrebillService.ViewAmounts);
        var drafts = await db.DraftInvoices.AsNoTracking().Where(d => d.PrebillId == prebillId).OrderBy(d => d.Number)
            .Select(d => new { d.Id, d.Number, d.Prefix, d.State, d.PayorName, d.PayorPosition, d.Currency, d.Net, d.DueDate, d.IssueDate })
            .Take(500).ToListAsync(ct);
        // Its Invoices (§3.4.4), by the (prebill_id, number) index; one per Payor, ≤ 500. Only a Faturada Pre-bill has any (until the
        // cancels of plan step 7), so the other states skip the query.
        var invoices = prebill.State != PrebillState.Invoiced ? [] : await db.Invoices.AsNoTracking().Where(i => i.PrebillId == prebillId).OrderBy(i => i.Number)
            .Select(i => new { i.Id, i.Number, i.Prefix, i.SeriesKind, i.State, i.PayorName, i.PayorPosition, i.Currency, i.Net, i.DueDate, i.IssueDate })
            .Take(500).ToListAsync(ct);
        // Where it will be forwarded or issued from: its Payors' billing offices and whether each has an active series of each document
        // (invoices.md §3.3), so the buttons say up front what the issue would refuse (no-series). Only in the states that forward or issue.
        var officeViews = offices && prebill.State is PrebillState.Reviewed or PrebillState.ReviewedWithRestrictions or PrebillState.ForwardedDraft or PrebillState.ForwardedInvoice
            ? await IssueOfficesAsync(prebillId, prebill.BillingOfficeId, prebill.Currency, ct)
            : [];
        return new PrebillIssueView(prebillId, prebill.State, prebill.Version, prebill.ForwardedBy, prebill.ForwardedAt, prebill.AdjustInstruction, prebill.AdjustedBy,
            prebill.AdjustedAt, last,
            drafts.Select(d => new PrebillDraftRow(d.Id, d.Number, d.Prefix, d.State, d.PayorName, d.PayorPosition, d.Currency, amounts ? d.Net : null, d.DueDate, d.IssueDate)).ToList())
        {
            Invoices = invoices.Select(i => new PrebillInvoiceRow(i.Id, i.Number, i.Prefix, i.SeriesKind, i.State, i.PayorName, i.PayorPosition, i.Currency,
                amounts ? i.Net : null, i.DueDate, i.IssueDate)).ToList(),
            Offices = officeViews,
            // While its issue waits or runs, whether a worker is visiting the queue, so the page says the truth (eyeball 2026-12-05).
            Worker = last is { Outcome: IssueUnitOutcome.Pending, RequestState: IssueRequestState.Queued or IssueRequestState.Running } ? await heartbeat.ReadAsync(ct) : null,
        };
    }

    /// <summary>
    /// A Pre-bill's billing offices (each Payor's, <see cref="IssueTerms.OfficeOf"/>; the Pre-bill's when it has no Payor rows), named,
    /// with their Payor count and whether each has an active series that would number a Draft and an Invoice in the Pre-bill's currency
    /// (<see cref="InvoiceSeries.Choose"/>, as the commit chooses). Three small queries: one grouped over the Pre-bill's ≤ 500 Payor rows,
    /// the offices' active series (a handful), and the office names.
    /// </summary>
    private async Task<IReadOnlyList<IssueOfficeView>> IssueOfficesAsync(Guid prebillId, Guid? prebillOffice, string currency, CancellationToken ct)
    {
        var byOffice = await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == prebillId)
            .GroupBy(t => t.BillingOfficeId).Select(g => new { Office = g.Key, Count = g.Count() }).ToListAsync(ct);
        var counts = new Dictionary<Guid, int>();
        foreach (var row in byOffice)
        {
            if ((row.Office ?? prebillOffice) is { } office)
            {
                counts[office] = counts.GetValueOrDefault(office) + row.Count;
            }
        }

        if (counts.Count == 0 && prebillOffice is { } own)
        {
            counts[own] = 0;
        }

        if (counts.Count == 0)
        {
            return [];
        }

        var ids = counts.Keys.ToList();
        var kinds = await SeriesKindsAsync(ids, null, ct);
        var names = await referenceLists.GetAsync(ReferenceList.Office, ids, ct);
        return ids.OrderBy(id => names.TryGetValue(id, out var n) ? n.Code ?? n.Name : "", StringComparer.Ordinal)
            .Select(id => new IssueOfficeView(id, names.TryGetValue(id, out var entry) ? OfficeRef.From(entry) : null, counts[id],
                HasSeries(kinds, id, SeriesDocument.Draft, currency), HasSeries(kinds, id, SeriesDocument.Invoice, currency)))
            .ToList();
    }

    /// <summary>The active Series Kinds of these offices, per office and document (one query; ≤ 4 kinds × 2 documents per office).</summary>
    private async Task<ILookup<(Guid Office, SeriesDocument Document), SeriesKind>> SeriesKindsAsync(
        IReadOnlyCollection<Guid> offices, SeriesDocument? document, CancellationToken ct)
    {
        var rows = await db.InvoiceSeries.AsNoTracking()
            .Where(s => offices.Contains(s.OfficeId) && s.Active && (document == null || s.Document == document))
            .Select(s => new { s.OfficeId, s.Document, s.Kind }).ToListAsync(ct);
        return rows.ToLookup(r => (r.OfficeId, r.Document), r => r.Kind);
    }

    /// <summary>Whether the office has a series that numbers this document in this currency (fees, as the preview assumes).</summary>
    private static bool HasSeries(ILookup<(Guid Office, SeriesDocument Document), SeriesKind> kinds, Guid office, SeriesDocument document, string currency) =>
        IssueTerms.HasSeries(document, currency, kinds[(office, document)].ToList());

    /// <summary>
    /// <b>Encaminhar para minuta</b> (§3.4.2) or <b>para faturar</b> (§3.4.4): <i>Revisada</i> (±) → <i>Encaminhada para minuta</i> or
    /// <i>para faturar</i>; levels 2, then every section. An arrangement that asks for a Draft first is never forwarded <i>para faturar</i>.
    /// </summary>
    public Task<Outcome<PrebillIssueView>> ForwardAsync(Guid prebillId, int version, SeriesDocument document, Actor actor, CancellationToken ct) =>
        ChangeStateAsync(prebillId, version, actor, allSections: true, ct, async (prebill, totals, now) =>
        {
            if (prebill.State is not (PrebillState.Reviewed or PrebillState.ReviewedWithRestrictions))
            {
                return ("invalid-state", "Only a reviewed prebill can be released for a draft invoice or an invoice.");
            }

            if (document == SeriesDocument.Invoice && PrebillSnapshot.DraftRequired(prebill.Snapshot))
            {
                return (DraftInvoiceIssuer.DraftRequired, "This billing arrangement asks for a draft invoice first: release it for a draft invoice.");
            }

            if (totals is { Recalculating: true })
            {
                return ("recalculating", "The prebill is still being recalculated; try again in a few seconds.");
            }

            if (prebill.ValuesChanged)
            {
                return ("values-changed", "Rates changed some of this prebill's entries since it was generated: cancel and generate it again before releasing it.");
            }

            var before = prebill.State;
            prebill.Forward(document, actor.Login, now);
            await db.SaveChangesAsync(ct);
            db.PrebillEvents.Add(PrebillEvent.Record(prebill.Id, PrebillEventKind.Forwarded, actor.Login, now, prebill.Version, null,
                JsonSerializer.Serialize(new { before = before.ToString(), after = prebill.State.ToString() })));
            return (null, null);
        });

    /// <summary><b>Recolher</b> (§3.4.2): <i>Encaminhada para minuta</i> or <i>para faturar</i> → <i>Em ajuste</i> with an instruction; nothing is released.</summary>
    public Task<Outcome<PrebillIssueView>> RecallAsync(Guid prebillId, int version, string? instruction, Actor actor, CancellationToken ct)
    {
        instruction = instruction?.Trim();
        if (InstructionProblem(instruction) is { } problem)
        {
            return Task.FromResult(Outcome<PrebillIssueView>.Invalid([problem]));
        }

        return ChangeStateAsync(prebillId, version, actor, allSections: true, ct, async (prebill, _, now) =>
        {
            if (!PrebillStates.IsForwarded(prebill.State))
            {
                return ("invalid-state", "Only a prebill released for a draft invoice or an invoice and not yet issued can be recalled.");
            }

            var before = prebill.State;
            prebill.Adjust(instruction!, actor.Login, now);
            await db.SaveChangesAsync(ct);
            db.PrebillEvents.Add(PrebillEvent.Record(prebill.Id, PrebillEventKind.Recalled, actor.Login, now, prebill.Version, instruction,
                JsonSerializer.Serialize(new { before = before.ToString(), after = nameof(PrebillState.Adjusting) })));
            return (null, null);
        });
    }

    /// <summary>
    /// <b>Retornar à revisão</b> (§3.4.2): <i>Em ajuste</i> → its sections' roll-up; level 2 only (no section changes state). The edits that
    /// follow lock their own sections and re-read the header, as every edit does.
    /// </summary>
    public Task<Outcome<PrebillIssueView>> ReturnToReviewAsync(Guid prebillId, int version, Actor actor, CancellationToken ct) =>
        ChangeStateAsync(prebillId, version, actor, allSections: false, ct, async (prebill, totals, now) =>
        {
            if (prebill.State != PrebillState.Adjusting)
            {
                return ("invalid-state", "Only a prebill returned for changes goes back to review.");
            }

            var rolled = PrebillStates.RollUp(totals?.OpenSections ?? 1, totals?.RestrictedSections ?? 0);
            prebill.ReturnToReview(rolled);
            await db.SaveChangesAsync(ct);
            db.PrebillEvents.Add(PrebillEvent.Record(prebill.Id, PrebillEventKind.ReturnedToReview, actor.Login, now, prebill.Version, null,
                JsonSerializer.Serialize(new { before = nameof(PrebillState.Adjusting), after = rolled.ToString() })));
            return (null, null);
        });

    /// <summary>
    /// <b>Cancelar minuta e ajustar pré-fatura</b> (§3.1, O2 (a)): every Draft Invoice of the Pre-bill → <i>Cancelada</i> (numbers kept),
    /// the Pre-bill → <i>Em ajuste</i> with the instruction; lines and entries stay linked. Levels 2, 2a (its Drafts, number order), 3.
    /// </summary>
    public async Task<Outcome<PrebillIssueView>> CancelDraftsAsync(Guid prebillId, int version, string? instruction, Actor actor, CancellationToken ct)
    {
        instruction = instruction?.Trim();
        if (InstructionProblem(instruction) is { } problem)
        {
            return Outcome<PrebillIssueView>.Invalid([problem]);
        }

        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await PrebillLocks.LockTimeoutAsync(db, ct);
            if (await PrebillLocks.GuardAsync(() => db.Prebills.Where(p => p.Id == prebillId).ExecuteUpdateAsync(u => u.SetProperty(p => p.Version, p => p.Version), ct)) == 0)
            {
                return Outcome<PrebillIssueView>.Missing();
            }

            var prebill = await db.Prebills.FirstAsync(p => p.Id == prebillId, ct);
            if (prebill.Version != version)
            {
                return Outcome<PrebillIssueView>.Conflict();
            }

            if (prebill.State != PrebillState.DraftIssued)
            {
                return Refused("invalid-state", "Only a prebill whose draft invoices were issued can have them canceled.");
            }

            await DraftLocksAsync(prebillId, ct);
            var drafts = await db.DraftInvoices.Where(d => d.PrebillId == prebillId && (d.State == DraftInvoiceState.AwaitingApproval || d.State == DraftInvoiceState.Approved))
                .OrderBy(d => d.Number).ToListAsync(ct);
            await PrebillLocks.SectionsAsync(db, prebillId, await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).Select(s => s.Position).ToListAsync(ct), ct);
            var now = clock.Now;
            foreach (var draft in drafts)
            {
                draft.Cancel(instruction!, actor.Login, now);
                db.InvoiceEvents.Add(InvoiceEvent.Record(draft.Id, SeriesDocument.Draft, InvoiceEventKind.Canceled, actor.Login, now, instruction,
                    JsonSerializer.Serialize(new { way = "adjust", prebillId })));
            }

            prebill.Adjust(instruction!, actor.Login, now);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Outcome<PrebillIssueView>.Conflict();
            }

            db.PrebillEvents.Add(PrebillEvent.Record(prebillId, PrebillEventKind.DraftsCanceled, actor.Login, now, prebill.Version, instruction,
                JsonSerializer.Serialize(new { numbers = drafts.Select(d => d.Number), before = nameof(PrebillState.DraftIssued), after = nameof(PrebillState.Adjusting) })));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        return Outcome<PrebillIssueView>.Ok((await PrebillAsync(prebillId, actor, ct))!);
    }

    // ---- Issue ------------------------------------------------------------------------------------------------------------------------

    /// <summary><i>Emitir mesmo assim</i> by a User with no Active Profile (§3.4.6): 403, they choose a Profile first.</summary>
    public const string NoActiveProfile = "no-active-profile";

    /// <summary>The Permission that issues <paramref name="document"/> (§3.13): <c>draft-invoices.issue</c> or <c>invoices.issue</c>.</summary>
    public static string IssuePermission(SeriesDocument document) => document == SeriesDocument.Invoice ? P.InvoicesIssue : P.DraftInvoicesIssue;

    /// <summary>
    /// Queues an issue of Draft Invoices or Invoices (§3.4, §3.4.2, §3.4.4): one request, one unit per Pre-bill, one job. A single Pre-bill is checked here
    /// (state and version: 409 at once) and may carry typed due dates per Payor position; a bulk request is checked by each unit.
    /// </summary>
    public async Task<Outcome<IssueRequestView>> IssueAsync(
        SeriesDocument document, IReadOnlyList<Guid> prebillIds, int? version, IReadOnlyDictionary<int, DateOnly>? dueDates, Actor actor, CancellationToken ct,
        bool fromDrafts = false, IReadOnlyList<Guid>? unapprovedConfirmed = null)
    {
        var ids = prebillIds.Distinct().ToList();
        if (ids.Count == 0 || ids.Count > IssueRequest.MaxPrebills)
        {
            return Outcome<IssueRequestView>.Invalid("prebillIds", "count", $"Issue between 1 and {IssueRequest.MaxPrebills} prebills at a time.");
        }

        // Emitir mesmo assim (§3.4.6): one Pre-bill, from its Drafts, naming at most 100 of them, by a User holding both Permissions
        // with an Active Profile the commit can check again (checked here too, whatever the caller).
        var confirmed = (unapprovedConfirmed ?? []).Distinct().ToList();
        if (confirmed.Count > 0 && (!actor.Can(P.InvoicesIssue) || !actor.Can(P.InvoicesIssueUnapproved)))
        {
            return Outcome<IssueRequestView>.Forbid();
        }

        if (confirmed.Count > 0 && actor.ProfileId is null)
        {
            // The worker checks the issuer again with this Profile at the commit: a User with no Active Profile (the tenant-admin
            // bootstrap alone) chooses one first.
            return new(default, [new FieldProblem("", NoActiveProfile, "Choose an active role before issuing invoices without approval.")], Forbidden: true);
        }

        if (confirmed.Count > 0 && (!fromDrafts || ids.Count != 1))
        {
            return Outcome<IssueRequestView>.Invalid("unapprovedConfirmed", "single-only", "Invoices can be issued without approval only for one prebill at a time.");
        }

        if (confirmed.Count > IssueRequestUnit.MaxUnapprovedConfirmed)
        {
            return Outcome<IssueRequestView>.Invalid("unapprovedConfirmed", "count", $"Confirm at most {IssueRequestUnit.MaxUnapprovedConfirmed} draft invoices at a time.");
        }

        var today = (await businessDays.GetAsync(ct)).DayOf(clock.Now);
        string? typed = null;
        if (dueDates is { Count: > 0 })
        {
            if (ids.Count > 1)
            {
                return Outcome<IssueRequestView>.Invalid("dueDates", "single-only", "Due dates can be typed only when issuing one prebill.");
            }

            if (dueDates.Any(d => d.Value < today))
            {
                return Outcome<IssueRequestView>.Invalid("dueDates", "due-date-before-issue", "A due date can't be before today, the issue date.");
            }

            typed = JsonSerializer.Serialize(dueDates.ToDictionary(d => d.Key.ToString(CultureInfo.InvariantCulture), d => d.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        }

        // One Pre-bill: its row is locked first, so a second click waits for the first one's transaction and then sees its pending unit
        // (on 2026-12-05 a second click while the worker was down queued three requests for one Pre-bill; the later units were refused
        // under the lock, but nothing should be queued twice). A selection of several keeps its documented behaviour: a Pre-bill pending in another
        // request gets a unit refused already-issuing at once, the others are issued.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (ids.Count == 1)
        {
            try
            {
                if (await PrebillLocks.HeaderAsync(db, ids[0], ct) == 0)
                {
                    return Outcome<IssueRequestView>.Missing();
                }
            }
            catch (PrebillBusyException)
            {
                return RefusedIssue(PrebillBusyException.Code, "Someone else is changing this prebill; try again in a moment.");
            }
        }

        var pending = IssueTerms.Pending(db);
        var found = await db.Prebills.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => new
        {
            p.Id,
            p.State,
            p.Version,
            Marking = p.ItemStatusDone < p.ItemStatusGeneration,
            Pending = pending.Contains(p.Id),
        }).ToListAsync(ct);
        if (found.Count != ids.Count)
        {
            return Outcome<IssueRequestView>.Missing();
        }

        if (ids.Count == 1 && found[0].Pending)
        {
            return RefusedIssue(IssueTerms.AlreadyIssuing, "This prebill is already being issued: wait for that issue to finish.");
        }

        if (ids.Count == 1)
        {
            var one = found[0];
            if (version is { } v && v != one.Version)
            {
                return Outcome<IssueRequestView>.Conflict();
            }

            if (fromDrafts && one.State != PrebillState.DraftIssued)
            {
                return RefusedIssue("invalid-state", "Only a prebill whose draft invoices were issued can have its invoices issued from them.");
            }

            if (fromDrafts && (await settings.GetAsync(ct)).Boolean(InvoiceSettings.DraftApprovalRequired))
            {
                // The Pre-bill's live Drafts (≤ its Payors): every one awaiting approval must be one the issuer confirmed (§3.4.6).
                var live = await db.DraftInvoices.AsNoTracking()
                    .Where(d => d.PrebillId == one.Id && (d.State == DraftInvoiceState.AwaitingApproval || d.State == DraftInvoiceState.Approved))
                    .Select(d => new { d.Id, d.State }).ToListAsync(ct);
                if (confirmed.Any(c => live.All(d => d.Id != c)))
                {
                    return Outcome<IssueRequestView>.Invalid("unapprovedConfirmed", "unknown", "Name only draft invoices of this prebill that can still be invoiced.");
                }

                if (live.Any(d => d.State == DraftInvoiceState.AwaitingApproval && !confirmed.Contains(d.Id)))
                {
                    return confirmed.Count == 0
                        ? RefusedIssue(DraftInvoiceIssuer.DraftNotApproved, "Every draft invoice of this prebill must be approved before its invoices are issued.")
                        : RefusedIssue(DraftInvoiceIssuer.DraftNotApproved, "Another draft invoice of this prebill now awaits approval. Review the list and confirm again.");
                }

                // Only the Drafts awaiting approval now are kept: a named Draft approved since the page was read is issued as approved, and
                // an undo of its approval before the commit refuses the unit (it was never confirmed unapproved).
                confirmed = live.Where(d => d.State == DraftInvoiceState.AwaitingApproval && confirmed.Contains(d.Id)).Select(d => d.Id).ToList();
            }
            else
            {
                confirmed = []; // approval not required (or not from Drafts): nothing is issued without it
            }

            if (!fromDrafts && one.State != PrebillStates.ForwardedFor(document))
            {
                return document == SeriesDocument.Invoice
                    ? RefusedIssue("invalid-state", "Only a prebill released for an invoice can have its invoices issued.")
                    : RefusedIssue("invalid-state", "Only a prebill released for a draft invoice can have its draft invoices issued.");
            }

            if (one.Marking)
            {
                // The previous act's entries are still being updated (invoices.md §3.4.1): one generation at a time.
                return RefusedIssue(DraftInvoiceIssuer.ItemsStillMarking, "This prebill's entries are still being updated by the previous issue; try again in a few minutes.");
            }
        }

        var request = IssueRequest.Create(document, ids.Count, actor.Login, clock.Now, fromDrafts);
        db.IssueRequests.Add(request);
        // Each unit keeps the version its Pre-bill had now: the job refuses it stale if the Pre-bill changes while the request waits.
        var versions = found.ToDictionary(p => p.Id, p => p.Version);
        var busy = found.Where(p => p.Pending).Select(p => p.Id).ToHashSet();
        db.IssueRequestUnits.AddRange(ids.Select((id, i) => Unit(request.Id, i + 1, id, versions[id], typed, busy.Contains(id), confirmed, actor.ProfileId)));
        await SaveWithJobsAsync([request], actor, transaction, ct);
        return Outcome<IssueRequestView>.Ok((await RequestAsync(request.Id, actor, ct))!);
    }

    /// <summary>
    /// <i>Emitir fatura</i> from approved Draft Invoices (§3.4, plan step 4d): the Pre-bills of the Draft ids the User sees (or the
    /// Pre-bills given), each issued as one unit from <i>Minuta emitida</i>, its Invoices reusing its Drafts' amounts. One Pre-bill is
    /// checked here (state, version, approval); a bulk request by each unit, and every unit again under the Drafts' locks at its commit.
    /// </summary>
    public async Task<Outcome<IssueRequestView>> IssueFromDraftsAsync(
        IReadOnlyList<Guid>? prebillIds, IReadOnlyList<Guid>? draftIds, int? version, IReadOnlyDictionary<int, DateOnly>? dueDates, Actor actor, CancellationToken ct,
        IReadOnlyList<Guid>? unapprovedConfirmed = null)
    {
        var ids = (prebillIds ?? []).ToList();
        if (draftIds is { Count: > 0 })
        {
            var asked = draftIds.Distinct().ToList();
            if (asked.Count > IssueRequest.MaxPrebills)
            {
                return Outcome<IssueRequestView>.Invalid("draftIds", "count", $"Issue between 1 and {IssueRequest.MaxPrebills} draft invoices at a time.");
            }

            // Every asked Draft must be one the User sees, else 404 (as every bulk path): none is dropped silently.
            var visible = await VisibleAsync(actor, ct);
            var found = await visible.Where(d => asked.Contains(d.Id)).Select(d => new { d.Id, d.PrebillId }).ToListAsync(ct);
            if (found.Count != asked.Count)
            {
                return Outcome<IssueRequestView>.Missing();
            }

            ids.AddRange(found.Select(d => d.PrebillId).Distinct().Where(p => !ids.Contains(p)));
        }

        return await IssueAsync(SeriesDocument.Invoice, ids, version, dueDates, actor, ct, fromDrafts: true, unapprovedConfirmed);
    }

    /// <summary>
    /// The bulk <i>Emitir</i> of the Pre-bills list's <i>Encaminhadas</i> tab over its filter (§3.4.5): the Pre-bills
    /// <paramref name="visible"/> (the list's filters and visibility) holds in the state that issues <paramref name="document"/>, read once
    /// (at most <see cref="InvoiceLimits.BulkIssueMax"/> + 1 ids and versions) and every answer decided from that read: <c>nothing-to-issue</c>,
    /// <c>too-many</c> above the limit, <c>counts-changed</c> when they are not the <paramref name="expectedCount"/> the User saw (a count,
    /// not a set: every Pre-bill taken matches the filter and is forwarded for the document, and each unit is re-checked under its lock),
    /// <c>already-issuing</c> when one of them is a pending unit of a request still queued or running; else requests of
    /// <see cref="InvoiceLimits.BulkIssueChunk"/> Pre-bills, their units and their jobs written in one transaction.
    /// </summary>
    public async Task<Outcome<BulkIssueView>> IssueByFilterAsync(
        SeriesDocument document, IQueryable<Prebill> visible, int expectedCount, Actor actor, CancellationToken ct)
    {
        var state = PrebillStates.ForwardedFor(document);
        var forwarded = visible.Where(p => p.State == state);
        // In the list's order (newest first); ≤ 5,001 rows of (id, version) read once (≈ 200 KB).
        var pending = IssueTerms.Pending(db);
        var found = await forwarded.OrderByDescending(p => p.GeneratedAt).ThenByDescending(p => p.Id)
            .Select(p => new { p.Id, p.Version, Pending = pending.Contains(p.Id) }).Take(limits.BulkIssueMax + 1).ToListAsync(ct);
        if (found.Count == 0)
        {
            return new(default, [new FieldProblem("", "nothing-to-issue", "No prebill matching these filters is released for these documents.")], Stale: true);
        }

        if (found.Count > limits.BulkIssueMax)
        {
            return Outcome<BulkIssueView>.Invalid("filter", "too-many", $"Narrow the filters: at most {limits.BulkIssueMax} prebills at a time.");
        }

        if (found.Count != expectedCount)
        {
            return new(default, [new FieldProblem("", "counts-changed", $"{found.Count} prebills now match these filters, not {expectedCount}. Check them and issue again.")], Stale: true);
        }

        // Another issue still has some of them pending (two Users issuing the same filter): those get a unit refused already-issuing at
        // once, as the dialog's check announced, and the others are issued (§3.4.5). The pending flag comes with the ids, from the same
        // read; two requests saved at the same instant still pass, and then each unit is refused under its Pre-bill's lock as before.
        var requests = new List<IssueRequest>();
        foreach (var chunk in found.Chunk(limits.BulkIssueChunk))
        {
            var request = IssueRequest.Create(document, chunk.Length, actor.Login, clock.Now);
            requests.Add(request);
            db.IssueRequests.Add(request);
            db.IssueRequestUnits.AddRange(chunk.Select((p, i) => Unit(request.Id, i + 1, p.Id, p.Version, null, p.Pending)));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await SaveWithJobsAsync(requests, actor, transaction, ct);
        return Outcome<BulkIssueView>.Ok(new BulkIssueView(requests.Select(r => r.Id).ToList(), found.Count));
    }

    /// <summary>
    /// The bulk <i>Emitir</i> dialog's check before the click (§3.4.5, "known refusals"): of the Pre-bills <paramref name="visible"/> holds in
    /// the state that issues <paramref name="document"/>, how many each issue would refuse for a reason known now, and why: a billing office
    /// with no active series for the document (<c>no-series</c>, per office), no billing office, a pending unit of another issue
    /// (<c>already-issuing</c>), entries still being marked by a previous issue (<c>items-still-marking</c>) or amounts still being
    /// recalculated (<c>recalculating</c>); each with up to <see cref="RefusalExamples"/> Pre-bills to open. Reads at most
    /// <see cref="InvoiceLimits.BulkIssueMax"/> + 1 Pre-bills (id and number), their distinct billing offices (one row per Pre-bill and
    /// office: a few thousand), the offices' active series, and three semi-joins by index; writes nothing. Above the limit it answers the
    /// count only (the issue refuses <c>too-many</c> anyway).
    /// </summary>
    public async Task<BulkIssueCheck> CheckByFilterAsync(SeriesDocument document, IQueryable<Prebill> visible, CancellationToken ct)
    {
        var state = PrebillStates.ForwardedFor(document);
        var forwarded = visible.Where(p => p.State == state);
        // One read of the Pre-bills with the flags the issue checks (the same rules, IssueTerms), so the answer is about these Pre-bills
        // and no other: one forwarded meanwhile is neither counted nor refused.
        var pending = IssueTerms.Pending(db);
        var recalculating = db.PrebillTotals.Where(IssueTerms.IsRecalculating).Select(t => t.PrebillId);
        var marking = db.Prebills.Where(IssueTerms.IsMarking).Select(p => p.Id);
        var found = await forwarded.OrderByDescending(p => p.GeneratedAt).ThenByDescending(p => p.Id)
            .Select(p => new
            {
                p.Id,
                p.Number,
                Pending = pending.Contains(p.Id),
                Marking = marking.Contains(p.Id),
                Recalculating = recalculating.Contains(p.Id),
            })
            .Take(limits.BulkIssueMax + 1).ToListAsync(ct);
        if (found.Count == 0 || found.Count > limits.BulkIssueMax)
        {
            return new BulkIssueCheck(document, found.Count, 0, []);
        }

        var numbers = found.ToDictionary(p => p.Id, p => p.Number);
        // Each Pre-bill's billing offices: its Payors' (frozen per Payor row), else its own when a row has none or it has no rows.
        var places = await (from p in forwarded
                            from t in db.PrebillPayorTotals.Where(t => t.PrebillId == p.Id).DefaultIfEmpty()
                            select new { p.Id, Office = t != null && t.BillingOfficeId != null ? t.BillingOfficeId : p.BillingOfficeId, p.Currency })
            .Distinct().ToListAsync(ct);
        var offices = places.Select(x => x.Office).OfType<Guid>().Distinct().ToList();
        var kinds = await SeriesKindsAsync(offices, document, ct);
        var refused = new Dictionary<(string Code, Guid? Office), List<Guid>>();
        void Refuse(string code, Guid? office, Guid prebill)
        {
            if (!refused.TryGetValue((code, office), out var list))
            {
                refused[(code, office)] = list = [];
            }

            if (!list.Contains(prebill))
            {
                list.Add(prebill);
            }
        }

        foreach (var place in places.Where(x => numbers.ContainsKey(x.Id)))
        {
            if (place.Office is not { } office)
            {
                Refuse(IssueTerms.NoBillingOffice, null, place.Id);
            }
            else if (!HasSeries(kinds, office, document, place.Currency))
            {
                Refuse("no-series", office, place.Id);
            }
        }

        foreach (var p in found)
        {
            if (p.Pending)
            {
                Refuse(IssueTerms.AlreadyIssuing, null, p.Id);
            }

            if (p.Marking)
            {
                Refuse(DraftInvoiceIssuer.ItemsStillMarking, null, p.Id);
            }

            if (p.Recalculating)
            {
                Refuse(IssueTerms.Recalculating, null, p.Id);
            }
        }

        var names = await referenceLists.GetAsync(ReferenceList.Office, refused.Keys.Select(k => k.Office).OfType<Guid>().Distinct().ToList(), ct);
        var refusals = refused
            .Select(r => new BulkIssueRefusal(r.Key.Code, r.Value.Count,
                r.Key.Office is { } o ? names.TryGetValue(o, out var entry) ? OfficeRef.From(entry) : new OfficeRef(o, null, "—", null, null, false) : null,
                r.Value.Where(numbers.ContainsKey).OrderBy(id => numbers[id]).Take(RefusalExamples).Select(id => new PrebillLink(id, numbers[id])).ToList()))
            .OrderByDescending(r => r.Count).ThenBy(r => r.Code, StringComparer.Ordinal).ToList();
        var refusedAny = refused.Values.SelectMany(v => v).Distinct().Count();
        return new BulkIssueCheck(document, found.Count, found.Count - refusedAny, refusals);
    }

    /// <summary>A unit of a request; one whose Pre-bill another issue still has pending is refused <c>already-issuing</c> at once.</summary>
    private static IssueRequestUnit Unit(
        Guid requestId, int seq, Guid prebillId, int version, string? dueDates, bool pending, IReadOnlyCollection<Guid>? unapprovedConfirmed = null, Guid? issuerProfileId = null)
    {
        var unit = IssueRequestUnit.Create(requestId, seq, prebillId, version, dueDates, unapprovedConfirmed, issuerProfileId);
        if (pending)
        {
            unit.Refuse(IssueTerms.AlreadyIssuing, null);
        }

        return unit;
    }

    /// <summary>The Pre-bills a known refusal names for the User to open (the rest are counted).</summary>
    public const int RefusalExamples = 5;

    /// <summary>
    /// Saves the tracked requests and their units and queues one issue job per request in the same transaction (§3.4.2): a request
    /// never exists without its job, nor a job without its request.
    /// </summary>
    private async Task SaveWithJobsAsync(IReadOnlyList<IssueRequest> requests, Actor actor, IDbContextTransaction transaction, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        await jobs.EnqueueManyAsync(DraftInvoiceIssuer.Kind, requests.Select(r => r.Id).ToList(), actor.Login, transaction.GetDbTransaction(), ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>An issue request and how each of its Pre-bills ended (≤ 500 units, read whole).</summary>
    /// <param name="worker">Also read the worker heartbeat while it waits or runs (the screen's follow; not the answer to the click).</param>
    public async Task<IssueRequestView?> RequestAsync(Guid requestId, Actor actor, CancellationToken ct, bool worker = false)
    {
        var request = await db.IssueRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null || (request.RequestedBy != actor.Login && !MaySeeAll(actor)))
        {
            return null;
        }

        var units = await (from u in db.IssueRequestUnits.AsNoTracking()
                           join p in db.Prebills.AsNoTracking() on u.PrebillId equals p.Id
                           where u.RequestId == requestId
                           orderby u.Seq
                           select new IssueRequestUnitView(u.Seq, u.PrebillId, p.Number, u.Outcome, u.Code, u.FirstNumber, u.LastNumber)).ToListAsync(ct);
        return new IssueRequestView(request.Id, request.Document, request.State, request.Total, request.Issued, request.Refused, request.RequestedBy, request.CreatedAt,
            request.EndedAt, request.EndCode, units)
        {
            Worker = worker && request.State is IssueRequestState.Queued or IssueRequestState.Running ? await heartbeat.ReadAsync(ct) : null,
        };
    }

    /// <summary>
    /// The issue dialog's numbers (§3.4 "The issue dialog"), as the job will write them: per Payor the net and due date (from the stored
    /// Payor totals, which the Issuance is checked against), the series and the first number it would take, the rates kept with their age,
    /// and the problems that would refuse the issue. Reads ≤ 500 Payor rows and a handful of others; writes nothing.
    /// </summary>
    public async Task<IssuePreview?> PreviewAsync(Guid prebillId, Actor actor, CancellationToken ct)
    {
        var prebill = await db.Prebills.AsNoTracking().FirstOrDefaultAsync(p => p.Id == prebillId, ct);
        if (prebill is null)
        {
            return null;
        }

        var amounts = actor.Can(PrebillService.ViewAmounts);
        var problems = new List<string>();
        // The document the Pre-bill's state issues: an Invoice from para faturar, else a Draft (the state problem says the rest).
        var document = prebill.State == PrebillState.ForwardedInvoice ? SeriesDocument.Invoice : SeriesDocument.Draft;
        if (prebill.State != PrebillStates.ForwardedFor(document))
        {
            problems.Add("invalid-state");
        }

        if (document == SeriesDocument.Invoice && PrebillSnapshot.DraftRequired(prebill.Snapshot))
        {
            problems.Add(DraftInvoiceIssuer.DraftRequired);
        }

        if (await db.PrebillTotals.AsNoTracking().AnyAsync(t => t.PrebillId == prebillId && t.RespreadGeneration != t.CleanGeneration, ct))
        {
            problems.Add("recalculating");
        }

        var payors = await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == prebillId).OrderBy(t => t.PayorPosition).Take(500).ToListAsync(ct);
        var offices = payors.Select(p => IssueTerms.OfficeOf(p, prebill)).ToList();
        var dates = await IssueTerms.LoadAsync(db, businessDays, settings, prebill, offices, clock.Now, ct);
        if (payors.Count == 0)
        {
            problems.Add("no-payors");
        }

        if (payors.Any(p => p.Net < 0m))
        {
            problems.Add("net-not-positive");
        }

        // The job's two other refusals, shown before the click (prebill-review §3.12: expenses are designed in, not built).
        if (payors.Any(p => p.SplitStored))
        {
            problems.Add("legacy-split");
        }

        if (await db.PrebillMatters.AsNoTracking().AnyAsync(m => m.PrebillId == prebillId && m.Expenses != 0m, ct))
        {
            problems.Add("expenses-not-supported");
        }

        // Each Payor's Draft in its billing office's series (§3.3): per office, the numbers its Payors would take, in Payor order.
        if (offices.Any(o => o is null) || (payors.Count == 0 && dates.OfficeId is null))
        {
            problems.Add(IssueTerms.NoBillingOffice);
        }

        var used = offices.OfType<Guid>().Distinct().ToList();
        if (used.Count == 0 && dates.OfficeId is { } prebillOffice)
        {
            used.Add(prebillOffice); // no Payor rows: the Pre-bill's office still says whether a series exists
        }

        // Each office's series for the document, the Series Kind chosen as the commit will (InvoiceSeries.Choose, §3.3).
        var choice = IssueTerms.SeriesChoice(document, prebill.Currency, []);
        var seriesRows = (await db.InvoiceSeries.AsNoTracking().Include(s => s.Reserved)
                .Where(s => used.Contains(s.OfficeId) && s.Document == document && s.Active).ToListAsync(ct))
            .GroupBy(s => s.OfficeId)
            .Select(g => InvoiceSeries.Choose(choice with { ActiveKinds = g.Select(s => s.Kind).ToList() }) is { } kind ? g.First(s => s.Kind == kind) : null)
            .OfType<InvoiceNumberingSeries>().ToList();
        var officeNames = await referenceLists.GetAsync(ReferenceList.Office, used, ct);
        var seriesList = new List<SeriesPreview>();
        var missing = new List<OfficeRef>();
        var numberAt = new Dictionary<int, (long Number, string? Prefix)>();
        foreach (var office in used.Order())
        {
            var row = seriesRows.FirstOrDefault(r => r.OfficeId == office);
            if (row is null)
            {
                // Named in the dialog, with a way to create the series for that office (Administração › Séries de faturas).
                problems.Add("no-series");
                missing.Add(officeNames.TryGetValue(office, out var named) ? OfficeRef.From(named) : new OfficeRef(office, null, "—", null, null, false));
                continue;
            }

            var positions = payors.Where((p, i) => offices[i] == office).Select(p => p.PayorPosition).ToList();
            var count = Math.Max(positions.Count, 1);
            var allocation = InvoiceSeries.Allocate(row.NextNumber, count, row.LastNumber, row.Reserved.Select(r => new NumberRange(r.From, r.To)).ToList());
            if (allocation.Exhausted(count))
            {
                problems.Add("series-exhausted");
                continue;
            }

            for (var k = 0; k < positions.Count; k++)
            {
                numberAt[positions[k]] = (allocation.Numbers[k], row.Prefix);
            }

            seriesList.Add(new SeriesPreview(row.Id, office, row.Prefix, allocation.Numbers.FirstOrDefault())
            {
                Kind = row.Kind,
                Office = officeNames.TryGetValue(office, out var entry) ? OfficeRef.From(entry) : null,
            });
        }

        // The Pre-bill's own office's series first (the summary line), then the others.
        var series = seriesList.FirstOrDefault(x => x.OfficeId == dates.OfficeId) ?? seriesList.FirstOrDefault();

        var people = payors.Select(p => p.PersonId).OfType<Guid>().ToList();
        var addresses = await PersonAddressesAsync(people, ct);
        var names = await PersonNamesAsync(people, ct);
        var rows = payors.Select((p, i) =>
        {
            var currency = p.PayorCurrency ?? prebill.Currency;
            var due = dates.For(p.PayorId, currency, offices[i]);
            var hasAddress = p.PersonId is { } person && addresses.Contains(person);
            return new IssuePreviewPayor(p.PayorPosition, p.PersonId, p.PersonId is { } id ? names.GetValueOrDefault(id) : null, p.Share, prebill.Currency,
                amounts ? p.Gross : null, amounts ? p.Discounts : null, amounts ? p.Net : null, p.PayorCurrency, amounts ? p.NetInPayorCurrency : null,
                due.DueDate, due.Origin, PaymentTermsCodec.Summary(due.Terms), due.DefaultDays, hasAddress)
            {
                OfficeId = offices[i],
                Office = offices[i] is { } o && officeNames.TryGetValue(o, out var office) ? OfficeRef.From(office) : null,
                Number = numberAt.TryGetValue(p.PayorPosition, out var n) ? n.Number : null,
                Prefix = numberAt.TryGetValue(p.PayorPosition, out var x) ? x.Prefix : null,
            };
        }).ToList();
        if (rows.Any(r => !r.HasAddress))
        {
            problems.Add("payor-without-address");
        }

        var rates = await db.PrebillExchangeRates.AsNoTracking().Where(r => r.PrebillId == prebillId).OrderBy(r => r.FromCurrency).ThenBy(r => r.ToCurrency)
            .Select(r => new { r.FromCurrency, r.ToCurrency, r.Rate, r.RateDate, r.Source }).ToListAsync(ct);
        var rateRows = rates.Select(r => new IssuePreviewRate(r.FromCurrency, r.ToCurrency, amounts ? r.Rate : null, r.RateDate, r.Source,
            dates.IssueDate.DayNumber - r.RateDate.DayNumber)).ToList();
        var warn = dates.RateAgeWarningDays;
        return new IssuePreview(prebillId, prebill.State, prebill.Version, dates.IssueDate, dates.OfficeId, series, payors.Count, rows, rateRows, warn,
            warn > 0 && rateRows.Any(r => r.AgeDays > warn), problems.Distinct().ToList())
        {
            AllSeries = seriesList,
            Document = document,
            MissingSeries = missing,
        };
    }

    // ---- Minutas list and page --------------------------------------------------------------------------------------------------------

    /// <summary>The list's tabs (§3.15): awaiting, approved, invoiced, canceled, all.</summary>
    public static DraftInvoiceState? TabState(string? tab) => tab switch
    {
        "awaiting" => DraftInvoiceState.AwaitingApproval,
        "approved" => DraftInvoiceState.Approved,
        "invoiced" => DraftInvoiceState.Invoiced,
        "canceled" => DraftInvoiceState.Canceled,
        _ => null,
    };

    /// <summary>
    /// The Minutas list (§3.14): keyset on (issue date desc, id desc), 25–100 a page, filters as chips, counts per tab on the first page
    /// (one grouped count with the filter). Without <see cref="MaySeeAll"/>, only the Drafts of Pre-bills the User reviews or reviewed, or
    /// is the billing attorney of (§3.13).
    /// </summary>
    public async Task<DraftInvoicePage> ListAsync(DraftInvoiceQuery q, Actor actor, CancellationToken ct)
    {
        var pageSize = Math.Clamp(q.PageSize, 25, 100);
        var filtered = await VisibleAsync(actor, ct);
        filtered = Filter(filtered, q);
        DraftInvoiceCounts? counts = null;
        var after = DraftCursor.Parse(q.After);
        if (after is null)
        {
            var byState = await filtered.GroupBy(d => d.State).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            int Of(DraftInvoiceState s) => byState.Where(x => x.Key == s).Sum(x => x.Count);
            counts = new DraftInvoiceCounts(Of(DraftInvoiceState.AwaitingApproval), Of(DraftInvoiceState.Approved), Of(DraftInvoiceState.Invoiced),
                Of(DraftInvoiceState.Canceled), byState.Sum(x => x.Count));
        }

        var query = TabState(q.Tab) is { } state ? filtered.Where(d => d.State == state) : filtered;
        if (after is { } c)
        {
            query = query.Where(d => d.IssueDate < c.Day || (d.IssueDate == c.Day && d.Id.CompareTo(c.Id) < 0));
        }

        var rows = await query.OrderByDescending(d => d.IssueDate).ThenByDescending(d => d.Id).Take(pageSize + 1)
            .Select(d => new
            {
                d.Id,
                d.Number,
                d.Prefix,
                d.State,
                d.PrebillId,
                d.PrebillNumber,
                d.ArrangementId,
                d.ClientId,
                d.OfficeId,
                d.PayorName,
                d.PayorPosition,
                d.IssueDate,
                d.DueDate,
                d.ApprovalDue,
                d.Currency,
                d.Net,
                d.PayorCurrency,
                d.NetPayorCurrency,
                d.ApprovedAt,
                d.Version,
            }).ToListAsync(ct);
        var page = rows.Take(pageSize).ToList();
        var clientNames = await clients.GetAsync(page.Select(r => r.ClientId).Distinct().ToList(), ct);
        var arrangementIds = page.Select(r => r.ArrangementId).Distinct().ToList();
        var arrangements = await db.Arrangements.AsNoTracking().IgnoreAutoIncludes().Where(a => arrangementIds.Contains(a.Id))
            .Select(a => new { a.Id, a.Code, a.Name, a.Active }).ToDictionaryAsync(a => a.Id, ct);
        var amounts = actor.Can(PrebillService.ViewAmounts);
        var items = page.Select(r => new DraftInvoiceRow(
            r.Id, r.Number, r.Prefix, r.State, r.PrebillId, r.PrebillNumber,
            clientNames.GetValueOrDefault(r.ClientId) is { } cl ? new PrebillClient(cl.Id, cl.Code, cl.Name) : new PrebillClient(r.ClientId, "", ""),
            arrangements.GetValueOrDefault(r.ArrangementId) is { } a ? new ArrangementRef(a.Id, a.Code, a.Name, a.Active) : null,
            r.OfficeId, r.PayorName, r.PayorPosition, r.IssueDate, r.DueDate, r.ApprovalDue, r.Currency, amounts ? r.Net : null, r.PayorCurrency,
            amounts ? r.NetPayorCurrency : null, r.ApprovedAt, r.Version)).ToList();
        var next = rows.Count > pageSize ? DraftCursor.Format(page[^1].IssueDate, page[^1].Id) : null;
        return new DraftInvoicePage(items, next, pageSize, counts);
    }

    /// <summary>The Drafts the User may see, as a query (<see cref="MaySeeAll"/> or the visibility rule of §3.13).</summary>
    internal async Task<IQueryable<DraftInvoice>> VisibleAsync(Actor actor, CancellationToken ct)
    {
        var all = db.DraftInvoices.AsNoTracking();
        if (MaySeeAll(actor))
        {
            return all;
        }

        var me = await professionals.OfLoginAsync(actor.Login, ct);
        if (me is not { } m)
        {
            return all.Where(d => false);
        }

        // Through a Pre-bill they reviewed only while their Active Profile lets them review (invoices.md §3.13: "the same visibility rule
        // as PR §3.2", owner decision 2026-12-04); as the billing attorney, always.
        return PrebillReviewerRights.ActsAsReviewer(actor)
            ? all.Where(d => d.BillingAttorneyId == m || db.PrebillReviewers.Any(r => r.ProfessionalId == m && r.PrebillId == d.PrebillId))
            : all.Where(d => d.BillingAttorneyId == m);
    }

    internal static IQueryable<DraftInvoice> Filter(IQueryable<DraftInvoice> query, DraftInvoiceQuery q)
    {
        if (q.ClientId is { } clientId)
        {
            query = query.Where(d => d.ClientId == clientId);
        }

        if (q.ArrangementId is { } arrangementId)
        {
            query = query.Where(d => d.ArrangementId == arrangementId);
        }

        if (q.OfficeId is { } officeId)
        {
            query = query.Where(d => d.OfficeId == officeId);
        }

        if (q.BillingAttorneyId is { } attorneyId)
        {
            query = query.Where(d => d.BillingAttorneyId == attorneyId);
        }

        if (q.PrebillId is { } prebillId)
        {
            query = query.Where(d => d.PrebillId == prebillId);
        }

        if (q.From is { } from)
        {
            query = query.Where(d => d.IssueDate >= from);
        }

        if (q.To is { } to)
        {
            query = query.Where(d => d.IssueDate <= to);
        }

        if (q.Number is { } number)
        {
            query = query.Where(d => d.Number == number);
        }

        return query;
    }

    /// <summary>A Draft Invoice's page: header, Payor data frozen at issue, totals and the rates used.</summary>
    public async Task<DraftInvoiceView?> GetAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var draft = await (await VisibleAsync(actor, ct)).FirstOrDefaultAsync(d => d.Id == id, ct);
        if (draft is null)
        {
            return null;
        }

        var amounts = actor.Can(PrebillService.ViewAmounts);
        var client = (await clients.GetAsync([draft.ClientId], ct)).GetValueOrDefault(draft.ClientId);
        var arrangement = await db.Arrangements.AsNoTracking().IgnoreAutoIncludes().Where(a => a.Id == draft.ArrangementId)
            .Select(a => new ArrangementRef(a.Id, a.Code, a.Name, a.Active)).FirstOrDefaultAsync(ct);
        var rates = await db.IssuanceExchangeRates.AsNoTracking().Where(r => r.IssuanceId == draft.IssuanceId).OrderBy(r => r.FromCurrency)
            .Select(r => new IssuanceRateView(r.FromCurrency, r.ToCurrency, amounts ? r.Rate : null, r.RateDate, r.Source, r.Bulletin, r.Updated)).ToListAsync(ct);
        // The Issuance's Drafts in one read: how many, and how many still await approval (they block Emitir fatura when it is required).
        var issued = await db.DraftInvoices.AsNoTracking().Where(d => d.IssuanceId == draft.IssuanceId).GroupBy(d => 1)
            .Select(g => new { Count = g.Count(), Awaiting = g.Count(d => d.State == DraftInvoiceState.AwaitingApproval) }).FirstOrDefaultAsync(ct);
        var siblings = issued?.Count ?? 0;
        var live = draft.State is DraftInvoiceState.AwaitingApproval or DraftInvoiceState.Approved;
        var blockedBy = live && issued?.Awaiting > 0 && (await settings.GetAsync(ct)).Boolean(InvoiceSettings.DraftApprovalRequired)
            ? DraftInvoiceIssuer.DraftNotApproved
            : null;
        // Emitir mesmo assim (§3.4.6): the Drafts awaiting approval the confirmation names, only while they block and only for a User
        // who may issue anyway (≤ 101 read); nobody else gets the other Payors' names, and approve and undo pay no extra query.
        IReadOnlyList<UnapprovedDraft>? unapproved = null;
        if (blockedBy is not null && actor.Can(P.InvoicesIssue) && actor.Can(P.InvoicesIssueUnapproved))
        {
            unapproved = await db.DraftInvoices.AsNoTracking().Where(d => d.IssuanceId == draft.IssuanceId && d.State == DraftInvoiceState.AwaitingApproval)
                .OrderBy(d => d.PayorPosition).Take(IssueRequestUnit.MaxUnapprovedConfirmed + 1)
                .Select(d => new UnapprovedDraft(d.Id, d.Number, d.Prefix, d.PayorName)).ToListAsync(ct);
        }

        var matterCount = await db.IssuanceAmounts.AsNoTracking().CountAsync(a => a.IssuanceId == draft.IssuanceId && a.PayorPosition == draft.PayorPosition, ct);
        return new DraftInvoiceView(
            draft.Id, draft.Number, draft.Prefix, draft.State, draft.PrebillId, draft.PrebillNumber,
            client is { } c ? new PrebillClient(c.Id, c.Code, c.Name) : new PrebillClient(draft.ClientId, "", ""), arrangement, draft.OfficeId, draft.PayorId,
            draft.PayorPosition, draft.PersonId, draft.PayorName, draft.BillingAttorneyId, draft.IssueDate, draft.DueDate, draft.ApprovalDue, draft.Currency,
            amounts ? draft.Gross : null, amounts ? draft.Discounts : null, amounts ? draft.Net : null, draft.PayorCurrency, amounts ? draft.PayorRate : null,
            amounts ? draft.NetPayorCurrency : null, Addressee(draft.Addressee), draft.ApprovedBy, draft.ApprovedAt, draft.ApproverName, draft.ApprovalNote,
            draft.CanceledBy, draft.CanceledAt, draft.CancelReason, rates, siblings, matterCount, draft.CreatedBy, draft.CreatedAt, draft.Version)
        {
            InvoiceId = draft.InvoiceId,
            IssueBlockedBy = blockedBy,
            UnapprovedDrafts = unapproved,
        };
    }

    /// <summary>The Draft's Matters with this Payor's amounts and discount lines (the Issuance, keyset on Matter position, 50 a page).</summary>
    public async Task<DraftMatterPage?> MattersAsync(Guid id, int? after, Actor actor, CancellationToken ct)
    {
        var draft = await (await VisibleAsync(actor, ct)).Where(d => d.Id == id).Select(d => new { d.IssuanceId, d.PayorPosition }).FirstOrDefaultAsync(ct);
        if (draft is null)
        {
            return null;
        }

        const int pageSize = 50;
        var rows = await db.IssuanceAmounts.AsNoTracking()
            .Where(a => a.IssuanceId == draft.IssuanceId && a.PayorPosition == draft.PayorPosition && (after == null || a.MatterPosition > after))
            .OrderBy(a => a.MatterPosition).ThenBy(a => a.ItemKind).Take(pageSize + 1).ToListAsync(ct);
        var page = rows.Take(pageSize).ToList();
        var positions = page.Select(r => r.MatterPosition).Distinct().ToList();
        var lines = await db.IssuanceDiscounts.AsNoTracking()
            .Where(d => d.IssuanceId == draft.IssuanceId && d.PayorPosition == draft.PayorPosition && positions.Contains(d.MatterPosition))
            .OrderBy(d => d.MatterPosition).ThenBy(d => d.Position).ToListAsync(ct);
        var names = await matters.GetAsync(page.Select(r => r.MatterId).Distinct().ToList(), ct);
        var amounts = actor.Can(PrebillService.ViewAmounts);
        var byMatter = lines.ToLookup(l => l.MatterPosition);
        var items = page.Select(r => new DraftMatterRow(r.MatterId, r.MatterPosition, names.GetValueOrDefault(r.MatterId)?.Code, names.GetValueOrDefault(r.MatterId)?.Title,
            r.ItemKind, amounts ? r.Gross : null, amounts ? r.Discounts : null, amounts ? r.Net : null,
            byMatter[r.MatterPosition].Select(l => new DraftDiscountRow(l.Label, l.Source, l.Percent, amounts ? l.Amount : null)).ToList())).ToList();
        return new DraftMatterPage(items, rows.Count > pageSize ? page[^1].MatterPosition : null);
    }

    /// <summary>The Draft's history (§3.16), newest first, 50 a page by keyset.</summary>
    public async Task<DraftEventPage?> EventsAsync(Guid id, Guid? before, Actor actor, CancellationToken ct)
    {
        if (!await (await VisibleAsync(actor, ct)).AnyAsync(d => d.Id == id, ct))
        {
            return null;
        }

        const int pageSize = 50;
        var query = db.InvoiceEvents.AsNoTracking().Where(e => e.DocumentId == id);
        if (before is { } b && await db.InvoiceEvents.AsNoTracking().Where(e => e.Id == b).Select(e => (DateTimeOffset?)e.At).FirstOrDefaultAsync(ct) is { } at)
        {
            query = query.Where(e => e.At < at || (e.At == at && e.Id.CompareTo(b) < 0));
        }

        var rows = await query.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).Take(pageSize + 1)
            .Select(e => new DraftEventRow(e.Id, e.Kind, e.At, e.By, e.Reason, e.Detail)).ToListAsync(ct);
        return new DraftEventPage(rows.Take(pageSize).ToList(), rows.Count > pageSize ? rows[pageSize - 1].Id : null);
    }

    /// <summary><b>Registrar aprovação</b>: <i>Aguardando aprovação</i> → <i>Aprovada</i> (level 2a: that Draft only).</summary>
    public Task<Outcome<DraftInvoiceView>> ApproveAsync(Guid id, int version, string? approverName, string? note, Actor actor, CancellationToken ct)
    {
        approverName = string.IsNullOrWhiteSpace(approverName) ? null : approverName.Trim();
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (approverName is { Length: > DraftInvoice.ApproverMaxLength })
        {
            return Task.FromResult(Outcome<DraftInvoiceView>.Invalid("approverName", "too-long", $"At most {DraftInvoice.ApproverMaxLength} characters."));
        }

        if (note is { Length: > DraftInvoice.TextMaxLength })
        {
            return Task.FromResult(Outcome<DraftInvoiceView>.Invalid("note", "too-long", $"At most {DraftInvoice.TextMaxLength} characters."));
        }

        return DraftActAsync(id, version, actor, ct, (draft, now) =>
        {
            if (draft.State != DraftInvoiceState.AwaitingApproval)
            {
                return ("invalid-state", "Only a draft invoice awaiting approval can be approved.");
            }

            draft.Approve(approverName, note, actor.Login, now);
            db.InvoiceEvents.Add(InvoiceEvent.Record(draft.Id, SeriesDocument.Draft, InvoiceEventKind.Approved, actor.Login, now, note,
                JsonSerializer.Serialize(new { approverName })));
            return (null, null);
        });
    }

    /// <summary><b>Desfazer aprovação</b>: <i>Aprovada</i> → <i>Aguardando aprovação</i>, with a reason (level 2a).</summary>
    public Task<Outcome<DraftInvoiceView>> UndoApprovalAsync(Guid id, int version, string? reason, Actor actor, CancellationToken ct)
    {
        reason = reason?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            return Task.FromResult(Outcome<DraftInvoiceView>.Invalid("reason", "required", "Say why the approval is undone."));
        }

        if (reason.Length > DraftInvoice.TextMaxLength)
        {
            return Task.FromResult(Outcome<DraftInvoiceView>.Invalid("reason", "too-long", $"At most {DraftInvoice.TextMaxLength} characters."));
        }

        return DraftActAsync(id, version, actor, ct, (draft, now) =>
        {
            if (draft.State != DraftInvoiceState.Approved)
            {
                return ("invalid-state", "Only an approved draft invoice can have its approval undone.");
            }

            draft.UndoApproval();
            db.InvoiceEvents.Add(InvoiceEvent.Record(draft.Id, SeriesDocument.Draft, InvoiceEventKind.ApprovalUndone, actor.Login, now, reason));
            return (null, null);
        });
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------------------------------

    private async Task<Outcome<DraftInvoiceView>> DraftActAsync(Guid id, int version, Actor actor, CancellationToken ct, Func<DraftInvoice, DateTimeOffset, (string? Code, string? Message)> act)
    {
        if (!await (await VisibleAsync(actor, ct)).AnyAsync(d => d.Id == id, ct))
        {
            return Outcome<DraftInvoiceView>.Missing();
        }

        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await PrebillLocks.LockTimeoutAsync(db, ct);
            await PrebillLocks.GuardAsync(() => db.DraftInvoices.Where(d => d.Id == id).ExecuteUpdateAsync(u => u.SetProperty(d => d.Version, d => d.Version), ct));
            var draft = await db.DraftInvoices.FirstAsync(d => d.Id == id, ct);
            if (draft.Version != version)
            {
                return Outcome<DraftInvoiceView>.Conflict();
            }

            var (code, message) = act(draft, clock.Now);
            if (code is not null)
            {
                return new(default, [new FieldProblem("", code, message ?? code)], Stale: true);
            }

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Outcome<DraftInvoiceView>.Conflict();
            }

            await transaction.CommitAsync(ct);
        }

        db.ChangeTracker.Clear();
        return Outcome<DraftInvoiceView>.Ok((await GetAsync(id, actor, ct))!);
    }

    /// <summary>
    /// A Pre-bill state change: level 2 (the header, by a no-op update), then every section (3) when <paramref name="allSections"/>, in one
    /// transaction. <paramref name="change"/> returns a refusal code and message, or writes and returns nulls.
    /// </summary>
    private async Task<Outcome<PrebillIssueView>> ChangeStateAsync(
        Guid prebillId, int version, Actor actor, bool allSections, CancellationToken ct,
        Func<Prebill, PrebillTotalsRow?, DateTimeOffset, Task<(string? Code, string? Message)>> change)
    {
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await PrebillLocks.LockTimeoutAsync(db, ct);
            if (await PrebillLocks.GuardAsync(() => db.Prebills.Where(p => p.Id == prebillId).ExecuteUpdateAsync(u => u.SetProperty(p => p.Version, p => p.Version), ct)) == 0)
            {
                return Outcome<PrebillIssueView>.Missing();
            }

            var prebill = await db.Prebills.FirstAsync(p => p.Id == prebillId, ct);
            if (prebill.Version != version)
            {
                return Outcome<PrebillIssueView>.Conflict();
            }

            if (allSections)
            {
                await PrebillLocks.SectionsAsync(db, prebillId, await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).Select(s => s.Position).ToListAsync(ct), ct);
            }

            var totals = await db.PrebillTotals.AsNoTracking().FirstOrDefaultAsync(t => t.PrebillId == prebillId, ct);
            var (code, message) = await change(prebill, totals, clock.Now);
            if (code is not null)
            {
                return Refused(code, message ?? code);
            }

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Outcome<PrebillIssueView>.Conflict();
            }

            await transaction.CommitAsync(ct);
        }

        db.ChangeTracker.Clear();
        return Outcome<PrebillIssueView>.Ok((await PrebillAsync(prebillId, actor, ct))!);
    }

    /// <summary>Level 2a: the Pre-bill's Draft Invoices, locked in number order by one statement (≤ 500 rows: one per Payor of each issue).</summary>
    private async Task DraftLocksAsync(Guid prebillId, CancellationToken ct)
    {
        var sql = db.IsOracle()
            ? "SELECT ID FROM DRAFT_INVOICE WHERE PREBILL_ID = {0} ORDER BY DRAFT_NUMBER FOR UPDATE WAIT 5"
            : "SELECT id FROM draft_invoice WHERE prebill_id = {0} ORDER BY draft_number FOR UPDATE";
        await PrebillLocks.GuardAsync(() => db.Database.ExecuteSqlRawAsync(sql, [prebillId], ct));
    }

    private async Task<HashSet<Guid>> PersonAddressesAsync(IReadOnlyCollection<Guid> people, CancellationToken ct) =>
        people.Count == 0 ? [] : [.. (await persons.AddressesAsync(people, ct)).Where(e => e.Value.Count > 0).Select(e => e.Key)];

    private async Task<Dictionary<Guid, string>> PersonNamesAsync(IReadOnlyCollection<Guid> people, CancellationToken ct) =>
        people.Count == 0 ? [] : (await persons.GetAsync(people, ct)).ToDictionary(e => e.Key, e => e.Value.Name);

    private static FieldProblem? InstructionProblem(string? instruction) =>
        string.IsNullOrEmpty(instruction) ? new FieldProblem("instruction", "required", "Say what must be adjusted.")
        : instruction.Length > InstructionMaxLength ? new FieldProblem("instruction", "too-long", $"At most {InstructionMaxLength} characters.")
        : null;

    private static Outcome<PrebillIssueView> Refused(string code, string message) => new(default, [new FieldProblem("", code, message)], Stale: true);

    private static Outcome<IssueRequestView> RefusedIssue(string code, string message) => new(default, [new FieldProblem("", code, message)], Stale: true);

    private static JsonNode? Addressee(string json)
    {
        try
        {
            return JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record DraftCursor(DateOnly Day, Guid Id)
    {
        public static DraftCursor? Parse(string? text)
        {
            if (string.IsNullOrEmpty(text) || text.Split('|') is not [var day, var id])
            {
                return null;
            }

            return DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && Guid.TryParse(id, out var g) ? new(d, g) : null;
        }

        public static string Format(DateOnly day, Guid id) => $"{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}|{id}";
    }
}

public sealed record IssueUnitView(Guid RequestId, IssueRequestState RequestState, IssueUnitOutcome Outcome, string? Code, long? FirstNumber, long? LastNumber, string RequestedBy, DateTimeOffset RequestedAt);

public sealed record PrebillDraftRow(Guid Id, long Number, string? Prefix, DraftInvoiceState State, string? PayorName, int PayorPosition, string Currency, decimal? Net, DateOnly DueDate, DateOnly IssueDate);

public sealed record PrebillIssueView(
    Guid PrebillId, PrebillState State, int Version, string? ForwardedBy, DateTimeOffset? ForwardedAt, string? AdjustInstruction, string? AdjustedBy,
    DateTimeOffset? AdjustedAt, IssueUnitView? LastIssue, IReadOnlyList<PrebillDraftRow> Drafts)
{
    /// <summary>The Pre-bill's Invoices (§3.4.4), in number order.</summary>
    public IReadOnlyList<PrebillInvoiceRow> Invoices { get; init; } = [];

    /// <summary>
    /// Its billing offices (each Payor's, §3.3) and whether each has an active series for a Draft and an Invoice; filled while it can be
    /// forwarded or issued (<i>Revisada</i>, <i>Encaminhada</i>), else empty.
    /// </summary>
    public IReadOnlyList<IssueOfficeView> Offices { get; init; } = [];

    /// <summary>While <see cref="LastIssue"/> is pending in a queued or running request: when a worker last visited the queue.</summary>
    public WorkerSeen? Worker { get; init; }
}

/// <summary>A billing office of a Pre-bill: its Payors there, and whether it has an active series that numbers a Draft and an Invoice.</summary>
public sealed record IssueOfficeView(Guid OfficeId, OfficeRef? Office, int Payors, bool DraftSeries, bool InvoiceSeries);

public sealed record PrebillInvoiceRow(
    Guid Id, long Number, string? Prefix, SeriesKind SeriesKind, InvoiceState State, string? PayorName, int PayorPosition, string Currency, decimal? Net,
    DateOnly DueDate, DateOnly IssueDate);

/// <summary>
/// The bulk issue's check (§3.4.5): of <paramref name="Total"/> Pre-bills forwarded for <paramref name="Document"/>, how many
/// <paramref name="WillIssue"/> as far as is known now, and each known refusal.
/// </summary>
public sealed record BulkIssueCheck(SeriesDocument Document, int Total, int WillIssue, IReadOnlyList<BulkIssueRefusal> Refusals);

/// <summary>A known refusal: its code, how many Pre-bills, the office it concerns (<c>no-series</c>) and a few of them to open.</summary>
public sealed record BulkIssueRefusal(string Code, int Count, OfficeRef? Office, IReadOnlyList<PrebillLink> Prebills);

/// <summary>A Pre-bill to link to: its id and number.</summary>
public sealed record PrebillLink(Guid Id, long Number);

/// <summary>A bulk issue by filter (§3.4.5): its requests (each one job, followed at <c>/api/invoice-jobs/{id}</c>) and how many Pre-bills they hold.</summary>
public sealed record BulkIssueView(IReadOnlyList<Guid> JobIds, int Total);

public sealed record IssueRequestUnitView(int Seq, Guid PrebillId, long PrebillNumber, IssueUnitOutcome Outcome, string? Code, long? FirstNumber, long? LastNumber);

public sealed record IssueRequestView(
    Guid Id, SeriesDocument Document, IssueRequestState State, int Total, int Issued, int Refused, string RequestedBy, DateTimeOffset CreatedAt, DateTimeOffset? EndedAt,
    string? EndCode, IReadOnlyList<IssueRequestUnitView> Units)
{
    /// <summary>While the request is queued or running: when a worker last visited the queue (a queued request nobody picks up).</summary>
    public WorkerSeen? Worker { get; init; }
}

public sealed record SeriesPreview(Guid SeriesId, Guid OfficeId, string? Prefix, long FirstNumber)
{
    /// <summary>The office, for the dialog to name it when the Payors bill from more than one.</summary>
    public OfficeRef? Office { get; init; }

    /// <summary>The Series Kind chosen (§3.3): always standard for Drafts.</summary>
    public SeriesKind Kind { get; init; } = SeriesKind.Standard;
}

public sealed record IssuePreviewPayor(
    int Position, Guid? PersonId, string? Name, decimal? Share, string Currency, decimal? Gross, decimal? Discounts, decimal? Net, string? PayorCurrency,
    decimal? NetPayorCurrency, DateOnly DueDate, string TermsOrigin, string? TermsSummary, int? DefaultDays, bool HasAddress)
{
    /// <summary>The billing office of this Payor's Draft (invoices.md §3.3), and the number (with its series prefix) it would take.</summary>
    public Guid? OfficeId { get; init; }

    /// <summary>That office, named (code and name), for the dialog to show where each Payor's document is numbered.</summary>
    public OfficeRef? Office { get; init; }

    public long? Number { get; init; }
    public string? Prefix { get; init; }
}

public sealed record IssuePreviewRate(string From, string To, decimal? Rate, DateOnly RateDate, string Source, int AgeDays);

public sealed record IssuePreview(
    Guid PrebillId, PrebillState State, int Version, DateOnly IssueDate, Guid? OfficeId, SeriesPreview? Series, int Documents, IReadOnlyList<IssuePreviewPayor> Payors,
    IReadOnlyList<IssuePreviewRate> Rates, int RateAgeWarningDays, bool OldRate, IReadOnlyList<string> Problems)
{
    /// <summary>Every office's series the Payors take, in office order; <see cref="Series"/> is the Pre-bill's office's (or the first).</summary>
    public IReadOnlyList<SeriesPreview> AllSeries { get; init; } = [];

    /// <summary>What the Pre-bill's state issues: Draft Invoices, or Invoices from <i>Encaminhada para faturar</i>.</summary>
    public SeriesDocument Document { get; init; } = SeriesDocument.Draft;

    /// <summary>The billing offices with no active series for <see cref="Document"/> (the <c>no-series</c> problem), named.</summary>
    public IReadOnlyList<OfficeRef> MissingSeries { get; init; } = [];
}

public sealed record DraftInvoiceQuery(
    string? Tab, Guid? ClientId, Guid? ArrangementId, Guid? OfficeId, Guid? BillingAttorneyId, Guid? PrebillId, DateOnly? From, DateOnly? To, long? Number,
    string? After, int PageSize);

public sealed record DraftInvoiceCounts(int Awaiting, int Approved, int Invoiced, int Canceled, int All);

public sealed record DraftInvoiceRow(
    Guid Id, long Number, string? Prefix, DraftInvoiceState State, Guid PrebillId, long PrebillNumber, PrebillClient Client, ArrangementRef? Arrangement, Guid OfficeId,
    string? PayorName, int PayorPosition, DateOnly IssueDate, DateOnly DueDate, DateOnly? ApprovalDue, string Currency, decimal? Net, string? PayorCurrency,
    decimal? NetPayorCurrency, DateTimeOffset? ApprovedAt, int Version);

public sealed record DraftInvoicePage(IReadOnlyList<DraftInvoiceRow> Items, string? Next, int PageSize, DraftInvoiceCounts? Counts);

public sealed record IssuanceRateView(string From, string To, decimal? Rate, DateOnly RateDate, string Source, string? Bulletin, bool Updated);

public sealed record DraftInvoiceView(
    Guid Id, long Number, string? Prefix, DraftInvoiceState State, Guid PrebillId, long PrebillNumber, PrebillClient Client, ArrangementRef? Arrangement, Guid OfficeId,
    Guid PayorId, int PayorPosition, Guid PersonId, string? PayorName, Guid? BillingAttorneyId, DateOnly IssueDate, DateOnly DueDate, DateOnly? ApprovalDue,
    string Currency, decimal? Gross, decimal? Discounts, decimal? Net, string? PayorCurrency, decimal? PayorRate, decimal? NetPayorCurrency, JsonNode? Addressee,
    string? ApprovedBy, DateTimeOffset? ApprovedAt, string? ApproverName, string? ApprovalNote, string? CanceledBy, DateTimeOffset? CanceledAt, string? CancelReason,
    IReadOnlyList<IssuanceRateView> Rates, int Documents, int Matters, string CreatedBy, DateTimeOffset CreatedAt, int Version)
{
    /// <summary>The Invoice issued from it (<i>Faturada</i>, plan step 4d).</summary>
    public Guid? InvoiceId { get; init; }

    /// <summary>
    /// Why <i>Emitir fatura</i> would be refused now (plan step 4d): <c>draft-not-approved</c> when the Tenant requires approval and a
    /// Draft of the same issue still awaits it; null otherwise (the request and the commit check again).
    /// </summary>
    public string? IssueBlockedBy { get; init; }

    /// <summary>
    /// While <see cref="IssueBlockedBy"/> is <c>draft-not-approved</c>: the Issuance's Drafts awaiting approval, in Payor order, that
    /// <i>Emitir mesmo assim</i> names in its confirmation (§3.4.6); more than <see cref="IssueRequestUnit.MaxUnapprovedConfirmed"/> are
    /// never issued that way (the list then holds one more). Null otherwise.
    /// </summary>
    public IReadOnlyList<UnapprovedDraft>? UnapprovedDrafts { get; init; }
}

/// <summary>A Draft Invoice awaiting approval, as <i>Emitir mesmo assim</i> names it (§3.4.6).</summary>
public sealed record UnapprovedDraft(Guid Id, long Number, string? Prefix, string? PayorName);

public sealed record DraftDiscountRow(string Label, string Source, decimal? Percent, decimal? Amount);

public sealed record DraftMatterRow(Guid MatterId, int Position, string? Code, string? Title, string ItemKind, decimal? Gross, decimal? Discounts, decimal? Net, IReadOnlyList<DraftDiscountRow> DiscountLines);

public sealed record DraftMatterPage(IReadOnlyList<DraftMatterRow> Items, int? Next);

public sealed record DraftEventRow(Guid Id, InvoiceEventKind Kind, DateTimeOffset At, string By, string? Reason, string? Detail);

public sealed record DraftEventPage(IReadOnlyList<DraftEventRow> Items, Guid? Next);
