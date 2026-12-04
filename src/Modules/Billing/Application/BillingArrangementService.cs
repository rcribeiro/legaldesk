using System.Globalization;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// Billing Arrangements, their Payors and their Billing Coverage (ADR-0045; docs/specs/billing-arrangements.md §1, §2, §7).
/// Every rule is checked here, on the server: Payor shares add up to 100.00, coverage never overlaps (under the Matter's lock),
/// the Matters are the arrangement's Client's.
/// </summary>
internal sealed partial class BillingArrangementService(
    BillingDbContext db, BillingClock clock, IPersonDirectory persons, IClientDirectory clients, IMatterDirectory matters, IDataIssues dataIssues,
    IUnbilledWork work, CoverageCheck coverageCheck, ChildCoverage children, BillingCurrencies currencies, ICorrectionIndexes correctionIndexes,
    IReferenceLists referenceLists, Microsoft.Extensions.Logging.ILogger<BillingArrangementService> logger)
{
    /// <summary>The export's amount columns: left out without <c>billing.view-amounts</c> (billing-methods-m3.md §3.8).</summary>
    private static readonly HashSet<string> AmountColumns =
        ["fixed_base_value", "excess_allowance_value", "cap_overall_amount", "cap_opening_consumed", "cap_reserved", "cap_remaining", "cap_invoice_amount", "carried_balance"];

    /// <summary>The list fields that are amounts: filtering or sorting by them needs <c>billing.view-amounts</c>.</summary>
    public static readonly IReadOnlySet<string> AmountFields = new HashSet<string>(StringComparer.Ordinal) { "capReserved", "carriedBalance" };

    /// <summary>The problems of a sort or filter on an amount field by one without <c>billing.view-amounts</c> (422, like any bad field).</summary>
    public static IReadOnlyList<ListProblem> AmountProblems(ListCriteria<BillingArrangement> criteria, bool amounts) => amounts
        ? []
        : [.. criteria.Sort.Select(k => k.Field.Name).Concat(criteria.Conditions.Select(c => c.Field.Name)).Where(AmountFields.Contains).Distinct()
            .Select(name => new ListProblem(name, "field-not-permitted", "Sorting or filtering by an amount needs the permission to see amounts."))];

    /// <summary>
    /// For one without <c>billing.view-amounts</c>, who never saw them: the amounts sent are the arrangement's own (the screen sends them
    /// blank), so a save never clears them.
    /// </summary>
    internal static ArrangementData KeepAmounts(ArrangementData data, BillingArrangement a) => data with
    {
        FixedFee = data.FixedFee is { } f ? f with { BaseValue = a.FixedBaseValue } : null,
        Excess = data.Excess is { } e ? e with { AllowanceValue = a.ExcessAllowanceValue } : null,
        Caps = data.Caps is { } c ? c with { OverallAmount = a.CapOverallAmount, OpeningConsumed = a.CapOpeningConsumed, InvoiceAmount = a.CapInvoiceAmount } : null,
    };

    /// <summary>The fields the list may be sorted and filtered by (docs/ux/list-parity.md).</summary>
    public static readonly ListFields<BillingArrangement> Fields = new ListFields<BillingArrangement>()
        .Code("code", a => a.Code)
        .Text("name", a => a.Name, key: a => a.NameSearch)
        .Reference("clientId", a => a.ClientId)
        .Reference("feeTypeId", a => a.FeeTypeId)
        .Reference("billingOfficeId", a => a.BillingOfficeId)
        .Code("currency", a => a.Currency)
        .Boolean("active", a => a.Active)
        .Boolean("instalmentsNeedApproval", a => a.InstalmentsNeedApproval)
        .Enum("exchangeRateDate", a => a.ExchangeRateDate)
        .Boolean("hasPaymentTerms", a => a.PaymentTermsJson != null) // invoices.md §3.5: the detail is a structured value, not filterable
        .Code("fixedCurrency", a => a.FixedCurrency)
        .Date("fixedFirstDueDate", a => a.FixedFirstDueDate)
        .Date("fixedReferenceEnd", a => a.FixedReferenceEnd)
        .Code("fixedCorrectionIndex", a => a.FixedCorrectionIndex)
        .Code("fixedCorrectionRateFrom", a => a.FixedCorrectionRateFrom)
        .Code("fixedCorrectionRateTo", a => a.FixedCorrectionRateTo)
        .Code("capCurrency", a => a.CapCurrency)
        .Number("capReserved", a => a.CapReserved)
        .Number("carriedBalance", a => a.CarriedBalance)
        .Boolean("billingStopped", a => a.StoppedFeesReason != null || a.StoppedServicesReason != null || a.StoppedExpensesReason != null || a.StoppedSuccessFeesReason != null)
        .Instant("updatedAt", a => a.UpdatedAt)
        .ThenBy(a => a.Id)
        .SortByDefault("name,code");

    public async Task<ArrangementPage> ListAsync(ArrangementQuery q, ListCriteria<BillingArrangement> criteria, CancellationToken ct)
    {
        var pageSize = Math.Clamp(q.PageSize, 1, 100);

        // The stored status is this month's once the month has turned (three set-based updates, once a month per Tenant).
        var query = Filtered(q, criteria);

        // Counts per status for the status tabs, with every other filter applied (docs/ux/reference-patterns.md): one grouped
        // count over an indexed column, on the first page only (a later page's client keeps them); the total is the tab's count.
        ArrangementCounts? counts = null;
        if (q.Count)
        {
            var byStatus = await query.GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
            counts = new ArrangementCounts(byStatus.GetValueOrDefault(ArrangementStatus.Ready), byStatus.GetValueOrDefault(ArrangementStatus.Incomplete),
                byStatus.GetValueOrDefault(ArrangementStatus.Inactive), byStatus.Values.Sum());
        }

        int? total = counts is null ? null : q.Status switch
        {
            ArrangementStatus.Ready => counts.Ready,
            ArrangementStatus.Incomplete => counts.Incomplete,
            ArrangementStatus.Inactive => counts.Inactive,
            _ => counts.All,
        };
        if (q.Status is { } status)
        {
            query = query.Where(a => a.Status == status);
        }

        // Keyset pages in the order asked for, never OFFSET (ADR-0048): a Tenant has about one arrangement per Matter.
        var keyset = await criteria.PageAsync(query.Include(a => a.Coverage), db.Database, a => a, q.After, pageSize, ct);
        var views = await SummariesAsync(keyset.Items, ct);
        return new ArrangementPage(views, total, keyset.Next, pageSize, counts);
    }

    /// <summary>Every arrangement the list shows with these filters, in its order, as a CSV export.</summary>
    public async Task<ListExport> ExportAsync(ArrangementQuery q, ListCriteria<BillingArrangement> criteria, bool amounts, CancellationToken ct)
    {
        var query = Filtered(q, criteria);
        if (q.Status is { } status)
        {
            query = query.Where(a => a.Status == status);
        }

        // A Tenant's Fee Types and Offices are a few dozen: read before the rows, since the reader holds this context's connection (ADR-0048 §5).
        var feeTypes = await db.FeeTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Code, ct);
        var offices = await referenceLists.ListAsync(ReferenceList.Office, ct);
        var ordered = criteria.Order(query, db.Database);
        return ListExport.Of(await query.CountAsync(ct), () => ListPages.DescribeAsync<BillingArrangement, (BillingArrangement A, ClientSummary? C, ReferenceEntrySummary? O)>(
            ListSnapshot.ReadAsync(db.Database, ordered.AsAsyncEnumerable, ct),
            async (page, t) =>
            {
                var info = await clients.GetAsync(page.Select(r => r.ClientId).Distinct().ToList(), t);
                return page.Select(a => (a, info.GetValueOrDefault(a.ClientId), a.BillingOfficeId is { } o ? offices.GetValueOrDefault(o) : null)).ToList();
            }, cancellationToken: ct), ((IReadOnlyList<(string Header, Func<(BillingArrangement A, ClientSummary? C, ReferenceEntrySummary? O), object?> Value)>)[
            ("code", r => r.A.Code), ("name", r => r.A.Name), ("client_code", r => r.C?.Code), ("client_name", r => r.C?.Name),
            ("fee_type", r => r.A.FeeTypeId is { } f ? feeTypes.GetValueOrDefault(f) : null),
            ("billing_office_code", r => r.O?.Code), ("billing_office", r => r.O?.Name),
            ("currency", r => r.A.Currency), ("status", r => r.A.Status), ("active", r => r.A.Active),
            ("fixed_currency", r => r.A.FixedCurrency), ("fixed_base_value", r => r.A.FixedBaseValue), ("fixed_periodicity_months", r => r.A.FixedPeriodicityMonths),
            ("fixed_reference_start", r => r.A.FixedReferenceStart), ("fixed_reference_end", r => r.A.FixedReferenceEnd),
            ("fixed_first_due_date", r => r.A.FixedFirstDueDate), ("fixed_correction", r => r.A.FixedCorrection),
            ("fixed_base_date", r => r.A.FixedBaseDate), ("fixed_correction_index", r => r.A.FixedCorrectionIndex),
            ("fixed_correction_periodicity_months", r => r.A.FixedCorrectionPeriodicityMonths),
            ("fixed_correction_rate_from", r => r.A.FixedCorrectionRateFrom), ("fixed_correction_rate_to", r => r.A.FixedCorrectionRateTo),
            ("fixed_open_ended", r => r.A.FixedOpenEnded), ("instalments_need_approval", r => r.A.InstalmentsNeedApproval),
            ("exchange_rate_date", r => r.A.ExchangeRateDate),
            ("payment_terms", r => PaymentTermsCodec.Summary(r.A.PaymentTerms)),
            ("excess_frequency_months", r => r.A.ExcessFrequencyMonths), ("excess_allowance_kind", r => r.A.ExcessAllowanceKind),
            ("excess_allowance_value", r => r.A.ExcessAllowanceValue), ("excess_allowance_hours", r => r.A.ExcessAllowanceHours),
            ("minimum_variant", r => r.A.MinimumVariant), ("minimum_discount_percent", r => r.A.MinimumDiscountPercent),
            ("minimum_allowance_hours", r => r.A.MinimumAllowanceHours), ("cap_currency", r => r.A.CapCurrency),
            ("cap_overall_amount", r => r.A.CapOverallAmount), ("cap_opening_consumed", r => r.A.CapOpeningConsumed),
            ("cap_reserved", r => r.A.CapReserved), ("cap_remaining", r => r.A.CapRemaining), ("cap_invoice_amount", r => r.A.CapInvoiceAmount),
            ("carried_balance", r => r.A.CarriedBalance),
            ("billing_stopped_fees", r => r.A.StoppedFeesReason is not null), ("billing_stopped_services", r => r.A.StoppedServicesReason is not null),
            ("billing_stopped_expenses", r => r.A.StoppedExpensesReason is not null), ("billing_stopped_success_fees", r => r.A.StoppedSuccessFeesReason is not null),
            ("billing_stopped_fees_reason", r => r.A.StoppedFeesReason)]).Where(c => amounts || !AmountColumns.Contains(c.Header)).ToList());
    }

    /// <summary>The list's filters, except the status (the status tabs count across it).</summary>
    private IQueryable<BillingArrangement> Filtered(ArrangementQuery q, ListCriteria<BillingArrangement> criteria)
    {
        // The list and its export never show discounts: no auto-included join per row (ADR-0048, runtime efficiency).
        var query = db.Arrangements.AsNoTracking().IgnoreAutoIncludes();
        if (q.ClientId is { } clientId)
        {
            query = query.Where(a => a.ClientId == clientId);
        }

        if (q.FeeTypeId is { } feeTypeId)
        {
            query = query.Where(a => a.FeeTypeId == feeTypeId);
        }

        if (q.MatterId is { } matterId)
        {
            query = query.Where(a => a.Coverage.Any(c => c.MatterId == matterId));
        }

        if (q.Ids is { Count: > 0 } ids)
        {
            var wanted = ids.Distinct().Take(100).ToList();
            query = query.Where(a => wanted.Contains(a.Id));
        }

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var key = ListText.SearchKey(q.Search)!;
            var pattern = $"%{key}%";
            var code = q.Search.Trim().ToUpperInvariant();
            query = query.Where(a => EF.Functions.Like(a.NameSearch!, pattern) || a.Code.ToUpper() == code);
        }

        return criteria.Filter(query);
    }

    public async Task<ArrangementView?> GetAsync(Guid id, CancellationToken ct)
    {
        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (arrangement is null)
        {
            return null;
        }

        if (!await RepairMergedPayorsAsync(arrangement, ct) && db.ChangeTracker.Entries().Any() is false)
        {
            arrangement = await db.Arrangements.Include(a => a.Coverage).FirstAsync(a => a.Id == id, ct);
        }

        return await ViewAsync(arrangement, ct);
    }

    /// <summary>
    /// A Payor still on a merged Person (the merge handler didn't run, or failed) moves to the Person it was merged into, now
    /// (ADR-0028 §5): no arrangement stays stuck with <c>merged-person</c>. Idempotent; the merge handler does the same.
    /// </summary>
    internal async Task<bool> RepairMergedPayorsAsync(BillingArrangement arrangement, CancellationToken ct)
    {
        var people = await persons.GetAsync(arrangement.Payors.Select(p => p.PersonId).ToList(), ct);
        var merged = people.Values.Where(p => p.MergedIntoId is not null).ToList();
        if (merged.Count == 0)
        {
            return false;
        }

        var notes = new List<string>();
        foreach (var person in merged)
        {
            var survivor = person.MergedIntoId!.Value;
            for (var depth = 0; depth < 20 && (await persons.GetAsync([survivor], ct)).GetValueOrDefault(survivor)?.MergedIntoId is { } next; depth++)
            {
                survivor = next;
            }

            arrangement.MovePayors(new HashSet<Guid> { person.Id }, survivor, notes);
        }

        arrangement.Touch(PersonsMergedHandler.Actor, clock.Now);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.PayorsMerged, null,
            notes.Count == 0 ? null : string.Join('\n', notes), PersonsMergedHandler.Actor, clock.Now));
        try
        {
            await db.SaveChangesAsync(ct);
            LogMergedPayorsRepaired(logger, arrangement.Id);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone saved it first (the merge handler, another read): theirs stands; the caller reads it again.
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<Outcome<ArrangementView>> CreateAsync(Guid clientId, ArrangementData data, IReadOnlyList<PayorData>? payors, Actor actor, CancellationToken ct)
    {
        var client = (await clients.GetAsync([clientId], ct)).GetValueOrDefault(clientId);
        if (client is null)
        {
            return Outcome<ArrangementView>.Invalid("clientId", "not-found", "This Client does not exist.");
        }

        // A new arrangement copies the Client's defaults (ADR-0045 §3): today, its Person paying 100% at its main address.
        payors = payors is { Count: > 0 } ? payors : [new PayorData(client.PersonId, null, 100m)];
        payors = await WithMainAddressesAsync(payors, ct);
        (payors, var warnings) = await DropArchivedChoicesAsync(payors, ct);
        warnings.AddRange(await PayorsWithoutTaxIdAsync(payors, ct));
        var problems = await ValidateAsync(clientId, null, data, payors, ct);
        if (problems.Count > 0)
        {
            return Outcome<ArrangementView>.Invalid(problems);
        }

        var createdMethod = data.FeeTypeId is { } typeId
            ? await db.FeeTypes.AsNoTracking().Where(t => t.Id == typeId).Select(t => (BillingMethod?)t.Method).FirstOrDefaultAsync(ct)
            : null;
        data = ForMethod(data, createdMethod);
        var code = (await db.NextAsync(CodeCounter, ct)).ToString(CultureInfo.InvariantCulture);
        var arrangement = BillingArrangement.Create(clientId, code, data, payors, actor.Login, clock.Now);
        arrangement.MarkPayorsChangedByUser(); // made by a User: never the Pre-load's to replace
        if (data.PaymentTerms is null)
        {
            // A new arrangement copies the Client's default Payment Terms (invoices.md §3.5, ADR-0045 note of 2026-11-30).
            arrangement.SetPaymentTerms(await ClientPaymentTermsService.DefaultOfAsync(db, clientId, ct));
        }

        db.Arrangements.Add(arrangement);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.Created, null, null, actor.Login, clock.Now));
        await db.SaveChangesAsync(ct);
        return Outcome<ArrangementView>.Ok(await ViewAsync(arrangement, ct, warnings));
    }

    /// <param name="amounts">Whether the editor sees amounts (<c>billing.view-amounts</c>): without it, the amounts sent are ignored and kept.</param>
    /// <param name="confirmCurrency">The User explicitly confirms a currency the Pre-load could only keep as a placeholder (<see cref="CurrencyCheck"/>).</param>
    public async Task<Outcome<ArrangementView>> UpdateAsync(
        Guid id, int version, ArrangementData data, IReadOnlyList<PayorData> payors, Actor actor, CancellationToken ct, bool amounts = true, bool confirmCurrency = false,
        bool confirmCapCurrency = false)
    {
        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (arrangement is null)
        {
            return Outcome<ArrangementView>.Missing();
        }

        if (!amounts)
        {
            data = KeepAmounts(data, arrangement);
        }

        if (arrangement.Version != version)
        {
            return Outcome<ArrangementView>.Conflict();
        }

        payors = await WithMainAddressesAsync(payors, ct);
        (payors, var warnings) = await DropArchivedChoicesAsync(payors, ct);
        warnings.AddRange(await PayorsWithoutTaxIdAsync(payors, ct));
        var problems = await ValidateAsync(arrangement.ClientId, arrangement.Id, data, payors, ct, arrangement.Coverage.Select(c => c.MatterId).ToHashSet(), arrangement);
        if (problems.Count > 0)
        {
            return Outcome<ArrangementView>.Invalid(problems);
        }

        if (data.FeeTypeId != arrangement.FeeTypeId)
        {
            // Spec §2 rule 14: refused while pending instalments exist; a method with no fixed fee clears the terms.
            if (await db.Instalments.AnyAsync(i => i.ArrangementId == arrangement.Id && i.Status == InstalmentStatus.Pending, ct))
            {
                return Outcome<ArrangementView>.Invalid("feeTypeId", "pending-instalments", "Delete or bill the pending instalments before changing the Fee Type.");
            }

            var method = await db.FeeTypes.AsNoTracking().Where(t => t.Id == data.FeeTypeId).Select(t => (BillingMethod?)t.Method).FirstOrDefaultAsync(ct);
            if (method is not (BillingMethod.FixedInstalments or BillingMethod.Mixed or BillingMethod.MinimumValue))
            {
                data = data with { FixedFee = null };
                arrangement.ClearFixedFee();
            }

            // billing-methods-m3.md §3.6: the terms the new method doesn't use are cleared; a new Valor mínimo starts plain.
            arrangement.ClearMethodTerms(method);
            data = ForMethod(data, method);
        }

        var payorsBefore = PayorsKey(arrangement.Payors);
        var before = await DescribeAsync(arrangement, ct);
        var currenciesBefore = (arrangement.Currency, arrangement.CapCurrency);
        arrangement.Update(data, payors, actor.Login, clock.Now);
        // A placeholder currency from the Pre-load is settled only by the User's explicit choice of that field: picking another value
        // there or confirming the one shown ("Confirmar moeda"). An unrelated save, or a change to the other field, keeps it flagged.
        var confirmedLines = new List<JsonObject>();
        if ((confirmCurrency || currenciesBefore.Currency != arrangement.Currency) && arrangement.ConfirmCurrency(ArrangementCurrencyField.Currency))
        {
            confirmedLines.Add(HistoryDetail.Field("currencyConfirmed", "", arrangement.Currency));
        }

        if ((confirmCapCurrency || currenciesBefore.CapCurrency != arrangement.CapCurrency) && arrangement.ConfirmCurrency(ArrangementCurrencyField.CapCurrency))
        {
            confirmedLines.Add(HistoryDetail.Field("capCurrencyConfirmed", "", arrangement.CapCurrency ?? arrangement.Currency));
        }

        var currencyConfirmed = confirmedLines.Count > 0 && !arrangement.CurrencyUnconfirmed;
        if (confirmedLines.Count > 0)
        {
            db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.Updated, null,
                HistoryDetail.Serialize(confirmedLines, BillingArrangement.TextMaxLength), actor.Login, clock.Now));
        }

        if (PayorsKey(arrangement.Payors) != payorsBefore)
        {
            arrangement.MarkPayorsChangedByUser(); // the Pre-load no longer replaces them (ADR-0017)
        }

        var after = await DescribeAsync(arrangement, ct);
        var detail = HistoryDetail.Serialize(Diff(before, after), BillingArrangement.TextMaxLength);
        if (detail is not null)
        {
            db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.Updated, null, detail, actor.Login, clock.Now));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ArrangementView>.Conflict();
        }

        // Valid Payors settle the legacy Payor issues of the Matters whose fees it bills (ADR-0028; raised on the Matter, whose
        // fees the legacy Payor paid).
        foreach (var matterId in arrangement.Coverage.Where(c => c.ItemKind == ItemKind.Fees).Select(c => c.MatterId).Distinct())
        {
            await dataIssues.ResolveAsync(MatterPayorIssues.Entity, matterId, MatterPayorIssues.Codes, actor.Login, ct);
        }

        if (currencyConfirmed)
        {
            await dataIssues.ResolveAsync(BillingDataIssues.Arrangement, arrangement.Id, [BillingDataIssues.CurrencyNotIso], actor.Login, ct);
        }

        if (arrangement.BillingOfficeId is not null)
        {
            // Saved with a billing office: the legacy one that couldn't be brought over is settled (ADR-0028).
            await dataIssues.ResolveAsync(BillingDataIssues.Arrangement, arrangement.Id, [BillingDataIssues.BillingOfficeNotMigrated], actor.Login, ct);
        }

        if (data.PaymentTerms is not null)
        {
            // The User set the Payment Terms (or removed them): the legacy terms that couldn't be read are settled (ADR-0028).
            await dataIssues.ResolveAsync(BillingDataIssues.Arrangement, arrangement.Id, [BillingDataIssues.PaymentTermsInvalid], actor.Login, ct);
        }

        await ResolveRepairedAsync(arrangement.Id, actor.Login, ct);
        return Outcome<ArrangementView>.Ok(await ViewAsync(arrangement, ct, warnings));
    }

    /// <summary>
    /// A User saved an arrangement the Coverage Check made for a Matter left without one: reviewing it was the fix, so its
    /// <see cref="BillingIssue.ArrangementRepaired"/> issue is resolved (spec §13a).
    /// </summary>
    private async Task ResolveRepairedAsync(Guid arrangementId, string user, CancellationToken ct)
    {
        var repaired = await db.Issues.AsNoTracking()
            .Where(i => i.ArrangementId == arrangementId && i.Code == BillingIssue.ArrangementRepaired && i.State == BillingIssueState.Open)
            .Select(i => i.Id).ToListAsync(ct);
        if (repaired.Count == 0)
        {
            return;
        }

        // Only the history rows are tracked here: the arrangement was saved already.
        db.ChangeTracker.Clear();
        await BillingIssueResolution.ResolveAsync(db, repaired, alsoDismissed: false, user, clock.Now, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Replaces the arrangement's coverage with these rows (spec §7 <c>PUT .../coverage</c>). Refused when a row overlaps another
    /// row of the same Matter and kind, here or in another arrangement (<c>coverage-overlap</c>), or covers another Client's Matter.
    /// </summary>
    public async Task<Outcome<ArrangementView>> SetCoverageAsync(Guid id, int version, IReadOnlyList<CoverageInput> rows, string? reason, Actor actor, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (arrangement is null)
        {
            return Outcome<ArrangementView>.Missing();
        }

        if (arrangement.Version != version)
        {
            return Outcome<ArrangementView>.Conflict();
        }

        if (!arrangement.Active)
        {
            return Outcome<ArrangementView>.Invalid("coverage", "arrangement-inactive", "The arrangement is inactive; activate it before changing its coverage.");
        }

        var problems = new List<FieldProblem>();
        var matterIds = rows.Select(r => r.MatterId).Concat(arrangement.Coverage.Select(c => c.MatterId)).Distinct().ToList();
        var found = await matters.GetAsync(matterIds, ct);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (!found.TryGetValue(row.MatterId, out var matter))
            {
                problems.Add(new($"coverage[{i}].matterId", "not-found", "This Matter does not exist."));
            }
            else if (matter.ClientId != arrangement.ClientId)
            {
                problems.Add(new($"coverage[{i}].matterId", "arrangement-client-mismatch", "The Matter belongs to another Client."));
            }

            if (!Enum.IsDefined(row.ItemKind))
            {
                problems.Add(new($"coverage[{i}].itemKind", "invalid-item-kind", "Choose fees, services, expenses or success fees."));
            }

            if (row.ToMonth is { } to && Months.Start(to) < Months.Start(row.FromMonth))
            {
                problems.Add(new($"coverage[{i}].toMonth", "before-from-month", "The last month can't be before the first."));
            }

            if (row.MatterDiscountPercent is { } percent)
            {
                if (row.ItemKind != ItemKind.Fees)
                {
                    problems.Add(new($"coverage[{i}].matterDiscountPercent", "fees-only", "A Matter discount is set on the Matter's fees row."));
                }
                else if (percent < -99.99m || percent > 100m || decimal.Round(percent, 2) != percent)
                {
                    problems.Add(new($"coverage[{i}].matterDiscountPercent", "invalid-value", "A percentage from -99.99 to 100.00, with up to two decimals."));
                }
            }

            var twin = rows.Take(i).Select((r, j) => (r, j)).FirstOrDefault(x => x.r.MatterId == row.MatterId && x.r.ItemKind == row.ItemKind
                && Months.Overlap(x.r.FromMonth, x.r.ToMonth, row.FromMonth, row.ToMonth));
            if (twin.r is not null)
            {
                problems.Add(new($"coverage[{i}].fromMonth", "coverage-overlap-row", $"This row overlaps row {twin.j + 1} of this arrangement.",
                    new Dictionary<string, string> { ["row"] = (twin.j + 1).ToString(CultureInfo.InvariantCulture) }));
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<ArrangementView>.Invalid(problems);
        }

        // A child's rows go where its parent's same kind is billed (rule 16), checked before overlaps so the reason is the rule.
        if (await ChildRowsProblemsAsync(arrangement, rows, found, ct) is { Count: > 0 } childProblems)
        {
            return Outcome<ArrangementView>.Invalid(childProblems);
        }

        // Children follow their parent's rows (rule 16): the tree is read once, and every descendant is locked with the others.
        var tree = await children.TreeAsync(rows.Select(r => r.MatterId).Distinct().ToList(), ct);
        var followers = tree.Values.SelectMany(c => c).Distinct().ToList();

        // Lock each Matter's coverage (in a fixed order, so two saves never wait on each other), then check the other arrangements.
        foreach (var matterId in matterIds.Union(followers).Order())
        {
            await db.NextAsync(LockKey(matterId), ct);
        }

        var others = await OtherCoverageAsync(matterIds, arrangement.Id, ct);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (others.FirstOrDefault(o => o.Row.MatterId == row.MatterId && o.Row.ItemKind == row.ItemKind && o.Row.Overlaps(row.FromMonth, row.ToMonth)) is { Row: not null } clash)
            {
                problems.Add(OverlapProblem($"coverage[{i}].fromMonth", clash.Arrangement, clash.Row, row.FromMonth));
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<ArrangementView>.Invalid(problems);
        }

        // Never leave unbilled work without an arrangement (owner decision 2026-11-30): what this arrangement stops covering
        // must be covered by another one, or have no unbilled items.
        var otherRows = others.Select(o => o.Row).ToList();
        var afterRows = rows.Select(r => (r.MatterId, r.ItemKind, Months.Start(r.FromMonth), r.ToMonth is { } t ? Months.Start(t) : (DateOnly?)null))
            .Concat(otherRows.Select(o => (o.MatterId, o.ItemKind, o.FromMonth, o.ToMonth))).ToList();
        if (LastCoverageRemoved(matterIds, afterRows, found, "coverage") is { } last)
        {
            return Outcome<ArrangementView>.Invalid([last]);
        }

        if (await LeftUncoveredAsync(matterIds, arrangement.Coverage.Concat(otherRows).ToList(), afterRows, found, ct) is { } uncovered)
        {
            return Outcome<ArrangementView>.Invalid([uncovered]);
        }

        var before = CoverageLine.Of(arrangement.Coverage, found);
        var beforeRows = arrangement.Coverage.Select(c => (c.MatterId, c.ItemKind, c.FromMonth, c.ToMonth)).ToHashSet();
        var now = clock.Now;
        var kept = new HashSet<BillingCoverage>();
        foreach (var row in rows)
        {
            var same = arrangement.Coverage.FirstOrDefault(c => !kept.Contains(c) && c.MatterId == row.MatterId && c.ItemKind == row.ItemKind
                && c.FromMonth == Months.Start(row.FromMonth));
            if (same is not null)
            {
                same.Set(row.FromMonth, row.ToMonth);
                same.SetMatterDiscount(row.MatterDiscountPercent);
                kept.Add(same);
            }
            else
            {
                var created = BillingCoverage.Create(arrangement.Id, row.MatterId, row.ItemKind, row.FromMonth, row.ToMonth, actor.Login, now);
                created.SetMatterDiscount(row.MatterDiscountPercent);
                arrangement.AddCoverage(created);
                db.Coverage.Add(created);
                kept.Add(created);
            }
        }

        foreach (var gone in arrangement.Coverage.Where(c => !kept.Contains(c)).ToList())
        {
            arrangement.RemoveCoverage(gone);
            db.Coverage.Remove(gone);
        }

        // Rule 16: each new or changed row of a Matter with children takes them along, from the current month on (unless this save set
        // their rows itself).
        if (followers.Count > 0)
        {
            var sent = rows.Select(r => (r.MatterId, r.ItemKind)).ToHashSet();
            foreach (var row in rows.Where(r => tree.ContainsKey(r.MatterId)
                && !beforeRows.Contains((r.MatterId, r.ItemKind, Months.Start(r.FromMonth), r.ToMonth is { } t ? Months.Start(t) : (DateOnly?)null))))
            {
                var below = ChildCoverage.Below(tree, row.MatterId).Where(c => !sent.Contains((c, row.ItemKind))).ToList();
                await children.FollowAsync(below, row.ItemKind, row.FromMonth, row.ToMonth, arrangement.Id, reason ?? ChildCoverage.FollowReason, actor.Login, now, ct);
            }
        }

        var changes = HistoryDetail.CoverageDiff(before, CoverageLine.Of(arrangement.Coverage, found)).ToList();
        arrangement.Touch(actor.Login, now);
        if (changes.Count > 0)
        {
            db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.CoverageChanged, reason,
                HistoryDetail.Serialize(changes, BillingArrangement.TextMaxLength), actor.Login, now));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ArrangementView>.Conflict();
        }

        await transaction.CommitAsync(ct);
        await CheckQuietlyAsync(matterIds, actor.Login, ct); // settles the "not covered" issues this coverage now covers
        await ResolveRepairedAsync(arrangement.Id, actor.Login, ct);
        return Outcome<ArrangementView>.Ok(await ViewAsync(arrangement, ct));
    }

    /// <summary>
    /// Moves a Matter's kind of item to another arrangement from a month (spec §2 rule 6): coverage of other arrangements ends
    /// the month before; rows that would start on or after it are removed. One transaction, under the Matter's lock, recorded in
    /// both arrangements' history with the reason.
    /// </summary>
    public async Task<Outcome<MatterCoverageView>> MoveAsync(Guid matterId, MoveCoverage move, Actor actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(move.Reason))
        {
            return Outcome<MatterCoverageView>.Invalid("reason", "reason-required", "Say why the coverage moves.");
        }

        if (!Enum.IsDefined(move.ItemKind))
        {
            return Outcome<MatterCoverageView>.Invalid("itemKind", "invalid-item-kind", "Choose fees, services, expenses or success fees.");
        }

        var matter = (await matters.GetAsync([matterId], ct)).GetValueOrDefault(matterId);
        if (matter is null)
        {
            return Outcome<MatterCoverageView>.Missing();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var target = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == move.ArrangementId, ct);
        if (target is null)
        {
            return Outcome<MatterCoverageView>.Invalid("arrangementId", "not-found", "This Billing Arrangement does not exist.");
        }

        if (target.ClientId != matter.ClientId)
        {
            return Outcome<MatterCoverageView>.Invalid("arrangementId", "arrangement-client-mismatch", "The Billing Arrangement belongs to another Client.");
        }

        if (!target.Active)
        {
            return Outcome<MatterCoverageView>.Invalid("arrangementId", "arrangement-inactive", "The Billing Arrangement is inactive.");
        }

        if (matter.ParentMatterId is { } parentId
            && (await ChildCoverage.ParentArrangementsAsync(db, parentId, move.FromMonth, ct)).TryGetValue(move.ItemKind, out var parentArrangement)
            && parentArrangement.Id != target.Id)
        {
            var parent = (await matters.GetAsync([parentId], ct)).GetValueOrDefault(parentId);
            return Outcome<MatterCoverageView>.Invalid("arrangementId", ChildCoverage.Code,
                ChildCoverage.Message(parent?.Code ?? "", parentArrangement.Code, parentArrangement.Name));
        }

        var tree = await children.TreeAsync([matterId], ct);
        var followers = ChildCoverage.Below(tree, matterId);
        foreach (var id in followers.Append(matterId).Order())
        {
            await db.NextAsync(LockKey(id), ct);
        }

        var from = Months.Start(move.FromMonth);
        var now = clock.Now;
        var rows = await db.Coverage.Where(c => c.MatterId == matterId && c.ItemKind == move.ItemKind).ToListAsync(ct);
        if (rows.Any(c => c.ArrangementId == target.Id && c.Covers(from) && c.ToMonth is null))
        {
            return Outcome<MatterCoverageView>.Invalid("arrangementId", "already-covered", "This arrangement already bills it from that month.");
        }

        var touched = new Dictionary<Guid, List<JsonObject>>();
        var label = CoverageLine.MatterLabel(matter, matterId);
        foreach (var row in rows.Where(r => r.Overlaps(from, null)))
        {
            var was = new CoverageSpan(row.FromMonth, row.ToMonth, row.MatterDiscountPercent);
            if (row.FromMonth >= from)
            {
                db.Coverage.Remove(row);
                Note(touched, row.ArrangementId, HistoryDetail.Coverage(label, move.ItemKind, was, null));
            }
            else
            {
                row.EndAt(Months.Previous(from));
                Note(touched, row.ArrangementId, HistoryDetail.Coverage(label, move.ItemKind, was, new CoverageSpan(row.FromMonth, row.ToMonth, row.MatterDiscountPercent)));
            }
        }

        var created = BillingCoverage.Create(target.Id, matterId, move.ItemKind, from, null, actor.Login, now);
        target.AddCoverage(created);
        db.Coverage.Add(created);
        target.Touch(actor.Login, now);
        foreach (var (arrangementId, lines) in touched.Where(t => t.Key != target.Id))
        {
            db.ArrangementChanges.Add(ArrangementChange.Record(arrangementId, ArrangementChangeKind.CoverageMovedOut, move.Reason,
                HistoryDetail.Serialize(lines, BillingArrangement.TextMaxLength), actor.Login, now));
            if (await db.Arrangements.FirstOrDefaultAsync(a => a.Id == arrangementId, ct) is { } source)
            {
                source.Touch(actor.Login, now);
            }
        }

        if (followers.Count > 0)
        {
            await children.FollowAsync(followers, move.ItemKind, from, null, target.Id, move.Reason!, actor.Login, now, ct); // rule 16: its children move with it
        }

        var inLines = touched.GetValueOrDefault(target.Id) ?? [];
        inLines.Add(HistoryDetail.Coverage(label, move.ItemKind, null, new CoverageSpan(from, null)));
        db.ArrangementChanges.Add(ArrangementChange.Record(target.Id, ArrangementChangeKind.CoverageMovedIn, move.Reason,
            HistoryDetail.Serialize(inLines, BillingArrangement.TextMaxLength), actor.Login, now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<MatterCoverageView>.Conflict();
        }

        await transaction.CommitAsync(ct);
        await CheckQuietlyAsync([matterId], actor.Login, ct);
        return Outcome<MatterCoverageView>.Ok(await MatterCoverageAsync(matterId, clock.Today, ct));
    }

    /// <summary>A Matter's Billing card (spec §7): per kind, the arrangement billing it in the month, and every coverage row.</summary>
    public async Task<MatterCoverageView> MatterCoverageAsync(Guid matterId, DateOnly month, CancellationToken ct)
    {
        var rows = await db.Coverage.AsNoTracking().Where(c => c.MatterId == matterId).OrderBy(c => c.ItemKind).ThenBy(c => c.FromMonth).ToListAsync(ct);

        var ids = rows.Select(r => r.ArrangementId).Distinct().ToList();
        var arrangements = await db.Arrangements.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        ArrangementRef Ref(Guid id) => arrangements.TryGetValue(id, out var a) ? new(a.Id, a.Code, a.Name, a.Active) : new(id, "", "", false);
        var kinds = Enum.GetValues<ItemKind>().Select(kind =>
        {
            var current = rows.FirstOrDefault(r => r.ItemKind == kind && r.Covers(month));
            return new KindCoverage(kind, current is null ? null : Ref(current.ArrangementId));
        }).ToList();
        var history = rows.Select(r => new MatterCoverageRow(r.Id, r.ItemKind, Ref(r.ArrangementId), r.FromMonth, r.ToMonth)).ToList();
        var issues = await db.Issues.AsNoTracking().Where(i => i.MatterId == matterId && i.Code == BillingIssue.NotCovered && i.State == BillingIssueState.Open)
            .OrderBy(i => i.Month).ThenBy(i => i.ItemKind).Select(i => new UncoveredMonth(i.ItemKind, i.Month, i.Items)).ToListAsync(ct);
        return new MatterCoverageView(matterId, Months.Start(month), kinds, history, issues);
    }

    /// <summary>Deactivate (spec §2 rule 9): coverage ends at <paramref name="lastMonth"/>; rows starting after it are removed.</summary>
    public async Task<Outcome<ArrangementView>> DeactivateAsync(Guid id, DateOnly lastMonth, string? reason, Actor actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Outcome<ArrangementView>.Invalid("reason", "reason-required", "Say why the arrangement is deactivated.");
        }

        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (arrangement is null)
        {
            return Outcome<ArrangementView>.Missing();
        }

        if (!arrangement.Active)
        {
            return Outcome<ArrangementView>.Invalid("status", "already-inactive", "The arrangement is already inactive.");
        }

        var last = Months.Start(lastMonth);
        var matterIds = arrangement.Coverage.Select(c => c.MatterId).Distinct().ToList();
        var found = await matters.GetAsync(matterIds, ct);
        var otherRows = (await OtherCoverageAsync(matterIds, arrangement.Id, ct)).Select(o => o.Row).ToList();
        var after = arrangement.Coverage.Where(c => c.FromMonth <= last)
            .Select(c => (c.MatterId, c.ItemKind, c.FromMonth, c.ToMonth is { } t && t <= last ? t : (DateOnly?)last))
            .Concat(otherRows.Select(o => (o.MatterId, o.ItemKind, o.FromMonth, o.ToMonth))).ToList();
        if (LastCoverageRemoved(matterIds, after, found, "lastMonth") is { } lastRow)
        {
            return Outcome<ArrangementView>.Invalid([lastRow]);
        }

        if (await LeftUncoveredAsync(matterIds, arrangement.Coverage.Concat(otherRows).ToList(), after, found, ct) is { } uncovered)
        {
            return Outcome<ArrangementView>.Invalid([uncovered with { Path = "lastMonth" }]);
        }

        var before = CoverageLine.Of(arrangement.Coverage, found);
        foreach (var row in arrangement.Coverage.ToList())
        {
            if (row.FromMonth > last)
            {
                arrangement.RemoveCoverage(row);
                db.Coverage.Remove(row);
            }
            else if (row.ToMonth is null || row.ToMonth > last)
            {
                row.EndAt(last);
            }
        }

        arrangement.Deactivate(reason.Trim(), actor.Login, clock.Now);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.Deactivated, reason,
            HistoryDetail.Serialize([.. HistoryDetail.CoverageDiff(before, CoverageLine.Of(arrangement.Coverage, found))], BillingArrangement.TextMaxLength),
            actor.Login, clock.Now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ArrangementView>.Conflict();
        }
        return Outcome<ArrangementView>.Ok(await ViewAsync(arrangement, ct));
    }

    public async Task<Outcome<ArrangementView>> ActivateAsync(Guid id, string? reason, Actor actor, CancellationToken ct)
    {
        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (arrangement is null)
        {
            return Outcome<ArrangementView>.Missing();
        }

        if (arrangement.Active)
        {
            return Outcome<ArrangementView>.Invalid("status", "already-active", "The arrangement is already active.");
        }

        arrangement.Activate(actor.Login, clock.Now);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.Activated, reason, null, actor.Login, clock.Now));
        await db.SaveChangesAsync(ct);
        return Outcome<ArrangementView>.Ok(await ViewAsync(arrangement, ct));
    }

    /// <summary>
    /// "Cobrar todos os períodos" (billing-methods-m3.md §3.3): the ended Minimum Periods through <paramref name="through"/> bill in one
    /// batch, however many. Only a minimum-value arrangement; the month must be one of its periods' first.
    /// </summary>
    public async Task<Outcome<ArrangementView>> ConfirmMinimumPeriodsAsync(Guid id, int version, DateOnly? through, Actor actor, CancellationToken ct)
    {
        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (arrangement is null)
        {
            return Outcome<ArrangementView>.Missing();
        }

        if (arrangement.Version != version)
        {
            return Outcome<ArrangementView>.Conflict();
        }

        var method = arrangement.FeeTypeId is { } f ? await db.FeeTypes.AsNoTracking().Where(t => t.Id == f).Select(t => (BillingMethod?)t.Method).FirstOrDefaultAsync(ct) : null;
        // Valor mínimo's Minimum Periods, or Misto's Excess Periods (billing-methods-m3.md §3.2-3.3).
        var periodMonths = method == BillingMethod.Mixed ? arrangement.ExcessFrequencyMonths : arrangement.FixedPeriodicityMonths;
        if (method is not (BillingMethod.MinimumValue or BillingMethod.Mixed) || arrangement.FixedReferenceStart is not { } start || periodMonths is not { } every)
        {
            return Outcome<ArrangementView>.Invalid("feeTypeId", "not-minimum-value", "Only a minimum-value or mixed arrangement with its periods set has periods to confirm.");
        }

        if (through is not { } month || !MinimumFee.EndedPeriods(start, every, arrangement.FixedReferenceEnd, DateOnly.MaxValue.AddMonths(-every - 1)).Any(p => p.From == Months.Start(month)))
        {
            return Outcome<ArrangementView>.Invalid("through", "not-a-period", "Give the first month of one of the arrangement's periods.");
        }

        arrangement.ConfirmMinimumPeriods(month, actor.Login, clock.Now);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.MinimumPeriodsConfirmed, null, Months.Text(month), actor.Login, clock.Now));
        await db.SaveChangesAsync(ct);
        return Outcome<ArrangementView>.Ok(await ViewAsync(arrangement, ct));
    }

    public async Task<IReadOnlyList<ArrangementChange>> HistoryAsync(Guid id, CancellationToken ct) =>
        await db.ArrangementChanges.AsNoTracking().Where(c => c.ArrangementId == id).OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id).ToListAsync(ct);

    /// <summary>
    /// Persons to choose as a Payor (any Person not merged; spec §1.2), by name or CPF/CNPJ. A CPF is matched and shown in full only
    /// with <c>persons.view-tax-ids</c> (ADR-0036 §11); a CNPJ is public company data and never masked.
    /// </summary>
    public async Task<IReadOnlyList<PayorCandidate>> PayorCandidatesAsync(string search, Actor actor, CancellationToken ct)
    {
        // Full CPFs, and matching by them, only for those who see them (persons.view-tax-ids, ADR-0036 §11); a CNPJ is public.
        var full = actor.Can(LegalDesk.Platform.Identity.Contracts.Permissions.PersonsViewTaxIds);
        var found = await persons.SearchAsync(search, 10, full, ct);
        var ids = found.Select(p => p.Id).ToList();
        var addresses = await persons.AddressesAsync(ids, ct);
        var points = await persons.ContactPointsAsync(ids, ct);
        return found.Select(p => new PayorCandidate(p.Id, p.Name, p.Kind, full ? p.TaxId : MaskCpf(p.TaxId), addresses.GetValueOrDefault(p.Id) ?? [],
            points.GetValueOrDefault(p.Id)?.Emails.Where(e => !e.Archived).ToList() ?? [],
            points.GetValueOrDefault(p.Id)?.Phones.Where(e => !e.Archived).ToList() ?? [])).ToList();
    }

    /// <summary>***.456.789-** for a CPF; anything else as it is (the same rule as the Clients export).</summary>
    internal static string? MaskCpf(string? taxId) =>
        taxId is { Length: 11 } cpf && cpf.All(char.IsAsciiDigit) ? $"***.{cpf[3..6]}.{cpf[6..9]}-**" : taxId;

    /// <summary>
    /// The unbilled work that the coverage <paramref name="before"/> bills and <paramref name="after"/> (every arrangement's rows
    /// for these Matters once the change is made) would leave without an arrangement; null when there is none.
    /// </summary>
    private async Task<FieldProblem?> LeftUncoveredAsync(
        IReadOnlyCollection<Guid> matterIds, IReadOnlyList<BillingCoverage> before, IReadOnlyList<(Guid MatterId, ItemKind Kind, DateOnly From, DateOnly? To)> after,
        IReadOnlyDictionary<Guid, MatterSummary> found, CancellationToken ct)
    {
        var left = new List<string>();
        var codes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var u in await work.UnbilledMonthsAsync(matterIds, ct))
        {
            if (!Enum.TryParse<ItemKind>(u.Kind, out var kind))
            {
                continue;
            }

            var month = Months.Start(u.Month);
            var wasCovered = before.Any(r => r.MatterId == u.MatterId && r.ItemKind == kind && r.Covers(month));
            var staysCovered = after.Any(r => r.MatterId == u.MatterId && r.Kind == kind && Months.Overlap(r.From, r.To, month, month));
            if (wasCovered && !staysCovered)
            {
                var label = CoverageLine.MatterLabel(found.GetValueOrDefault(u.MatterId), u.MatterId);
                left.Add($"{label} {kind} {Months.Text(month)} ({u.Items})");
                codes.Add(label);
            }
        }

        return left.Count == 0
            ? null
            : new FieldProblem("coverage", "would-leave-items-uncovered",
                "This change would leave unbilled items without a Billing Arrangement: " + string.Join("; ", left.Take(20)) + (left.Count > 20 ? "; …" : "")
                + ". Cover them with another arrangement first (Change arrangement on the Matter), or keep them here.",
                new Dictionary<string, string> { ["matters"] = string.Join(", ", codes.Take(20)) + (codes.Count > 20 ? ", …" : "") });
    }

    /// <summary>The coverage is saved; its "not covered" issues are settled now if possible, else by the nightly check.</summary>
    private async Task CheckQuietlyAsync(IReadOnlyCollection<Guid> matterIds, string user, CancellationToken ct)
    {
        try
        {
            await coverageCheck.CheckAsync(matterIds, user, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogCheckFailed(logger, e);
        }
    }

    [Microsoft.Extensions.Logging.LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Error, Message = "The Coverage Check after a coverage change failed; the nightly check repeats it")]
    private static partial void LogCheckFailed(Microsoft.Extensions.Logging.ILogger logger, Exception exception);

    [Microsoft.Extensions.Logging.LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Warning, Message = "Payors of Billing Arrangement {Id} were still on a merged Person; moved to the kept one")]
    private static partial void LogMergedPayorsRepaired(Microsoft.Extensions.Logging.ILogger logger, Guid id);

    /// <summary>The Matters this change would leave with no coverage row at all (refused: a Matter always keeps at least one).</summary>
    private static FieldProblem? LastCoverageRemoved(
        IReadOnlyCollection<Guid> matterIds, IReadOnlyList<(Guid MatterId, ItemKind Kind, DateOnly From, DateOnly? To)> after,
        IReadOnlyDictionary<Guid, MatterSummary> found, string path)
    {
        var left = matterIds.Where(id => !after.Any(r => r.MatterId == id)).Select(id => CoverageLine.MatterLabel(found.GetValueOrDefault(id), id)).ToList();
        return left.Count == 0
            ? null
            : new FieldProblem(path, "last-coverage", "A Matter must keep at least one coverage row (it can be ended, not removed): " + string.Join(", ", left.Take(20)) + ".",
                new Dictionary<string, string> { ["matters"] = string.Join(", ", left.Take(20)) + (left.Count > 20 ? ", …" : "") });
    }

    internal const string CodeCounter = "arrangement";

    private static string PayorsKey(IEnumerable<ArrangementPayor> payors) =>
        string.Join(';', payors.OrderBy(p => p.PersonId).Select(p => $"{p.PersonId}/{p.AddressId}/{p.Share.ToString(CultureInfo.InvariantCulture)}/{p.PoNumber}"
            + $"/{p.CurrencyOverride}/{p.InvoiceLanguageOverride}/{p.CoverLetterLanguageOverride}/{p.DiscountOverride}/{p.BillingOfficeOverrideId}/"
            + string.Join(',', p.Contacts.OrderBy(c => c.SortOrder).Select(c => $"{c.PersonId}:{c.EmailId}:{c.AddressId}:{c.PhoneId}:{c.IsPrimary}"))));

    internal static string LockKey(Guid matterId) => $"coverage:{matterId}";

    /// <summary>
    /// Rule 16: a child Matter's new or changed row must be on the arrangement that covers its parent's same kind in the row's first
    /// month (this save's rows first, then the parent's saved coverage). Rows the save leaves as they were are never refused, so an
    /// arrangement a migration left a child on can still be edited. One query per distinct parent and month.
    /// </summary>
    private async Task<List<FieldProblem>> ChildRowsProblemsAsync(
        BillingArrangement arrangement, IReadOnlyList<CoverageInput> rows, IReadOnlyDictionary<Guid, MatterSummary> found, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var byMatterKind = rows.ToLookup(r => (r.MatterId, r.ItemKind));
        var parents = new Dictionary<(Guid, DateOnly), Dictionary<ItemKind, (Guid Id, string Code, string Name)>>();
        IReadOnlyDictionary<Guid, MatterSummary>? parentSummaries = null;
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (!found.TryGetValue(row.MatterId, out var matter) || matter.ParentMatterId is not { } parentId)
            {
                continue;
            }

            var from = Months.Start(row.FromMonth);
            var to = row.ToMonth is { } t ? Months.Start(t) : (DateOnly?)null;
            if (arrangement.Coverage.Any(c => c.MatterId == row.MatterId && c.ItemKind == row.ItemKind && c.FromMonth == from && c.ToMonth == to))
            {
                continue; // unchanged
            }

            if (byMatterKind[(parentId, row.ItemKind)].Any(r => Months.Overlap(r.FromMonth, r.ToMonth, from, from)))
            {
                continue; // the parent's same kind is billed here that month
            }

            if (!parents.TryGetValue((parentId, from), out var billing))
            {
                parents[(parentId, from)] = billing = await ChildCoverage.ParentArrangementsAsync(db, parentId, from, ct);
            }

            if (billing.TryGetValue(row.ItemKind, out var parentArrangement) && parentArrangement.Id != arrangement.Id)
            {
                parentSummaries ??= await matters.GetAsync(found.Values.Select(m => m.ParentMatterId).OfType<Guid>().Distinct().ToList(), ct);
                problems.Add(new($"coverage[{i}].matterId", ChildCoverage.Code,
                    ChildCoverage.Message(parentSummaries.GetValueOrDefault(parentId)?.Code ?? "", parentArrangement.Code, parentArrangement.Name)));
            }
        }

        return problems;
    }

    private async Task<List<(BillingArrangement Arrangement, BillingCoverage Row)>> OtherCoverageAsync(IReadOnlyList<Guid> matterIds, Guid exceptArrangementId, CancellationToken ct)
    {
        var rows = new List<BillingCoverage>();
        foreach (var chunk in matterIds.Chunk(500))
        {
            rows.AddRange(await db.Coverage.AsNoTracking().Where(c => chunk.Contains(c.MatterId) && c.ArrangementId != exceptArrangementId).ToListAsync(ct));
        }

        var ids = rows.Select(r => r.ArrangementId).Distinct().ToList();
        var arrangements = await db.Arrangements.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        return rows.Select(r => (arrangements[r.ArrangementId], r)).ToList();
    }

    private static FieldProblem OverlapProblem(string path, BillingArrangement other, BillingCoverage row, DateOnly from)
    {
        var start = Months.Start(from) > row.FromMonth ? Months.Start(from) : row.FromMonth;
        var parameters = new Dictionary<string, string>
        {
            ["arrangement"] = $"{other.Code} · {other.Name}",
            ["from"] = Months.Text(row.FromMonth),
            ["first"] = Months.Text(start),
        };
        if (row.ToMonth is { } to)
        {
            parameters["until"] = Months.Text(to);
        }

        // With a last month the screen says "from … to …" (coverage-overlap-until), without one "from … on" (coverage-overlap).
        return new(path, row.ToMonth is null ? "coverage-overlap" : "coverage-overlap-until",
            $"\"{other.Code} – {other.Name}\" already bills this kind of item of this Matter from {Months.Text(row.FromMonth)}"
            + (row.ToMonth is { } t ? $" until {Months.Text(t)}" : "") + $"; the first month in both is {Months.Text(start)}.", parameters);
    }

    private static void Note(Dictionary<Guid, List<JsonObject>> notes, Guid arrangementId, JsonObject line) =>
        (notes.TryGetValue(arrangementId, out var list) ? list : notes[arrangementId] = []).Add(line);

    private async Task<List<FieldProblem>> ValidateAsync(
        Guid clientId, Guid? arrangementId, ArrangementData data, IReadOnlyList<PayorData> payors, CancellationToken ct, IReadOnlySet<Guid>? coveredMatters = null,
        BillingArrangement? current = null)
    {
        coveredMatters ??= new HashSet<Guid>();
        var problems = new List<FieldProblem>();
        var name = BillingArrangement.Normalize(data.Name ?? "");
        if (name.Length == 0)
        {
            problems.Add(new("name", "required", "The name is required."));
        }
        else if (name.Length > BillingArrangement.NameMaxLength)
        {
            problems.Add(new("name", "too-long", $"At most {BillingArrangement.NameMaxLength} characters."));
        }
        else
        {
            var key = name.ToLowerInvariant();
            if (await db.Arrangements.AnyAsync(a => a.ClientId == clientId && a.NameKey == key && a.Id != arrangementId, ct))
            {
                problems.Add(new("name", "duplicate-name", "This Client already has a Billing Arrangement with this name."));
            }
        }

        if (data.FeeTypeId is not { } feeTypeId)
        {
            problems.Add(new("feeTypeId", "required", "Choose the Fee Type."));
        }
        else if (await db.FeeTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == feeTypeId, ct) is not { } feeType)
        {
            problems.Add(new("feeTypeId", "not-found", "This Fee Type does not exist."));
        }
        else if (!feeType.Active && !await db.Arrangements.AnyAsync(a => a.Id == arrangementId && a.FeeTypeId == feeTypeId, ct))
        {
            problems.Add(new("feeTypeId", "fee-type-inactive", "This Fee Type is inactive and can't be chosen."));
        }

        // The billing office (spec §1): required on a new arrangement; left out of a save, the arrangement keeps its own. An inactive
        // Office stays only on the arrangement that already has it.
        if (data.BillingOfficeId is { } officeId)
        {
            if (!(await referenceLists.GetAsync(ReferenceList.Office, [officeId], ct)).TryGetValue(officeId, out var office))
            {
                problems.Add(new("billingOfficeId", "not-found", "This office does not exist."));
            }
            else if (!office.Active && current?.BillingOfficeId != officeId)
            {
                problems.Add(new("billingOfficeId", "office-inactive", "This office is inactive and can't be chosen."));
            }
        }
        else if (current is null)
        {
            problems.Add(new("billingOfficeId", "required", "Choose the billing office."));
        }

        // A Payor's own billing office (invoices.md §3.3): an Office, active unless that Payor already has it.
        var payorOffices = payors.Select(p => p.Overrides?.BillingOfficeId).OfType<Guid>().Distinct().ToList();
        if (payorOffices.Count > 0)
        {
            var found = await referenceLists.GetAsync(ReferenceList.Office, payorOffices, ct);
            for (var i = 0; i < payors.Count; i++)
            {
                if (payors[i].Overrides?.BillingOfficeId is not { } own)
                {
                    continue;
                }

                if (!found.TryGetValue(own, out var office))
                {
                    problems.Add(new($"payors[{i}].overrides.billingOfficeId", "not-found", "This office does not exist."));
                }
                else if (!office.Active && current?.Payors.Any(p => p.PersonId == payors[i].PersonId && p.BillingOfficeOverrideId == own) != true)
                {
                    problems.Add(new($"payors[{i}].overrides.billingOfficeId", "office-inactive", "This office is inactive and can't be chosen."));
                }
            }
        }

        if (string.IsNullOrWhiteSpace(data.Currency))
        {
            problems.Add(new("currency", "required", "Choose the currency."));
        }

        // Every currency the arrangement names is an active ISO currency of the Tenant, or the one the record already holds.
        var kept = current?.Payors.GroupBy(p => p.PersonId).ToDictionary(g => g.Key, g => g.Select(p => p.CurrencyOverride).FirstOrDefault(c => c is not null))
            ?? new Dictionary<Guid, string?>();
        foreach (var (path, value, before) in new[] { ("currency", data.Currency, current?.Currency), ("fixedFee.currency", data.FixedFee?.Currency, current?.FixedFee.Currency),
            ("caps.currency", data.Caps?.Currency, current?.CapCurrency) }
            .Concat(payors.Select((p, i) => ($"payors[{i}].overrides.currency", p.Overrides?.Currency, kept.GetValueOrDefault(p.PersonId)))))
        {
            if (await currencies.CheckAsync(path, value, before, ct) is { } problem)
            {
                problems.Add(problem);
            }
        }

        if (!BillingArrangement.Languages.Contains(data.InvoiceLanguage))
        {
            problems.Add(new("invoiceLanguage", "invalid-language", "Choose Portuguese, English or Spanish."));
        }

        if (data.CoverLetterLanguage is { } letter && !BillingArrangement.Languages.Contains(letter))
        {
            problems.Add(new("coverLetterLanguage", "invalid-language", "Choose Portuguese, English or Spanish."));
        }

        foreach (var (path, text) in new[] { ("narrative", data.Narrative), ("notes", data.Notes) })
        {
            if (text is not null && text.Trim().Length > BillingArrangement.TextMaxLength)
            {
                problems.Add(new(path, "too-long", $"At most {BillingArrangement.TextMaxLength} characters."));
            }
        }

        if (data.FixedFee is { } terms)
        {
            problems.AddRange(ValidateFixedFee(terms));

            // The index is one of the Tenant's Correction Indexes (Indicators), or the one the record already holds (a migrated code).
            // One indexed read, only when the index changes.
            if (terms.Correction == FixedFeeCorrection.Index && !string.IsNullOrWhiteSpace(terms.CorrectionIndex)
                && !string.Equals(terms.CorrectionIndex.Trim(), current?.FixedCorrectionIndex, StringComparison.Ordinal))
            {
                var index = await correctionIndexes.FindAsync(terms.CorrectionIndex.Trim(), ct);
                if (index is null)
                {
                    problems.Add(new("fixedFee.correctionIndex", "correction-index-unknown", "Choose one of the firm's correction indexes."));
                }
                else if (!index.Active)
                {
                    problems.Add(new("fixedFee.correctionIndex", "correction-index-inactive", "This correction index is inactive and can't be chosen."));
                }
            }

            if (terms.Correction == FixedFeeCorrection.ConversionTable)
            {
                foreach (var (path, value, before) in new[] { ("fixedFee.correctionRateFrom", terms.CorrectionRateFrom, current?.FixedCorrectionRateFrom), ("fixedFee.correctionRateTo", terms.CorrectionRateTo, current?.FixedCorrectionRateTo) })
                {
                    if (await currencies.CheckAsync(path, value, before, ct) is { } problem)
                    {
                        problems.Add(problem);
                    }
                }
            }
        }

        problems.AddRange(MethodTermsValidation.Validate(data.Excess, data.Minimum, data.Caps));

        problems.AddRange(ValidateDiscounts(data.Discounts, coveredMatters));
        problems.AddRange(ValidatePresentation(data.Presentation, coveredMatters));
        problems.AddRange(ValidateStopped(data.Stopped));
        if (data.PaymentTerms?.Value is { } paymentTerms)
        {
            problems.AddRange(paymentTerms.Problems("paymentTerms").Select(p => new FieldProblem(p.Path, p.Code, PaymentTermsMessage(p.Code))));
        }

        problems.AddRange(await ValidatePayorsAsync(payors, ct));
        return problems;
    }

    /// <summary>
    /// Keeps only the terms the method uses (billing-methods-m3.md §3.6); a new Valor mínimo starts plain (billing-arrangements.md
    /// §4.2), a migrated one keeps what the Pre-load set, even no variant.
    /// </summary>
    private static ArrangementData ForMethod(ArrangementData data, BillingMethod? method) => data with
    {
        Excess = method == BillingMethod.Mixed ? data.Excess : null,
        Minimum = method == BillingMethod.MinimumValue ? data.Minimum ?? new MinimumTerms { Variant = MinimumVariant.Plain } : null,
        Caps = method is BillingMethod.HourlyOverallCap or BillingMethod.HourlyInvoiceCap ? data.Caps : null,
    };

    /// <summary>Spec §4.1: each value that is there is valid; what is missing only keeps the arrangement incomplete.</summary>
    internal static string PaymentTermsMessage(string code) => code switch
    {
        "month-days-or-weekdays" => "Choose days of the month or weekdays, not both.",
        _ => "Days after issue from 0 to 365; days of the month from 1 to 31; each day or weekday once.",
    };

    private static IEnumerable<FieldProblem> ValidateFixedFee(FixedFeeTerms t)
    {
        if (t.BaseValue is { } v && (v <= 0 || decimal.Round(v, 2) != v || v > 999_999_999_999m))
        {
            yield return new("fixedFee.baseValue", "invalid-value", "More than zero, with up to two decimals.");
        }

        if (t.PeriodicityMonths is { } p && (p < 1 || p > 120))
        {
            yield return new("fixedFee.periodicityMonths", "invalid-value", "From 1 to 120 months.");
        }

        if (t.CorrectionPeriodicityMonths is { } cp && (cp < 1 || cp > 120))
        {
            yield return new("fixedFee.correctionPeriodicityMonths", "invalid-value", "From 1 to 120 months.");
        }

        if (!Enum.IsDefined(t.Correction))
        {
            yield return new("fixedFee.correction", "invalid-value", "Choose none, an index or a conversion table.");
        }
        else if (t.Correction == FixedFeeCorrection.Index && string.IsNullOrWhiteSpace(t.CorrectionIndex))
        {
            yield return new("fixedFee.correctionIndex", "required", "Choose the correction index.");
        }
        else if (t.Correction == FixedFeeCorrection.ConversionTable && (string.IsNullOrWhiteSpace(t.CorrectionRateFrom) || string.IsNullOrWhiteSpace(t.CorrectionRateTo)))
        {
            yield return new("fixedFee.correctionRateFrom", "required", "Choose the two currencies whose exchange rate corrects the amount.");
        }
        else if (t.Correction == FixedFeeCorrection.ConversionTable && string.Equals(t.CorrectionRateFrom?.Trim(), t.CorrectionRateTo?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            yield return new("fixedFee.correctionRateTo", "same-currency", "Choose two different currencies.");
        }

        if (t.ReferenceStart is { } start && t.ReferenceEnd is { } end && end < start)
        {
            yield return new("fixedFee.referenceEnd", "before-reference-start", "The reference end can't be before its start.");
        }

        if (t.ReferenceStart is { } s2 && t.FirstDueDate is { } due && Months.Start(due) <= Months.Start(s2))
        {
            yield return new("fixedFee.firstDueDate", "due-before-reference", "The first due date must be in a month after the one the reference period starts in.");
        }

        if (t.Description is { } d && d.Trim().Length > FixedFeeTerms.DescriptionMaxLength)
        {
            yield return new("fixedFee.description", "too-long", $"At most {FixedFeeTerms.DescriptionMaxLength} characters.");
        }
    }

    /// <summary>Spec §3: a label, a value in range, at least one Item Kind, Matters this arrangement covers, a valid period.</summary>
    private static IEnumerable<FieldProblem> ValidateDiscounts(IReadOnlyList<DiscountData>? discounts, IReadOnlySet<Guid> coveredMatters)
    {
        if (discounts is null)
        {
            yield break;
        }

        for (var i = 0; i < discounts.Count; i++)
        {
            var d = discounts[i];
            var path = $"discounts[{i}]";
            if (string.IsNullOrWhiteSpace(d.Label))
            {
                yield return new($"{path}.label", "required", "The label on the invoice is required.");
            }

            foreach (var (field, text) in new[] { ("label", d.Label), ("labelEn", d.LabelEn), ("labelEs", d.LabelEs) })
            {
                if (text is not null && text.Trim().Length > ArrangementDiscount.LabelMaxLength)
                {
                    yield return new($"{path}.{field}", "too-long", $"At most {ArrangementDiscount.LabelMaxLength} characters.");
                }
            }

            if (!Enum.IsDefined(d.Kind) || !Enum.IsDefined(d.Base))
            {
                yield return new($"{path}.kind", "invalid-kind", "Choose a percentage or a fixed amount.");
            }
            else if (decimal.Round(d.Value, 2) != d.Value)
            {
                yield return new($"{path}.value", "invalid-value", "Use at most two decimals.");
            }
            else if (d.Kind == DiscountKind.Percentage && (d.Value < -99.99m || d.Value > 100m || d.Value == 0m))
            {
                yield return new($"{path}.value", "invalid-value", "A percentage goes from -99.99 (a surcharge) to 100.00, and is not zero.");
            }
            else if (d.Kind == DiscountKind.FixedAmount && (d.Value <= 0m || d.Value > 999_999_999_999m))
            {
                yield return new($"{path}.value", "invalid-value", "A fixed amount is more than zero.");
            }

            if (d.AppliesTo is { } kinds && kinds.Any(k => !Enum.IsDefined(k)))
            {
                yield return new($"{path}.appliesTo", "invalid-item-kind", "Choose fees, services, expenses or success fees.");
            }

            if (d.MatterIds is { } ids && ids.FirstOrDefault(id => !coveredMatters.Contains(id)) is var outside && outside != Guid.Empty)
            {
                yield return new($"{path}.matterIds", "matter-not-covered", "Choose Matters this arrangement covers.");
            }

            if (d.FromMonth is { } from && d.ToMonth is { } to && Months.Start(to) < Months.Start(from))
            {
                yield return new($"{path}.toMonth", "before-from-month", "The last month can't be before the first.");
            }
        }
    }

    /// <summary>Spec §5: "as one Matter" names a covered lead Matter or a title.</summary>
    /// <summary>Billing Stopped (spec §4.4): a stopped kind needs its reason, at most 200 characters (the request sends "" to say "stopped, no reason").</summary>
    private static IEnumerable<FieldProblem> ValidateStopped(BillingStop? stopped)
    {
        if (stopped is null)
        {
            yield break;
        }

        foreach (var (path, reason) in new[] { ("fees", stopped.Fees), ("services", stopped.Services), ("expenses", stopped.Expenses), ("successFees", stopped.SuccessFees) })
        {
            if (reason is not null && string.IsNullOrWhiteSpace(reason))
            {
                yield return new($"billingStopped.{path}", "reason-required", "Say why billing stops.");
            }
            else if (reason is { Length: > BillingStop.ReasonMaxLength })
            {
                yield return new($"billingStopped.{path}", "too-long", $"At most {BillingStop.ReasonMaxLength} characters.");
            }
        }
    }

    private static IEnumerable<FieldProblem> ValidatePresentation(PresentationData? presentation, IReadOnlySet<Guid> coveredMatters)
    {
        if (presentation is null)
        {
            yield break;
        }

        if (!Enum.IsDefined(presentation.Mode))
        {
            yield return new("presentation", "invalid-presentation", "Choose each Matter or as one Matter.");
        }
        else if (presentation.Mode == InvoicePresentation.AsOneMatter)
        {
            if (presentation.PresentedAsMatterId is { } lead && !coveredMatters.Contains(lead))
            {
                yield return new("presentedAsMatterId", "matter-not-covered", "Choose a Matter this arrangement covers.");
            }
            else if (presentation.PresentedAsMatterId is null && string.IsNullOrWhiteSpace(presentation.PresentedAsTitle))
            {
                yield return new("presentedAsTitle", "required", "Choose the lead Matter or type a title.");
            }

            if (presentation.PresentedAsTitle is { } title && title.Trim().Length > BillingArrangement.NameMaxLength)
            {
                yield return new("presentedAsTitle", "too-long", $"At most {BillingArrangement.NameMaxLength} characters.");
            }
        }
    }

    /// <summary>Spec §2 rule 8, on every save: each Person once, shares more than 0 with two decimals adding up to exactly 100.00.</summary>
    private async Task<IEnumerable<FieldProblem>> ValidatePayorsAsync(IReadOnlyList<PayorData> payors, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        if (payors.Count == 0)
        {
            problems.Add(new("payors", "required", "An arrangement needs at least one Payor."));
            return problems;
        }

        var ids = payors.Select(p => p.PersonId).Distinct().ToList();
        var people = await persons.GetAsync(ids, ct);
        var addresses = await persons.AddressesAsync(ids, ct);
        for (var i = 0; i < payors.Count; i++)
        {
            var payor = payors[i];
            if (!people.TryGetValue(payor.PersonId, out var person))
            {
                problems.Add(new($"payors[{i}].personId", "not-found", "This Person does not exist."));
            }
            else if (person.MergedIntoId is not null)
            {
                problems.Add(new($"payors[{i}].personId", "merged-person", "This Person was merged into another; choose the kept Person."));
            }
            else if (payor.AddressId is { } addressId && (addresses.GetValueOrDefault(payor.PersonId) ?? []).All(a => a.Id != addressId))
            {
                problems.Add(new($"payors[{i}].addressId", "not-found", "The address must be one of the Payor's addresses."));
            }

            if (payor.Share <= 0 || payor.Share > 100 || decimal.Round(payor.Share, 2) != payor.Share)
            {
                problems.Add(new($"payors[{i}].share", "invalid-share", "The share must be more than 0 and at most 100, with up to two decimals."));
            }

            if (payor.PoNumber is { } po && po.Trim().Length > ArrangementPayor.PoNumberMaxLength)
            {
                problems.Add(new($"payors[{i}].poNumber", "too-long", $"At most {ArrangementPayor.PoNumberMaxLength} characters."));
            }

            if (payors.Take(i).Any(p => p.PersonId == payor.PersonId))
            {
                problems.Add(new($"payors[{i}].personId", "payor-duplicate", "This Person is already a Payor of the arrangement."));
            }

            if (payor.Overrides is { } o)
            {
                if (o.Discount is { } discount && (discount < -99.99m || discount > 100m || discount == 0m || decimal.Round(discount, 2) != discount))
                {
                    problems.Add(new($"payors[{i}].overrides.discount", "invalid-value", "A percentage from -99.99 (a surcharge) to 100.00, not zero, with up to two decimals."));
                }

                if (o.PaymentTerms is { } own)
                {
                    problems.AddRange(own.Problems($"payors[{i}].overrides.paymentTerms").Select(p => new FieldProblem(p.Path, p.Code, PaymentTermsMessage(p.Code))));
                }

                foreach (var (field, language) in new[] { ("invoiceLanguage", o.InvoiceLanguage), ("coverLetterLanguage", o.CoverLetterLanguage) })
                {
                    if (language is not null && !BillingArrangement.Languages.Contains(language))
                    {
                        problems.Add(new($"payors[{i}].overrides.{field}", "invalid-language", "Choose Portuguese, English or Spanish."));
                    }
                }
            }
        }

        problems.AddRange(await ValidateContactsAsync(payors, ct));

        var total = payors.Sum(p => p.Share);
        if (problems.Count == 0 && total != 100m)
        {
            problems.Add(new("payors", "payor-shares-not-100", $"The Payors' shares add up to {total.ToString("0.00", CultureInfo.InvariantCulture)}%; they must add up to 100%."));
        }

        return problems;
    }

    /// <summary>
    /// ADR-0035 §7: on each Payor, at least one Invoice Contact and exactly one primary; each Person once, existing and not merged;
    /// every contact point chosen is that Person's own and not archived (person-contacts-and-names.md, "Role choices").
    /// </summary>
    private async Task<IEnumerable<FieldProblem>> ValidateContactsAsync(IReadOnlyList<PayorData> payors, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var ids = payors.SelectMany(p => p.Contacts ?? []).Select(c => c.PersonId).Distinct().ToList();
        if (ids.Count == 0 && payors.All(p => p.Contacts is null))
        {
            return problems;
        }

        var people = await persons.GetAsync(ids, ct);
        var points = await persons.ContactPointsAsync(ids, ct);
        for (var i = 0; i < payors.Count; i++)
        {
            if (payors[i].Contacts is not { } contacts)
            {
                continue;
            }

            if (contacts.Count == 0)
            {
                problems.Add(new($"payors[{i}].contacts", "required", "A Payor needs at least one Invoice Contact."));
                continue;
            }

            if (contacts.Count(c => c.Primary) != 1)
            {
                problems.Add(new($"payors[{i}].contacts", "one-primary", "Exactly one Invoice Contact must be the primary one."));
            }

            for (var j = 0; j < contacts.Count; j++)
            {
                var contact = contacts[j];
                var path = $"payors[{i}].contacts[{j}]";
                if (!people.TryGetValue(contact.PersonId, out var person))
                {
                    problems.Add(new($"{path}.personId", "not-found", "This Person does not exist."));
                    continue;
                }

                if (person.MergedIntoId is not null)
                {
                    problems.Add(new($"{path}.personId", "merged-person", "This Person was merged into another; choose the kept Person."));
                }

                if (contacts.Take(j).Any(c => c.PersonId == contact.PersonId))
                {
                    problems.Add(new($"{path}.personId", "contact-duplicate", "This Person is already an Invoice Contact of this Payor."));
                }

                var own = points.GetValueOrDefault(contact.PersonId);
                foreach (var (field, id, list) in new[]
                {
                    ("emailId", contact.EmailId, own?.Emails), ("addressId", contact.AddressId, own?.Addresses), ("phoneId", contact.PhoneId, own?.Phones),
                })
                {
                    if (id is not { } chosen)
                    {
                        continue;
                    }

                    var point = (list ?? []).FirstOrDefault(x => x.Id == chosen);
                    if (point is null)
                    {
                        problems.Add(new($"{path}.{field}", "contact-point-not-of-person", "Choose one of this contact's own e-mails, addresses or phones."));
                    }

                }
            }
        }

        return problems;
    }

    /// <summary>
    /// A contact point chosen earlier and archived since (ADR-0035 §3) never blocks a save: the choice becomes blank (the
    /// Person's main one), and the save answers with a warning naming it, so unrelated changes go through.
    /// </summary>
    private async Task<(IReadOnlyList<PayorData> Payors, List<FieldProblem> Warnings)> DropArchivedChoicesAsync(IReadOnlyList<PayorData> payors, CancellationToken ct)
    {
        var warnings = new List<FieldProblem>();
        var ids = payors.SelectMany(p => p.Contacts ?? []).Select(c => c.PersonId).Distinct().ToList();
        if (ids.Count == 0)
        {
            return (payors, warnings);
        }

        var points = await persons.ContactPointsAsync(ids, ct);
        bool Archived(IReadOnlyList<ContactPointSummary>? list, Guid? id) => id is { } x && (list ?? []).Any(p => p.Id == x && p.Archived);
        var result = payors.Select((p, i) => p.Contacts is not { } contacts ? p : p with
        {
            Contacts = contacts.Select((c, j) =>
            {
                var own = points.GetValueOrDefault(c.PersonId);
                var path = $"payors[{i}].contacts[{j}]";
                var cleaned = c;
                if (Archived(own?.Emails, c.EmailId))
                {
                    cleaned = cleaned with { EmailId = null };
                    warnings.Add(new($"{path}.emailId", "contact-point-archived", "The chosen e-mail was removed from the Person; the main one is used."));
                }

                if (Archived(own?.Phones, c.PhoneId))
                {
                    cleaned = cleaned with { PhoneId = null };
                    warnings.Add(new($"{path}.phoneId", "contact-point-archived", "The chosen phone was removed from the Person; the main one is used."));
                }

                if (Archived(own?.Addresses, c.AddressId))
                {
                    cleaned = cleaned with { AddressId = null };
                    warnings.Add(new($"{path}.addressId", "contact-point-archived", "The chosen address was removed from the Person; the Payor's billing address is used."));
                }

                return cleaned;
            }).ToList(),
        }).ToList();
        return (result, warnings);
    }

    /// <summary>
    /// A readiness warning, on every read, for each Payor whose Person has no address at all, so there is no billing address to
    /// send the invoice to. A Payor without a chosen address whose Person has one is fine: the main address applies (the
    /// SISJURI Pre-load and new Matters leave it blank by design). The arrangement still bills by the hour and its Pre-bills are
    /// generated; the invoice will need the address (spec §1.2). Indexed as the view lists the Payors.
    /// </summary>
    private static IEnumerable<FieldProblem> PayorsWithoutAddress(IReadOnlyList<ArrangementPayor> ordered, IReadOnlyDictionary<Guid, PersonSummary> people,
        IReadOnlyDictionary<Guid, IReadOnlyList<PersonAddressSummary>> addresses) =>
        ordered.Select((p, i) => (p, i)).Where(x => (addresses.GetValueOrDefault(x.p.PersonId) ?? []).Count == 0)
            .Select(x => new FieldProblem($"payors[{x.i}].addressId", PayorWithoutAddress,
                $"{people.GetValueOrDefault(x.p.PersonId)?.Name} has no address: add one to the Person before this Payor is invoiced."));

    /// <summary>The readiness warning of a Payor whose Person has no address (<see cref="PayorsWithoutAddress"/>).</summary>
    public const string PayorWithoutAddress = "payor-without-address";

    /// <summary>
    /// A Payor is the taker of its Invoice's NFS-e, which needs its CPF/CNPJ: a Payor whose Person has none (a Person created
    /// as an Invoice Contact, or migrated without one) is saved, with a warning naming it, so the firm completes it before
    /// invoicing (ADR-0035 §7; never blocked, as the migration keeps such Persons, ADR-0028).
    /// </summary>
    private async Task<IEnumerable<FieldProblem>> PayorsWithoutTaxIdAsync(IReadOnlyList<PayorData> payors, CancellationToken ct)
    {
        var people = await persons.GetAsync(payors.Select(p => p.PersonId).Distinct().ToList(), ct);
        return payors.Select((p, i) => (p, i))
            .Where(x => people.GetValueOrDefault(x.p.PersonId) is { TaxId: null, Kind: not PersonKinds.Foreign })
            .Select(x => new FieldProblem($"payors[{x.i}].personId", "payor-without-tax-id",
                $"{people[x.p.PersonId].Name} has no CPF/CNPJ: add it to the Person before this Payor is invoiced."))
            .ToList();
    }

    /// <summary>A Payor sent without an address is billed at its Person's main address (if it has one).</summary>
    private async Task<IReadOnlyList<PayorData>> WithMainAddressesAsync(IReadOnlyList<PayorData> payors, CancellationToken ct)
    {
        payors = payors.Select(p => p with
        {
            PoNumber = string.IsNullOrWhiteSpace(p.PoNumber) ? null : p.PoNumber.Trim(),
            Overrides = p.Overrides is { } o
                ? new PayorOverrides(
                    string.IsNullOrWhiteSpace(o.Currency) ? null : o.Currency.Trim().ToUpperInvariant(),
                    string.IsNullOrWhiteSpace(o.InvoiceLanguage) ? null : o.InvoiceLanguage,
                    string.IsNullOrWhiteSpace(o.CoverLetterLanguage) ? null : o.CoverLetterLanguage,
                    o.Discount,
                    o.PaymentTerms,
                    o.BillingOfficeId)
                : null,
        }).ToList();
        var missing = payors.Where(p => p.AddressId is null).Select(p => p.PersonId).Distinct().ToList();
        if (missing.Count == 0)
        {
            return payors;
        }

        var addresses = await persons.AddressesAsync(missing, ct);
        return payors.Select(p => p.AddressId is null && (addresses.GetValueOrDefault(p.PersonId) ?? []).FirstOrDefault(a => a.Main) is { } main
            ? p with { AddressId = main.Id }
            : p).ToList();
    }

    /// <summary>What is missing for the arrangement to bill (spec §2 rule 7), as codes the screen explains.</summary>
    internal static IReadOnlyList<string> Missing(BillingArrangement a, FeeType? feeType, DateOnly today)
    {
        var missing = new List<string>();
        if (!a.Coverage.Any(c => c.Covers(today)))
        {
            missing.Add("coverage");
        }

        if (a.Payors.Count == 0 || a.Payors.Sum(p => p.Share) != 100m)
        {
            missing.Add("payors");
        }

        if (a.BillingOfficeId is null)
        {
            missing.Add("billing-office");
        }

        switch (feeType?.Method)
        {
            case null:
                missing.Add("fee-type");
                break;
            case BillingMethod.HourlyOverallCap:
                if (a.CapOverallAmount is null)
                {
                    missing.Add("overall-cap");
                }

                break;
            case BillingMethod.HourlyInvoiceCap:
                if (a.CapInvoiceAmount is null)
                {
                    missing.Add("invoice-cap");
                }

                break;
            case BillingMethod.FixedInstalments:
                if (a.FixedFee.MissingForInstalments().Count > 0)
                {
                    missing.Add("fixed-fee");
                }

                break;
            case BillingMethod.MinimumValue:
                // The minimum is the fixed base value (billing-methods-m3.md §3.3); periods follow the fixed periodicity.
                if (a.FixedFee.Currency is null || a.FixedFee.BaseValue is null || a.FixedFee.PeriodicityMonths is null || a.FixedFee.ReferenceStart is null)
                {
                    missing.Add("fixed-fee");
                }

                if (!a.Minimum.Complete)
                {
                    missing.Add("minimum-terms");
                }

                break;
            case BillingMethod.Mixed:
                if (a.FixedFee.MissingForInstalments().Count > 0)
                {
                    missing.Add("fixed-fee");
                }

                if (!a.Excess.Complete)
                {
                    missing.Add("excess-terms");
                }

                break;
        }

        return missing;
    }

    private async Task<IReadOnlyList<ArrangementSummary>> SummariesAsync(IReadOnlyList<BillingArrangement> rows, CancellationToken ct)
    {
        var clientInfo = await clients.GetAsync(rows.Select(r => r.ClientId).Distinct().ToList(), ct);
        var feeTypeIds = rows.Select(r => r.FeeTypeId).OfType<Guid>().Distinct().ToList();
        var feeTypes = await db.FeeTypes.AsNoTracking().Where(t => feeTypeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        var offices = await referenceLists.GetAsync(ReferenceList.Office, rows.Select(r => r.BillingOfficeId).OfType<Guid>().Distinct().ToList(), ct);
        var today = clock.Today;
        return rows.Select(a =>
        {
            var feeType = a.FeeTypeId is { } f ? feeTypes.GetValueOrDefault(f) : null;
            var missing = Missing(a, feeType, today);
            var client = clientInfo.GetValueOrDefault(a.ClientId);
            return new ArrangementSummary(
                a.Id, a.Code, a.Name, new ClientRef(a.ClientId, client?.Code ?? "", client?.Name ?? ""), feeType is null ? null : FeeTypeRef.From(feeType),
                a.Currency, a.Active, StatusOf(a, missing), missing, a.Coverage.Where(c => c.Covers(today)).Select(c => c.MatterId).Distinct().Count(),
                a.Version, a.UpdatedAt)
            {
                BillingOffice = a.BillingOfficeId is { } billingOfficeId && offices.TryGetValue(billingOfficeId, out var billingOffice) ? OfficeRef.From(billingOffice) : null,
            };
        }).ToList();
    }

    private static ArrangementStatus StatusOf(BillingArrangement a, IReadOnlyList<string> missing) =>
        !a.Active ? ArrangementStatus.Inactive : missing.Count == 0 ? ArrangementStatus.Ready : ArrangementStatus.Incomplete;

    private async Task<ArrangementView> ViewAsync(BillingArrangement a, CancellationToken ct, IReadOnlyList<FieldProblem>? warnings = null)
    {
        var client = (await clients.GetAsync([a.ClientId], ct)).GetValueOrDefault(a.ClientId);
        var feeType = a.FeeTypeId is { } f ? await db.FeeTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == f, ct) : null;
        var personIds = a.Payors.Select(p => p.PersonId).ToList();
        var contactIds = a.Payors.SelectMany(p => p.Contacts).Select(c => c.PersonId).ToList();
        var people = await persons.GetAsync(personIds.Concat(contactIds).Distinct().ToList(), ct);
        var addresses = await persons.AddressesAsync(personIds, ct);
        var points = await persons.ContactPointsAsync(contactIds.Distinct().ToList(), ct);
        var found = await matters.GetAsync(a.Coverage.Select(c => c.MatterId).Distinct().ToList(), ct);
        var missing = Missing(a, feeType, clock.Today);
        var ordered = a.PayorsInOrder();
        // The arrangement's office and its Payors' own, in one read (a Tenant has a few dozen offices).
        var offices = await referenceLists.GetAsync(ReferenceList.Office,
            [.. new[] { a.BillingOfficeId }.Concat(ordered.Select(p => p.BillingOfficeOverrideId)).OfType<Guid>().Distinct()], ct);
        return new ArrangementView(
            a.Id, a.Version, a.Code, a.Name, new ClientRef(a.ClientId, client?.Code ?? "", client?.Name ?? ""), client?.PersonId,
            feeType is null ? null : FeeTypeRef.From(feeType), a.Currency, a.InvoiceLanguage, a.CoverLetterLanguage, a.Narrative, a.Notes,
            a.Active, a.InactiveReason, StatusOf(a, missing), missing,
            ordered.Select(p => new PayorView(
                p.Id, p.PersonId, people.GetValueOrDefault(p.PersonId)?.Name, p.AddressId,
                (addresses.GetValueOrDefault(p.PersonId) ?? []).FirstOrDefault(x => x.Id == p.AddressId)?.Label, p.Share, p.PoNumber,
                addresses.GetValueOrDefault(p.PersonId) ?? [],
                new PayorOverrides(p.CurrencyOverride, p.InvoiceLanguageOverride, p.CoverLetterLanguageOverride, p.DiscountOverride, p.PaymentTermsOverride,
                    p.BillingOfficeOverrideId), PayorTerms.Resolve(a, p, clock.Today),
                p.Contacts.OrderByDescending(c => c.IsPrimary).ThenBy(c => c.SortOrder).Select(c => ContactView(c, people, points)).ToList())
            {
                BillingOffice = p.BillingOfficeOverrideId is { } ownOffice && offices.TryGetValue(ownOffice, out var payorOffice) ? OfficeRef.From(payorOffice) : null,
            }).ToList(),
            a.Coverage.OrderBy(c => found.GetValueOrDefault(c.MatterId)?.Number.PadLeft(10, '0')).ThenBy(c => c.ItemKind).ThenBy(c => c.FromMonth)
                .Select(c => new CoverageView(c.Id, c.MatterId, found.GetValueOrDefault(c.MatterId)?.Number, found.GetValueOrDefault(c.MatterId)?.Title,
                    c.ItemKind, c.FromMonth, c.ToMonth, c.Covers(clock.Today), c.MatterDiscountPercent)).ToList(),
            a.LegacyId, a.CreatedBy, a.CreatedAt, a.UpdatedBy, a.UpdatedAt, [.. warnings ?? [], .. PayorsWithoutAddress(ordered, people, addresses)], a.FixedFee, a.InstalmentsNeedApproval,
            a.Discounts.OrderBy(d => d.SortOrder).ThenBy(d => d.Id).Select(d => DiscountView.From(d, d == a.StandardDiscountIn(clock.Today))).ToList(),
            new PresentationData(a.Presentation, a.PresentedAsMatterId, a.PresentedAsTitle, a.ShowLineMatter),
            a.Excess, a.Minimum, a.Caps, CapStateView.Of(a.CapOverallAmount, a.CapOpeningConsumed, a.CapLegacyConsumed, a.CapsFromPreload, a.CapReserved, a.CarriedBalance),
            a.Stopped, a.StoppedFromPreload)
        {
            PaymentTerms = a.PaymentTerms,
            CurrencyCheck = a.CurrencyCheck,
            CapCurrencyCheck = a.CapCurrencyCheck,
            ExchangeRateDate = a.ExchangeRateDate,
            MinimumPending = await MinimumPendingAsync(a, feeType, ct),
            BillingOffice = a.BillingOfficeId is { } billingOfficeId && offices.TryGetValue(billingOfficeId, out var billingOffice) ? OfficeRef.From(billingOffice) : null,
        };
    }

    /// <summary>The ended Minimum Periods not billed yet (as of today), and the month confirmed; null for another method.</summary>
    private async Task<MinimumPendingView?> MinimumPendingAsync(BillingArrangement a, FeeType? feeType, CancellationToken ct)
    {
        var periodMonths = feeType?.Method == BillingMethod.Mixed ? a.ExcessFrequencyMonths : a.FixedPeriodicityMonths;
        var kind = feeType?.Method == BillingMethod.Mixed ? BillingPeriodKind.Excess : BillingPeriodKind.Minimum;
        if (feeType?.Method is not (BillingMethod.MinimumValue or BillingMethod.Mixed) || a.FixedReferenceStart is not { } start || periodMonths is not { } every)
        {
            return null;
        }

        var taken = (await db.BillingPeriods.AsNoTracking()
            .Where(p => p.ArrangementId == a.Id && p.Kind == kind && p.State != BillingPeriodState.Open).Select(p => p.FromMonth).ToListAsync(ct)).ToHashSet();
        var pending = MinimumFee.EndedPeriods(start, every, a.FixedReferenceEnd, clock.Today).Where(p => !taken.Contains(p.From)).ToList();
        return new MinimumPendingView(pending.Count, pending.FirstOrDefault()?.From, pending.LastOrDefault()?.From, pending.LastOrDefault()?.To, a.MinimumConfirmedThrough);
    }

    /// <summary>
    /// An Invoice Contact with its chosen contact points resolved; a blank or archived choice shows the Person's main one, and
    /// <see cref="InvoiceContactView.Fallback"/> says which choices fell back from an archived one (ADR-0035 §3).
    /// </summary>
    private static InvoiceContactView ContactView(InvoiceContact c, IReadOnlyDictionary<Guid, PersonSummary> people, IReadOnlyDictionary<Guid, PersonContactPoints> points)
    {
        var own = points.GetValueOrDefault(c.PersonId);
        var fallback = new List<string>();
        string? Resolve(string field, Guid? id, IReadOnlyList<ContactPointSummary>? list, bool mainWhenBlank)
        {
            var chosen = id is { } x ? (list ?? []).FirstOrDefault(p => p.Id == x) : null;
            if (chosen is { Archived: false })
            {
                return chosen.Label;
            }

            if (chosen is not null)
            {
                fallback.Add(field);
            }

            return mainWhenBlank || chosen is not null ? (list ?? []).FirstOrDefault(p => p is { Main: true, Archived: false })?.Label : null;
        }

        var email = Resolve("email", c.EmailId, own?.Emails, mainWhenBlank: true);
        var phone = Resolve("phone", c.PhoneId, own?.Phones, mainWhenBlank: true);
        // A blank delivery address is the Payor's billing address, not the contact's main address.
        var address = Resolve("address", c.AddressId, own?.Addresses, mainWhenBlank: false);
        return new InvoiceContactView(
            c.Id, c.PersonId, people.GetValueOrDefault(c.PersonId)?.Name, c.EmailId, email, c.AddressId, address, c.PhoneId, phone, c.IsPrimary, fallback,
            (own?.Emails ?? []).Where(p => !p.Archived).ToList(), (own?.Phones ?? []).Where(p => !p.Archived).ToList(),
            (own?.Addresses ?? []).Where(p => !p.Archived).ToList());
    }

    /// <summary>The fields history compares, keyed as the screen translates them.</summary>
    private async Task<Dictionary<string, string>> DescribeAsync(BillingArrangement a, CancellationToken ct)
    {
        var feeType = a.FeeTypeId is { } f ? await db.FeeTypes.AsNoTracking().Where(t => t.Id == f).Select(t => t.Code).FirstOrDefaultAsync(ct) : null;
        var names = await persons.GetAsync(a.Payors.Select(p => p.PersonId).Concat(a.Payors.SelectMany(p => p.Contacts).Select(c => c.PersonId)).Distinct().ToList(), ct);
        string Name(Guid id) => names.GetValueOrDefault(id)?.Name ?? id.ToString();
        var offices = await referenceLists.GetAsync(ReferenceList.Office,
            [.. new[] { a.BillingOfficeId }.Concat(a.Payors.Select(p => p.BillingOfficeOverrideId)).OfType<Guid>().Distinct()], ct);
        var office = a.BillingOfficeId is { } o ? offices.GetValueOrDefault(o) : null;
        string OfficeText(Guid id) => offices.GetValueOrDefault(id) is { } x ? (x.Code is { } c ? $"{c} {x.Name}" : x.Name) : id.ToString();
        return new()
        {
            ["name"] = a.Name,
            ["feeType"] = feeType ?? "",
            ["billingOffice"] = office is null ? "" : office.Code is { } code ? $"{code} {office.Name}" : office.Name,
            ["currency"] = a.Currency,
            ["invoiceLanguage"] = a.InvoiceLanguage,
            ["coverLetterLanguage"] = a.CoverLetterLanguage ?? "",
            ["narrative"] = a.Narrative ?? "",
            ["notes"] = a.Notes ?? "",
            ["fixedFee"] = FixedFeeText(a.FixedFee),
            ["instalmentsNeedApproval"] = a.InstalmentsNeedApproval ? "yes" : "no",
            ["exchangeRateDate"] = a.ExchangeRateDate.ToString(),
            ["paymentTerms"] = PaymentTermsCodec.Summary(a.PaymentTerms) ?? "",
            ["excess"] = a.Excess.IsEmpty ? "" : $"every {a.ExcessFrequencyMonths} months, allowance {a.ExcessAllowanceKind} {(a.ExcessAllowanceKind == AllowanceKind.Hours ? a.ExcessAllowanceHours : a.ExcessAllowanceValue)}",
            ["minimum"] = a.MinimumVariant is null ? "" : $"{a.MinimumVariant} {a.MinimumDiscountPercent?.ToString("0.00", CultureInfo.InvariantCulture)}{a.MinimumAllowanceHours?.ToString("0.##", CultureInfo.InvariantCulture)}".Trim(),
            ["caps"] = a.CapOverallAmount is null && a.CapInvoiceAmount is null ? ""
                : $"{a.CapCurrency} overall {a.CapOverallAmount?.ToString("0.00", CultureInfo.InvariantCulture)} consumed before {a.CapOpeningConsumed?.ToString("0.00", CultureInfo.InvariantCulture)} per invoice {a.CapInvoiceAmount?.ToString("0.00", CultureInfo.InvariantCulture)}",
            ["discounts"] = string.Join("; ", a.Discounts.OrderBy(d => d.SortOrder).Select(d => d.Describe())),
            ["billingStopped"] = string.Join("; ", Enum.GetValues<ItemKind>().Where(k => a.Stopped.For(k) is not null).Select(k => $"{k}: {a.Stopped.For(k)}")),
            ["presentation"] = a.Presentation == InvoicePresentation.EachMatter ? "EachMatter"
                : $"AsOneMatter {a.PresentedAsTitle ?? a.PresentedAsMatterId?.ToString()}{(a.ShowLineMatter ? " showLineMatter" : "")}",
            ["payors"] = string.Join("; ", a.PayorsInOrder().Select(p =>
                $"{Name(p.PersonId)} {p.Share.ToString("0.00", CultureInfo.InvariantCulture)}%"
                + (p.PoNumber is null ? "" : $" PO {p.PoNumber}")
                + (p.CurrencyOverride is null ? "" : $" currency {p.CurrencyOverride}")
                + (p.InvoiceLanguageOverride is null ? "" : $" invoiceLanguage {p.InvoiceLanguageOverride}")
                + (p.CoverLetterLanguageOverride is null ? "" : $" coverLetterLanguage {p.CoverLetterLanguageOverride}")
                + (p.DiscountOverride is { } d ? $" discount {d.ToString("0.00", CultureInfo.InvariantCulture)}%" : "")
                + (p.BillingOfficeOverrideId is { } o ? $" billingOffice {OfficeText(o)}" : ""))),
            ["invoiceContacts"] = string.Join("; ", a.PayorsInOrder().Select(p =>
                $"{Name(p.PersonId)}: " + string.Join(", ", p.Contacts.OrderByDescending(c => c.IsPrimary).ThenBy(c => c.SortOrder)
                    .Select(c => Name(c.PersonId) + (c.IsPrimary ? " (A/C)" : ""))))),
        };
    }

    private static string FixedFeeText(FixedFeeTerms t) => t.MissingForInstalments().Count == 6 && t.BaseDate is null
        ? ""
        : string.Create(CultureInfo.InvariantCulture,
            $"{t.Currency} {t.BaseValue:0.00} every {t.PeriodicityMonths} months, reference {t.ReferenceStart:yyyy-MM-dd}..{t.ReferenceEnd:yyyy-MM-dd}, first due {t.FirstDueDate:yyyy-MM-dd}{(t.Correction == FixedFeeCorrection.None ? "" : $", correction {t.Correction} {t.CorrectionIndex}")}{(t.OpenEnded ? ", open-ended" : "")}{(t.BillAtMatterEnd ? ", at the end of the Matter" : "")}");

    private static List<JsonObject> Diff(Dictionary<string, string> before, Dictionary<string, string> after) =>
        [.. before.Where(b => after[b.Key] != b.Value).Select(b => HistoryDetail.Field(b.Key, b.Value, after[b.Key]))];
}

/// <param name="Ids">Only these arrangements (a filter's chips, resolved by id; at most 100).</param>
public sealed record ArrangementQuery(
    Guid? ClientId, Guid? FeeTypeId, Guid? MatterId, string? Search, ArrangementStatus? Status, string? After, int PageSize, IReadOnlyList<Guid>? Ids = null, bool Count = true);

public sealed record ArrangementCounts(int Ready, int Incomplete, int Inactive, int All);

/// <summary>
/// A page of the arrangements list: <paramref name="Next"/> is the cursor of the next page (<c>after=</c>), null on the last one.
/// The total and counts come with the first page only (null on later ones: the client keeps the first page's).
/// </summary>
public sealed record ArrangementPage(IReadOnlyList<ArrangementSummary> Items, int? Total, string? Next, int PageSize, ArrangementCounts? Counts);

public sealed record ClientRef(Guid Id, string Code, string Name);

public sealed record FeeTypeRef(Guid Id, string Code, string Name, string? NameEn, string? NameEs, BillingMethod Method, bool Active)
{
    public static FeeTypeRef From(FeeType t) => new(t.Id, t.Code, t.Name, t.NameEn, t.NameEs, t.Method, t.Active);
}

public sealed record ArrangementSummary(
    Guid Id, string Code, string Name, ClientRef Client, FeeTypeRef? FeeType, string Currency, bool Active, ArrangementStatus Status,
    IReadOnlyList<string> Missing, int Matters, int Version, DateTimeOffset UpdatedAt)
{
    /// <summary>The billing office (spec §1); null while the arrangement has none.</summary>
    public OfficeRef? BillingOffice { get; init; }
}

/// <summary>An Office of Legal's reference list, as an arrangement names it.</summary>
public sealed record OfficeRef(Guid Id, string? Code, string Name, string? NameEn, string? NameEs, bool Active)
{
    public static OfficeRef From(ReferenceEntrySummary o) => new(o.Id, o.Code, o.Name, o.NameEn, o.NameEs, o.Active);
}

public sealed record PayorView(
    Guid Id, Guid PersonId, string? PersonName, Guid? AddressId, string? AddressLabel, decimal Share, string? PoNumber, IReadOnlyList<PersonAddressSummary> Addresses,
    PayorOverrides Overrides, EffectivePayorTerms Effective, IReadOnlyList<InvoiceContactView> Contacts)
{
    /// <summary>The Payor's own billing office (<see cref="PayorOverrides.BillingOfficeId"/>), named; null: the arrangement's.</summary>
    public OfficeRef? BillingOffice { get; init; }
}

/// <param name="Fallback">The choices (email, phone, address) that pointed at an archived contact point and now show the main one.</param>
/// <param name="Emails">The contact's e-mails to choose from (not archived); <paramref name="Phones"/> and <paramref name="Addresses"/> likewise.</param>
public sealed record InvoiceContactView(
    Guid Id, Guid PersonId, string? PersonName, Guid? EmailId, string? Email, Guid? AddressId, string? AddressLabel, Guid? PhoneId, string? Phone,
    bool Primary, IReadOnlyList<string> Fallback, IReadOnlyList<ContactPointSummary> Emails, IReadOnlyList<ContactPointSummary> Phones,
    IReadOnlyList<ContactPointSummary> Addresses);

public sealed record CoverageView(
    Guid Id, Guid MatterId, string? MatterNumber, string? MatterTitle, ItemKind ItemKind, DateOnly FromMonth, DateOnly? ToMonth, bool InForce, decimal? MatterDiscountPercent);

/// <param name="Standard">The standard discount (spec §3): replaced per Matter by a Matter discount.</param>
public sealed record DiscountView(
    Guid Id, string Label, string? LabelEn, string? LabelEs, DiscountKind Kind, decimal Value, IReadOnlyList<ItemKind> AppliesTo, IReadOnlyList<Guid>? MatterIds,
    DiscountBase Base, DateOnly? FromMonth, DateOnly? ToMonth, bool Itemise, bool Standard)
{
    public static DiscountView From(ArrangementDiscount d, bool standard) =>
        new(d.Id, d.Label, d.LabelEn, d.LabelEs, d.Kind, d.Value, d.AppliesTo, d.MatterIds, d.Base, d.FromMonth, d.ToMonth, d.Itemise, standard);
}

public sealed record ArrangementView(
    Guid Id, int Version, string Code, string Name, ClientRef Client, Guid? ClientPersonId, FeeTypeRef? FeeType, string Currency, string InvoiceLanguage,
    string? CoverLetterLanguage, string? Narrative, string? Notes, bool Active, string? InactiveReason, ArrangementStatus Status, IReadOnlyList<string> Missing,
    IReadOnlyList<PayorView> Payors, IReadOnlyList<CoverageView> Coverage, string? LegacyId, string CreatedBy, DateTimeOffset CreatedAt, string UpdatedBy,
    DateTimeOffset UpdatedAt, IReadOnlyList<FieldProblem> Warnings, FixedFeeTerms FixedFee, bool InstalmentsNeedApproval,
    IReadOnlyList<DiscountView> Discounts, PresentationData Presentation, ExcessTerms Excess, MinimumTerms Minimum, CapTerms Caps, CapStateView? CapState,
    BillingStop? BillingStopped = null, bool BillingStoppedFromPreload = false)
{
    /// <summary>
    /// The arrangement for one without <c>billing.view-amounts</c> (billing-methods-m3.md §3.8): every amount left out, the terms' other
    /// values kept. Saving it back keeps the amounts (<see cref="BillingArrangementService.KeepAmounts"/>).
    /// </summary>
    public ArrangementView WithoutAmounts() => this with
    {
        FixedFee = FixedFee with { BaseValue = null },
        Excess = Excess with { AllowanceValue = null },
        Caps = Caps with { OverallAmount = null, OpeningConsumed = null, InvoiceAmount = null },
        CapState = null,
        AmountsHidden = true,
    };

    /// <summary>True when the amounts were left out for the reader.</summary>
    public bool AmountsHidden { get; init; }

    /// <summary>A minimum-value arrangement's ended periods not billed yet; null for another method.</summary>
    /// <summary>Unconfirmed: the Pre-load kept a placeholder currency; emission refuses the arrangement until a User confirms it.</summary>
    public CurrencyCheck CurrencyCheck { get; init; }

    /// <summary>The same for the caps' currency.</summary>
    public CurrencyCheck CapCurrencyCheck { get; init; }

    /// <summary>"Data do câmbio" (prebill-review §3.10).</summary>
    public ExchangeRateDate ExchangeRateDate { get; init; }

    public MinimumPendingView? MinimumPending { get; init; }

    /// <summary>The arrangement's Payment Terms (invoices.md §3.5); null: the Tenant's default days.</summary>
    public PaymentTerms? PaymentTerms { get; init; }

    /// <summary>The billing office (spec §1); null while the arrangement has none (it can't bill: <c>billing-office</c> is missing).</summary>
    public OfficeRef? BillingOffice { get; init; }
}

/// <summary>
/// A minimum-value arrangement's ended periods not billed yet (billing-methods-m3.md §3.3): more than three bill only once a User confirms
/// through <paramref name="LastFrom"/>.
/// </summary>
public sealed record MinimumPendingView(int Count, DateOnly? FirstFrom, DateOnly? LastFrom, DateOnly? LastTo, DateOnly? ConfirmedThrough);

/// <summary>
/// The running cap amounts (billing-methods-m3.md §3.4-3.5): read-only, written by emission. <see cref="RemainingUnknown"/>: a migrated
/// overall cap whose SISJURI consumption hasn't been brought over yet.
/// </summary>
public sealed record CapStateView(decimal Reserved, decimal? Remaining, bool RemainingUnknown, decimal CarriedBalance)
{
    public static CapStateView Of(decimal? cap, decimal? opening, decimal? legacyConsumed, bool fromPreload, decimal reserved, decimal carried) =>
        new(reserved, CapMath.Remaining(cap, opening, legacyConsumed, fromPreload, reserved), cap is not null && fromPreload && legacyConsumed is null, carried);
}

/// <param name="MatterDiscountPercent">Fees rows only: replaces the standard discount for this Matter (spec §1.1, §3).</param>
public sealed record CoverageInput(Guid MatterId, ItemKind ItemKind, DateOnly FromMonth, DateOnly? ToMonth, decimal? MatterDiscountPercent = null);

public sealed record MoveCoverage(ItemKind ItemKind, Guid ArrangementId, DateOnly FromMonth, string? Reason);

public sealed record ArrangementRef(Guid Id, string Code, string Name, bool Active);

public sealed record KindCoverage(ItemKind ItemKind, ArrangementRef? Arrangement);

public sealed record MatterCoverageRow(Guid Id, ItemKind ItemKind, ArrangementRef Arrangement, DateOnly FromMonth, DateOnly? ToMonth);

public sealed record MatterCoverageView(
    Guid MatterId, DateOnly Month, IReadOnlyList<KindCoverage> Kinds, IReadOnlyList<MatterCoverageRow> Rows, IReadOnlyList<UncoveredMonth> Uncovered);

/// <summary>An open "not covered" Billing Issue of the Matter: unbilled items of a kind in a month that no arrangement bills.</summary>
public sealed record UncoveredMonth(ItemKind ItemKind, DateOnly Month, int Items);

public sealed record PayorCandidate(
    Guid Id, string Name, string Kind, string? TaxId, IReadOnlyList<PersonAddressSummary> Addresses, IReadOnlyList<ContactPointSummary> Emails,
    IReadOnlyList<ContactPointSummary> Phones);
