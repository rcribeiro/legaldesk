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
    BillingDbContext db, IPrebillItems items, IValuationReader valuationReader, IValuationReadiness readiness, PrebillHold hold, ITenantSettings settings, IMatterDirectory matters)
    : IPrebillGenerator
{
    public const int PageSize = 2000;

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

        // The unit records valuation-pending itself, linked to its batch, arrangement and period (the drain neither raises nor resolves it).
        var ready = await readiness.EnsureCurrentAsync(matterIds, ReadinessTimeout, batch.RequestedBy, ct, raiseIssues: false);
        if (ready.Ready)
        {
            return null;
        }

        var month = Months.Start(batch.FeesTo);
        return new PrebillIssuesFound([.. matterIds.Order().Select(m => new EmissionIssue(ValuationPending, m, month, 0, Json(new { heldChanges = ready.StillHeld })))]);
    }

    public async Task<PrebillUnitResult> GenerateAsync(PrebillUnitInput input, CancellationToken ct)
    {
        var (batch, arrangement, ranges) = (input.Batch, input.Arrangement, input.FeesRanges);
        var issues = new List<EmissionIssue>();
        var month = Months.Start(batch.FeesTo);
        var firstMatter = ranges.Select(r => r.MatterId).FirstOrDefault(arrangement.Coverage.Select(c => c.MatterId).FirstOrDefault());

        // 0. Billing Stopped for fees (billing-arrangements.md §4.4; SISJURI ENC_HONOR, billing-methods-m3.md §3.2-3.3): nothing is
        //    billed, not the time, an instalment, a minimum or an excess; the entries stay Unbilled and the arrangement shows why.
        if (arrangement.StoppedFeesReason is not null)
        {
            return new PrebillNothingToBill("billing-stopped");
        }

        // 1. Gates (spec §3.4 step 1).
        var method = input.FeeType?.Method;
        if (method is not (BillingMethod.Hourly or BillingMethod.FixedInstalments or BillingMethod.NoCharge)
            || (method == BillingMethod.FixedInstalments && arrangement.FixedCorrection != FixedFeeCorrection.None))
        {
            issues.Add(new(BillingMethodNotAvailable, firstMatter, month, 0, Json(new { method = method?.ToString() })));
        }

        if (arrangement.Status != ArrangementStatus.Ready)
        {
            issues.Add(new(ArrangementNotReady, firstMatter, month, 0, Json(new { status = arrangement.Status.ToString() })));
        }

        if (method == BillingMethod.NoCharge)
        {
            return issues.Count > 0 ? new PrebillIssuesFound(issues) : new PrebillNothingToBill("no-charge");
        }

        var matterIds = ranges.Select(r => r.MatterId).Distinct().ToList();
        var values = await settings.GetAsync(ct);
        var fixedFee = method == BillingMethod.FixedInstalments && arrangement.FixedCorrection == FixedFeeCorrection.None;
        var blocked = issues.Count > 0; // a gate failed: the causes below are still collected, nothing is built

        // 2. The hold setting (spec §3.4 step 6, ADR-0053 §8): the whole arrangement waits for its time's Billing Review.
        //    Each coverage range on its own: a Matter's time before this arrangement covered it is another arrangement's.
        var waiting = new Dictionary<Guid, int>();
        string? holdCode = null;
        foreach (var group in ranges.GroupBy(r => (r.From, r.To)))
        {
            if (await hold.CheckAsync([.. group.Select(r => r.MatterId).Distinct()], group.Key.From ?? DateOnly.MinValue, group.Key.To, ct) is { } held)
            {
                holdCode = held.Code;
                foreach (var m in held.Matters)
                {
                    waiting[m.MatterId] = waiting.GetValueOrDefault(m.MatterId) + m.Entries;
                }
            }
        }

        issues.AddRange(waiting.OrderBy(w => w.Key).Select(w => new EmissionIssue(holdCode!, w.Key, month, w.Value, Json(new { entries = w.Value }))));

        // 3. Fixed-fee instalments due by the batch date plus the lead days (spec §3.4 step 5).
        var instalments = new List<FixedFeeInstalment>();
        if (fixedFee)
        {
            if (arrangement.FixedFee.MissingForInstalments() is { Count: > 0 } missing)
            {
                issues.Add(new(FixedFeeIncomplete, firstMatter, month, 0, Json(new { missing })));
            }

            var foreign = !string.Equals(arrangement.Currency, BillingArrangement.DefaultCurrency, StringComparison.Ordinal);
            // The Client's own lead days when it has them (SISJURI's per-Client SUGVENC*), else the Tenant's: one read by key.
            var clientDays = await db.ClientLeadDays.AsNoTracking().FirstOrDefaultAsync(d => d.ClientId == arrangement.ClientId, ct);
            var lead = ClientInstalmentLeadDays.Resolve(clientDays, foreign,
                (int)values.Integer(foreign ? FixedFeeSettings.InstalmentLeadDaysForeign : FixedFeeSettings.InstalmentLeadDays));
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
        var periods = instalments.Select(i => (i.ReferenceStart, i.ReferenceEnd)).Distinct().ToList(); // the fee covers every Matter of the arrangement
        // Each page is turned at once into what the Pre-bill keeps (its draft line, the money function's line, the item's version)
        // and per-Matter counters for the Billing Issues; the page, its items and valuations are dropped before the next one, so
        // memory grows only by the lines themselves (spec §4: 50,000 lines under the 64 MB cap).
        var draftLines = new List<PrebillDraftLine>();
        var mathLines = new Dictionary<Guid, List<MathTimeLine>>();
        var versions = new List<PrebillItemVersion>();
        var causes = new Dictionary<(Guid MatterId, string Code), (int Entries, SortedSet<string> Problems, HashSet<Guid> Professionals)>();
        var currencies = new Dictionary<Guid, (SortedSet<string> Codes, int Entries)>();
        var monthsByMatter = new Dictionary<Guid, HashSet<DateOnly>>(); // the months billed, per Matter (discounts in force in each)
        PrebillTimeCursor? after = null;
        while (true)
        {
            var page = await items.PageTimeAsync(ranges, after, PageSize, input.Transaction, ct);
            if (page.Count == 0)
            {
                break;
            }

            var consumed = fixedFee ? [.. page.Where(i => consumes && periods.Any(p => i.WorkedOn >= p.ReferenceStart && i.WorkedOn <= p.ReferenceEnd))] : page;
            var valuations = await valuationReader.ReadAsync([.. consumed.Select(i => i.Id)], ct);
            foreach (var item in page)
            {
                if (fixedFee)
                {
                    if (!consumes || !periods.Any(p => item.WorkedOn >= p.ReferenceStart && item.WorkedOn <= p.ReferenceEnd))
                    {
                        continue;
                    }

                    // At 0,00 on the Pre-bill, but with the valuation it had (rate, Category, fingerprint), as the spec's line keeps it.
                    var kept = valuations.GetValueOrDefault(item.Id);
                    draftLines.Add(new PrebillDraftLine(PrebillLineKind.TimeInFixedFee, item.Id, item.MatterId, item.WorkedOn, 0m, 1m, item.BillableMinutes,
                        kept?.Rate, kept?.Currency, item.BilledAsProfessionalId, kept?.CategoryId, kept?.InvoiceCategoryId, null, kept?.Fingerprint, ReviewState(item)));
                    BilledIn(monthsByMatter, item.MatterId, item.WorkedOn);
                    versions.Add(new PrebillItemVersion(item.Id, item.Version));
                    continue;
                }

                var valued = valuations.GetValueOrDefault(item.Id);
                if (Cause(valued) is { } code)
                {
                    if (!causes.TryGetValue((item.MatterId, code), out var cause))
                    {
                        cause = (0, new SortedSet<string>(StringComparer.Ordinal), []);
                    }

                    cause.Problems.Add(valued?.Problem ?? "no-valuation");
                    cause.Professionals.Add(item.BilledAsProfessionalId);
                    causes[(item.MatterId, code)] = (cause.Entries + 1, cause.Problems, cause.Professionals);
                    continue;
                }

                if (valued!.Currency is { } currency)
                {
                    var seen = currencies.TryGetValue(item.MatterId, out var c) ? c : (new SortedSet<string>(StringComparer.Ordinal), 0);
                    seen.Item1.Add(currency);
                    currencies[item.MatterId] = (seen.Item1, seen.Item2 + 1);
                }

                if (causes.Count > 0 || blocked)
                {
                    continue; // the unit ends with Billing Issues: only the counts matter from here on
                }

                BilledIn(monthsByMatter, item.MatterId, item.WorkedOn);

                draftLines.Add(new PrebillDraftLine(PrebillLineKind.Time, item.Id, item.MatterId, item.WorkedOn, valued.Value, 1m, item.BillableMinutes,
                    valued.Rate, valued.Currency, item.BilledAsProfessionalId, valued.CategoryId, valued.InvoiceCategoryId, null, valued.Fingerprint, ReviewState(item)));
                if (!mathLines.TryGetValue(item.MatterId, out var list))
                {
                    mathLines[item.MatterId] = list = [];
                }

                list.Add(valued.ToMathLine(item.BilledAsProfessionalId, arrangement.Currency, Months.Start(item.WorkedOn)));
                versions.Add(new PrebillItemVersion(item.Id, item.Version));
            }

            if (page.Count < PageSize)
            {
                break;
            }

            after = page[^1].Cursor;
        }

        // 5. Valuation causes (spec §3.4 step 4): one Billing Issue per cause and Matter, listing what is missing.
        foreach (var ((matterId, code), cause) in causes)
        {
            issues.Add(new(code, matterId, month, cause.Entries,
                Json(new { problems = cause.Problems, entries = cause.Entries, professionals = cause.Professionals.Count })));
        }

        foreach (var (matterId, (codes, entries)) in currencies)
        {
            if (codes.Count > 1)
            {
                issues.Add(new(RateTableCurrency, matterId, month, entries, Json(new { currencies = codes })));
            }
            else if (!string.Equals(codes.Min, arrangement.Currency, StringComparison.Ordinal))
            {
                issues.Add(new(MissingExchangeRate, matterId, month, entries, Json(new { from = codes.Min, to = arrangement.Currency })));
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

        if (draftLines.Count == 0 && instalments.Count == 0)
        {
            return new PrebillNothingToBill();
        }

        // 6. The money function (spec §3.6), Matters in Matter code order.
        var lineMatters = mathLines.Keys.Concat(draftLines.Where(l => l.Kind == PrebillLineKind.TimeInFixedFee).Select(l => l.MatterId)).Concat(instalments.Select(i => i.MatterId)).Distinct().ToList();
        var matterCodes = (await matters.GetAsync(lineMatters, ct)).ToDictionary(x => x.Key, x => x.Value.Code);
        // The discounts in force in each month billed (the time's months, an instalment's reference month): when they differ
        // between those months, each month's fees take that month's discounts (owner decision 7C, spec §3.6 step 3).
        foreach (var instalment in instalments)
        {
            BilledIn(monthsByMatter, instalment.MatterId, instalment.ReferenceStart);
        }

        var timeMonths = monthsByMatter.Values.SelectMany(m => m).ToHashSet();
        if (timeMonths.Count == 0)
        {
            timeMonths.Add(month);
        }

        var inForce = PrebillInputBuilder.Discounts(arrangement, timeMonths);
        var discounts = inForce.Terms;
        var mathInput = PrebillInputBuilder.Build(arrangement, inForce, PrebillInputBuilder.MatterDiscounts(arrangement, monthsByMatter), matterCodes, mathLines,
            instalments.Select(i => new InstalmentAmount(i.MatterId, Amount(i), Months.Start(i.ReferenceStart))).ToList(), lineMatters);
        var ordered = mathInput.Matters.Select(m => m.MatterId).ToList();
        var payors = arrangement.PayorsInOrder();
        var result = PrebillMath.Compute(mathInput);
        if (result.Issues.Count > 0)
        {
            return new PrebillIssuesFound(result.Issues.Select(i => new EmissionIssue(i.Code, i.MatterId ?? firstMatter, month, 0,
                Json(new { discounts = i.Discounts, amount = i.Amount, excess = i.Discounts - i.Amount, payorId = i.PayorId }))).ToList());
        }

        // 7. The draft: sections, lines, discount lines and Payor amounts as computed; the snapshot of the terms used.
        var position = ordered.Select((m, n) => (m, n + 1)).ToDictionary(x => x.m, x => x.Item2);
        var sections = result.Matters.Select(m => new PrebillDraftSection(m.MatterId, position[m.MatterId], m.Gross, m.Discounts)).ToList();
        draftLines.AddRange(instalments.Select(i => new PrebillDraftLine(PrebillLineKind.Instalment, i.Id, i.MatterId, i.DueDate, Amount(i),
            Instalment: Json(new { number = i.Number, reference = $"{i.ReferenceStart:yyyy-MM-dd}/{i.ReferenceEnd:yyyy-MM-dd}", baseValue = i.BaseValue, correctedValue = i.CorrectedValue, description = i.Description }))));
        var labels = discounts.ToDictionary(d => d.Id.ToString(), d => Label(d, arrangement.InvoiceLanguage));
        var draftDiscounts = result.Discounts.Select(d => new PrebillDraftDiscount(
            d.MatterId, d.PayorId, d.Source.ToString().ToLowerInvariant(), d.DiscountId is { } id && Guid.TryParse(id, out var g) ? g : null,
            d.DiscountId is { } key && labels.TryGetValue(key, out var label) ? label : d.Source.ToString(), d.Percent, d.Base, d.Amount,
            d.DiscountId is { } k2 && discounts.FirstOrDefault(x => x.Id.ToString() == k2) is { } source ? source.Itemise : true, d.Order, d.Month)).ToList();
        var payorPosition = payors.Select((p, n) => (p.Id, n + 1)).ToDictionary(x => x.Id, x => x.Item2);
        var payorAmounts = result.Payors.Select(p => new PrebillDraftPayorAmount(p.PayorId, payorPosition[p.PayorId], p.MatterId, nameof(ItemKind.Fees), p.Gross, p.Discounts)).ToList();
        return new PrebillGenerated(new PrebillDraft(
            arrangement.Currency, PrebillSnapshot.Of(arrangement, input.FeeType, discounts, batch.FeesFrom, batch.FeesTo), PrebillMath.Version, sections, draftLines, draftDiscounts, payorAmounts, versions,
            Instalments: [.. instalments.Select(i => new PrebillItemVersion(i.Id, i.Version))]));
    }

    /// <summary>The valuation's problem as a Billing Issue code (billing-arrangements §13); null when it is valued.</summary>
    private static string? Cause(ValuedEntry? valuation) => valuation switch
    {
        null => ValuationPending,
        { Problem: null } => null,
        { Problem: "no-rate-terms" } => "missing-rate-table",
        { Problem: "no-category" } => "missing-professional-period",
        _ => "missing-rate",
    };

    private static void BilledIn(Dictionary<Guid, HashSet<DateOnly>> months, Guid matterId, DateOnly day)
    {
        if (!months.TryGetValue(matterId, out var set))
        {
            months[matterId] = set = [];
        }

        set.Add(Months.Start(day));
    }

    private static decimal Amount(FixedFeeInstalment instalment) => Money.Round(instalment.CorrectedValue is > 0m ? instalment.CorrectedValue.Value : instalment.BaseValue);

    // A handful of distinct values: one string each, not one per line (50,000 lines).
    private readonly Dictionary<(string, string), string> reviewStates = [];

    private string ReviewState(PrebillTimeItem item)
    {
        var key = (item.ApprovalStatus, item.BillingReviewStatus);
        if (!reviewStates.TryGetValue(key, out var state))
        {
            reviewStates[key] = state = string.Concat(item.ApprovalStatus, "/", item.BillingReviewStatus);
        }

        return state;
    }


    private static string Label(ArrangementDiscount discount, string language) => language switch
    {
        "en" when !string.IsNullOrWhiteSpace(discount.LabelEn) => discount.LabelEn!,
        "es" when !string.IsNullOrWhiteSpace(discount.LabelEs) => discount.LabelEs!,
        _ => discount.Label,
    };

    private static string Json(object value) => JsonSerializer.Serialize(value);
}
