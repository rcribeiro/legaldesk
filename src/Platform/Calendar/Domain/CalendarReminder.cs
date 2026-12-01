namespace LegalDesk.Platform.Calendar.Domain;

/// <summary>
/// That the yearly reminder ran for <see cref="Year"/> (ADR-0054 §11): it tells the administrators, or adds the national
/// holidays by law, once per year and Tenant, however often the worker runs it.
/// </summary>
public sealed class CalendarReminder
{
    private CalendarReminder()
    {
    }

    public CalendarReminder(int year, int added, DateTimeOffset at)
    {
        Year = year;
        Added = added;
        RemindedAt = at;
    }

    /// <summary>The year whose holidays were missing.</summary>
    public int Year { get; private set; }

    /// <summary>How many national holidays it added (0: it only told the administrators).</summary>
    public int Added { get; private set; }

    public DateTimeOffset RemindedAt { get; private set; }
}
