namespace LegalDesk.Platform.Calendar.Contracts;

/// <summary>
/// The calendar business days are counted with (glossary: Business Day, Firm Holiday). Today there is one per Tenant: Monday to
/// Friday minus the Tenant's Firm Holidays, in the Tenant's time zone. When offices exist, each office gets its own (its
/// holidays and time zone, ADR-0042 §2) and an overload takes the office; callers that hold a calendar don't change.
/// </summary>
public interface IBusinessDays
{
    /// <summary>
    /// The calendar of <paramref name="officeId"/>'s Office: today the Tenant's (every Firm Holiday, a few dozen, read once per
    /// request), whatever the Office, because Offices don't exist yet. When they do, an Office's calendar will be the national,
    /// state, municipal and firm holidays that apply to it (ADR-0042, consequences); null will still mean the Tenant's own days.
    /// </summary>
    Task<BusinessCalendar> GetAsync(Guid? officeId, CancellationToken cancellationToken);

    /// <summary>The Tenant's calendar, for callers that don't know the Office.</summary>
    Task<BusinessCalendar> GetAsync(CancellationToken cancellationToken) => GetAsync(null, cancellationToken);
}

/// <summary>A Firm Holiday: a day the firm doesn't work, on one date or on the same day and month every year.</summary>
/// <param name="Date">The day; with <paramref name="EveryYear"/>, only its day and month count (29 February only in leap years).</param>
public sealed record FirmHolidayDay(DateOnly Date, bool EveryYear, string Name)
{
    public bool FallsOn(DateOnly day) => EveryYear ? Date.Month == day.Month && Date.Day == day.Day : Date == day;
}

/// <summary>
/// Business days and the clock of one calendar: pure and immutable, so rules that count business days (the Cut-off, the Hours
/// Target) are tested without a database. A business day is Monday to Friday and not a Firm Holiday (LegalDesk 12
/// <c>DiaUtilHelper.IsDiaUtil</c>).
/// </summary>
public sealed class BusinessCalendar
{
    /// <summary>Brasília: the Tenant's time zone until the Tenant Setting exists (ADR-0034 §4).</summary>
    public static readonly TimeZoneInfo DefaultTimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private readonly HashSet<DateOnly> _dated;
    private readonly Dictionary<(int Month, int Day), string> _yearly;
    private readonly Dictionary<DateOnly, string> _names;

    public BusinessCalendar(IEnumerable<FirmHolidayDay> holidays, TimeZoneInfo? timeZone = null)
    {
        TimeZone = timeZone ?? DefaultTimeZone;
        Holidays = holidays.ToList();
        _dated = Holidays.Where(h => !h.EveryYear).Select(h => h.Date).ToHashSet();
        _names = Holidays.Where(h => !h.EveryYear).GroupBy(h => h.Date).ToDictionary(g => g.Key, g => g.First().Name);
        _yearly = Holidays.Where(h => h.EveryYear).GroupBy(h => (h.Date.Month, h.Date.Day)).ToDictionary(g => g.Key, g => g.First().Name);
    }

    /// <summary>A calendar with weekends only, no holidays (tests, and Tenants that haven't listed their holidays yet).</summary>
    public static BusinessCalendar WeekendsOnly { get; } = new([]);

    /// <summary>Where "today" and closing times are reckoned.</summary>
    public TimeZoneInfo TimeZone { get; }

    public IReadOnlyList<FirmHolidayDay> Holidays { get; }

    /// <summary>The Firm Holiday on <paramref name="day"/>, if any (a dated one wins over a yearly one).</summary>
    public string? HolidayOn(DateOnly day) =>
        _names.TryGetValue(day, out var name) ? name : _yearly.GetValueOrDefault((day.Month, day.Day));

    public bool IsBusinessDay(DateOnly day) =>
        day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !_dated.Contains(day) && !_yearly.ContainsKey((day.Month, day.Day));

    /// <summary>
    /// The <paramref name="count"/>-th business day after <paramref name="day"/> (before it when negative), never counting
    /// <paramref name="day"/> itself; <paramref name="day"/> when 0. LegalDesk 12 <c>DiaUtilHelper.ProxDiaUtil</c>.
    /// </summary>
    public DateOnly AddBusinessDays(DateOnly day, int count)
    {
        var step = Math.Sign(count);
        var current = day;
        for (var left = Math.Abs(count); left > 0;)
        {
            current = current.AddDays(step);
            if (IsBusinessDay(current))
            {
                left--;
            }
        }

        return current;
    }

    /// <summary>The business days from <paramref name="from"/> to <paramref name="to"/>, both included, in order.</summary>
    public IEnumerable<DateOnly> BusinessDays(DateOnly from, DateOnly to)
    {
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (IsBusinessDay(day))
            {
                yield return day;
            }
        }
    }

    /// <summary>How many business days from <paramref name="from"/> to <paramref name="to"/>, both included (0 when to &lt; from).</summary>
    public int CountBusinessDays(DateOnly from, DateOnly to) => BusinessDays(from, to).Count();

    /// <summary>The calendar day <paramref name="instant"/> falls on in this calendar's time zone.</summary>
    public DateOnly DayOf(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, TimeZone).DateTime);

    /// <summary>The instant a local time of <paramref name="day"/> happens in this calendar's time zone.</summary>
    public DateTimeOffset At(DateOnly day, TimeOnly time)
    {
        var local = day.ToDateTime(time, DateTimeKind.Unspecified);
        // A local time skipped by a daylight-saving change doesn't exist: take the first instant after the gap.
        while (TimeZone.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        return new DateTimeOffset(local, TimeZone.GetUtcOffset(local));
    }

    /// <summary>The instant <paramref name="day"/> starts (local midnight).</summary>
    public DateTimeOffset StartOf(DateOnly day) => At(day, TimeOnly.MinValue);
}

/// <summary>
/// A check another module makes before a Firm Holiday is created, changed or deleted (e.g. the Cut-off refuses changes that
/// would move days it has already closed, ADR-0042). Register any number with <c>services.AddScoped&lt;IFirmHolidayGuard, …&gt;()</c>.
/// </summary>
public interface IFirmHolidayGuard
{
    /// <summary>Why the change can't be made, or null when it can.</summary>
    Task<FirmHolidayRefusal?> CheckAsync(FirmHolidayChange change, CancellationToken cancellationToken);
}

/// <summary>The calendar before and after a change, and the holidays it adds or removes (an edit touches the old and the new).</summary>
public sealed record FirmHolidayChange(BusinessCalendar Before, BusinessCalendar After, IReadOnlyList<FirmHolidayDay> Touched);

/// <summary>A refusal: a stable problem code, an English message, and values the screen formats (ISO dates).</summary>
public sealed record FirmHolidayRefusal(string Code, string Message, IReadOnlyDictionary<string, string> Params);
