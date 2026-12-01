using System.Globalization;
using System.Text.Json;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Pre-bill emission for the hourly and the fixed-by-instalments methods (docs/specs/prebill-emission.md §3.4, plan step 7; ADR-0055).
/// Before the unit's transaction it drains the valuations of the arrangement's Matters (<see cref="IValuationReadiness"/>, ADR-0041 §6);
/// inside it, it collects every cause it can see (gates, the hold setting, valuations, instalments, discounts) before deciding, so the
/// operator fixes them in one pass; then it values the lines with the stored valuations and runs the one money function
/// (<see cref="PrebillMath"/>). It never writes: <see cref="PrebillUnitRunner"/> does, after reconciling the draft.
/// <para>
/// Memory: one page of 2,000 items read at a time; per item a small line record kept until the draft (the money function needs
/// them all); valuations read by id in IN lists of 500 and kept as value records only. Statements: pages of 2,000, valuations per 500,
/// instalments and Matters once.
/// </para>
/// </summary>
internal sealed class EmissionGenerator(
    BillingDbContext db, IPrebillItems items, IValuationReadiness readiness, PrebillHold hold, ITenantSettings settings, IMatterDirectory matters)
    : IPrebillGenerator
{
    public const int PageSize = 2000;
    public const int ValuationChunk = 500;

    /// <summary>How long the drain waits for valuation changes another worker holds before the unit gives up (<c>valuation-pending</c>).</summary>
    public static readonly TimeSpan ReadinessTimeout = TimeSpan.FromSeconds(30);

    public const string BillingMethodNotAvailable = "billing-method-not-available";
    public const string ArrangementNotReady = "arrangement-not-ready";
    public const string FixedFeeIncomplete = "fixed-fee-incomplete";
    public const string InstalmentNotApproved = "instalment-not-approved";
    public const string MissingExchangeRate = "missing-exchange-rate";
    public const string RateTableCurrency = "rate-table-currency";
    public const string ValuationPending = "valuation-pending";

    public async Task<PrebillUnitResult?> PrepareAsync(PrebillBatch batch, BillingArrangement arrangement, IReadOnlyList<MatterDays> feesRanges, CancellationToken ct)
    {
        var matterIds = feesRanges.Select(r => r.MatterId).Distinct().ToList();
        if (matterIds.Count == 0)
        {
            return null;
        }

        // The drain raises valuation-pending on each Matter itself (and resolves it when ready): the unit only ends with it.
        var ready = await readiness.EnsureCurrentAsync(matterIds, ReadinessTimeout, batch.RequestedBy, ct);
        return ready.Ready ? null : new PrebillIssuesRaisedElsewhere(ValuationPending, matterIds.Count);
    }

    public async Task<PrebillUnitResult> GenerateAsync(PrebillUnitInput input, CancellationToken ct)
    {
        var (batch, arrangement, ranges) = (input.Batch, input.Arrangement, input.FeesRanges);
        var issues = new List<EmissionIssue>();
        var month = Months.Start(batch.FeesTo);
        var firstMatter = ranges.Select(r => r.MatterId).FirstOrDefault(arrangement.Coverage.Select(c => c.MatterId).FirstOrDefault());

        // 1. Gates (spec §3.4 step 1).
        var method = input.FeeType?.Method;
        if (method is not (BillingMethod.Hourly or BillingMethod.FixedInstalments or BillingMethod.NoCharge)
            || (method == BillingMethod.FixedInstalments && arrangement.FixedCorrection != FixedFeeCorrection.None))
        {
            issues.Add(new(BillingMethodNotAvailable, firstMatter, month, 0, Json(new { method = method?.ToString() })));
        }
        else if (arrangement.Status != ArrangementStatus.Ready)
        {
            issues.Add(new(ArrangementNotReady, firstMatter, month, 0, Json(new { status = arrangement.Status.ToString() })));
        }

        if (method == BillingMethod.NoCharge)
        {
            return issues.Count > 0 ? new PrebillIssuesFound(issues) : new PrebillNothingToBill("no-charge");
        }

        if (issues.Count > 0)
        {
            return new PrebillIssuesFound(issues);
        }

        var matterIds = ranges.Select(r => r.MatterId).Distinct().ToList();
        var values = await settings.GetAsync(ct);
        var fixedFee = method == BillingMethod.FixedInstalments;

        // 2. The hold setting (spec §3.4 step 6, ADR-0053 §8): the whole arrangement waits for its time's Billing Review.
        var from = batch.FeesFrom ?? ranges.Select(r => r.From ?? DateOnly.MinValue).DefaultIfEmpty(DateOnly.MinValue).Min();
        if (matterIds.Count > 0 && await hold.CheckAsync(matterIds, from, batch.FeesTo, ct) is { } held)
        {
            issues.AddRange(held.Matters.Select(m => new EmissionIssue(held.Code, m.MatterId, month, m.Entries, Json(new { entries = m.Entries }))));
        }

        // 3. Fixed-fee instalments due by the batch date plus the lead days (spec §3.4 step 5).
        var instalments = new List<FixedFeeInstalment>();
        if (fixedFee)
        {
            if (arrangement.FixedFee.MissingForInstalments() is { Count: > 0 } missing)
            {
                issues.Add(new(FixedFeeIncomplete, firstMatter, month, 0, Json(new { missing })));
            }

            var foreign = !string.Equals(arrangement.Currency, BillingArrangement.DefaultCurrency, StringComparison.Ordinal);
            var lead = (int)values.Integer(foreign ? FixedFeeSettings.InstalmentLeadDaysForeign : FixedFeeSettings.InstalmentLeadDays);
            var dueBy = batch.FeesTo.AddDays(lead);
            instalments = await db.Instalments.AsNoTracking()
                .Where(i => i.ArrangementId == arrangement.Id && i.Status == InstalmentStatus.Pending && i.DueDate <= dueBy)
                .OrderBy(i => i.Number).ToListAsync(ct);
            var unapproved = arrangement.InstalmentsNeedApproval ? instalments.Where(i => !i.Approved).ToList() : [];
            foreach (var group in unapproved.GroupBy(i => i.MatterId))
            {
                issues.Add(new(InstalmentNotApproved, group.Key, month, group.Count(), Json(new { instalments = group.Select(i => i.Number) })));
            }

            if (instalments.Any(i => !string.Equals(i.Currency, arrangement.Currency, StringComparison.Ordinal)))
            {
                issues.Add(new(MissingExchangeRate, firstMatter, month, 0, Json(new { from = instalments.First(i => i.Currency != arrangement.Currency).Currency, to = arrangement.Currency })));
            }
        }

        // 4. Time: every selectable entry of the ranges, page by page (keyset), with its stored valuation (read by id, 500 at a time).
        var consumes = fixedFee && values.Boolean(FixedFeeSettings.FixedFeeConsumesTime);
        var periods = instalments.Select(i => (i.MatterId, i.ReferenceStart, i.ReferenceEnd)).ToList();
        var timeLines = new List<(PrebillTimeItem Item, TimeEntryValuation? Valuation, bool InFixedFee)>();
        PrebillTimeCursor? after = null;
        while (true)
        {
            var page = await items.PageTimeAsync(ranges, after, PageSize, input.Transaction, ct);
            if (page.Count == 0)
            {
                break;
            }

            var billed = fixedFee
                ? page.Where(i => consumes && periods.Any(p => p.MatterId == i.MatterId && i.WorkedOn >= p.ReferenceStart && i.WorkedOn <= p.ReferenceEnd)).ToList()
                : page.ToList();
            var valuations = new Dictionary<Guid, TimeEntryValuation>();
            foreach (var chunk in billed.Where(_ => !fixedFee).Select(i => i.Id).Chunk(ValuationChunk))
            {
                var ids = chunk.ToList();
                foreach (var v in await db.Valuations.AsNoTracking().Where(v => ids.Contains(v.TimeEntryId)).ToListAsync(ct))
                {
                    valuations[v.TimeEntryId] = v;
                }
            }

            timeLines.AddRange(billed.Select(i => (i, valuations.GetValueOrDefault(i.Id), fixedFee)));
            if (page.Count < PageSize)
            {
                break;
            }

            after = page[^1].Cursor;
        }

        // 5. Valuation causes (spec §3.4 step 4): one Billing Issue per cause and Matter, listing what is missing.
        foreach (var group in timeLines.Where(t => !t.InFixedFee).GroupBy(t => (t.Item.MatterId, Code: Cause(t.Valuation))).Where(g => g.Key.Code is not null))
        {
            var problems = group.Select(t => t.Valuation?.Problem ?? "no-valuation").Distinct().Order(StringComparer.Ordinal).ToList();
            issues.Add(new(group.Key.Code!, group.Key.MatterId, month, group.Count(),
                Json(new { problems, entries = group.Count(), professionals = group.Select(t => t.Item.BilledAsProfessionalId).Distinct().Count() })));
        }

        foreach (var matter in timeLines.Where(t => !t.InFixedFee && t.Valuation?.Currency is not null).GroupBy(t => t.Item.MatterId))
        {
            var currencies = matter.Select(t => t.Valuation!.Currency!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            if (currencies.Count > 1)
            {
                issues.Add(new(RateTableCurrency, matter.Key, month, matter.Count(), Json(new { currencies })));
            }
            else if (!string.Equals(currencies[0], arrangement.Currency, StringComparison.Ordinal))
            {
                issues.Add(new(MissingExchangeRate, matter.Key, month, matter.Count(), Json(new { from = currencies[0], to = arrangement.Currency })));
            }
        }

        var payorCurrencies = arrangement.Payors.Select(p => p.CurrencyOverride).OfType<string>().Where(c => c != arrangement.Currency).Distinct().ToList();
        if (payorCurrencies.Count > 0)
        {
            issues.Add(new(MissingExchangeRate, firstMatter, month, 0, Json(new { from = arrangement.Currency, to = payorCurrencies })));
        }

        if (issues.Count > 0)
        {
            return new PrebillIssuesFound(issues);
        }

        if (timeLines.Count == 0 && instalments.Count == 0)
        {
            return new PrebillNothingToBill();
        }

        // 6. The money function (spec §3.6), Matters in Matter code order.
        var lineMatters = timeLines.Select(t => t.Item.MatterId).Concat(instalments.Select(i => i.MatterId)).Distinct().ToList();
        var codes = await matters.GetAsync(lineMatters, ct);
        var ordered = lineMatters.OrderBy(m => codes.GetValueOrDefault(m)?.Code ?? "", StringComparer.Ordinal).ThenBy(m => m).ToList();
        var feeRows = arrangement.Coverage.Where(c => c.ItemKind == ItemKind.Fees).ToList();
        var mathMatters = ordered.Select(m => new MathMatter(
            m, codes.GetValueOrDefault(m)?.Code ?? "",
            timeLines.Where(t => t.Item.MatterId == m && !t.InFixedFee)
                .Select(t => new MathTimeLine(t.Item.BilledAsProfessionalId, t.Valuation!.Rate, t.Valuation.InvoiceCategoryId?.ToString(), t.Valuation.Currency ?? arrangement.Currency, 1m, t.Valuation.Value))
                .ToList(),
            instalments.Where(i => i.MatterId == m).Select(Amount).ToList(),
            feeRows.Where(c => c.MatterId == m && c.Covers(batch.FeesTo)).Select(c => c.MatterDiscountPercent).FirstOrDefault())).ToList();
        var discounts = arrangement.Discounts
            .Where(d => d.AppliesToFees && (d.FromMonth is not { } f || f <= month) && (d.ToMonth is not { } t || t >= Months.Start(from == DateOnly.MinValue ? month : from)))
            .OrderBy(d => d.SortOrder).ToList();
        var standard = discounts.FirstOrDefault() is { Kind: DiscountKind.Percentage, MatterIds: null } first && first == arrangement.Discounts.OrderBy(d => d.SortOrder).FirstOrDefault() ? first.Id : (Guid?)null;
        var payors = arrangement.Payors.ToList();
        var result = PrebillMath.Compute(new PrebillMathInput(
            mathMatters,
            discounts.Select(d => new MathDiscount(d.Id.ToString(), d.Kind, d.Value, d.Base, d.MatterIds, d.Id == standard)).ToList(),
            payors.Select(p => new MathPayor(p.Id, p.Share)).ToList()));
        if (result.Issues.Count > 0)
        {
            return new PrebillIssuesFound(result.Issues.Select(i => new EmissionIssue(i.Code, i.MatterId ?? firstMatter, month, 0,
                Json(new { discounts = i.Discounts, amount = i.Amount, excess = i.Discounts - i.Amount, payorId = i.PayorId }))).ToList());
        }

        // 7. The draft: sections, lines, discount lines and Payor amounts as computed; the snapshot of the terms used.
        var position = ordered.Select((m, n) => (m, n + 1)).ToDictionary(x => x.m, x => x.Item2);
        var sections = result.Matters.Select(m => new PrebillDraftSection(m.MatterId, position[m.MatterId], m.Gross, m.Discounts)).ToList();
        var lines = timeLines.Select(t => t.InFixedFee
                ? new PrebillDraftLine(PrebillLineKind.TimeInFixedFee, t.Item.Id, t.Item.MatterId, t.Item.WorkedOn, 0m, Minutes: t.Item.BillableMinutes,
                    BilledAsId: t.Item.BilledAsProfessionalId, ReviewState: ReviewState(t.Item))
                : new PrebillDraftLine(PrebillLineKind.Time, t.Item.Id, t.Item.MatterId, t.Item.WorkedOn, t.Valuation!.Value, 1m, t.Item.BillableMinutes,
                    t.Valuation.Rate, t.Valuation.Currency, t.Item.BilledAsProfessionalId, t.Valuation.CategoryId, t.Valuation.InvoiceCategoryId, null,
                    t.Valuation.Fingerprint, ReviewState(t.Item)))
            .Concat(instalments.Select(i => new PrebillDraftLine(PrebillLineKind.Instalment, i.Id, i.MatterId, i.DueDate, Amount(i),
                Instalment: Json(new { number = i.Number, reference = $"{i.ReferenceStart:yyyy-MM-dd}/{i.ReferenceEnd:yyyy-MM-dd}", baseValue = i.BaseValue, i.CorrectedValue, i.Description }))))
            .ToList();
        var labels = discounts.ToDictionary(d => d.Id.ToString(), d => Label(d, arrangement.InvoiceLanguage));
        var draftDiscounts = result.Discounts.Select(d => new PrebillDraftDiscount(
            d.MatterId, d.PayorId, d.Source.ToString().ToLowerInvariant(), d.DiscountId is { } id && Guid.TryParse(id, out var g) ? g : null,
            d.DiscountId is { } key && labels.TryGetValue(key, out var label) ? label : d.Source.ToString(), d.Percent, d.Base, d.Amount,
            d.DiscountId is { } k2 && discounts.FirstOrDefault(x => x.Id.ToString() == k2) is { } source ? source.Itemise : true, d.Order)).ToList();
        var payorPosition = payors.Select((p, n) => (p.Id, n + 1)).ToDictionary(x => x.Id, x => x.Item2);
        var payorAmounts = result.Payors.Select(p => new PrebillDraftPayorAmount(p.PayorId, payorPosition[p.PayorId], p.MatterId, nameof(ItemKind.Fees), p.Gross, p.Discounts)).ToList();
        return new PrebillGenerated(new PrebillDraft(
            arrangement.Currency, Snapshot(arrangement, input.FeeType, discounts, feeRows, batch), PrebillMath.Version, sections, lines, draftDiscounts, payorAmounts,
            timeLines.Select(t => new PrebillItemVersion(t.Item.Id, t.Item.Version)).ToList()));
    }

    /// <summary>The valuation's problem as a Billing Issue code (billing-arrangements §13); null when it is valued.</summary>
    private static string? Cause(TimeEntryValuation? valuation) => valuation switch
    {
        null => ValuationPending,
        { Problem: null } => null,
        { Problem: "no-rate-terms" } => "missing-rate-table",
        { Problem: "no-category" } => "missing-professional-period",
        _ => "missing-rate",
    };

    private static decimal Amount(FixedFeeInstalment instalment) => Money.Round(instalment.CorrectedValue is > 0m ? instalment.CorrectedValue.Value : instalment.BaseValue);

    private static string ReviewState(PrebillTimeItem item) => $"{item.ApprovalStatus}/{item.BillingReviewStatus}";

    private static string Label(ArrangementDiscount discount, string language) => language switch
    {
        "en" when !string.IsNullOrWhiteSpace(discount.LabelEn) => discount.LabelEn!,
        "es" when !string.IsNullOrWhiteSpace(discount.LabelEs) => discount.LabelEs!,
        _ => discount.Label,
    };

    /// <summary>
    /// The arrangement's terms as this unit read them (spec §3.3, ADR-0055 §1): never changed after generation. Field names follow
    /// <see cref="PrebillService.ShownWithoutAmounts"/>: money sits under <c>amount</c>/<c>baseValue</c> only, hidden without amounts.
    /// </summary>
    private static string Snapshot(BillingArrangement a, FeeType? feeType, IReadOnlyList<ArrangementDiscount> discounts, IReadOnlyList<BillingCoverage> coverage, PrebillBatch batch) =>
        JsonSerializer.Serialize(new
        {
            arrangementId = a.Id,
            arrangementVersion = a.Version,
            code = a.Code,
            name = a.Name,
            feeTypeId = a.FeeTypeId,
            method = feeType?.Method.ToString(),
            currency = a.Currency,
            invoiceLanguage = a.InvoiceLanguage,
            coverLetterLanguage = a.CoverLetterLanguage,
            payors = a.Payors.Select((p, n) =>
            {
                var terms = PayorTerms.Resolve(a, p);
                return new
                {
                    payorId = p.Id,
                    personId = p.PersonId,
                    position = n + 1,
                    share = p.Share,
                    addressId = p.AddressId,
                    poNumber = p.PoNumber,
                    overrides = new
                    {
                        currency = new { origin = terms.Currency.Origin.ToString(), currencyCode = terms.Currency.Value },
                        invoiceLanguage = new { origin = terms.InvoiceLanguage.Origin.ToString(), language = terms.InvoiceLanguage.Value },
                        coverLetterLanguage = new { origin = terms.CoverLetterLanguage.Origin.ToString(), language = terms.CoverLetterLanguage.Value },
                    },
                    invoiceContacts = p.Contacts.OrderBy(c => c.SortOrder).Select(c => new { contactId = c.Id, primary = c.IsPrimary, personId = c.PersonId }),
                };
            }),
            discounts = discounts.Select(d => new
            {
                discountId = d.Id,
                label = d.Label,
                kind = d.Kind.ToString(),
                percent = d.Kind == DiscountKind.Percentage ? d.Value : (decimal?)null,
                amount = d.Kind == DiscountKind.Percentage ? (decimal?)null : d.Value,
                @base = d.Base.ToString(),
                order = d.SortOrder,
                itemised = d.Itemise,
                matterIds = d.MatterIds,
            }),
            coverage = coverage.Where(c => c.Covers(batch.FeesTo) || (batch.FeesFrom is { } f && c.Covers(f))).Select(c => new
            {
                matterId = c.MatterId,
                itemKind = c.ItemKind.ToString(),
                fromMonth = c.FromMonth,
                toMonth = c.ToMonth,
                percent = c.MatterDiscountPercent,
            }),
            fixedFee = feeType?.Method == BillingMethod.FixedInstalments
                ? new { a.FixedCurrency, baseValue = a.FixedBaseValue, a.FixedPeriodicityMonths, a.FixedFirstDueDate, a.InstalmentsNeedApproval }
                : null,
        });

    private static string Json(object value) => JsonSerializer.Serialize(value);
}
