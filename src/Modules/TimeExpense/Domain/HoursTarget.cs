namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// A Professional's Hours Target (glossary: Hours Target; docs/specs/home-dashboard.md §4): each working day is expected to
/// have the hours per day of the Professional Period in effect that month (ADR-0033: <see cref="Professional.PeriodFor"/>,
/// never the current values), from the first period's start and not after the day the Professional left. Missing Time is
/// what a working day lacks: never negative. All recorded time counts, billable or not (LegalDesk 12 does the same).
/// <para>
/// "Working day" is given by the caller: Monday to Friday until the business-day calendar exists (decided 2026-11-29, spec
/// §10.1); holidays come with it, without changes here.
/// </para>
/// </summary>
public static class HoursTarget
{
    /// <summary>The expected minutes of each working day of <paramref name="professional"/> from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static IEnumerable<ExpectedDay> ExpectedDays(Professional professional, DateOnly from, DateOnly to, Func<DateOnly, bool> isWorkingDay)
    {
        var first = professional.Periods[0].StartsOn;
        var last = professional.LeftOn ?? DateOnly.MaxValue;
        var start = from > first ? from : first;
        var end = to < last ? to : last;
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            if (isWorkingDay(day))
            {
                yield return new ExpectedDay(day, professional.PeriodFor(day).DailyHours * 60m);
            }
        }
    }

    /// <summary>What a day lacks: expected minus recorded, never below zero.</summary>
    public static decimal Missing(decimal expectedMinutes, decimal recordedMinutes) => Math.Max(0m, expectedMinutes - recordedMinutes);

    /// <summary>Minutes as shown: a decimal target rounded half up to the whole minute.</summary>
    public static int WholeMinutes(decimal minutes) => (int)Math.Round(minutes, MidpointRounding.AwayFromZero);

    /// <summary>Monday to Friday: the working days until the business-day calendar exists.</summary>
    public static bool MondayToFriday(DateOnly day) => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
}

/// <summary>One working day and the minutes expected on it (a decimal: 7.75 h is 465 minutes, 7.33 h is 439.8).</summary>
public sealed record ExpectedDay(DateOnly Day, decimal ExpectedMinutes);
