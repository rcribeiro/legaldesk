namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// The Pre-bill Parity Run's classifier (docs/specs/prebill-emission.md §7, §7.1): pure, decimal only. A legacy pre-bill (open or
/// invoiced) is compared with two computations of the one money function on the same replayed items and the legacy terms:
/// <c>Replayed</c> uses the legacy line values and isolates the arithmetic (grouping, rounding, discounts, Payor split); <c>Ours</c>
/// uses the platform's valuations and adds the valuation differences, each already classified by the valuation Parity Run.
/// </summary>
public static class PrebillParity
{
    /// <summary>At most this many differing lines are kept per unit; the rest are counted.</summary>
    public const int LinesKept = 200;

    public static ParityResult Classify(ParityUnit unit, PrebillMathResult replayed, PrebillMathResult ours)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(replayed);
        ArgumentNullException.ThrowIfNull(ours);
        var amounts = Amounts(unit, ours);
        var lines = unit.Lines.Where(l => l.EntryId is null || l.OurValue != l.LegacyValue).ToList();
        var kept = lines.Take(LinesKept).Select(l => new ParityLineRow(l.LegacyId, l.EntryId, l.MatterId, l.LegacyValue, l.OurValue,
            l.EntryId is null ? PrebillParityOutcome.ItemMissing : l.ValuationOutcome ?? PrebillParityOutcome.Differs)).ToList();
        ParityResult Result(string outcome, string? reason = null) =>
            new(outcome, reason, amounts, kept, lines.Count, unit.Total, ours.Totals.Net);

        if (unit.OutOfScope is { } why)
        {
            return Result(PrebillParityOutcome.OutOfScope, why);
        }

        if (unit.Lines.Any(l => l.EntryId is null))
        {
            return Result(PrebillParityOutcome.ItemMissing);
        }

        if (unit.ReviewEditNotSynced)
        {
            return Result(PrebillParityOutcome.ReviewEditNotSynced);
        }

        var arithmetic = Arithmetic(unit, replayed);
        var valuationDiffers = lines.Count > 0 || !SameAmounts(replayed, ours);
        if (!valuationDiffers)
        {
            return Result(arithmetic);
        }

        if (lines.Count == 0)
        {
            // Our amounts moved with no line value changed: nothing explains it.
            return Result(PrebillParityOutcome.Differs);
        }

        // The rest of the difference is the lines' values: explained when every differing line's valuation outcome is.
        var flaggedLine = lines.Any(l => l.ValuationOutcome is null || !PrebillParityOutcome.ExplainedValuation.Contains(l.ValuationOutcome));
        if (arithmetic == PrebillParityOutcome.Equal)
        {
            return Result(flaggedLine ? PrebillParityOutcome.ValuationFlagged : PrebillParityOutcome.ValuationExplained);
        }

        return Result(flaggedLine && !PrebillParityOutcome.Flagged.Contains(arithmetic) ? PrebillParityOutcome.ValuationFlagged : arithmetic);
    }

    /// <summary>The legacy against the function on the legacy values: the first outcome that applies (§7's table).</summary>
    internal static string Arithmetic(ParityUnit unit, PrebillMathResult replayed)
    {
        var timeDiffers = false;
        var capsDiffer = false;
        var spreadDiffers = false;
        var spreadWithinCent = true;
        foreach (var legacy in unit.Matters)
        {
            var mine = replayed.Matters.FirstOrDefault(m => m.MatterId == legacy.MatterId);
            var time = mine?.Time ?? 0m;
            var instalments = mine?.Instalments ?? 0m;
            timeDiffers |= time != legacy.Time || instalments != legacy.Instalments;
            capsDiffer |= (mine?.Caps ?? 0m) != legacy.Caps;
            var spread = replayed.Discounts.Where(d => d.MatterId == legacy.MatterId && d.Source == DiscountSource.Invoice).Sum(d => d.Amount);
            if (spread != legacy.SpreadDiscount)
            {
                spreadDiffers = true;
                spreadWithinCent &= Math.Abs(spread - legacy.SpreadDiscount) <= 0.01m;
            }
        }

        var standard = replayed.Discounts.Where(d => d.Source != DiscountSource.Invoice).Sum(d => d.Amount);
        var standardDiffers = standard != unit.StandardDiscount;
        var payorDiffs = PayorDifferences(unit, replayed);
        var payorDiffers = payorDiffs.Count > 0;

        // The unit's own total too: an open pre-bill whose VALOR_FAT_H isn't Σ VALOR_H of its Casos is not equal.
        if (!timeDiffers && !capsDiffer && !spreadDiffers && !standardDiffers && !payorDiffers && unit.Total == replayed.Totals.Net)
        {
            return PrebillParityOutcome.Equal;
        }

        if (unit.TypedTotal is { } original && original == replayed.Totals.Gross)
        {
            // The operator typed the fees over SISJURI's own computation, which ours equals.
            return PrebillParityOutcome.LegacyValueTyped;
        }

        if (timeDiffers)
        {
            // Same line values and still another time amount: SISJURI grouped or rounded on a key we don't share.
            return unit.Lines.All(l => l.EntryId is not null) ? PrebillParityOutcome.GroupDiffers : PrebillParityOutcome.Differs;
        }

        // The caps cut or drew the same in total but not per Matter: SISJURI caps each Caso's own fees (OBJ:12882-12907, FNLIMITE per
        // Caso), the platform the arrangement's Pre-bill and spreads by fees (billing-methods-m3.md §3.4-3.5, §7 question 7).
        if (capsDiffer)
        {
            var legacyCaps = unit.Matters.Sum(m => m.Caps);
            var ourCaps = replayed.Matters.Sum(m => m.Caps);
            return legacyCaps == ourCaps && unit.Matters.Count(m => m.Caps != 0m || replayed.Matters.Any(r => r.MatterId == m.MatterId && r.Caps != 0m)) > 1
                ? PrebillParityOutcome.CapPerCaso
                : PrebillParityOutcome.Differs;
        }

        // Only the Payors differ, each by a cent, and the unit's total is ours: SISJURI rounded each share on its own (§7).
        if (!spreadDiffers && !standardDiffers && payorDiffs.All(d => d <= 0.01m) && unit.Total == replayed.Totals.Net)
        {
            return PrebillParityOutcome.PayorCent;
        }

        // TODO(v1.1, docs/specs/prebill-emission.md §7.1): the run replays Σ DESCONTO2, not the typed invoice discount
        // (RCR.FILA_IMPRESSAO.DESCONTOH), so it can't tell SISJURI's lost remainder from any other cent yet. Until the Pre-load reads
        // DESCONTOH and sets InvoiceDiscountReplayed, the case is `differs`; then declare prebill-discount-remainder again.
        if (unit.InvoiceDiscountReplayed && spreadDiffers && spreadWithinCent && !standardDiffers && payorDiffs.All(d => d <= 0.01m))
        {
            return PrebillParityOutcome.DiscountRemainder;
        }

        // The legacy standard discount is a clean percentage of the fees other than the Caso's today (§7.1): the terms changed since.
        if (standardDiffers && !spreadDiffers && unit.ImpliedStandardPercentDiffers)
        {
            return PrebillParityOutcome.TermsChanged;
        }

        return PrebillParityOutcome.Differs;
    }

    /// <summary>
    /// The absolute differences of the Payors' gross and discounts (only those that differ). Invoiced units carry SISJURI's
    /// real Payor invoices; open ones its formula, <c>round(amount × share / 100, 2)</c> (OBJ:14673-14681), predicted here.
    /// </summary>
    internal static List<decimal> PayorDifferences(ParityUnit unit, PrebillMathResult result)
    {
        var diffs = new List<decimal>();
        for (var i = 0; i < unit.Payors.Count; i++)
        {
            var (gross, discounts) = LegacyPayor(unit, i);
            var id = PayorId(i);
            var ourGross = result.Payors.Where(p => p.PayorId == id).Sum(p => p.Gross);
            var ourDiscounts = result.Payors.Where(p => p.PayorId == id).Sum(p => p.Discounts);
            if (gross != ourGross)
            {
                diffs.Add(Math.Abs(gross - ourGross));
            }

            if (discounts != ourDiscounts)
            {
                diffs.Add(Math.Abs(discounts - ourDiscounts));
            }
        }

        return diffs;
    }

    /// <summary>The Payor's legacy gross and discounts: its invoice's, or SISJURI's formula on the pre-bill's amounts.</summary>
    internal static (decimal Gross, decimal Discounts) LegacyPayor(ParityUnit unit, int index)
    {
        var payor = unit.Payors[index];
        if (payor.Gross is { } gross)
        {
            return (gross, payor.Discounts ?? 0m);
        }

        var predictedGross = unit.Matters.Sum(m => Money.Round((m.Time + m.Instalments + m.Caps) * payor.Share / 100m));
        var predictedDiscounts = Money.Round((unit.StandardDiscount + unit.Matters.Sum(m => m.SpreadDiscount)) * payor.Share / 100m);
        return (predictedGross, predictedDiscounts);
    }

    /// <summary>
    /// The standard discount's percentage of the fees when it is a clean one, else null (§7.1, <c>terms-changed</c>): at most one
    /// decimal, giving the amount back to the cent, on fees of at least <see cref="CleanPercentMinimumFees"/>. On smaller fees almost
    /// any amount is some two-decimal percentage (each 0.01% step is under a cent), so a match would say nothing about the terms;
    /// from 1,000 a 0.1% step is at least 1.00, so an arbitrary amount lands on one by chance about once in a hundred.
    /// </summary>
    public static decimal? CleanPercent(decimal fees, decimal standardDiscount)
    {
        if (fees < CleanPercentMinimumFees)
        {
            return null;
        }

        var percent = Math.Round(standardDiscount * 100m / fees, 1, MidpointRounding.AwayFromZero);
        return Money.Round(fees * percent / 100m) == standardDiscount ? percent : null;
    }

    /// <summary>The smallest fees on which <see cref="CleanPercent"/> trusts an implied percentage.</summary>
    public const decimal CleanPercentMinimumFees = 1000m;

    /// <summary>The id the run gives the unit's i-th legacy Payor in the function's input (a legacy pre-bill's Payors are no records of ours).</summary>
    public static Guid PayorId(int index) => new(index + 1, 0, 0, new byte[8]);

    private static bool SameAmounts(PrebillMathResult a, PrebillMathResult b) =>
        a.Totals == b.Totals && a.Matters.SequenceEqual(b.Matters) && a.Payors.SequenceEqual(b.Payors);

    private static List<ParityAmountRow> Amounts(ParityUnit unit, PrebillMathResult ours)
    {
        var rows = new List<ParityAmountRow>(unit.Matters.Count + unit.Payors.Count);
        foreach (var legacy in unit.Matters)
        {
            var mine = ours.Matters.FirstOrDefault(m => m.MatterId == legacy.MatterId);
            var discounts = ours.Discounts.Where(d => d.MatterId == legacy.MatterId).Sum(d => d.Amount);
            rows.Add(new(ParityLevel.Matter, legacy.Code, legacy.MatterId, legacy.Time + legacy.Instalments + legacy.Caps, mine?.Gross ?? 0m,
                legacy.SpreadDiscount, discounts, Predicted: false));
        }

        for (var i = 0; i < unit.Payors.Count; i++)
        {
            var (gross, discounts) = LegacyPayor(unit, i);
            var id = PayorId(i);
            rows.Add(new(ParityLevel.Payor, unit.Payors[i].LegacyKey, null, gross, ours.Payors.Where(p => p.PayorId == id).Sum(p => p.Gross),
                discounts, ours.Payors.Where(p => p.PayorId == id).Sum(p => p.Discounts), Predicted: unit.Payors[i].Gross is null));
        }

        return rows;
    }
}

public enum ParityUnitKind
{
    /// <summary>A pre-bill open at the run: the truth is the pre-bill itself.</summary>
    Open,

    /// <summary>A pre-bill (or fixed group) invoiced in the run's months: the truth is its Payor invoices.</summary>
    Invoiced,
}

public enum ParityLevel
{
    Matter,
    Payor,
}

/// <summary>A replayed item: the legacy line and the migrated Time Entry it maps to (null when none was migrated).</summary>
/// <param name="ValuationOutcome">The entry's outcome in the valuation Parity Run of the same Pre-load, when its value differs.</param>
public sealed record ParityLine(string LegacyId, Guid? EntryId, Guid MatterId, decimal LegacyValue, decimal? OurValue, string? ValuationOutcome);

/// <summary>A Matter of the legacy unit: its time value, instalments and spread invoice discount (SISJURI's <c>VALOR_H</c>, fixed value, <c>DESCONTO2</c>).</summary>
/// <param name="Caps">What the caps did to its fees (signed: <c>VALORUTILFAT − SALDOFATPROXFAT − DESCONTO</c>; billing-methods-m3.md §6).</param>
public sealed record ParityMatter(Guid MatterId, string Code, decimal Time, decimal Instalments, decimal SpreadDiscount, decimal Caps = 0m);

/// <summary>A legacy Payor: its share and, for an invoiced unit, its invoice's fees and discount (null on an open pre-bill).</summary>
public sealed record ParityPayor(string LegacyKey, decimal Share, decimal? Gross = null, decimal? Discounts = null);

/// <param name="StandardDiscount">The legacy standard discount of the unit (<c>PRE_FATURA.DESCONTO</c>, or the invoices' less the spread part).</param>
/// <param name="Total">The pre-bill's own net total (<c>VALOR_FAT_H − DESCONTO − Σ DESCONTO2</c>), for open and invoiced units alike.</param>
/// <param name="TypedTotal">When the operator typed the fees on the print queue: SISJURI's computed value (<c>VALOR_FAT_H_ORIG</c>).</param>
/// <param name="ImpliedStandardPercentDiffers">The legacy standard discount over the fees billed is a clean percentage
/// (<see cref="PrebillParity.CleanPercent"/>) and it differs from the Caso's current one: the terms changed since (§7.1).</param>
/// <param name="InvoiceDiscountReplayed">The run replayed the typed invoice discount (v1.1, <c>RCR.FILA_IMPRESSAO.DESCONTOH</c>), so a spread
/// discount a cent off can be <c>discount-remainder</c>; false in v1, where that case is <c>differs</c>.</param>
/// <param name="OutOfScope">The reason the unit holds a method or part the run doesn't compute; null when in scope.</param>
public sealed record ParityUnit(
    string Key, ParityUnitKind Kind, IReadOnlyList<ParityMatter> Matters, IReadOnlyList<ParityLine> Lines, IReadOnlyList<ParityPayor> Payors,
    decimal StandardDiscount, decimal Total, decimal? TypedTotal = null, bool ImpliedStandardPercentDiffers = false, bool ReviewEditNotSynced = false,
    string? OutOfScope = null, bool InvoiceDiscountReplayed = false);

/// <param name="Predicted">The legacy side is SISJURI's formula on an open pre-bill, not an issued invoice.</param>
public sealed record ParityAmountRow(
    ParityLevel Level, string LegacyKey, Guid? MatterId, decimal LegacyGross, decimal OurGross, decimal LegacyDiscounts, decimal OurDiscounts, bool Predicted);

public sealed record ParityLineRow(string LegacyId, Guid? EntryId, Guid MatterId, decimal LegacyValue, decimal? OurValue, string Outcome);

public sealed record ParityResult(
    string Outcome, string? Reason, IReadOnlyList<ParityAmountRow> Amounts, IReadOnlyList<ParityLineRow> Lines, int DifferingLines,
    decimal LegacyTotal, decimal OurTotal);

/// <summary>The Pre-bill Parity Run's outcomes (spec §7, §7.1), as stored and reported.</summary>
public static class PrebillParityOutcome
{
    public const string Equal = "equal";
    public const string OutOfScope = "out-of-scope";
    public const string ItemMissing = "prebill-item-missing";
    public const string ReviewEditNotSynced = "prebill-review-edit-not-synced";
    public const string PayorCent = "prebill-payor-cent";
    public const string DiscountRemainder = "prebill-discount-remainder";
    public const string LegacyValueTyped = "prebill-legacy-value-typed";
    public const string TermsChanged = "prebill-terms-changed";
    public const string ValuationExplained = "prebill-valuation-explained";
    public const string ValuationFlagged = "prebill-valuation-flagged";
    public const string GroupDiffers = "prebill-group-differs";

    /// <summary>A capped unit whose caps cut or drew the same total as SISJURI, split otherwise over its Matters (SISJURI caps each Caso).</summary>
    public const string CapPerCaso = "prebill-cap-per-caso";
    public const string Differs = "prebill-differs";

    /// <summary>
    /// An instalment on an arrangement that corrects by an index: SISJURI billed the base or the stored value nobody updated, ours is the
    /// terms' (billing-methods-m3b.md §6.3, the spec's "correction-automatic"; declared as an Intentional Divergence under this code). Any
    /// other amount SISJURI billed stays <see cref="Differs"/>.
    /// </summary>
    public const string CorrectionNotApplied = "prebill-correction-not-applied";

    /// <summary>
    /// A month the correction needs has no value (SISJURI counted it as 0 %, emission raises the Billing Issue <c>missing-correction-index</c>)
    /// and SISJURI billed the base or the stored value.
    /// </summary>
    public const string CorrectionMissingMonth = "prebill-correction-missing-month";

    /// <summary>Differences nobody explained: listed for the Tenant to review before accepting the Pre-load.</summary>
    public static readonly IReadOnlySet<string> Flagged = new HashSet<string>(StringComparer.Ordinal)
    {
        ItemMissing, ReviewEditNotSynced, ValuationFlagged, GroupDiffers, Differs,
    };

    /// <summary>The valuation Parity Run's explained outcomes (Intentional Divergences there): a line with one is explained here.</summary>
    public static readonly IReadOnlySet<string> ExplainedValuation = new HashSet<string>(StringComparer.Ordinal)
    {
        "valuation-rounding", "valuation-legacy-zero", "valuation-personal-rate-category", "valuation-billed-kept",
        CorrectionNotApplied, CorrectionMissingMonth,
    };
}
