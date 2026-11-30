using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Calendar.Contracts;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Cut-off's arithmetic (ADR-0042; docs/specs/timesheet-policies.md, Acceptance Examples 1-7). Synthetic calendar: the only
/// holiday is 2027-01-01; times are Brasília's.
/// </summary>
public sealed class CutoffRulesTests
{
    private static readonly BusinessCalendar Calendar = new([new(new DateOnly(2027, 1, 1), false, "Confraternização Universal")]);

    private static DateTimeOffset At(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, TimeSpan.FromHours(-3));

    private static DateOnly D(int year, int month, int day) => new(year, month, day);

    private static bool Closed(CutoffRule[] rules, DateOnly day, DateTimeOffset now) => CutoffRules.ClosedPeriodOf(rules, day, now, Calendar) is not null;

    private static readonly CutoffTolerance TwoDaysAtNoon = new(2, new TimeOnly(12, 0));

    [Fact]
    public void Example_1_monthly_with_a_tolerance_of_two_business_days_at_noon()
    {
        CutoffRule[] rules = [CutoffRule.Monthly(TwoDaysAtNoon)];
        Assert.False(Closed(rules, D(2026, 11, 27), At(2026, 12, 2, 11, 59)));
        var closed = CutoffRules.ClosedPeriodOf(rules, D(2026, 11, 27), At(2026, 12, 2, 12, 0), Calendar);
        Assert.Equal(new CutoffPeriod(CutoffKind.Monthly, D(2026, 11, 1), D(2026, 11, 30), At(2026, 12, 2, 12, 0)), closed);
        // October is closed throughout December.
        Assert.True(Closed(rules, D(2026, 10, 31), At(2026, 12, 1)));
        Assert.Equal(D(2026, 10, 31), CutoffRules.ClosedThrough(rules, At(2026, 12, 2, 11, 59), Calendar));
        Assert.Equal(D(2026, 11, 30), CutoffRules.ClosedThrough(rules, At(2026, 12, 2, 12, 0), Calendar));
    }

    [Fact]
    public void Example_2_monthly_without_tolerance_closes_at_the_end_of_the_months_last_day()
    {
        CutoffRule[] rules = [CutoffRule.Monthly(new CutoffTolerance(0, new TimeOnly(12, 0)))]; // the time is ignored with 0 days
        Assert.False(Closed(rules, D(2026, 11, 30), At(2026, 11, 30, 23, 59)));
        Assert.True(Closed(rules, D(2026, 11, 30), At(2026, 12, 1)));
    }

    [Fact]
    public void Example_3_semi_monthly_skips_the_holiday_and_the_weekend()
    {
        var rule = CutoffRule.SemiMonthly(new CutoffTolerance(1, new TimeOnly(18, 0)));
        Assert.Equal(new CutoffPeriod(CutoffKind.SemiMonthly, D(2026, 12, 1), D(2026, 12, 15), At(2026, 12, 16, 18, 0)), CutoffRules.PeriodOf(rule, D(2026, 12, 7), Calendar));
        Assert.Equal(new CutoffPeriod(CutoffKind.SemiMonthly, D(2026, 12, 16), D(2026, 12, 31), At(2027, 1, 4, 18, 0)), CutoffRules.PeriodOf(rule, D(2026, 12, 16), Calendar));
    }

    [Fact]
    public void Example_4_day_of_month_closes_each_period_on_that_day()
    {
        CutoffRule[] rules = [CutoffRule.DayOfMonth(25)];
        Assert.True(Closed(rules, D(2026, 11, 25), At(2026, 11, 26, 9, 0)));
        Assert.False(Closed(rules, D(2026, 11, 26), At(2026, 11, 26, 9, 0)));
        Assert.Equal((D(2026, 11, 26), D(2026, 12, 25)), Bounds(rules[0], D(2026, 12, 1)));
        // Beyond the month's length, its last day: day 31 in February ends on the 28th, and March starts on 1 March.
        Assert.Equal((D(2027, 2, 1), D(2027, 2, 28)), Bounds(CutoffRule.DayOfMonth(31), D(2027, 2, 10)));
        Assert.Equal((D(2027, 3, 1), D(2027, 3, 31)), Bounds(CutoffRule.DayOfMonth(31), D(2027, 3, 1)));
        // Day 30: 31 March belongs to the period that ends on 30 April.
        Assert.Equal((D(2027, 3, 31), D(2027, 4, 30)), Bounds(CutoffRule.DayOfMonth(30), D(2027, 3, 31)));
    }

    [Fact]
    public void Example_5_weekly_ends_the_day_before_the_closing_weekday_and_closes_on_it()
    {
        // LegalDesk 12's default, 0/12:00 on Monday: the week closes on the closing weekday itself at 12:00.
        var rule = CutoffRule.Weekly(DayOfWeek.Monday, new CutoffTolerance(0, new TimeOnly(12, 0)));
        Assert.Equal(new CutoffPeriod(CutoffKind.Weekly, D(2026, 11, 23), D(2026, 11, 29), At(2026, 11, 30, 12, 0)), CutoffRules.PeriodOf(rule, D(2026, 11, 25), Calendar));
        Assert.Equal((D(2026, 11, 23), D(2026, 11, 29)), Bounds(rule, D(2026, 11, 29)));
        Assert.Equal((D(2026, 11, 30), D(2026, 12, 6)), Bounds(rule, D(2026, 11, 30)));
        // A week closing on Sunday runs Sunday to Saturday.
        Assert.Equal((D(2026, 11, 22), D(2026, 11, 28)), Bounds(CutoffRule.Weekly(DayOfWeek.Sunday), D(2026, 11, 25)));
        // With 1 business day, the business day after the closing weekday; without a time, at 00:00 (LegalDesk 12 0/00:00).
        Assert.Equal(At(2026, 12, 1, 12, 0), CutoffRules.PeriodOf(CutoffRule.Weekly(DayOfWeek.Monday, new CutoffTolerance(1, new TimeOnly(12, 0))), D(2026, 11, 25), Calendar).ClosesAt);
        Assert.Equal(At(2026, 11, 30), CutoffRules.PeriodOf(CutoffRule.Weekly(DayOfWeek.Monday), D(2026, 11, 25), Calendar).ClosesAt);
    }

    [Fact]
    public void A_weekly_close_on_a_weekend_or_a_holiday_closes_on_that_day_itself_with_no_tolerance_as_LegalDesk_12()
    {
        // Saturday: the week runs Saturday to Friday and closes on Saturday 12:00, although Saturday is no business day.
        var saturday = CutoffRule.Weekly(DayOfWeek.Saturday, new CutoffTolerance(0, new TimeOnly(12, 0)));
        Assert.Equal(new CutoffPeriod(CutoffKind.Weekly, D(2026, 11, 21), D(2026, 11, 27), At(2026, 11, 28, 12, 0)), CutoffRules.PeriodOf(saturday, D(2026, 11, 25), Calendar));
        // With 1 business day: the Monday after (ProxDiaUtil counts business days after the closing weekday).
        Assert.Equal(At(2026, 11, 30, 12, 0), CutoffRules.PeriodOf(saturday with { Tolerance = new CutoffTolerance(1, new TimeOnly(12, 0)) }, D(2026, 11, 25), Calendar).ClosesAt);
        Assert.Equal(At(2026, 11, 29, 12, 0), CutoffRules.PeriodOf(CutoffRule.Weekly(DayOfWeek.Sunday, new CutoffTolerance(0, new TimeOnly(12, 0))), D(2026, 11, 25), Calendar).ClosesAt);

        // Friday 2027-01-01 is a holiday: a week closing on Friday closes on the holiday itself, or the Monday after with 1 day.
        var friday = CutoffRule.Weekly(DayOfWeek.Friday, new CutoffTolerance(0, new TimeOnly(12, 0)));
        Assert.Equal(At(2027, 1, 1, 12, 0), CutoffRules.PeriodOf(friday, D(2026, 12, 30), Calendar).ClosesAt);
        Assert.Equal(At(2027, 1, 4, 12, 0), CutoffRules.PeriodOf(friday with { Tolerance = new CutoffTolerance(1, new TimeOnly(12, 0)) }, D(2026, 12, 30), Calendar).ClosesAt);
    }

    [Fact]
    public void A_yearly_holiday_on_29_February_counts_only_in_leap_years()
    {
        var calendar = new BusinessCalendar([new(new DateOnly(2000, 2, 29), true, "Dia bissexto fictício")]);
        var monthly = CutoffRule.Monthly(new CutoffTolerance(1));
        // January 2028 closes after 1 business day: Tuesday 01/02. February 2028 ends on Tuesday 29/02, a holiday that year,
        // which doesn't matter for the period's own days; March 2027 has no 29 February.
        Assert.Equal(At(2028, 3, 2), CutoffRules.PeriodOf(monthly, D(2028, 2, 10), calendar).ClosesAt); // 1st business day after 29/02 is Wed 01/03, closes at its end
        Assert.False(calendar.IsBusinessDay(D(2028, 2, 29)));
        Assert.Equal(At(2027, 3, 2), CutoffRules.PeriodOf(monthly, D(2027, 2, 10), calendar).ClosesAt); // 28/02/2027 is a Sunday: Monday 01/03
        // A rolling close of 1 business day on Wednesday 01/03/2028 closes Monday 28/02 (29/02 is the holiday, skipped).
        Assert.Equal(D(2028, 2, 28), CutoffRules.ClosedThrough([CutoffRule.Rolling(1)], At(2028, 3, 1, 9, 0), calendar));
    }

    [Fact]
    public void The_next_rolling_close_is_shown_on_a_business_day()
    {
        // On Wednesday 02/12 with 3 business days, Saturday 28/11 is the first open day; it closes with Monday 30/11.
        var next = CutoffRules.NextClose([CutoffRule.Rolling(3)], At(2026, 12, 2, 10, 0), Calendar)!;
        Assert.Equal((D(2026, 11, 30), At(2026, 12, 3)), (next.From, next.ClosesAt));
    }

    [Fact]
    public void Example_6_rolling_business_days()
    {
        CutoffRule[] rules = [CutoffRule.Rolling(3)];
        var wednesday = At(2026, 12, 2, 10, 0);
        Assert.True(Closed(rules, D(2026, 11, 27), wednesday));
        Assert.False(Closed(rules, D(2026, 11, 30), wednesday));
        Assert.Equal(D(2026, 11, 27), CutoffRules.ClosedThrough(rules, wednesday, Calendar));
        // Friday 27/11 closed at the start of Wednesday 02/12; Saturday 28/11 closes at the start of Thursday 03/12.
        Assert.Equal(At(2026, 12, 2), CutoffRules.PeriodOf(rules[0], D(2026, 11, 27), Calendar).ClosesAt);
        Assert.Equal(At(2026, 12, 3), CutoffRules.PeriodOf(rules[0], D(2026, 11, 28), Calendar).ClosesAt);
        Assert.Equal(new CutoffPeriod(CutoffKind.RollingBusinessDays, D(2026, 11, 30), D(2026, 11, 30), At(2026, 12, 3)), CutoffRules.NextClose(rules, wednesday, Calendar));
    }

    [Fact]
    public void Example_7_a_day_is_closed_when_any_kind_has_closed_it()
    {
        CutoffRule[] rules = [CutoffRule.Monthly(TwoDaysAtNoon), CutoffRule.Weekly(DayOfWeek.Monday, new CutoffTolerance(0, new TimeOnly(12, 0)))];
        var now = At(2026, 12, 1, 9, 0);
        var closed = CutoffRules.ClosedPeriodOf(rules, D(2026, 11, 27), now, Calendar);
        Assert.Equal(CutoffKind.Weekly, closed!.Kind); // its week closed on 2026-11-30 12:00, although November is still open
        Assert.Equal(D(2026, 11, 29), CutoffRules.ClosedThrough(rules, now, Calendar));
        // Next: of the periods holding 30/11, the week closes on 07/12 12:00 and November on 02/12 12:00.
        Assert.Equal(new CutoffPeriod(CutoffKind.Monthly, D(2026, 11, 1), D(2026, 11, 30), At(2026, 12, 2, 12, 0)), CutoffRules.NextClose(rules, now, Calendar));
        Assert.Null(CutoffRules.NextClose([], now, Calendar));
        Assert.Null(CutoffRules.ClosedThrough([], now, Calendar));
    }

    private static (DateOnly, DateOnly) Bounds(CutoffRule rule, DateOnly day)
    {
        var p = CutoffRules.PeriodOf(rule, day, Calendar);
        return (p.From, p.To);
    }
}
