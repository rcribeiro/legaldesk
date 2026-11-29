using LegalDesk.Platform.Calendar.Contracts;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Business days (glossary): Monday to Friday minus Firm Holidays, dated or yearly (ADR-0042).</summary>
public sealed class BusinessCalendarTests
{
    private static readonly BusinessCalendar Calendar = new([
        new(new DateOnly(2027, 1, 1), EveryYear: false, "Confraternização Universal"),
        new(new DateOnly(2000, 11, 20), EveryYear: true, "Consciência Negra"),
        new(new DateOnly(2024, 2, 29), EveryYear: true, "Dia bissexto fictício"),
    ]);

    [Fact]
    public void Weekends_and_holidays_are_not_business_days()
    {
        Assert.True(Calendar.IsBusinessDay(new DateOnly(2026, 11, 27))); // Friday
        Assert.False(Calendar.IsBusinessDay(new DateOnly(2026, 11, 28))); // Saturday
        Assert.False(Calendar.IsBusinessDay(new DateOnly(2026, 11, 29))); // Sunday
        Assert.False(Calendar.IsBusinessDay(new DateOnly(2027, 1, 1))); // a dated holiday on a Friday
        Assert.True(Calendar.IsBusinessDay(new DateOnly(2026, 1, 1))); // dated: only that year
        Assert.False(Calendar.IsBusinessDay(new DateOnly(2026, 11, 20))); // yearly, past and future years alike
        Assert.False(Calendar.IsBusinessDay(new DateOnly(1999, 11, 19).AddDays(1)));
        Assert.False(Calendar.IsBusinessDay(new DateOnly(2028, 2, 29))); // a yearly 29 February, in leap years only
        Assert.Equal("Consciência Negra", Calendar.HolidayOn(new DateOnly(2030, 11, 20)));
        Assert.Null(Calendar.HolidayOn(new DateOnly(2030, 11, 21)));
    }

    [Fact]
    public void Adding_business_days_skips_weekends_and_holidays_and_never_counts_the_start()
    {
        // From Thursday 31/12/2026: Friday 01/01 is a holiday, then the weekend: the first business day is Monday 04/01.
        Assert.Equal(new DateOnly(2027, 1, 4), Calendar.AddBusinessDays(new DateOnly(2026, 12, 31), 1));
        Assert.Equal(new DateOnly(2026, 12, 2), Calendar.AddBusinessDays(new DateOnly(2026, 11, 30), 2));
        // Backwards from Wednesday 02/12: Tuesday, Monday, then Friday 27/11.
        Assert.Equal(new DateOnly(2026, 11, 27), Calendar.AddBusinessDays(new DateOnly(2026, 12, 2), -3));
        // From a Saturday, the next business day is Monday.
        Assert.Equal(new DateOnly(2026, 11, 30), Calendar.AddBusinessDays(new DateOnly(2026, 11, 28), 1));
        Assert.Equal(new DateOnly(2026, 11, 28), Calendar.AddBusinessDays(new DateOnly(2026, 11, 28), 0));
    }

    [Fact]
    public void Business_days_of_a_range_are_counted_with_both_ends_included()
    {
        // November 2026: 21 weekdays, minus Friday 20/11.
        Assert.Equal(20, Calendar.CountBusinessDays(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));
        Assert.Equal(0, Calendar.CountBusinessDays(new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 1)));
        Assert.Equal([new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 4)], Calendar.BusinessDays(new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 4)));
    }

    [Fact]
    public void Days_and_instants_are_in_the_calendars_time_zone()
    {
        // 02:00 UTC on 2 December is still 1 December in Brasília (UTC-3).
        Assert.Equal(new DateOnly(2026, 12, 1), Calendar.DayOf(new DateTimeOffset(2026, 12, 2, 2, 0, 0, TimeSpan.Zero)));
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.FromHours(-3)), Calendar.At(new DateOnly(2026, 12, 2), new TimeOnly(12, 0)));
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.FromHours(-3)), Calendar.StartOf(new DateOnly(2026, 12, 2)));
    }
}
