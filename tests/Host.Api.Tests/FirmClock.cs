using LegalDesk.Platform.Calendar.Contracts;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Today and this month as the firm lives them (Brasília), never UTC: from 21:00 UTC's date is a day ahead.</summary>
public static class FirmClock
{
    public static DateOnly Today(DateTimeOffset? at = null) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at ?? DateTimeOffset.UtcNow, BusinessCalendar.DefaultTimeZone).DateTime);

    public static DateOnly ThisMonth(DateTimeOffset? at = null)
    {
        var today = Today(at);
        return new DateOnly(today.Year, today.Month, 1);
    }
}

public sealed class FirmClockTests
{
    [Fact]
    public void At_23_30_in_Brasilia_on_the_last_day_of_a_month_it_is_still_that_day_and_month()
    {
        var at = new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.FromHours(-3)); // 2026-12-01T02:30Z
        Assert.Equal(new DateOnly(2026, 11, 30), FirmClock.Today(at));
        Assert.Equal(new DateOnly(2026, 11, 1), FirmClock.ThisMonth(at));
    }
}
