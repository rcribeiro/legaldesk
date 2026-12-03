namespace LegalDesk.Modules.TimeExpense.Contracts;

/// <summary>
/// The one set of rules for time arithmetic (ADR-0044), shared by every module that reads Time Entries (valuation, pre-bills,
/// reports) and mirrored in the browser by <c>web/src/features/time-entries/duration.ts</c>. Both run the cases in
/// <c>tests/conformance/durations.json</c>. Integer and <see cref="decimal"/> arithmetic only, never floating point.
/// </summary>
public static class Durations
{
    /// <summary>Decimal places of Decimal Hours (glossary): hundredths of an hour, as LegalDesk 12's reports show them.</summary>
    public const int DecimalHoursPlaces = 2;

    /// <summary>
    /// Rounds a time up to the next multiple of the Billing Increment (glossary): 61 minutes become 70 with an increment of 10,
    /// 60 stay 60. Zero or less is returned as it is (the caller refuses it).
    /// </summary>
    public static int RoundUp(int minutes, int incrementMinutes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(incrementMinutes, 1);
        return minutes <= 0 ? minutes : (minutes + incrementMinutes - 1) / incrementMinutes * incrementMinutes;
    }

    /// <summary>A day has 24 hours: neither Worked Time nor Billable Time of one entry exceeds it (LegalDesk 12 RN-187).</summary>
    public const int MinutesPerDay = 24 * 60;

    /// <summary>
    /// Billable Time (glossary) from the minutes a reviewer typed: rounded up to the Billing Increment like Worked Time, but 0 is
    /// kept (bill nothing) and more than the Worked Time is allowed (ADR-0053 §1). Null when out of range: negative, or more than
    /// <see cref="MinutesPerDay"/> after rounding (1,439 minutes with an increment of 7 round to 1,442).
    /// </summary>
    public static int? BillableMinutes(int minutes, int incrementMinutes)
    {
        var rounded = RoundUp(minutes, incrementMinutes);
        return rounded is >= 0 and <= MinutesPerDay ? rounded : null;
    }

    /// <summary>
    /// Productive Time (glossary) from the minutes a reviewer typed, on an entry of <paramref name="workedMinutes"/>: rounded up to
    /// the Billing Increment, 0 kept, and never above the Worked Time (docs/specs/prebill-review.md §3.11; LegalDesk 12
    /// <c>ValidaHoraProdutiva</c>). A typed time within the Worked Time that rounds above it is the Worked Time (a migrated entry's
    /// Worked Time may not be a multiple of the increment). Null when negative or above the Worked Time.
    /// </summary>
    public static int? ProductiveMinutes(int minutes, int incrementMinutes, int workedMinutes)
    {
        if (minutes < 0 || minutes > workedMinutes)
        {
            return null;
        }

        return Math.Min(RoundUp(minutes, incrementMinutes), workedMinutes);
    }

    /// <summary>
    /// Decimal Hours (glossary) of a number of minutes: minutes / 60, rounded to two decimal places, halves away from zero
    /// (Oracle <c>ROUND(x, 2)</c>; LegalDesk 12 reports compute <c>ROUND(SUM(minutes) / 60, 2)</c>). 10 minutes are 0.17 h,
    /// 90 are 1.50 h. Convert a <b>total</b> of minutes: summing converted values adds rounding errors (6 × 0.17 ≠ 1.00).
    /// Money is computed from minutes, never from rounded hours.
    /// </summary>
    public static decimal ToDecimalHours(long minutes)
    {
        var magnitude = Math.Abs(minutes) * 100; // hundredths of an hour, times 60
        var hundredths = magnitude / 60 + (magnitude % 60 * 2 >= 60 ? 1 : 0);
        return Math.Sign(minutes) * hundredths * 0.01m; // always two decimal places: 90 → 1.50, 0 → 0.00
    }

    /// <summary>
    /// Minutes in a number of decimal hours, to the nearest whole minute, halves away from zero: 1.5 h is 90 minutes, 0.333 h
    /// is 20 (19.98), 0.0083 h is 0 (0.498). Negative values keep their sign.
    /// </summary>
    public static long FromDecimalHours(decimal hours) => (long)Math.Round(hours * 60m, 0, MidpointRounding.AwayFromZero);
}
