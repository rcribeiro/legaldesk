using LegalDesk.Platform.Calendar.Contracts;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// A Professional's Hours Target (glossary: Hours Target; docs/specs/home-dashboard.md §4): each working day is expected to
/// have the hours per day of the Professional Period in effect that month (ADR-0033: <see cref="Professional.PeriodFor"/>,
/// never the current values), from the day the Professional started and not after the day they left. Missing Time is
/// what a working day lacks: never negative. All recorded time counts, billable or not (LegalDesk 12 does the same).
/// <para>
/// Working days are the Business Days of the calendar of the Office of that month's Professional Period (ADR-0054 §4-§5); a
/// partial-day holiday expects the hours per day minus its hours off (§7, as LegalDesk 12's <c>sis_fn_horasuteis_advg</c>).
/// </para>
/// </summary>
public static class HoursTarget
{
    /// <summary>
    /// The expected minutes of each working day of <paramref name="professional"/> from <paramref name="from"/> to
    /// <paramref name="to"/>, each day on its month's Office calendar; a partial holiday's day expects what its hours off leave.
    /// </summary>
    public static IEnumerable<ExpectedDay> ExpectedDays(Professional professional, DateOnly from, DateOnly to, BusinessCalendars calendars)
    {
        var first = FirstDay(professional);
        var last = professional.LeftOn ?? DateOnly.MaxValue;
        var start = from > first ? from : first;
        var end = to < last ? to : last;
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            var period = professional.PeriodFor(day);
            var calendar = calendars.For(period.OfficeId);
            if (calendar.IsBusinessDay(day))
            {
                yield return new ExpectedDay(day, period.DailyHours * 60m);
            }
            else if (calendar.PartialHoursOff(day) is { } off && period.DailyHours > off)
            {
                yield return new ExpectedDay(day, (period.DailyHours - off) * 60m);
            }
        }
    }

    /// <summary>The expected minutes of each working day of <paramref name="professional"/> from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static IEnumerable<ExpectedDay> ExpectedDays(Professional professional, DateOnly from, DateOnly to, Func<DateOnly, bool> isWorkingDay)
    {
        var first = FirstDay(professional);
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

    /// <summary>
    /// The first day anything is expected: the day the Professional started, though the first period starts on the 1st of that
    /// month (walkthrough I-08). Nothing is expected after the day they left either.
    /// </summary>
    private static DateOnly FirstDay(Professional professional) =>
        professional.StartedOn > professional.Periods[0].StartsOn ? professional.StartedOn : professional.Periods[0].StartsOn;

    /// <summary>What a day lacks: expected minus recorded, never below zero.</summary>
    public static decimal Missing(decimal expectedMinutes, decimal recordedMinutes) => Math.Max(0m, expectedMinutes - recordedMinutes);

    /// <summary>Minutes as shown: a decimal target rounded half up to the whole minute.</summary>
    public static int WholeMinutes(decimal minutes) => (int)Math.Round(minutes, MidpointRounding.AwayFromZero);

    /// <summary>Monday to Friday: the working days until the business-day calendar exists.</summary>
    public static bool MondayToFriday(DateOnly day) => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
}

/// <summary>One working day and the minutes expected on it (a decimal: 7.75 h is 465 minutes, 7.33 h is 439.8).</summary>
public sealed record ExpectedDay(DateOnly Day, decimal ExpectedMinutes);
