namespace LegalDesk.Platform.Calendar.Contracts;

/// <summary>
/// The calendars business days are counted with (glossary: Business Day, Firm Holiday; ADR-0054). Each Office has its own:
/// Monday to Friday minus the Firm Holidays whose Holiday Scope reaches it (the whole firm's, its country's, its state's, its
/// Municipality's and its own). The Tenant calendar (no Office) has the whole-firm and Brazil's national holidays. Time zone:
/// the Tenant's.
/// </summary>
public interface IBusinessDays
{
    /// <summary>The calendar of <paramref name="officeId"/>'s Office; the Tenant calendar for null or an unknown Office.</summary>
    Task<BusinessCalendar> GetAsync(Guid? officeId, CancellationToken cancellationToken);

    /// <summary>The Tenant calendar, for callers that don't know the Office.</summary>
    Task<BusinessCalendar> GetAsync(CancellationToken cancellationToken) => GetAsync(null, cancellationToken);

    /// <summary>
    /// Every Office's calendar and the Tenant calendar at once (one cached read), for code that counts days of several
    /// Professionals: pick each one's with <see cref="BusinessCalendars.For"/> and the Office of the day's Professional Period.
    /// </summary>
    Task<BusinessCalendars> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Forgets the cached calendars on this instance (others refresh within 30 s), e.g. after an Office moves.</summary>
    void Forget();
}

/// <summary>
/// Where a Firm Holiday applies (glossary: Holiday Scope; ADR-0054 §1): the whole firm, a country, a state (UF), a Municipality
/// (IBGE code) or one Office.
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<HolidayScope>))]
public enum HolidayScope
{
    Firm,
    National,
    State,
    Municipality,
    Office,
}

/// <summary>A Firm Holiday: a day the firm doesn't work, on one date or on the same day and month every year.</summary>
/// <param name="Date">The day; with <paramref name="EveryYear"/>, only its day and month count (29 February only in leap years).</param>
/// <param name="HoursOff">
/// A partial day's hours off (LegalDesk 12 <c>QUANTIDADE_HORAS</c>, ADR-0054 §7); null: the whole day. Either way the day is no
/// Business Day for the Cut-off; the Hours Target expects the Professional's hours per day minus these.
/// </param>
public sealed record FirmHolidayDay(DateOnly Date, bool EveryYear, string Name, decimal? HoursOff = null)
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
        // A day's hours off: null when any holiday on it is a whole day, else the most hours off (indexed once, read per day).
        static decimal? Combine(IEnumerable<FirmHolidayDay> on) => on.Any(h => h.HoursOff is null) ? null : on.Max(h => h.HoursOff);
        _datedOff = Holidays.Where(h => !h.EveryYear).GroupBy(h => h.Date).ToDictionary(g => g.Key, g => Combine(g));
        _yearlyOff = Holidays.Where(h => h.EveryYear).GroupBy(h => (h.Date.Month, h.Date.Day)).ToDictionary(g => g.Key, g => Combine(g));
    }

    private readonly Dictionary<DateOnly, decimal?> _datedOff;
    private readonly Dictionary<(int Month, int Day), decimal?> _yearlyOff;

    /// <summary>A calendar with weekends only, no holidays (tests, and Tenants that haven't listed their holidays yet).</summary>
    public static BusinessCalendar WeekendsOnly { get; } = new([]);

    /// <summary>Where "today" and closing times are reckoned.</summary>
    public TimeZoneInfo TimeZone { get; }

    public IReadOnlyList<FirmHolidayDay> Holidays { get; }

    /// <summary>The Firm Holiday on <paramref name="day"/>, if any (a dated one wins over a yearly one).</summary>
    public string? HolidayOn(DateOnly day) =>
        _names.TryGetValue(day, out var name) ? name : _yearly.GetValueOrDefault((day.Month, day.Day));

    /// <summary>
    /// The hours off of <paramref name="day"/> when every holiday on it is a partial day (the most hours off among them); null
    /// when it is no holiday or a whole-day one (ADR-0054 §7).
    /// </summary>
    public decimal? PartialHoursOff(DateOnly day)
    {
        if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            return null;
        }

        var dated = _datedOff.TryGetValue(day, out var d);
        var yearly = _yearlyOff.TryGetValue((day.Month, day.Day), out var y);
        if (!(dated || yearly) || (dated && d is null) || (yearly && y is null))
        {
            return null;
        }

        return dated && yearly ? Math.Max(d!.Value, y!.Value) : dated ? d : y;
    }

    /// <summary>Whether both calendars have the same holiday days (names and hours aside).</summary>
    public bool SameDaysAs(BusinessCalendar other) =>
        _dated.SetEquals(other._dated) && _yearly.Count == other._yearly.Count && _yearly.Keys.All(other._yearly.ContainsKey);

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

/// <summary>
/// A change of Firm Holidays or of an Office's place: every calendar whose days it changes (the Tenant calendar's and each
/// touched Office's, ADR-0054 §6), and the holidays it adds or removes (an edit touches the old and the new; none for a move).
/// </summary>
public sealed record FirmHolidayChange(IReadOnlyList<CalendarChange> Calendars, IReadOnlyList<FirmHolidayDay> Touched);

/// <summary>One calendar before and after a change: an Office's (<paramref name="OfficeId"/>, its name) or the Tenant's (null).</summary>
public sealed record CalendarChange(Guid? OfficeId, string? OfficeName, BusinessCalendar Before, BusinessCalendar After);

/// <summary>
/// Every calendar of the Tenant at one moment (ADR-0054 §3): the Tenant calendar and each Office's. Pure and immutable.
/// </summary>
public sealed class BusinessCalendars
{
    private readonly IReadOnlyDictionary<Guid, BusinessCalendar> _offices;

    public BusinessCalendars(BusinessCalendar tenant, IReadOnlyDictionary<Guid, BusinessCalendar>? offices = null, IReadOnlyDictionary<Guid, string>? names = null)
    {
        Tenant = tenant;
        _offices = offices ?? new Dictionary<Guid, BusinessCalendar>();
        Names = names ?? new Dictionary<Guid, string>();
    }

    /// <summary>One calendar for everyone (tests, and Tenants without Offices).</summary>
    public static BusinessCalendars Single(BusinessCalendar calendar) => new(calendar);

    /// <summary>The Tenant calendar: whole-firm and national holidays, for days whose Office isn't known.</summary>
    public BusinessCalendar Tenant { get; }

    /// <summary>The Offices with a calendar of their own.</summary>
    public IReadOnlyCollection<Guid> Offices => _offices.Keys.ToList();

    /// <summary>The Offices' names, for messages that name one.</summary>
    public IReadOnlyDictionary<Guid, string> Names { get; }

    /// <summary>The calendar of <paramref name="officeId"/>; the Tenant calendar for null or an unknown Office.</summary>
    public BusinessCalendar For(Guid? officeId) => officeId is { } id && _offices.TryGetValue(id, out var calendar) ? calendar : Tenant;
}

/// <summary>
/// Lets Legal ask, before an Office moves (its country or Municipality changes), whether the calendar it would get is allowed
/// (the same <see cref="IFirmHolidayGuard"/>s as a holiday change, ADR-0054 §6). Implemented by the Calendar.
/// </summary>
public interface IOfficeCalendarGuard
{
    Task<FirmHolidayRefusal?> CheckMoveAsync(Guid officeId, string countryCode, string? municipalityCode, CancellationToken cancellationToken);
}

/// <summary>A refusal: a stable problem code, an English message, and values the screen formats (ISO dates).</summary>
public sealed record FirmHolidayRefusal(string Code, string Message, IReadOnlyDictionary<string, string> Params);
