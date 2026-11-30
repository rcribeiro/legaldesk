using LegalDesk.Platform.Calendar.Contracts;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>The period kinds of the Cut-off (glossary; ADR-0042 §1). Several may be on at once; a day is closed when any has closed it.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<CutoffKind>))]
public enum CutoffKind
{
    /// <summary>Each calendar month (LegalDesk 12 <c>PERIODO_CORTE_MENSAL</c>).</summary>
    Monthly,

    /// <summary>The 1st to the 15th, and the 16th to the end of the month (new).</summary>
    SemiMonthly,

    /// <summary>Periods that end on day D of each month, or the month's last day when shorter (<c>PERIODO_CORTE_DATA</c>).</summary>
    DayOfMonth,

    /// <summary>Seven days ending the day before a chosen weekday (<c>PERIODO_CORTE_SEMANAL</c>).</summary>
    Weekly,

    /// <summary>A day closes once it is N business days before today (<c>PERIODO_CORTE_N_DIAS</c>).</summary>
    RollingBusinessDays,
}

/// <summary>
/// How long a period stays open after its last day: until <see cref="At"/> on the <see cref="BusinessDays"/>-th business day
/// after it (the end of that day without a time); with 0 days, until the end of the period's last day, whatever the time
/// (ADR-0042 §2, as LegalDesk 12 <c>PeriodoCorteHelper.GetPeriodoCorteTolerancia</c>). The weekly close counts from its closing
/// weekday instead, as LegalDesk 12 does (<c>GetDateTimeCorteSemanal</c>): until <see cref="At"/> (00:00 without one) on the
/// closing weekday itself with 0 days, business day or not, or on the n-th business day after it.
/// </summary>
public sealed record CutoffTolerance(int BusinessDays, TimeOnly? At = null)
{
    public static readonly CutoffTolerance None = new(0);
}

/// <summary>One period kind that is on, with its parameters: the day of month, the weekday the next week starts on, or N.</summary>
public sealed record CutoffRule(CutoffKind Kind, CutoffTolerance Tolerance, int Day = 0, DayOfWeek NextWeekStartsOn = DayOfWeek.Monday, int BusinessDays = 0)
{
    public static CutoffRule Monthly(CutoffTolerance? tolerance = null) => new(CutoffKind.Monthly, tolerance ?? CutoffTolerance.None);

    public static CutoffRule SemiMonthly(CutoffTolerance? tolerance = null) => new(CutoffKind.SemiMonthly, tolerance ?? CutoffTolerance.None);

    public static CutoffRule DayOfMonth(int day, CutoffTolerance? tolerance = null) => new(CutoffKind.DayOfMonth, tolerance ?? CutoffTolerance.None, Day: day);

    public static CutoffRule Weekly(DayOfWeek closesOn, CutoffTolerance? tolerance = null) =>
        new(CutoffKind.Weekly, tolerance ?? CutoffTolerance.None, NextWeekStartsOn: closesOn);

    public static CutoffRule Rolling(int businessDays) => new(CutoffKind.RollingBusinessDays, CutoffTolerance.None, BusinessDays: businessDays);
}

/// <summary>A period of one kind, and the instant it closes (or closed).</summary>
public sealed record CutoffPeriod(CutoffKind Kind, DateOnly From, DateOnly To, DateTimeOffset ClosesAt);

/// <summary>
/// The Cut-off's arithmetic (ADR-0042 §1-2; docs/specs/timesheet-policies.md, Acceptance Examples 1-7). Pure: the rules, the
/// calendar of the entry's Professional (business days and time zone) and "now" are given. Every kind closes the days up to
/// some date, so what is closed is always every day up to <see cref="ClosedThrough"/>.
/// </summary>
public static class CutoffRules
{
    /// <summary>Guards the backward and forward searches (a period kind never needs more than a few steps).</summary>
    private const int MaxSteps = 1000;

    /// <summary>The period of <paramref name="rule"/>'s kind that holds <paramref name="day"/>, and when it closes.</summary>
    public static CutoffPeriod PeriodOf(CutoffRule rule, DateOnly day, BusinessCalendar calendar)
    {
        if (rule.Kind == CutoffKind.RollingBusinessDays)
        {
            // The day closes at the start of the first day X whose N-th business day back is on or after it.
            var x = day.AddDays(1);
            for (var i = 0; i < MaxSteps && calendar.AddBusinessDays(x, -rule.BusinessDays) < day; i++)
            {
                x = x.AddDays(1);
            }

            return new(rule.Kind, day, day, calendar.StartOf(x));
        }

        var (from, to) = Bounds(rule, day);
        return new(rule.Kind, from, to, rule.Kind == CutoffKind.Weekly ? WeeklyClosingOf(to, rule.Tolerance, calendar) : ClosingOf(to, rule.Tolerance, calendar));
    }

    /// <summary>The last day closed by <paramref name="rules"/> at <paramref name="now"/>; null when none closes anything.</summary>
    public static DateOnly? ClosedThrough(IReadOnlyList<CutoffRule> rules, DateTimeOffset now, BusinessCalendar calendar) =>
        rules.Select(r => LastClosed(r, now, calendar)?.To).Max();

    /// <summary>
    /// The latest closed period: the one that closed <see cref="ClosedThrough"/> (the earliest to close, if several end there).
    /// </summary>
    public static CutoffPeriod? LastClosedPeriod(IReadOnlyList<CutoffRule> rules, DateTimeOffset now, BusinessCalendar calendar) =>
        rules.Select(r => LastClosed(r, now, calendar)).OfType<CutoffPeriod>()
            .OrderByDescending(p => p.To).ThenBy(p => p.ClosesAt).FirstOrDefault();

    /// <summary>
    /// The period that closed <paramref name="day"/> (the first to close, if several did); null while the day is open. A day
    /// is closed when any enabled kind has closed it (ADR-0042 §1).
    /// </summary>
    public static CutoffPeriod? ClosedPeriodOf(IReadOnlyList<CutoffRule> rules, DateOnly day, DateTimeOffset now, BusinessCalendar calendar) =>
        rules.Select(r => PeriodOf(r, day, calendar)).Where(p => p.ClosesAt <= now).OrderBy(p => p.ClosesAt).FirstOrDefault();

    /// <summary>
    /// The next close: of the periods that hold the first open day, the one that closes first. Null when no kind is on.
    /// </summary>
    public static CutoffPeriod? NextClose(IReadOnlyList<CutoffRule> rules, DateTimeOffset now, BusinessCalendar calendar)
    {
        if (rules.Count == 0)
        {
            return null;
        }

        var firstOpen = ClosedThrough(rules, now, calendar)?.AddDays(1) ?? calendar.DayOf(now);
        // A rolling close is shown on a business day: the weekend or holiday before it closes at the same moment.
        DateOnly DayFor(CutoffRule r) => r.Kind == CutoffKind.RollingBusinessDays && !calendar.IsBusinessDay(firstOpen)
            ? calendar.AddBusinessDays(firstOpen, 1)
            : firstOpen;
        return rules.Select(r => PeriodOf(r, DayFor(r), calendar)).OrderBy(p => p.ClosesAt).First();
    }

    /// <summary>The latest period of <paramref name="rule"/>'s kind closed at <paramref name="now"/>.</summary>
    private static CutoffPeriod? LastClosed(CutoffRule rule, DateTimeOffset now, BusinessCalendar calendar)
    {
        var today = calendar.DayOf(now);
        if (rule.Kind == CutoffKind.RollingBusinessDays)
        {
            var last = calendar.AddBusinessDays(today, -rule.BusinessDays);
            return PeriodOf(rule, last, calendar);
        }

        var period = PeriodOf(rule, today, calendar);
        for (var i = 0; i < MaxSteps && period.ClosesAt > now; i++)
        {
            period = PeriodOf(rule, period.From.AddDays(-1), calendar);
        }

        return period.ClosesAt <= now ? period : null;
    }

    private static (DateOnly From, DateOnly To) Bounds(CutoffRule rule, DateOnly day)
    {
        switch (rule.Kind)
        {
            case CutoffKind.Monthly:
                return (new DateOnly(day.Year, day.Month, 1), LastOfMonth(day));
            case CutoffKind.SemiMonthly:
                return day.Day <= 15
                    ? (new DateOnly(day.Year, day.Month, 1), new DateOnly(day.Year, day.Month, 15))
                    : (new DateOnly(day.Year, day.Month, 16), LastOfMonth(day));
            case CutoffKind.DayOfMonth:
                {
                    var endThisMonth = EndIn(day.Year, day.Month, rule.Day);
                    var to = day <= endThisMonth ? endThisMonth : EndIn(day.AddMonths(1).Year, day.AddMonths(1).Month, rule.Day);
                    var previous = new DateOnly(to.Year, to.Month, 1).AddMonths(-1);
                    return (EndIn(previous.Year, previous.Month, rule.Day).AddDays(1), to);
                }

            case CutoffKind.Weekly:
                {
                    // The week ends the day before the closing weekday (LegalDesk 12 PeriodoCorteHelper.GetDateTimeCorteSemanal).
                    var lastWeekday = ((int)rule.NextWeekStartsOn + 6) % 7;
                    var to = day.AddDays((lastWeekday - (int)day.DayOfWeek + 7) % 7);
                    return (to.AddDays(-6), to);
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(rule), rule.Kind, "Not a period kind.");
        }
    }

    /// <summary>Day <paramref name="day"/> of the month, or its last day when the month is shorter.</summary>
    private static DateOnly EndIn(int year, int month, int day) => new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));

    private static DateOnly LastOfMonth(DateOnly day) => new(day.Year, day.Month, DateTime.DaysInMonth(day.Year, day.Month));

    /// <summary>The weekly close: on the closing weekday (the day after the week) plus N business days, at the time or 00:00.</summary>
    private static DateTimeOffset WeeklyClosingOf(DateOnly lastDay, CutoffTolerance tolerance, BusinessCalendar calendar) =>
        calendar.At(calendar.AddBusinessDays(lastDay.AddDays(1), Math.Max(tolerance.BusinessDays, 0)), tolerance.At ?? TimeOnly.MinValue);

    private static DateTimeOffset ClosingOf(DateOnly lastDay, CutoffTolerance tolerance, BusinessCalendar calendar)
    {
        if (tolerance.BusinessDays <= 0)
        {
            return calendar.StartOf(lastDay.AddDays(1));
        }

        var day = calendar.AddBusinessDays(lastDay, tolerance.BusinessDays);
        return tolerance.At is { } at ? calendar.At(day, at) : calendar.StartOf(day.AddDays(1));
    }
}
