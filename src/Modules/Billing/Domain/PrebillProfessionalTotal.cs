namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// One section's billed time per billed-as Professional, Category, rate and exchange rate (docs/specs/prebill-review-ux-v2.md §3.1; LegalDesk 12
/// <c>FAT_PREFATURA_PROFISSIONAL</c>, one row per Pre-bill, Matter, Professional and rate): its lines, Billable and Worked Time, the Worked Time
/// of the lines valued at their rate, and the exact sum of the lines' values. Kept by difference under the section's lock, as the rounding
/// groups are, so the Profissionais view sums stored rows (≈ 25,000 at the target) and never reads the lines. Only billable lines of time
/// (Time and Time in a Fixed Fee) with a billed-as Professional are counted.
/// </summary>
public sealed class PrebillProfessionalTotal
{
    private PrebillProfessionalTotal()
    {
    }

    public Guid Id { get; private set; }

    public Guid PrebillId { get; private set; }

    /// <summary>Its section's position: a section's rows are read by <c>(prebill_id, matter_position)</c> under the section's lock.</summary>
    public int MatterPosition { get; private set; }

    public Guid BilledAsId { get; private set; }

    /// <summary>The lines' Category (their valuation's, frozen with it); null when the valuation had none.</summary>
    public Guid? CategoryId { get; private set; }

    public decimal? Rate { get; private set; }

    public string? RateCurrency { get; private set; }

    /// <summary>To the Pre-bill's currency; 1 in one currency.</summary>
    public decimal Factor { get; private set; }

    public int Lines { get; private set; }

    /// <summary>Σ Billable Time.</summary>
    public int Minutes { get; private set; }

    /// <summary>Σ Worked Time.</summary>
    public int WorkedMinutes { get; private set; }

    /// <summary>Σ Worked Time of the lines valued at their rate (Time); a fixed fee's consumed time is worth 0,00.</summary>
    public int PricedWorkedMinutes { get; private set; }

    /// <summary>Σ of the lines' values, exact (never rounded).</summary>
    public decimal ValueSum { get; private set; }

    public ProfessionalTotalKey Key => new(MatterPosition, BilledAsId, CategoryId, Rate, RateCurrency, Factor);

    internal static PrebillProfessionalTotal Create(Guid prebillId, ProfessionalTotalKey key, Guid id) => new()
    {
        Id = id,
        PrebillId = prebillId,
        MatterPosition = key.MatterPosition,
        BilledAsId = key.BilledAsId,
        CategoryId = key.CategoryId,
        Rate = key.Rate,
        RateCurrency = key.RateCurrency,
        Factor = key.Factor,
    };

    internal void Add(ProfessionalTotalDelta delta)
    {
        Lines += delta.Lines;
        Minutes += delta.Minutes;
        WorkedMinutes += delta.WorkedMinutes;
        PricedWorkedMinutes += delta.PricedWorkedMinutes;
        ValueSum += delta.Value;
    }
}

/// <summary>What a per-Professional total row is kept for: a section, a billed-as Professional, a Category, a rate and an exchange rate.</summary>
public readonly record struct ProfessionalTotalKey(int MatterPosition, Guid BilledAsId, Guid? CategoryId, decimal? Rate, string? RateCurrency, decimal Factor);

/// <summary>A line as the per-Professional totals count it.</summary>
public sealed record ProfessionalLine(ProfessionalTotalKey Key, int Minutes, int WorkedMinutes, int PricedWorkedMinutes, decimal Value)
{
    /// <summary>The line as counted now; null when it isn't (not billable, not time, no billed-as Professional).</summary>
    public static ProfessionalLine? Of(PrebillLine line) =>
        line.State != PrebillLineState.Billable || line.BilledAsId is not { } billedAs || line.Kind is not (PrebillLineKind.Time or PrebillLineKind.TimeInFixedFee)
            ? null
            : new(new(line.MatterPosition, billedAs, line.CategoryId, line.Rate, line.RateCurrency, line.Factor), line.Minutes ?? 0, line.WorkedMinutes ?? 0,
                line.Kind == PrebillLineKind.Time ? line.WorkedMinutes ?? 0 : 0, line.Value);
}

/// <summary>A row's change by an act.</summary>
public sealed record ProfessionalTotalDelta(ProfessionalTotalKey Key, int Lines, int Minutes, int WorkedMinutes, int PricedWorkedMinutes, decimal Value);

/// <summary>The per-Professional totals' arithmetic. Pure.</summary>
public static class ProfessionalTotals
{
    /// <summary>
    /// The difference an act makes: each line's old facts taken off its old row, its new facts added to its new one (null: not counted
    /// before, or after). Rows whose difference is nothing are left out.
    /// </summary>
    public static List<ProfessionalTotalDelta> Deltas(IEnumerable<(ProfessionalLine? Before, ProfessionalLine? After)> changes)
    {
        var sums = new Dictionary<ProfessionalTotalKey, (int Lines, int Minutes, int Worked, int Priced, decimal Value)>();
        var order = new List<ProfessionalTotalKey>();
        void Add(ProfessionalLine line, int sign)
        {
            if (!sums.TryGetValue(line.Key, out var acc))
            {
                order.Add(line.Key);
            }

            sums[line.Key] = (acc.Lines + sign, acc.Minutes + (sign * line.Minutes), acc.Worked + (sign * line.WorkedMinutes),
                acc.Priced + (sign * line.PricedWorkedMinutes), acc.Value + (sign * line.Value));
        }

        foreach (var (before, after) in changes)
        {
            if (before is not null)
            {
                Add(before, -1);
            }

            if (after is not null)
            {
                Add(after, 1);
            }
        }

        return [.. order.Where(k => sums[k] != default).Select(k => new ProfessionalTotalDelta(k, sums[k].Lines, sums[k].Minutes, sums[k].Worked, sums[k].Priced, sums[k].Value))];
    }
}
