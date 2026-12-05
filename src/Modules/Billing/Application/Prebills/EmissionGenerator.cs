using System.Text.Json;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Indicators.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Pre-bill emission for the hourly, the capped hourly (billing-methods-m3.md §3.4-3.5), the fixed-by-instalments, the minimum-value and the
/// mixed methods (billing-methods-m3.md §3.2-3.3) (docs/specs/prebill-emission.md §3.4, plan step 7; ADR-0055).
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
internal sealed partial class EmissionGenerator(
    BillingDbContext db, IPrebillItems items, IValuationReader valuationReader, IValuationReadiness readiness, PrebillHold hold, ITenantSettings settings, IMatterDirectory matters,
    EmissionOptions options, IServiceProvider services, BillingClock clock)
    : IPrebillGenerator
{
    public const int PageSize = 2000;

    /// <summary>How long the drain waits for valuation changes another worker holds before the unit gives up (<c>valuation-pending</c>).</summary>
    public static readonly TimeSpan ReadinessTimeout = TimeSpan.FromSeconds(30);

    public const string MissingCorrectionIndex = "missing-correction-index";
    public const string MinimumManyPeriods = "minimum-many-periods";
    public const string CapConsumptionUnknown = "cap-consumption-unknown";
    public const string ArrangementNotReady = "arrangement-not-ready";
    public const string FixedFeeIncomplete = "fixed-fee-incomplete";

    /// <summary>
    /// The arrangement has no billing office (BA §1): a Pre-bill always carries one, frozen at generation, which numbers and dates its
    /// Invoices (SISJURI <c>PRE_FATURA.ORGNCODIG</c> from the billing Caso's <c>PASTA.ORGNCODIG</c>). The code the issue refuses with too.
    /// </summary>
    public const string NoBillingOffice = "no-billing-office";
    public const string InstalmentNotApproved = "instalment-not-approved";
    public const string MissingExchangeRate = "missing-exchange-rate";
    public const string RateTableCurrency = "rate-table-currency";

    /// <summary>The arrangement, or a Rate Table its Matters use, keeps a currency the Pre-load could only keep as a placeholder (<see cref="CurrencyCheck"/>).</summary>
    public const string CurrencyNotIso = BillingDataIssues.CurrencyNotIso;
    public const string ValuationPending = "valuation-pending";

    /// <summary>A deferred entry whose work month is before every Minimum or Excess Period the arrangement bills (billing-methods-m3.md §3.3).</summary>
    public const string DeferredOutsidePeriod = "deferred-outside-period";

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
        if (method is not (BillingMethod.Hourly or BillingMethod.HourlyOverallCap or BillingMethod.HourlyInvoiceCap or BillingMethod.FixedInstalments
                or BillingMethod.MinimumValue or BillingMethod.Mixed or BillingMethod.NoCharge))
        {
            // No Fee Type (a migrated arrangement still incomplete): never billed by a guess at its method.
            issues.Add(new(ArrangementNotReady, firstMatter, month, 0, Json(new { method = method?.ToString() })));
        }

        if (arrangement.Status != ArrangementStatus.Ready)
        {
            issues.Add(new(ArrangementNotReady, firstMatter, month, 0, Json(new { status = arrangement.Status.ToString() })));
        }

        if (arrangement.BillingOfficeId is null)
        {
            issues.Add(new(NoBillingOffice, firstMatter, month, 0, Json(new { arrangement = arrangement.Code })));
        }

        if (method == BillingMethod.NoCharge)
        {
            return issues.Count > 0 ? new PrebillIssuesFound(issues) : new PrebillNothingToBill("no-charge");
        }

        var matterIds = ranges.Select(r => r.MatterId).Distinct().ToList();

        // A migrated currency with no ISO code (billing-methods-m3b.md §6.1) is never billed until a User confirms it: the arrangement's own,
        // or a Rate Table's that its Matters or Client use. One small query (no flagged table: nothing more).
        if (arrangement.CurrencyUnconfirmed)
        {
            issues.Add(new(CurrencyNotIso, firstMatter, month, 0, Json(new
            {
                arrangement = arrangement.Code,
                currency = arrangement.CurrencyCheck == CurrencyCheck.Unconfirmed ? arrangement.Currency : null,
                capCurrency = arrangement.CapCurrencyCheck == CurrencyCheck.Unconfirmed ? arrangement.CapCurrency ?? arrangement.Currency : null,
            })));
        }

        var flagged = await db.RateTables.AsNoTracking().Where(t => t.CurrencyCheck == CurrencyCheck.Unconfirmed).Select(t => new { t.Id, t.Code }).ToListAsync(ct);
        if (flagged.Count > 0)
        {
            var flaggedIds = flagged.Select(t => t.Id).ToList();
            var used = await db.MatterRateTerms.AsNoTracking().Where(t => matterIds.Contains(t.MatterId) && flaggedIds.Contains(t.RateTableId)).Select(t => t.RateTableId)
                .Concat(db.ClientRateDefaults.AsNoTracking().Where(d => d.ClientId == arrangement.ClientId && flaggedIds.Contains(d.RateTableId)).Select(d => d.RateTableId))
                .Distinct().ToListAsync(ct);
            if (used.Count > 0)
            {
                issues.Add(new(CurrencyNotIso, firstMatter, month, 0, Json(new { rateTables = flagged.Where(t => used.Contains(t.Id)).Select(t => t.Code).Order(StringComparer.Ordinal).ToList() })));
            }
        }

        var values = await settings.GetAsync(ct);
        // Instalments: fixed by instalments and Misto's fixed part. Only the former's instalments take the time of their period.
        var fixedFee = method == BillingMethod.FixedInstalments;
        var instalmentsDue = method is BillingMethod.FixedInstalments or BillingMethod.Mixed;
        // Periods: Valor mínimo's Minimum Periods, Misto's Excess Periods (billing-methods-m3.md §3.2-3.3).
        var minimum = method is BillingMethod.MinimumValue or BillingMethod.Mixed;
        var mixed = method == BillingMethod.Mixed;
        var periodKind = mixed ? BillingPeriodKind.Excess : BillingPeriodKind.Minimum;
        var adjustmentKind = mixed ? PrebillLineKind.ExcessAllowance : PrebillLineKind.MinimumAdjustment;
        var periodMonths = mixed ? arrangement.ExcessFrequencyMonths : arrangement.FixedPeriodicityMonths;
        var termsComplete = mixed ? arrangement.Excess.Complete : arrangement.Minimum.Complete && arrangement.FixedBaseValue is not null;
        var blocked = issues.Count > 0; // a gate failed: the causes below are still collected, nothing is built

        // 3c. Caps (billing-methods-m3.md §3.4-3.5): the arrangement's running amounts, read under its lock (the unit took the row), so two
        //     units never consume the same remaining. The money function applies them; the unit writes the Cap Ledger.
        MathCap? cap = null;
        if (method is BillingMethod.HourlyOverallCap or BillingMethod.HourlyInvoiceCap)
        {
            // A migrated overall cap whose SISJURI consumption isn't brought over yet: its remaining is unknown, never the whole cap.
            if (arrangement.CapOverallAmount is not null && arrangement.CapRemaining is null)
            {
                issues.Add(new(CapConsumptionUnknown, firstMatter, month, 0, Json(new { legacyId = arrangement.LegacyId })));
            }

            cap = new MathCap(arrangement.CapInvoiceAmount, Math.Max(arrangement.CarriedBalance, 0m), arrangement.CapRemaining, values.Boolean(CapSettings.BillWhenCapExhausted));
        }

        // 3b. Valor mínimo (billing-methods-m3.md §3.3): the Minimum Periods that ended by the batch date and aren't billed, oldest first.
        //     The period is the unit: its hours are read from its own first day, whatever the batch's "from" (below). Its entries are
        //     billed with it; entries of a period not yet ended stay Unbilled. Entries of a period already billed (late ones) bill the
        //     difference they make (billing-arrangements §4.2, decided 2026-11-29; step 3b, 5c below).
        var minimumPeriods = new List<(MinimumPeriod Period, Guid Id, bool Exists, bool Late)>();
        if (minimum && !blocked && termsComplete && periodMonths is { } every && arrangement.FixedReferenceStart is { } start)
        {
            var known = await db.BillingPeriods.AsNoTracking()
                .Where(p => p.ArrangementId == arrangement.Id && p.Kind == periodKind).ToDictionaryAsync(p => p.FromMonth, ct);
            foreach (var period in MinimumFee.EndedPeriods(start, every, arrangement.FixedReferenceEnd, batch.FeesTo))
            {
                var row = known.GetValueOrDefault(period.From);
                minimumPeriods.Add((period, row?.Id ?? Guid.CreateVersion7(), row is not null, row is not null && row.State != BillingPeriodState.Open));
            }

            // Many periods at once (a reference start in the past): billed only once a User confirmed them, through the last one.
            var open = minimumPeriods.Where(p => !p.Late).ToList();
            if (open.Count > MinimumFee.PeriodsWithoutConfirmation
                && (arrangement.MinimumConfirmedThrough is not { } confirmed || open[^1].Period.From > confirmed))
            {
                issues.Add(new(MinimumManyPeriods, firstMatter, month, open.Count, Json(new
                {
                    periods = open.Count,
                    from = open[0].Period.From,
                    to = open[^1].Period.To,
                })));
                minimumPeriods.RemoveAll(p => !p.Late);
            }
        }

        // Periods are in order and never overlap: a binary search per entry (up to 600 periods, 50,000 entries).
        int PeriodOf(DateOnly day)
        {
            var (lo, hi) = (0, minimumPeriods.Count - 1);
            while (lo <= hi)
            {
                var mid = (lo + hi) / 2;
                var p = minimumPeriods[mid].Period;
                if (day < p.From)
                {
                    hi = mid - 1;
                }
                else if (day > p.To)
                {
                    lo = mid + 1;
                }
                else
                {
                    return mid;
                }
            }

            return -1;
        }

        // The ranges read: for a minimum, each Matter's from the first period's first day, but never before the month this arrangement
        // started covering the Matter's fees (earlier time is another arrangement's).
        var readRanges = ranges;
        if (minimumPeriods.Count > 0)
        {
            var earliest = minimumPeriods[0].Period.From;
            readRanges = [.. ranges.Select(r => r.From is { } from && from > earliest
                ? r with { From = Max(earliest, arrangement.Coverage.Where(c => c.MatterId == r.MatterId && c.ItemKind == ItemKind.Fees && c.Covers(from))
                    .Select(c => c.FromMonth).DefaultIfEmpty(from).Max()) }
                : r)];
        }

        // 2. The hold setting (spec §3.4 step 6, ADR-0053 §8): the whole arrangement waits for its time's Billing Review. Over the
        //    ranges read, so a minimum's period is checked from its first day (billing-methods-m3.md §3.3).
        //    Each coverage range on its own: a Matter's time before this arrangement covered it is another arrangement's.
        var waiting = new Dictionary<Guid, int>();
        string? holdCode = null;
        foreach (var group in readRanges.GroupBy(r => (r.From, r.To)))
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
        if (instalmentsDue)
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
        }

        // 4. Time: every selectable entry of the ranges, page by page (keyset), with its stored valuation (read by id, 500 at a time).
        var consumes = fixedFee && values.Boolean(FixedFeeSettings.FixedFeeConsumesTime);
        var periods = instalments.Select(i => (i.ReferenceStart, i.ReferenceEnd)).Distinct().ToList(); // the fee covers every Matter of the arrangement
        // Each page is turned at once into what the Pre-bill keeps (its draft line, the money function's line, the item's version)
        // and per-Matter counters for the Billing Issues; the page, its items and valuations are dropped before the next one, so
        // memory grows only by the lines themselves (spec §4: 50,000 lines under the 64 MB cap).
        var draftLines = new List<PrebillDraftLine>();
        // The rounding groups and months (spec prebill-review §3.1 prebill_group): the money function runs on them, never on the lines.
        var groupSums = new Dictionary<PrebillGroupKey, (int Lines, int Minutes, decimal Value)>();
        var versions = new List<PrebillItemVersion>();
        var causes = new Dictionary<(Guid MatterId, string Code), (int Entries, SortedSet<string> Problems, HashSet<Guid> Professionals)>();
        var currencies = new Dictionary<Guid, (SortedSet<string> Codes, int Entries)>();
        var monthsByMatter = new Dictionary<Guid, HashSet<DateOnly>>(); // the months billed, per Matter (discounts in force in each)
        // Set-based (prebill-review §4): Time & Expense stages the entries, Billing aggregates them; no line enters memory. The writer
        // inserts the lines from the stage and links the staged entries. Item by item only for the property test (EmissionOptions).
        StagedTime? staged = null;
        var outsidePeriods = new Dictionary<Guid, int>(); // deferred entries no period can bill, per Matter (deferred-outside-period)
        if (!options.ItemByItem)
        {
            staged = await StageAsync(arrangement, batch, readRanges, input.Transaction ?? throw new InvalidOperationException("Emission runs in the unit's transaction."),
                fixedFee, consumes, periods, minimum, [.. minimumPeriods.Select(p => p.Period)], !blocked, ct);
            foreach (var (matterId, problem, billedAs, count) in staged.Causes)
            {
                var code = Cause(problem is null ? null : new ValuedEntry(Guid.Empty, 0m, null, 0m, null, null, "", problem))!;
                if (!causes.TryGetValue((matterId, code), out var cause))
                {
                    cause = (0, new SortedSet<string>(StringComparer.Ordinal), []);
                }

                cause.Problems.Add(problem ?? "no-valuation");
                cause.Professionals.Add(billedAs);
                causes[(matterId, code)] = (cause.Entries + count, cause.Problems, cause.Professionals);
            }

            foreach (var (matterId, count) in staged.OutsidePeriods)
            {
                outsidePeriods[matterId] = count;
            }

            foreach (var (matterId, currency, count) in staged.Currencies)
            {
                var seen = currencies.TryGetValue(matterId, out var c) ? c : (new SortedSet<string>(StringComparer.Ordinal), 0);
                seen.Item1.Add(currency);
                currencies[matterId] = (seen.Item1, seen.Item2 + count);
            }

            if (staged.Kind == PrebillLineKind.TimeInFixedFee || (causes.Count == 0 && !blocked))
            {
                foreach (var (matterId, monthOf) in staged.Months)
                {
                    BilledIn(monthsByMatter, matterId, monthOf);
                }
            }

            foreach (var g in staged.Groups)
            {
                groupSums[g.Key] = (g.Lines, g.Minutes, g.ValueSum);
            }
        }

        PrebillTimeCursor? after = null;
        while (staged is null)
        {
            var page = await items.PageTimeAsync(readRanges, after, PageSize, input.Transaction, ct, DeferredRanges(arrangement, batch.FeesFrom, readRanges), batch.FeesTo);
            if (page.Count == 0)
            {
                break;
            }

            var consumed = fixedFee ? [.. page.Where(i => consumes && periods.Any(p => i.WorkedOn >= p.ReferenceStart && i.WorkedOn <= p.ReferenceEnd))]
                : minimum ? [.. page.Where(i => PeriodOf(i.WorkedOn) >= 0)]
                : page;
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
                        kept?.Rate, kept?.Currency, item.BilledAsProfessionalId, kept?.CategoryId, kept?.InvoiceCategoryId, null, kept?.Fingerprint, ReviewState(item),
                        WorkedMinutes: item.WorkedMinutes, WorkedById: item.ProfessionalId, ActivityTypeId: item.ActivityTypeId, ProductiveMinutes: item.ProductiveMinutes));
                    BilledIn(monthsByMatter, item.MatterId, item.WorkedOn);
                    versions.Add(new PrebillItemVersion(item.Id, item.Version));
                    continue;
                }

                var period = minimum ? PeriodOf(item.WorkedOn) : -1;
                if (minimum && period < 0)
                {
                    // Not in a period this Pre-bill bills: stays Unbilled. A deferred entry outside every period the arrangement has
                    // can never be billed: a Billing Issue (as StageAsync).
                    if (item.DeferredUntil is not null && arrangement.FixedReferenceStart is { } refStart
                        && (item.WorkedOn < refStart || item.WorkedOn > (arrangement.FixedReferenceEnd ?? DateOnly.MaxValue)))
                    {
                        outsidePeriods[item.MatterId] = outsidePeriods.GetValueOrDefault(item.MatterId) + 1;
                    }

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
                    valued.Rate, valued.Currency, item.BilledAsProfessionalId, valued.CategoryId, valued.InvoiceCategoryId, null, valued.Fingerprint, ReviewState(item),
                    WorkedMinutes: item.WorkedMinutes, WorkedById: item.ProfessionalId, ActivityTypeId: item.ActivityTypeId, ProductiveMinutes: item.ProductiveMinutes));
                // A minimum's time is rounded per period, so each period's hours are what the money function bills for it (spec §3.3).
                var key = new PrebillGroupKey(item.MatterId, item.BilledAsProfessionalId, valued.Rate, valued.InvoiceCategoryId, valued.Currency ?? arrangement.Currency, 1m,
                    Months.Start(item.WorkedOn), period >= 0 ? minimumPeriods[period].Period.From : null);
                var acc = groupSums.GetValueOrDefault(key);
                groupSums[key] = (acc.Lines + 1, acc.Minutes + item.BillableMinutes, acc.Value + valued.Value);
                versions.Add(new PrebillItemVersion(item.Id, item.Version));
            }

            if (page.Count < PageSize)
            {
                break;
            }

            after = page[^1].Cursor;
        }

        // 5a. Deferred entries no Minimum or Excess Period can bill (billing-methods-m3.md §3.3): never dropped silently.
        foreach (var (matterId, count) in outsidePeriods)
        {
            issues.Add(new(DeferredOutsidePeriod, matterId, month, count, Json(new { entries = count })));
        }

        // 5. Valuation causes (spec §3.4 step 4): one Billing Issue per cause and Matter, listing what is missing.
        foreach (var ((matterId, code), cause) in causes)
        {
            issues.Add(new(code, matterId, month, cause.Entries,
                Json(new { problems = cause.Problems, entries = cause.Entries, professionals = cause.Professionals.Count })));
        }

        // 5d. Exchange Rates (billing-methods-m3b.md §3.4): every pair this Pre-bill meets, looked up once for the day the unit runs (the
        //     rate of the day before, or of the look-back), frozen on the Pre-bill. A pair without a rate is missing-exchange-rate, naming
        //     the pair and the day wanted; never 0, 1 or a last known rate (owner decision 37). One lookup per pair, none in one currency.
        // Indicators is resolved only when a pair needs a rate: a unit in one currency never opens its context.
        var rates = new ExchangeRateCache(() => services.GetRequiredService<IExchangeRates>(), clock.Today, arrangement.Currency);
        async Task NeedAsync(string? from, Guid matterId, int items, string? to = null)
        {
            if (await rates.LookupAsync(from ?? arrangement.Currency, to ?? arrangement.Currency, ct) is { Found: null } missing)
            {
                issues.Add(new(MissingExchangeRate, matterId, month, items, Json(new { from = missing.From, to = missing.To, date = missing.WantedDate })));
            }
        }

        foreach (var (matterId, (codes, entries)) in currencies.OrderBy(c => c.Key))
        {
            if (codes.Count > 1)
            {
                issues.Add(new(RateTableCurrency, matterId, month, entries, Json(new { currencies = codes })));
            }
            else
            {
                await NeedAsync(codes.Min, matterId, entries); // the Rate Table's currency → the Pre-bill's
            }
        }

        if (cap is not null)
        {
            await NeedAsync(arrangement.CapCurrency, firstMatter, 0);
        }

        // A Valor mínimo's minimum, or a Misto allowance given as a value, is an amount in the fixed fee's currency; an allowance in
        // hours converts nothing.
        if (minimumPeriods.Count > 0 && (!mixed || arrangement.Excess.AllowanceKind == AllowanceKind.Value))
        {
            await NeedAsync(arrangement.FixedCurrency, firstMatter, 0);
        }

        foreach (var currency in instalments.Select(i => i.Currency).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            await NeedAsync(currency, firstMatter, 0);
        }

        foreach (var currency in arrangement.Payors.Select(p => p.CurrencyOverride).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            await NeedAsync(arrangement.Currency, firstMatter, 0, currency); // the Pre-bill's → the Payor's (its invoices' net)
        }

        // 5e. Monetary Correction of the fixed amounts (billing-methods-m3b.md §3.3): automatic, never typed. Each instalment to its
        //     reference end; each Minimum Period's minimum, or Misto allowance given as a value, to its period's last month. In the fixed
        //     fee's currency, before the conversion (§3.2). The index's values are read once (one query), from the base month.
        var corrections = new Dictionary<Guid, CorrectionTrace>();
        decimal AmountOf(FixedFeeInstalment i) => corrections.TryGetValue(i.Id, out var trace) ? trace.Corrected : Amount(i);
        if (arrangement.FixedCorrection != FixedFeeCorrection.None && (instalments.Count > 0 || minimumPeriods.Count > 0))
        {
            if (arrangement.FixedFee.MissingForCorrection() is { Count: > 0 } incomplete)
            {
                issues.Add(new(FixedFeeIncomplete, firstMatter, month, 0, Json(new { missing = incomplete })));
            }
            else
            {
                var targets = instalments.Select(i => (i.Id, i.BaseValue, Target: i.ReferenceEnd, i.Currency)).ToList();
                var periodBase = mixed ? (arrangement.Excess.AllowanceKind == AllowanceKind.Value ? arrangement.Excess.AllowanceValue : null) : arrangement.FixedBaseValue;
                if (periodBase is { } value)
                {
                    targets.AddRange(minimumPeriods.Select(p => (p.Id, value, Target: p.Period.To, arrangement.FixedCurrency ?? arrangement.Currency)));
                }

                await CorrectAsync(arrangement, targets, corrections, issues, firstMatter, month, ct);
            }
        }

        if (issues.Count > 0)
        {
            return new PrebillIssuesFound(MergeMissingRates(issues));
        }

        // No fees: nothing to bill, unless a per-invoice cap has a Carried Balance to draw (SISJURI offers such Casos without time,
        // ATU:4797-4854): then the Pre-bill draws it on the lead Matter.
        var drawOnly = draftLines.Count == 0 && (staged?.Count ?? 0) == 0 && instalments.Count == 0 && !minimumPeriods.Any(p => !p.Late);
        if (drawOnly && cap is not { InvoiceCap: not null, Carried: > 0m })
        {
            return new PrebillNothingToBill();
        }

        // 5b. Each Minimum Period's adjustment (spec §3.3): what takes its hours (rounded per group, as the money function does) to what
        //     it bills, spread over the period's Matters by their hours (SISJURI CValorHDRateado, OBJ:12641-12663; Allocation.Spread), so
        //     no Matter goes below zero; on the lead Matter when the period has no hours.
        var rangeMatters = ranges.Select(r => r.MatterId).Distinct().ToList();
        var periodCodes = minimumPeriods.Count > 0 || drawOnly ? (await matters.GetAsync(rangeMatters, ct)).ToDictionary(x => x.Key, x => x.Value.Code) : new Dictionary<Guid, string>();
        var leadMatter = arrangement.PresentedAsMatterId is { } presented && rangeMatters.Contains(presented)
            ? presented
            : rangeMatters.OrderBy(m => periodCodes.GetValueOrDefault(m) ?? "", StringComparer.Ordinal).ThenBy(m => m).FirstOrDefault(firstMatter);
        // Time in another currency: each group's and line's factor is the frozen rate (rounded per group, Round(Σ values × rate), §3.4).
        var groups = groupSums.Select(g => new StoredGroup(g.Key with { Factor = rates.Factor(g.Key.RateCurrency) }, g.Value.Lines, g.Value.Minutes, g.Value.Value)).ToList();
        if (rates.Converts)
        {
            for (var i = 0; i < draftLines.Count; i++)
            {
                if (draftLines[i] is { Kind: PrebillLineKind.Time } line && rates.Factor(line.RateCurrency) is var f && f != 1m)
                {
                    draftLines[i] = line with { Factor = f };
                }
            }
        }
        PeriodTerms? periodTerms = null;
        var adjustments = new List<InstalmentAmount>();
        var draftPeriods = new List<PrebillDraftPeriod>();
        if (minimumPeriods.Count > 0)
        {
            // 5c. A late period (billed before) is billed against what its earlier Pre-bills (not cancelled) billed for it: read once,
            //     kept in the terms, so a review that adds its first late entry bills it the same way (prebill-review §3.8.4).
            var terms = new List<PeriodTerm>();
            foreach (var (period, id, _, late) in minimumPeriods)
            {
                var before = late ? await BilledForPeriodAsync(arrangement.Id, period, adjustmentKind, ct) : default;
                var corrected = corrections.GetValueOrDefault(id);
                terms.Add(new PeriodTerm(id, period.From, period.To, late, before.Hours, before.Minutes, before.Billed, corrected?.Corrected, corrected));
            }

            periodTerms = new PeriodTerms(mixed, mixed ? null : arrangement.Minimum, mixed ? 0m : arrangement.FixedBaseValue ?? 0m, mixed ? arrangement.Excess : null, leadMatter, terms,
                mixed && arrangement.Excess.AllowanceKind != AllowanceKind.Value ? 1m : rates.Factor(arrangement.FixedCurrency));
            var codeOrder = rangeMatters.OrderBy(m => periodCodes.GetValueOrDefault(m) ?? "", StringComparer.Ordinal).ThenBy(m => m).ToList();
            var exists = minimumPeriods.ToDictionary(p => p.Id, p => p.Exists);
            foreach (var outcome in PeriodAdjustments.Compute(periodTerms, codeOrder, groups))
            {
                var period = outcome.Period;
                if (!period.Late)
                {
                    draftPeriods.Add(new PrebillDraftPeriod(period.Id, exists[period.Id], periodKind, period.From, period.To, outcome.Computed.Billed));
                }

                var details = PeriodAdjustments.Details(periodTerms, outcome);
                for (var n = 0; n < outcome.Parts.Count; n++)
                {
                    var (matterId, part) = outcome.Parts[n];
                    var detail = details[n];
                    adjustments.Add(new InstalmentAmount(matterId, part, period.From));
                    BilledIn(monthsByMatter, matterId, period.From);
                    // One line per period and Matter: its source id is derived from both (a Pre-bill's line sources are unique).
                    draftLines.Add(new PrebillDraftLine(adjustmentKind, LineSource(period.Id, matterId), matterId, period.To, part, Instalment: detail));
                }
            }
        }

        // 6. The money function (spec §3.6), Matters in Matter code order.
        var mathLines = groups.GroupBy(g => g.Key.MatterId).ToDictionary(g => g.Key, g => g.Select(x => x.AsMathLine()).ToList());
        var lineMatters = mathLines.Keys.Concat(draftLines.Where(l => l.Kind is PrebillLineKind.TimeInFixedFee or PrebillLineKind.MinimumAdjustment or PrebillLineKind.ExcessAllowance).Select(l => l.MatterId))
            .Concat(instalments.Select(i => i.MatterId)).Concat(drawOnly ? new[] { leadMatter } : Array.Empty<Guid>()).Distinct().ToList();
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

        // Caps in another currency (§3.4): converted to the Pre-bill's; what the Pre-bill moves goes back to the Cap Ledger in the cap's.
        var capInCapCurrency = cap;
        var capRate = cap is null ? 1m : rates.Factor(arrangement.CapCurrency);
        if (cap is not null)
        {
            cap = PrebillConversion.Cap(cap, capRate);
        }

        var inForce = PrebillInputBuilder.Discounts(arrangement, timeMonths);
        var discounts = inForce.Terms;
        var mathInput = PrebillInputBuilder.Build(arrangement, inForce, PrebillInputBuilder.MatterDiscounts(arrangement, monthsByMatter), matterCodes, mathLines,
            instalments.Select(i => new InstalmentAmount(i.MatterId, PrebillConversion.Convert(AmountOf(i), rates.Factor(i.Currency)), Months.Start(i.ReferenceStart))).ToList(), lineMatters, adjustments) with
        { Cap = cap };
        var ordered = mathInput.Matters.Select(m => m.MatterId).ToList();
        var payors = arrangement.PayorsInOrder();
        // The terms it was computed on (prebill-review §3.8): the review's recompute runs the same function on the stored groups.
        var mathTerms = PrebillMathTerms.Of(mathInput, periodTerms) with
        {
            Labels = [.. discounts.Select(d => new DiscountLabel(d.Id.ToString(), Label(d, arrangement.InvoiceLanguage), d.Itemise))],
            CapOverall = cap is null || arrangement.CapOverallAmount is not { } overall ? null : PrebillConversion.Convert(overall, capRate),
            CapRate = cap is not null && capRate != 1m ? capRate : null,
            CapInCapCurrency = cap is not null && capRate != 1m ? capInCapCurrency : null,
        };
        var result = PrebillLayers.Compute(mathTerms, groups).Math;
        if (result.Issues.Count > 0)
        {
            var billable = staged?.Count ?? versions.Count;
            return new PrebillIssuesFound(result.Issues.Select(i => i.Code == PrebillMath.CapExhausted
                ? new EmissionIssue(i.Code, firstMatter, month, billable, Json(new
                {
                    cap = arrangement.CapOverallAmount,
                    currency = arrangement.CapCurrency ?? arrangement.Currency,
                    consumed = arrangement.CapOverallAmount - arrangement.CapRemaining,
                    fees = i.Discounts,
                }))
                : new EmissionIssue(i.Code, i.MatterId ?? firstMatter, month, 0,
                    Json(new { discounts = i.Discounts, amount = i.Amount, excess = i.Discounts - i.Amount, payorId = i.PayorId }))).ToList());
        }

        // 7. The draft: sections, lines, discount lines and Payor amounts as computed; the snapshot of the terms used.
        var position = ordered.Select((m, n) => (m, n + 1)).ToDictionary(x => x.m, x => x.Item2);
        var sections = result.Matters.Select(m => new PrebillDraftSection(m.MatterId, position[m.MatterId], m.Gross, m.Discounts)).ToList();
        // An instalment in another currency keeps its amount in that currency with the rate as its factor (as time lines do); the
        // section bills Round(amount × rate) (§3.4).
        draftLines.AddRange(instalments.Select(i => new PrebillDraftLine(PrebillLineKind.Instalment, i.Id, i.MatterId, i.DueDate, AmountOf(i), rates.Factor(i.Currency),
            RateCurrency: rates.Factor(i.Currency) == 1m ? null : i.Currency, Instalment: InstalmentDetail(i, corrections.GetValueOrDefault(i.Id)))));
        var labels = PrebillDiscountRows.Labels(mathTerms);
        var draftDiscounts = result.Discounts.Select(d => PrebillDiscountRows.Draft(d, labels)).ToList();
        // The caps' lines (billing-methods-m3.md §3.4-3.5): one per kind and Matter, dated the batch's "to", its source derived from a
        // fresh id per kind and the Matter (a Pre-bill's line sources are unique); what they move goes to the Cap Ledger in the unit.
        var capMoves = new List<PrebillDraftCapMove>();
        if (result.Cap is { } capped)
        {
            var sources = new Dictionary<CapLineKind, Guid>();
            foreach (var line in capped.Lines)
            {
                var source = sources.TryGetValue(line.Kind, out var s) ? s : sources[line.Kind] = Guid.CreateVersion7();
                draftLines.Add(new PrebillDraftLine(PrebillCapLines.Kind(line.Kind), LineSource(source, line.MatterId), line.MatterId, batch.FeesTo, line.Amount,
                    Instalment: PrebillCapLines.Detail(capped, cap!, mathTerms.CapOverall)));
            }

            var capCurrency = arrangement.CapCurrency ?? arrangement.Currency;
            var (reserve, carry, draw) = mathTerms.CapMoves(capped);
            if (reserve != 0m)
            {
                capMoves.Add(new(CapLedgerKind.Reserve, reserve, capCurrency));
            }

            if (carry != 0m)
            {
                capMoves.Add(new(CapLedgerKind.Carry, carry, capCurrency));
            }

            if (draw != 0m)
            {
                capMoves.Add(new(CapLedgerKind.Draw, -draw, capCurrency));
            }
        }

        var payorPosition = payors.Select((p, n) => (p.Id, n + 1)).ToDictionary(x => x.Id, x => x.Item2);
        // Payor × Matter amounts are not kept (prebill-review §3.8.9): one row per Payor with its sums, and each Matter's Payor sums for
        // the reconciliation. 500 Matters × 500 Payors would otherwise hold 250,000 rows twice (§4: the unit stays under 100 MB).
        var payorSums = new Dictionary<Guid, (decimal Gross, decimal Discounts)>();
        var matterSums = new Dictionary<Guid, (decimal Gross, decimal Discounts)>();
        foreach (var p in result.Payors)
        {
            var bp = payorSums.GetValueOrDefault(p.PayorId);
            payorSums[p.PayorId] = (bp.Gross + p.Gross, bp.Discounts + p.Discounts);
            var bm = matterSums.GetValueOrDefault(p.MatterId);
            matterSums[p.MatterId] = (bm.Gross + p.Gross, bm.Discounts + p.Discounts);
        }

        var payorAmounts = payorSums.Select(p => new PrebillDraftPayorAmount(p.Key, payorPosition[p.Key], Guid.Empty, nameof(ItemKind.Fees), p.Value.Gross, p.Value.Discounts))
            .OrderBy(p => p.PayorPosition).ToList();
        return new PrebillGenerated(new PrebillDraft(
            arrangement.Currency, PrebillSnapshot.Of(arrangement, input.FeeType, discounts, batch.FeesFrom, batch.FeesTo), PrebillMath.Version, sections, draftLines, draftDiscounts, payorAmounts, versions,
            Instalments: [.. instalments.Select(i => new PrebillItemVersion(i.Id, i.Version))], Periods: draftPeriods, CapMoves: capMoves,
            BillingOfficeId: arrangement.BillingOfficeId, // frozen on the Pre-bill (BA §1): its Invoices are numbered and dated in it
            Terms: mathTerms, Groups: groups,
            Staged: staged is null ? null : new PrebillDraftStaged(staged.Kind, staged.Count, Converted(staged.PerMatter, groups))
            {
                Factors = rates.Converts ? rates.Factors : null,
            },
            PayorSumsByMatter: result.Payors.Count == 0 ? null : matterSums)
        {
            ExchangeRates = rates.Frozen,
            CorrectedInstalments = instalments.Where(i => corrections.ContainsKey(i.Id)).ToDictionary(i => i.Id, i => corrections[i.Id].Corrected),
            PayorCurrencies = arrangement.Payors.Where(p => p.CurrencyOverride is { } c && c != arrangement.Currency)
                .ToDictionary(p => p.Id, p => (p.CurrencyOverride!, rates.Factor(arrangement.Currency, p.CurrencyOverride!))),
        });
    }

    /// <summary>
    /// One <c>missing-exchange-rate</c> per Matter and month (a Billing Issue is kept per code, Matter and month): when a unit misses
    /// several pairs there (the Rate Table's, the fixed fee's, a Payor's, a correction's days), their details go together, the first
    /// pair as before and every pair under <c>pairs</c>, so none is lost.
    /// </summary>
    internal static IReadOnlyList<EmissionIssue> MergeMissingRates(IReadOnlyList<EmissionIssue> issues)
    {
        var merged = new List<EmissionIssue>(issues.Count);
        foreach (var group in issues.GroupBy(i => i.Code == MissingExchangeRate ? (i.MatterId, i.Month, true) : (Guid.Empty, DateOnly.MinValue, false)))
        {
            if (!group.Key.Item3)
            {
                merged.AddRange(group);
                continue;
            }

            var all = group.ToList();
            if (all.Count == 1)
            {
                merged.Add(all[0]);
                continue;
            }

            var pairs = all.Select(i => i.Detail is { } d ? System.Text.Json.Nodes.JsonNode.Parse(d) : null).OfType<System.Text.Json.Nodes.JsonNode>()
                .DistinctBy(p => p.ToJsonString()).ToList();
            var detail = pairs.Count > 0 ? pairs[0].DeepClone().AsObject() : [];
            detail["pairs"] = new System.Text.Json.Nodes.JsonArray([.. pairs.Select(p => p.DeepClone())]);
            merged.Add(all[0] with { Items = all.Sum(i => i.Items), Detail = detail.ToJsonString() });
        }

        return merged;
    }

    /// <summary>
    /// The staged lines' exact sums per Matter in the Pre-bill's currency (Σ value × factor of its groups), so the reconciliation compares
    /// them with the section's gross as it compares the item-by-item lines' value × factor.
    /// </summary>
    private static IReadOnlyDictionary<Guid, (int Lines, int Minutes, decimal Value)> Converted(
        IReadOnlyDictionary<Guid, (int Lines, int Minutes, decimal Value)> perMatter, IReadOnlyList<StoredGroup> groups)
    {
        if (groups.All(g => g.Key.Factor == 1m))
        {
            return perMatter;
        }

        var converted = groups.GroupBy(g => g.Key.MatterId).ToDictionary(g => g.Key, g => g.Sum(x => x.ValueSum * x.Key.Factor));
        return perMatter.ToDictionary(p => p.Key, p => (p.Value.Lines, p.Value.Minutes, converted.TryGetValue(p.Key, out var v) ? v : p.Value.Value));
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

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;

    /// <summary>
    /// What the arrangement's Pre-bills that weren't cancelled billed for a Minimum Period: its billable time lines (dated in the period,
    /// summed per Pre-bill and rounding group as the money function rounds them; a line marked non-billable on its Pre-bill is out of its
    /// totals, prebill-review §3.4), their minutes, and with the period's adjustment lines (dated its last day) the total. Read only when
    /// late entries exist: a few Pre-bills' lines, by index.
    /// </summary>
    private async Task<(decimal Hours, int Minutes, decimal Billed)> BilledForPeriodAsync(Guid arrangementId, MinimumPeriod period, PrebillLineKind adjustmentKind, CancellationToken ct)
    {
        var lines = await (
            from l in db.PrebillLines.AsNoTracking()
            join p in db.Prebills.AsNoTracking() on l.PrebillId equals p.Id
            where p.ArrangementId == arrangementId && p.State != PrebillState.Canceled
                && ((l.Kind == PrebillLineKind.Time && l.State == PrebillLineState.Billable && l.Day >= period.From && l.Day <= period.To) || (l.Kind == adjustmentKind && l.Day == period.To))
            select new { l.PrebillId, l.Kind, l.MatterId, l.BilledAsId, l.Rate, l.InvoiceCategoryId, l.RateCurrency, l.Factor, l.Value, l.Minutes })
            .ToListAsync(ct);
        var time = lines.Where(l => l.Kind == PrebillLineKind.Time).ToList();
        var hours = time.GroupBy(l => (l.PrebillId, l.MatterId, l.BilledAsId, l.Rate, l.InvoiceCategoryId, l.RateCurrency, l.Factor))
            .Sum(g => Money.Round(g.Sum(l => l.Value) * g.Key.Factor));
        var adjusted = lines.Where(l => l.Kind == adjustmentKind).Sum(l => l.Value);
        return (hours, time.Sum(l => l.Minutes ?? 0), hours + adjusted);
    }

    /// <summary>A Minimum Period's adjustment line on one Matter: a stable id from the period and the Matter.</summary>
    internal static Guid LineSource(Guid periodId, Guid matterId)
    {
        Span<byte> bytes = stackalloc byte[32];
        periodId.TryWriteBytes(bytes[..16]);
        matterId.TryWriteBytes(bytes[16..]);
        return new Guid(System.Security.Cryptography.SHA256.HashData(bytes)[..16]);
    }

    /// <summary>An instalment line's text (JSON): its number, reference period, base and corrected values, and how it was corrected.</summary>
    private static string InstalmentDetail(FixedFeeInstalment i, CorrectionTrace? correction) => correction is null
        ? Json(new { number = i.Number, reference = $"{i.ReferenceStart:yyyy-MM-dd}/{i.ReferenceEnd:yyyy-MM-dd}", baseValue = i.BaseValue, correctedValue = i.CorrectedValue, description = i.Description })
        : JsonSerializer.Serialize(new
        {
            number = i.Number,
            reference = $"{i.ReferenceStart:yyyy-MM-dd}/{i.ReferenceEnd:yyyy-MM-dd}",
            baseValue = i.BaseValue,
            correctedValue = i.CorrectedValue, // what the instalment held before this Pre-bill (a migrated value, or none): given back on cancel
            description = i.Description,
            correction,
        }, PeriodAdjustments.TraceOptions);

    /// <summary>
    /// Corrects each target (an instalment or a period, by id) from the arrangement's base date (billing-methods-m3b.md §3.3): by its
    /// Correction Index (one read of its values), or by its Exchange Rate pair (the base date's rate and each target day's). What it can't
    /// correct is a Billing Issue: <c>missing-correction-index</c> naming the index and months, or <c>missing-exchange-rate</c>.
    /// </summary>
    private async Task CorrectAsync(BillingArrangement a, List<(Guid Id, decimal Base, DateOnly Target, string Currency)> targets, Dictionary<Guid, CorrectionTrace> into,
        List<EmissionIssue> issues, Guid matter, DateOnly month, CancellationToken ct)
    {
        if (targets.Count == 0)
        {
            return;
        }

        var baseDate = a.FixedBaseDate!.Value;
        if (a.FixedCorrection == FixedFeeCorrection.Index)
        {
            var code = a.FixedCorrectionIndex!;
            var series = await services.GetRequiredService<ICorrectionIndexes>().SeriesAsync(code, IndexSeries.Month(baseDate), IndexSeries.Month(targets.Max(t => t.Target)), ct);
            if (series is null)
            {
                issues.Add(new(MissingCorrectionIndex, matter, month, 0, Json(new { index = code, months = Array.Empty<string>() })));
                return;
            }

            var missing = new SortedSet<DateOnly>();
            foreach (var t in targets)
            {
                var result = Correction.Apply(t.Base, baseDate, t.Target, a.FixedCorrectionPeriodicityMonths, series);
                if (result.Trace is { } trace)
                {
                    into[t.Id] = trace with { Currency = t.Currency };
                }
                else
                {
                    missing.UnionWith(result.MissingMonths);
                }
            }

            if (missing.Count > 0)
            {
                issues.Add(new(MissingCorrectionIndex, matter, month, 0, Json(new { index = series.Code, months = missing.Select(m => m.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture)) })));
            }

            return;
        }

        // By an Exchange Rate pair (SISJURI FAT_CORRECAOTABCONV): base × rate(target) / rate(base), each the rate of the day before (with
        // the look-back), exact days; a target after the day the unit runs isn't corrected yet (SISJURI corrects only to today or before).
        var (from, to) = (a.FixedCorrectionRateFrom!, a.FixedCorrectionRateTo!);
        var pair = $"{from}/{to}";
        var exchangeRates = services.GetRequiredService<IExchangeRates>();
        var atBase = await exchangeRates.RateForAsync(from, to, baseDate, ct);
        if (atBase.Found is not { } baseRate)
        {
            issues.Add(new(MissingExchangeRate, matter, month, 0, Json(new { from, to, date = atBase.WantedDate })));
            return;
        }

        var today = clock.Today;
        var atTargets = new Dictionary<DateOnly, RateLookup>();
        foreach (var t in targets)
        {
            if (t.Target > today)
            {
                into[t.Id] = Correction.ApplyRate(t.Base, baseDate, t.Target, pair, baseRate.Rate, baseRate.Rate) with { Currency = t.Currency };
                continue;
            }

            if (!atTargets.TryGetValue(t.Target, out var lookup))
            {
                atTargets[t.Target] = lookup = await exchangeRates.RateForAsync(from, to, t.Target, ct);
                if (lookup.Found is null)
                {
                    issues.Add(new(MissingExchangeRate, matter, month, 0, Json(new { from, to, date = lookup.WantedDate })));
                }
            }

            if (lookup.Found is { } targetRate)
            {
                into[t.Id] = Correction.ApplyRate(t.Base, baseDate, t.Target, pair, baseRate.Rate, targetRate.Rate) with { Currency = t.Currency };
            }
        }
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
