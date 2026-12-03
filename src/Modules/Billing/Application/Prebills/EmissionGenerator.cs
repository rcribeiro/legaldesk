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
internal sealed class EmissionGenerator(
    BillingDbContext db, IPrebillItems items, IValuationReader valuationReader, IValuationReadiness readiness, PrebillHold hold, ITenantSettings settings, IMatterDirectory matters)
    : IPrebillGenerator
{
    public const int PageSize = 2000;

    /// <summary>How long the drain waits for valuation changes another worker holds before the unit gives up (<c>valuation-pending</c>).</summary>
    public static readonly TimeSpan ReadinessTimeout = TimeSpan.FromSeconds(30);

    public const string BillingMethodNotAvailable = "billing-method-not-available";
    public const string MinimumManyPeriods = "minimum-many-periods";
    public const string CapConsumptionUnknown = "cap-consumption-unknown";
    public const string ArrangementNotReady = "arrangement-not-ready";
    public const string FixedFeeIncomplete = "fixed-fee-incomplete";
    public const string InstalmentNotApproved = "instalment-not-approved";
    public const string MissingExchangeRate = "missing-exchange-rate";
    public const string RateTableCurrency = "rate-table-currency";

    /// <summary>The arrangement, or a Rate Table its Matters use, keeps a currency the Pre-load could only keep as a placeholder (<see cref="CurrencyCheck"/>).</summary>
    public const string CurrencyNotIso = BillingDataIssues.CurrencyNotIso;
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
        if (method is not (BillingMethod.Hourly or BillingMethod.HourlyOverallCap or BillingMethod.HourlyInvoiceCap or BillingMethod.FixedInstalments
                or BillingMethod.MinimumValue or BillingMethod.Mixed or BillingMethod.NoCharge)
            || (method is BillingMethod.FixedInstalments or BillingMethod.MinimumValue or BillingMethod.Mixed && arrangement.FixedCorrection != FixedFeeCorrection.None)) // correction: its own Spec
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
        var noCorrection = arrangement.FixedCorrection == FixedFeeCorrection.None;
        // Instalments: fixed by instalments and Misto's fixed part. Only the former's instalments take the time of their period.
        var fixedFee = method == BillingMethod.FixedInstalments && noCorrection;
        var instalmentsDue = method is BillingMethod.FixedInstalments or BillingMethod.Mixed && noCorrection;
        // Periods: Valor mínimo's Minimum Periods, Misto's Excess Periods (billing-methods-m3.md §3.2-3.3).
        var minimum = method is BillingMethod.MinimumValue or BillingMethod.Mixed && noCorrection;
        var mixed = method == BillingMethod.Mixed;
        var periodKind = mixed ? BillingPeriodKind.Excess : BillingPeriodKind.Minimum;
        var adjustmentKind = mixed ? PrebillLineKind.ExcessAllowance : PrebillLineKind.MinimumAdjustment;
        var periodMonths = mixed ? arrangement.ExcessFrequencyMonths : arrangement.FixedPeriodicityMonths;
        var termsComplete = mixed ? arrangement.Excess.Complete : arrangement.Minimum.Complete && arrangement.FixedBaseValue is not null;
        MinimumResult Bill(decimal hours, int minutes) => mixed
            ? ExcessFee.Compute(arrangement.Excess, hours, minutes)
            : MinimumFee.Compute(arrangement.Minimum, arrangement.FixedBaseValue!.Value, hours, minutes);
        var blocked = issues.Count > 0; // a gate failed: the causes below are still collected, nothing is built

        // 3c. Caps (billing-methods-m3.md §3.4-3.5): the arrangement's running amounts, read under its lock (the unit took the row), so two
        //     units never consume the same remaining. The money function applies them; the unit writes the Cap Ledger.
        MathCap? cap = null;
        if (method is BillingMethod.HourlyOverallCap or BillingMethod.HourlyInvoiceCap)
        {
            var capCurrency = arrangement.CapCurrency ?? arrangement.Currency;
            if (!string.Equals(capCurrency, arrangement.Currency, StringComparison.Ordinal))
            {
                issues.Add(new(MissingExchangeRate, firstMatter, month, 0, Json(new { from = capCurrency, to = arrangement.Currency })));
            }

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

            if (arrangement.FixedCurrency is { } fixedCurrency && !string.Equals(fixedCurrency, arrangement.Currency, StringComparison.Ordinal))
            {
                issues.Add(new(MissingExchangeRate, firstMatter, month, 0, Json(new { from = fixedCurrency, to = arrangement.Currency })));
            }
        }

        // Per Minimum Period: its time per rounding group (as the money function rounds it) and minutes, and the hours per Matter.
        var periodGroups = new Dictionary<int, Dictionary<(Guid, Guid, decimal, string?, string), decimal>>();
        var periodMinutes = new Dictionary<int, int>();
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
            var page = await items.PageTimeAsync(readRanges, after, PageSize, input.Transaction, ct);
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
                        kept?.Rate, kept?.Currency, item.BilledAsProfessionalId, kept?.CategoryId, kept?.InvoiceCategoryId, null, kept?.Fingerprint, ReviewState(item)));
                    BilledIn(monthsByMatter, item.MatterId, item.WorkedOn);
                    versions.Add(new PrebillItemVersion(item.Id, item.Version));
                    continue;
                }

                var period = minimum ? PeriodOf(item.WorkedOn) : -1;
                if (minimum && period < 0)
                {
                    continue; // not in a period this Pre-bill bills: stays Unbilled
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

                // A minimum's time is rounded per period, so each period's hours are what the money function bills for it (spec §3.3).
                var mathLine = valued.ToMathLine(item.BilledAsProfessionalId, arrangement.Currency, Months.Start(item.WorkedOn))
                    with
                { RoundingPeriod = period >= 0 ? minimumPeriods[period].Period.From : null };
                list.Add(mathLine);
                versions.Add(new PrebillItemVersion(item.Id, item.Version));
                if (period >= 0)
                {
                    var groups = periodGroups.TryGetValue(period, out var g) ? g : periodGroups[period] = new();
                    var key = (item.MatterId, mathLine.BilledAs, mathLine.Rate, mathLine.InvoiceCategory, mathLine.RateCurrency);
                    groups[key] = groups.GetValueOrDefault(key) + mathLine.Value;
                    periodMinutes[period] = periodMinutes.GetValueOrDefault(period) + item.BillableMinutes;
                }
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

        // No fees: nothing to bill, unless a per-invoice cap has a Carried Balance to draw (SISJURI offers such Casos without time,
        // ATU:4797-4854): then the Pre-bill draws it on the lead Matter.
        var drawOnly = draftLines.Count == 0 && instalments.Count == 0 && !minimumPeriods.Any(p => !p.Late);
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
        var adjustments = new List<InstalmentAmount>();
        var draftPeriods = new List<PrebillDraftPeriod>();
        for (var k = 0; k < minimumPeriods.Count; k++)
        {
            var (period, id, exists, late) = minimumPeriods[k];
            if (late && !periodGroups.ContainsKey(k))
            {
                continue; // a billed period with no late entry: nothing to bill
            }

            // Per Matter, its hours as rounded groups (in Matter code order: Spread gives ties to the earliest part).
            var byMatter = periodGroups.TryGetValue(k, out var groups)
                ? groups.GroupBy(g => g.Key.Item1).Select(g => (Matter: g.Key, Hours: g.Sum(x => Money.Round(x.Value))))
                    .OrderBy(x => periodCodes.GetValueOrDefault(x.Matter) ?? "", StringComparer.Ordinal).ThenBy(x => x.Matter).ToList()
                : [];
            var hours = byMatter.Sum(x => x.Hours);
            MinimumResult computed;
            decimal adjustment;
            if (late)
            {
                // 5c. Late entries: the period recomputed with them, against what its earlier Pre-bills (not cancelled) billed for it;
                //     they bill the difference, never below zero (BA §4.2). The adjustment takes their hours to that difference.
                var before = await BilledForPeriodAsync(arrangement.Id, period, adjustmentKind, ct);
                computed = Bill(before.Hours + hours, before.Minutes + periodMinutes.GetValueOrDefault(k));
                adjustment = Math.Max(computed.Billed - before.Billed, 0m) - hours;
            }
            else
            {
                computed = Bill(hours, periodMinutes.GetValueOrDefault(k));
                adjustment = computed.Adjustment;
                draftPeriods.Add(new PrebillDraftPeriod(id, exists, periodKind, period.From, period.To, computed.Billed));
            }

            if (adjustment == 0m)
            {
                continue;
            }

            foreach (var (matterId, part) in MinimumFee.Spread(adjustment, byMatter, leadMatter))
            {
                adjustments.Add(new InstalmentAmount(matterId, part, period.From));
                BilledIn(monthsByMatter, matterId, period.From);
                // One line per period and Matter: its source id is derived from both (a Pre-bill's line sources are unique).
                draftLines.Add(new PrebillDraftLine(adjustmentKind, LineSource(id, matterId), matterId, period.To, part,
                    Instalment: mixed
                        ? Json(new
                        {
                            period = $"{period.From:yyyy-MM-dd}/{period.To:yyyy-MM-dd}",
                            periodId = id,
                            late,
                            allowanceKind = arrangement.Excess.AllowanceKind?.ToString(),
                            allowance = computed.Minimum,
                            hours = computed.Hours,
                            excess = computed.Billed,
                            allowanceHours = arrangement.Excess.AllowanceHours,
                        })
                        : Json(new
                        {
                            period = $"{period.From:yyyy-MM-dd}/{period.To:yyyy-MM-dd}",
                            periodId = id,
                            late,
                            variant = arrangement.Minimum.Variant?.ToString(),
                            minimum = computed.Minimum,
                            hours = computed.Hours,
                            discountPercent = arrangement.Minimum.DiscountPercent,
                            allowanceHours = arrangement.Minimum.AllowanceHours,
                        })));
            }
        }

        // 6. The money function (spec §3.6), Matters in Matter code order.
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

        var inForce = PrebillInputBuilder.Discounts(arrangement, timeMonths);
        var discounts = inForce.Terms;
        var mathInput = PrebillInputBuilder.Build(arrangement, inForce, PrebillInputBuilder.MatterDiscounts(arrangement, monthsByMatter), matterCodes, mathLines,
            instalments.Select(i => new InstalmentAmount(i.MatterId, Amount(i), Months.Start(i.ReferenceStart))).ToList(), lineMatters, adjustments) with
        { Cap = cap };
        var ordered = mathInput.Matters.Select(m => m.MatterId).ToList();
        var payors = arrangement.PayorsInOrder();
        var result = PrebillMath.Compute(mathInput);
        if (result.Issues.Count > 0)
        {
            var billable = versions.Count;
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
        draftLines.AddRange(instalments.Select(i => new PrebillDraftLine(PrebillLineKind.Instalment, i.Id, i.MatterId, i.DueDate, Amount(i),
            Instalment: Json(new { number = i.Number, reference = $"{i.ReferenceStart:yyyy-MM-dd}/{i.ReferenceEnd:yyyy-MM-dd}", baseValue = i.BaseValue, correctedValue = i.CorrectedValue, description = i.Description }))));
        var labels = discounts.ToDictionary(d => d.Id.ToString(), d => Label(d, arrangement.InvoiceLanguage));
        var draftDiscounts = result.Discounts.Select(d => new PrebillDraftDiscount(
            d.MatterId, d.PayorId, d.Source.ToString().ToLowerInvariant(), d.DiscountId is { } id && Guid.TryParse(id, out var g) ? g : null,
            d.DiscountId is { } key && labels.TryGetValue(key, out var label) ? label : d.Source.ToString(), d.Percent, d.Base, d.Amount,
            d.DiscountId is { } k2 && discounts.FirstOrDefault(x => x.Id.ToString() == k2) is { } source ? source.Itemise : true, d.Order, d.Month)).ToList();
        // The caps' lines (billing-methods-m3.md §3.4-3.5): one per kind and Matter, dated the batch's "to", its source derived from a
        // fresh id per kind and the Matter (a Pre-bill's line sources are unique); what they move goes to the Cap Ledger in the unit.
        var capMoves = new List<PrebillDraftCapMove>();
        if (result.Cap is { } capped)
        {
            var sources = new Dictionary<CapLineKind, Guid>();
            foreach (var line in capped.Lines)
            {
                var source = sources.TryGetValue(line.Kind, out var s) ? s : sources[line.Kind] = Guid.CreateVersion7();
                draftLines.Add(new PrebillDraftLine(LineKind(line.Kind), LineSource(source, line.MatterId), line.MatterId, batch.FeesTo, line.Amount,
                    Instalment: Json(new
                    {
                        fees = capped.Fees,
                        invoiceCap = cap!.InvoiceCap,
                        carriedBefore = cap.Carried,
                        overallCap = arrangement.CapOverallAmount,
                        remainingBefore = cap.Remaining,
                    })));
            }

            var capCurrency = arrangement.CapCurrency ?? arrangement.Currency;
            if (capped.Reserve != 0m)
            {
                capMoves.Add(new(CapLedgerKind.Reserve, capped.Reserve, capCurrency));
            }

            if (capped.Carry != 0m)
            {
                capMoves.Add(new(CapLedgerKind.Carry, capped.Carry, capCurrency));
            }

            if (capped.Draw != 0m)
            {
                capMoves.Add(new(CapLedgerKind.Draw, -capped.Draw, capCurrency));
            }
        }

        var payorPosition = payors.Select((p, n) => (p.Id, n + 1)).ToDictionary(x => x.Id, x => x.Item2);
        var payorAmounts = result.Payors.Select(p => new PrebillDraftPayorAmount(p.PayorId, payorPosition[p.PayorId], p.MatterId, nameof(ItemKind.Fees), p.Gross, p.Discounts)).ToList();
        return new PrebillGenerated(new PrebillDraft(
            arrangement.Currency, PrebillSnapshot.Of(arrangement, input.FeeType, discounts, batch.FeesFrom, batch.FeesTo), PrebillMath.Version, sections, draftLines, draftDiscounts, payorAmounts, versions,
            Instalments: [.. instalments.Select(i => new PrebillItemVersion(i.Id, i.Version))], Periods: draftPeriods, CapMoves: capMoves));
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
    /// What the arrangement's Pre-bills that weren't cancelled billed for a Minimum Period: its time lines (dated in the period, summed
    /// per Pre-bill and rounding group as the money function rounds them), their minutes, and with the period's adjustment lines (dated
    /// its last day) the total. Read only when late entries exist: a few Pre-bills' lines, by index.
    /// </summary>
    private async Task<(decimal Hours, int Minutes, decimal Billed)> BilledForPeriodAsync(Guid arrangementId, MinimumPeriod period, PrebillLineKind adjustmentKind, CancellationToken ct)
    {
        var lines = await (
            from l in db.PrebillLines.AsNoTracking()
            join p in db.Prebills.AsNoTracking() on l.PrebillId equals p.Id
            where p.ArrangementId == arrangementId && p.State != PrebillState.Canceled
                && ((l.Kind == PrebillLineKind.Time && l.Day >= period.From && l.Day <= period.To) || (l.Kind == adjustmentKind && l.Day == period.To))
            select new { l.PrebillId, l.Kind, l.MatterId, l.BilledAsId, l.Rate, l.InvoiceCategoryId, l.RateCurrency, l.Factor, l.Value, l.Minutes })
            .ToListAsync(ct);
        var time = lines.Where(l => l.Kind == PrebillLineKind.Time).ToList();
        var hours = time.GroupBy(l => (l.PrebillId, l.MatterId, l.BilledAsId, l.Rate, l.InvoiceCategoryId, l.RateCurrency, l.Factor))
            .Sum(g => Money.Round(g.Sum(l => l.Value) * g.Key.Factor));
        var adjusted = lines.Where(l => l.Kind == adjustmentKind).Sum(l => l.Value);
        return (hours, time.Sum(l => l.Minutes ?? 0), hours + adjusted);
    }

    private static PrebillLineKind LineKind(CapLineKind kind) => kind switch
    {
        CapLineKind.InvoiceCapExcess => PrebillLineKind.InvoiceCapExcess,
        CapLineKind.CarriedBalanceDraw => PrebillLineKind.CarriedBalanceDraw,
        _ => PrebillLineKind.OverallCapExcess,
    };

    /// <summary>A Minimum Period's adjustment line on one Matter: a stable id from the period and the Matter.</summary>
    internal static Guid LineSource(Guid periodId, Guid matterId)
    {
        Span<byte> bytes = stackalloc byte[32];
        periodId.TryWriteBytes(bytes[..16]);
        matterId.TryWriteBytes(bytes[16..]);
        return new Guid(System.Security.Cryptography.SHA256.HashData(bytes)[..16]);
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
