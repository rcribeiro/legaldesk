using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Calendar.Domain;
using LegalDesk.Platform.Calendar.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LegalDesk.Platform.Calendar.Application;

/// <summary>
/// Firm Holidays (glossary) and the Tenant's <see cref="BusinessCalendar"/>. Changing a holiday changes which days are business
/// days from then on: a period of the Cut-off that hasn't closed yet may close a day earlier or later (ADR-0042).
/// </summary>
internal sealed class FirmHolidayService(
    CalendarDbContext db, TimeProvider time, IEnumerable<IFirmHolidayGuard> guards, IMemoryCache cache, ITenantContext tenant) : IBusinessDays
{
    private BusinessCalendar? _calendar;

    /// <summary>Holidays are cached like the configuration: this instance forgets them at once on a change, others within 30 s.</summary>
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(30);

    private string CacheKey => $"calendar:holidays:{tenant.SchemaName}";

    /// <summary>Every Office shares the Tenant's list until Offices exist (ADR-0042, consequences).</summary>
    public async Task<BusinessCalendar> GetAsync(Guid? officeId, CancellationToken ct) =>
        _calendar ??= (await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheFor;
            return new BusinessCalendar(await db.FirmHolidays.AsNoTracking().Select(h => new FirmHolidayDay(h.Date, h.EveryYear, h.Name)).ToListAsync(ct));
        }))!;

    /// <summary>Forgets the cached calendar after a change (this instance; others refresh within 30 s).</summary>
    internal void Forget()
    {
        cache.Remove(CacheKey);
        _calendar = null;
    }

    /// <summary>The holidays that fall in <paramref name="year"/> (dated ones of that year, and every yearly one), by day.</summary>
    public async Task<IReadOnlyList<FirmHoliday>> ListAsync(int? year, CancellationToken ct)
    {
        var all = await db.FirmHolidays.AsNoTracking().ToListAsync(ct);
        return all.Where(h => year is null || h.EveryYear || h.Date.Year == year)
            .OrderBy(h => h.Date.Month).ThenBy(h => h.Date.Day).ThenBy(h => h.EveryYear).ThenBy(h => h.Name, StringComparer.Ordinal).ToList();
    }

    public async Task<FirmHoliday?> GetAsync(Guid id, CancellationToken ct) => await db.FirmHolidays.AsNoTracking().FirstOrDefaultAsync(h => h.Id == id, ct);

    public async Task<Outcome<FirmHoliday>> CreateAsync(FirmHolidayInput input, string user, CancellationToken ct)
    {
        var (data, problems) = await ValidateAsync(input, null, ct);
        if (data is null)
        {
            return Outcome<FirmHoliday>.Invalid(problems);
        }

        var holiday = FirmHoliday.Create(data, user, time.GetUtcNow());
        if (await RefusalAsync(null, holiday.ToDay(), ct) is { } refusal)
        {
            return Outcome<FirmHoliday>.Invalid([refusal]);
        }

        db.FirmHolidays.Add(holiday);
        return await SaveAsync(holiday, ct);
    }

    public async Task<Outcome<FirmHoliday>> UpdateAsync(Guid id, int version, FirmHolidayInput input, string user, CancellationToken ct)
    {
        var holiday = await db.FirmHolidays.FirstOrDefaultAsync(h => h.Id == id, ct);
        if (holiday is null)
        {
            return Outcome<FirmHoliday>.Missing();
        }

        if (holiday.Version != version)
        {
            return Outcome<FirmHoliday>.Conflict();
        }

        var (data, problems) = await ValidateAsync(input, id, ct);
        if (data is null)
        {
            return Outcome<FirmHoliday>.Invalid(problems);
        }

        var before = holiday.ToDay();
        holiday.Update(data, user, time.GetUtcNow());
        if (await RefusalAsync(before, holiday.ToDay(), ct) is { } refusal)
        {
            return Outcome<FirmHoliday>.Invalid([refusal]);
        }

        return await SaveAsync(holiday, ct);
    }

    /// <summary>Removes a holiday: the day becomes a business day again (if it is a weekday).</summary>
    public async Task<Outcome<FirmHoliday>> DeleteAsync(Guid id, int? version, CancellationToken ct)
    {
        var holiday = await db.FirmHolidays.FirstOrDefaultAsync(h => h.Id == id, ct);
        if (holiday is null)
        {
            return Outcome<FirmHoliday>.Missing();
        }

        if (version is null)
        {
            return Outcome<FirmHoliday>.Invalid("version", "required", "Send the version read, so a changed holiday isn't deleted unseen.");
        }

        if (version != holiday.Version)
        {
            return Outcome<FirmHoliday>.Conflict();
        }

        if (await RefusalAsync(holiday.ToDay(), null, ct) is { } refusal)
        {
            return Outcome<FirmHoliday>.Invalid([refusal]);
        }

        db.FirmHolidays.Remove(holiday);
        try
        {
            await db.SaveChangesAsync(ct);
            Forget();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<FirmHoliday>.Conflict();
        }

        return Outcome<FirmHoliday>.Ok(holiday);
    }

    private async Task<Outcome<FirmHoliday>> SaveAsync(FirmHoliday holiday, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            Forget();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<FirmHoliday>.Conflict();
        }
        catch (DbUpdateException)
        {
            // The unique index: another holiday was saved on the same day at the same moment.
            return Outcome<FirmHoliday>.Invalid("date", "duplicate-holiday", "There is already a holiday on this day.");
        }

        return Outcome<FirmHoliday>.Ok(holiday);
    }

    /// <summary>
    /// Asks every <see cref="IFirmHolidayGuard"/> whether the calendar may change from <paramref name="removed"/> to
    /// <paramref name="added"/> (either may be null), e.g. the Cut-off, whose closed days must never move (ADR-0042).
    /// </summary>
    private async Task<FieldProblem?> RefusalAsync(FirmHolidayDay? removed, FirmHolidayDay? added, CancellationToken ct)
    {
        var current = await GetAsync(null, ct);
        var after = current.Holidays.ToList();
        if (removed is not null)
        {
            after.Remove(removed);
        }

        if (added is not null)
        {
            after.Add(added);
        }

        var change = new FirmHolidayChange(current, new BusinessCalendar(after, current.TimeZone), new[] { removed, added }.OfType<FirmHolidayDay>().ToList());
        foreach (var guard in guards)
        {
            if (await guard.CheckAsync(change, ct) is { } refusal)
            {
                return new FieldProblem("date", refusal.Code, refusal.Message, refusal.Params);
            }
        }

        return null;
    }

    private async Task<(FirmHolidayData? Data, List<FieldProblem> Problems)> ValidateAsync(FirmHolidayInput input, Guid? id, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var name = input.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            problems.Add(new("name", "required", "Name the holiday."));
        }
        else if (name.Length > FirmHoliday.NameMaxLength)
        {
            problems.Add(new("name", "too-long", $"At most {FirmHoliday.NameMaxLength} characters."));
        }

        if (input.Date is not { } date)
        {
            problems.Add(new("date", "required", "Enter the holiday's date."));
            return (null, problems);
        }

        var data = new FirmHolidayData(date, input.EveryYear ?? false, name);
        // A second holiday on the same day changes nothing; refused so the list stays readable (checked here, not by an index:
        // a yearly holiday has no year to index on portably).
        var others = await db.FirmHolidays.AsNoTracking().Where(h => h.Id != id && h.EveryYear == data.EveryYear).ToListAsync(ct);
        if (others.Any(h => h.SameDayAs(data)))
        {
            problems.Add(new("date", "duplicate-holiday", "There is already a holiday on this day."));
        }

        return problems.Count > 0 ? (null, problems) : (data, problems);
    }
}

/// <summary>What the User sends; null fields are reported as required.</summary>
public sealed record FirmHolidayInput(DateOnly? Date, bool? EveryYear, string? Name);

/// <summary>A problem with what the User sent, located by field path.</summary>
/// <remarks><paramref name="Params"/>: values the screen formats into its message (ISO dates), when the code needs them.</remarks>
public sealed record FieldProblem(string Path, string Code, string Message, IReadOnlyDictionary<string, string>? Params = null);

/// <summary>The result of a command: a value, problems (422), not found (404) or a stale version (409).</summary>
public sealed record Outcome<T>(T? Value, IReadOnlyList<FieldProblem> Problems, bool NotFound = false, bool Stale = false)
{
    public static Outcome<T> Ok(T value) => new(value, []);
    public static Outcome<T> Invalid(IReadOnlyList<FieldProblem> problems) => new(default, problems);
    public static Outcome<T> Invalid(string path, string code, string message) => new(default, [new(path, code, message)]);
    public static Outcome<T> Missing() => new(default, [], NotFound: true);
    public static Outcome<T> Conflict() => new(default, [], Stale: true);
}
