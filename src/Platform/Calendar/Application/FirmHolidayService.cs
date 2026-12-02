using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Calendar.Domain;
using LegalDesk.Platform.Calendar.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Localities.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LegalDesk.Platform.Calendar.Application;

/// <summary>
/// Firm Holidays (glossary) and every calendar of the Tenant (ADR-0054): each Office's (the holidays whose Holiday Scope reaches
/// it) and the Tenant's (whole-firm and national). Changing a holiday, or moving an Office, changes which days are business days
/// from then on: a Cut-off period that hasn't closed yet may close a day earlier or later, one that has closed never reopens
/// (<see cref="IFirmHolidayGuard"/>, ADR-0042).
/// </summary>
internal sealed class FirmHolidayService(
    CalendarDbContext db, TimeProvider time, IEnumerable<IFirmHolidayGuard> guards, IMemoryCache cache, ITenantContext tenant,
    IOfficeLocations officeLocations, ILocalities localities, IDataIssues dataIssues) : IBusinessDays, IOfficeCalendarGuard
{
    private Snapshot? _snapshot;

    /// <summary>Holidays and Offices are cached like the configuration: this instance forgets them at once on a change, others within 30 s.</summary>
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(30);

    private string CacheKey => $"calendar:holidays:{tenant.SchemaName}";

    public async Task<BusinessCalendar> GetAsync(Guid? officeId, CancellationToken ct) => (await SnapshotAsync(ct)).Calendars.For(officeId);

    public async Task<BusinessCalendars> GetAllAsync(CancellationToken ct) => (await SnapshotAsync(ct)).Calendars;

    /// <summary>Forgets the cached calendars after a change (this instance; others refresh within 30 s).</summary>
    public void Forget()
    {
        cache.Remove(CacheKey);
        _snapshot = null;
    }

    /// <summary>The Offices' places, as the Calendar sees them (cached with the holidays).</summary>
    public async Task<IReadOnlyList<OfficePlace>> OfficesAsync(CancellationToken ct) => (await SnapshotAsync(ct)).Offices;

    private async Task<Snapshot> SnapshotAsync(CancellationToken ct) =>
        _snapshot ??= (await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheFor;
            var holidays = await db.FirmHolidays.AsNoTracking()
                .Select(h => new Held(new FirmHolidayDay(h.Date, h.EveryYear, h.Name, h.HoursOff), new HolidayPlace(h.Scope, h.CountryCode, h.Uf, h.MunicipalityCode, h.OfficeId)))
                .ToListAsync(ct);
            var offices = (await officeLocations.ListOfficesAsync(ct)).Select(o => new OfficePlace(o.Id, o.Name, o.CountryCode, o.Uf, o.MunicipalityCode, o.Code)).ToList();
            return new Snapshot(holidays, offices, Build(holidays, offices));
        }))!;

    /// <summary>The Tenant calendar and each Office's from these holidays and places (ADR-0054 §3).</summary>
    internal static BusinessCalendars Build(IReadOnlyList<Held> holidays, IReadOnlyList<OfficePlace> offices)
    {
        BusinessCalendar For(OfficePlace? office) => new(holidays.Where(h => HolidayScopes.Reaches(h.Place, office)).Select(h => h.Day));
        return new BusinessCalendars(For(null), offices.ToDictionary(o => o.Id, o => For(o)), offices.ToDictionary(o => o.Id, o => o.Name));
    }

    /// <summary>
    /// The holidays that fall in <paramref name="year"/> (dated ones of that year, and every yearly one), by day; of one scope,
    /// or only those in <paramref name="officeId"/>'s calendar (its own and every one it inherits).
    /// </summary>
    public async Task<IReadOnlyList<FirmHoliday>> ListAsync(int? year, HolidayScope? scope, Guid? officeId, CancellationToken ct)
    {
        var all = await db.FirmHolidays.AsNoTracking().ToListAsync(ct);
        var office = officeId is { } id ? (await OfficesAsync(ct)).FirstOrDefault(o => o.Id == id) : null;
        return all.Where(h => year is null || h.EveryYear || h.Date.Year == year)
            .Where(h => scope is null || h.Scope == scope)
            .Where(h => officeId is null || HolidayScopes.Reaches(h.Place, office))
            .OrderBy(h => h.Date.Month).ThenBy(h => h.Date.Day).ThenBy(h => h.EveryYear).ThenBy(h => h.Scope).ThenBy(h => h.Name, StringComparer.Ordinal).ToList();
    }

    public async Task<FirmHoliday?> GetAsync(Guid id, CancellationToken ct) => await db.FirmHolidays.AsNoTracking().FirstOrDefaultAsync(h => h.Id == id, ct);

    /// <summary>The problems creating <paramref name="input"/> would meet (validation and the guards), without saving: the import preview.</summary>
    public async Task<IReadOnlyList<FieldProblem>> CheckAsync(FirmHolidayInput input, CancellationToken ct)
    {
        var (data, problems) = await ValidateAsync(input, null, ct);
        if (data is null)
        {
            return problems;
        }

        var holiday = FirmHoliday.Create(data, "preview", time.GetUtcNow());
        return await RefusalAsync(null, holiday, ct) is { } refusal ? [refusal] : [];
    }

    public async Task<Outcome<FirmHoliday>> CreateAsync(FirmHolidayInput input, string user, CancellationToken ct, HolidaySource source = HolidaySource.Manual)
    {
        var (data, problems) = await ValidateAsync(input, null, ct);
        if (data is null)
        {
            return Outcome<FirmHoliday>.Invalid(problems);
        }

        var holiday = FirmHoliday.Create(data, user, time.GetUtcNow(), source);
        if (await RefusalAsync(null, holiday, ct) is { } refusal)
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

        var (data, problems) = await ValidateAsync(input, holiday, ct);
        if (data is null)
        {
            return Outcome<FirmHoliday>.Invalid(problems);
        }

        var before = new Held(holiday.ToDay(), holiday.Place);
        holiday.Update(data, user, time.GetUtcNow());
        // A rename (same day, kind, hours and place) keeps the business days as they were: the guards (the Cut-off) aren't asked.
        var sameDays = before.Day with { Name = "" } == holiday.ToDay() with { Name = "" } && before.Place == holiday.Place;
        if (!sameDays && await RefusalAsync(before, holiday, ct) is { } refusal)
        {
            return Outcome<FirmHoliday>.Invalid([refusal]);
        }

        var saved = await SaveAsync(holiday, ct);
        if (saved.Value is not null)
        {
            // A valid save settles what the Pre-load flagged: the User has seen the hours and the code.
            await dataIssues.ResolveAsync(CalendarDataIssues.Holiday, holiday.Id, [CalendarDataIssues.HoursInvalid, CalendarDataIssues.CodeTooLong], user, ct);
        }

        return saved;
    }

    /// <summary>Removes a holiday: the day becomes a business day again (if it is a weekday) where it applied.</summary>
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

        if (await RefusalAsync(new Held(holiday.ToDay(), holiday.Place), null, ct) is { } refusal)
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
            // A unique index: another holiday was saved on the same day and scope, or with the same code, at the same moment.
            return Outcome<FirmHoliday>.Invalid("date", "duplicate-holiday", "There is already a holiday on this day.");
        }

        return Outcome<FirmHoliday>.Ok(holiday);
    }

    /// <summary>
    /// Asks every <see cref="IFirmHolidayGuard"/> whether the calendars may change from having <paramref name="removed"/> to
    /// having <paramref name="added"/> (either may be null). Only calendars whose days change are given; a rename or a change of
    /// hours off changes none, so it is never refused.
    /// </summary>
    private async Task<FieldProblem?> RefusalAsync(Held? removed, FirmHoliday? added, CancellationToken ct)
    {
        var snapshot = await SnapshotAsync(ct);
        var after = snapshot.Holidays.ToList();
        if (removed is not null)
        {
            after.Remove(removed);
        }

        if (added is not null)
        {
            after.Add(new Held(added.ToDay(), added.Place));
        }

        var touched = new[] { removed?.Day, added?.ToDay() }.OfType<FirmHolidayDay>().ToList();
        return await AskGuardsAsync(snapshot.Calendars, Build(after, snapshot.Offices), snapshot.Offices.Select(o => o.Id), touched, "date", ct);
    }

    /// <summary>Whether <paramref name="officeId"/> may move: its calendar there must not reopen or move a closed period.</summary>
    public async Task<FirmHolidayRefusal?> CheckMoveAsync(Guid officeId, string countryCode, string? municipalityCode, CancellationToken ct)
    {
        var snapshot = await SnapshotAsync(ct);
        if (snapshot.Offices.FirstOrDefault(o => o.Id == officeId) is not { } office)
        {
            return null; // a new Office: no calendar to keep
        }

        var uf = municipalityCode is null ? null : (await localities.MunicipalitiesAsync([municipalityCode], ct)).GetValueOrDefault(municipalityCode)?.Uf;
        var moved = snapshot.Offices.Select(o => o.Id == officeId ? o with { CountryCode = countryCode, Uf = uf, MunicipalityCode = municipalityCode } : o).ToList();
        var problem = await AskGuardsAsync(snapshot.Calendars, Build(snapshot.Holidays, moved), [office.Id], [], "municipalityCode", ct);
        return problem is null ? null : new FirmHolidayRefusal(problem.Code, problem.Message, problem.Params ?? new Dictionary<string, string>());
    }

    private async Task<FieldProblem?> AskGuardsAsync(
        BusinessCalendars before, BusinessCalendars after, IEnumerable<Guid> offices, IReadOnlyList<FirmHolidayDay> touched, string path, CancellationToken ct)
    {
        var changes = new List<CalendarChange>();
        if (!before.Tenant.SameDaysAs(after.Tenant))
        {
            changes.Add(new CalendarChange(null, null, before.Tenant, after.Tenant));
        }

        foreach (var id in offices)
        {
            if (!before.For(id).SameDaysAs(after.For(id)))
            {
                changes.Add(new CalendarChange(id, after.Names.GetValueOrDefault(id) ?? before.Names.GetValueOrDefault(id), before.For(id), after.For(id)));
            }
        }

        if (changes.Count == 0)
        {
            return null;
        }

        var change = new FirmHolidayChange(changes, touched);
        foreach (var guard in guards)
        {
            if (await guard.CheckAsync(change, ct) is { } refusal)
            {
                return new FieldProblem(path, refusal.Code, refusal.Message, refusal.Params);
            }
        }

        return null;
    }

    private async Task<(FirmHolidayData? Data, List<FieldProblem> Problems)> ValidateAsync(FirmHolidayInput input, FirmHoliday? saved, CancellationToken ct) =>
        Validate(input, saved, await LookupsAsync([input], ct));

    /// <summary>
    /// What validation reads, once for any number of holidays: every holiday (a few thousand at most), the known countries,
    /// states, the Municipalities named and the Offices.
    /// </summary>
    private async Task<Lookups> LookupsAsync(IReadOnlyCollection<FirmHolidayInput> inputs, CancellationToken ct)
    {
        var existing = await db.FirmHolidays.AsNoTracking().ToListAsync(ct);
        var countries = inputs.Any(i => i.Scope == HolidayScope.National)
            ? (await localities.CountriesAsync(ct)).Select(c => c.IsoCode).ToHashSet(StringComparer.Ordinal)
            : [];
        var states = inputs.Any(i => i.Scope == HolidayScope.State) ? (await localities.StatesAsync(ct)).Select(st => st.Uf).ToHashSet(StringComparer.Ordinal) : [];
        var codes = inputs.Where(i => i.Scope == HolidayScope.Municipality).Select(i => i.MunicipalityCode?.Trim()).OfType<string>().Distinct().ToList();
        var municipalities = codes.Count == 0 ? new HashSet<string>(StringComparer.Ordinal) : (await localities.MunicipalitiesAsync(codes, ct)).Keys.ToHashSet(StringComparer.Ordinal);
        var offices = inputs.Any(i => i.Scope == HolidayScope.Office)
            ? (await officeLocations.ListOfficesAsync(ct)).Select(o => o.Id).ToHashSet()
            : [];
        // The Tenant's year: its calendar's time zone (cached with the holidays), as every other date rule of the Calendar.
        var zone = (await SnapshotAsync(ct)).Calendars.Tenant.TimeZone;
        var thisYear = TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).Year;
        return new Lookups(existing, countries, states, municipalities, offices, thisYear);
    }

    private static (FirmHolidayData? Data, List<FieldProblem> Problems) Validate(FirmHolidayInput input, FirmHoliday? saved, Lookups lookups)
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

        var scope = input.Scope ?? HolidayScope.Firm;
        string? country = null, uf = null, municipality = null;
        Guid? office = null;
        switch (scope)
        {
            case HolidayScope.National:
                country = string.IsNullOrWhiteSpace(input.CountryCode) ? HolidayScopes.DefaultCountry : input.CountryCode.Trim().ToUpperInvariant();
                if (country != HolidayScopes.DefaultCountry && !lookups.Countries.Contains(country))
                {
                    problems.Add(new("countryCode", "unknown-country", "Choose a country from the list."));
                }

                break;
            case HolidayScope.State:
                uf = input.Uf?.Trim().ToUpperInvariant();
                if (string.IsNullOrEmpty(uf))
                {
                    problems.Add(new("uf", "required", "Choose the state."));
                }
                else if (!lookups.States.Contains(uf))
                {
                    problems.Add(new("uf", "unknown-state", "Choose a state from the list."));
                }

                break;
            case HolidayScope.Municipality:
                municipality = input.MunicipalityCode?.Trim();
                if (string.IsNullOrEmpty(municipality))
                {
                    problems.Add(new("municipalityCode", "required", "Choose the Municipality."));
                }
                else if (!lookups.Municipalities.Contains(municipality))
                {
                    problems.Add(new("municipalityCode", "unknown-municipality", "Choose the Municipality from the list."));
                }

                break;
            case HolidayScope.Office:
                office = input.OfficeId;
                if (office is null)
                {
                    problems.Add(new("officeId", "required", "Choose the Office."));
                }
                else if (!lookups.Offices.Contains(office.Value))
                {
                    problems.Add(new("officeId", "not-found", "This Office does not exist."));
                }

                break;
        }

        if (input.HoursOff is { } hours && (hours <= 0 || hours >= FirmHoliday.MaxHoursOff || decimal.Round(hours, 2) != hours))
        {
            problems.Add(new("hoursOff", "invalid-hours", "Hours off are more than 0 and less than 24, with at most two decimals; leave empty for the whole day."));
        }

        var id = saved?.Id;
        var code = string.IsNullOrWhiteSpace(input.Code) ? null : input.Code.Trim();
        if (code?.Length > FirmHoliday.CodeMaxLength)
        {
            problems.Add(new("code", "too-long", $"At most {FirmHoliday.CodeMaxLength} characters."));
        }
        else if (code is not null && code != saved?.Code && lookups.Existing.Any(h => h.Code == code && h.Id != id))
        {
            problems.Add(new("code", "duplicate-code", "Another holiday already has this code."));
        }

        if (input.Date is not { } date)
        {
            problems.Add(new("date", "required", "Enter the holiday's date."));
            return (null, problems);
        }

        var data = new FirmHolidayData(date, input.EveryYear ?? false, name, scope, country, uf, municipality, office, input.HoursOff, input.CountsForDeadlines ?? false, code);
        // An edit that keeps the day, the kind and the place (a rename) is never checked again: a migrated pair stays editable.
        var scopeKey = HolidayScopes.Key(scope, country, uf, municipality, office);
        if (saved is not null && saved.EveryYear == data.EveryYear && saved.Date == FirmHoliday.Normalize(data.Date, data.EveryYear) && saved.ScopeKey == scopeKey)
        {
            return problems.Count > 0 ? (null, problems) : (data, problems);
        }

        // A second holiday on the same day and scope changes nothing; refused so the list stays readable (checked here, not
        // only by the index, to say why). Holidays of other scopes on the same day are fine: a calendar is a set of days. In one
        // scope, a yearly holiday and a dated one on its day and month are the same day too:
        //  - a dated holiday on a yearly holiday's day and month is refused;
        //  - a yearly holiday is refused only when a dated one on its day and month falls this year or later: past dated rows are
        //    history (the Cut-off may forbid deleting them), and the yearly holiday changes nothing on those days.
        var others = lookups.Existing.Where(h => h.Id != id && h.ScopeKey == scopeKey).ToList();
        bool SameDayAndMonth(FirmHoliday h) => h.Date.Month == data.Date.Month && h.Date.Day == data.Date.Day;
        if (others.Any(h => h.SameDayAs(data)))
        {
            problems.Add(new("date", "duplicate-holiday", "There is already a holiday on this day."));
        }
        else if (!data.EveryYear && others.FirstOrDefault(h => h.EveryYear && SameDayAndMonth(h)) is { } yearly)
        {
            problems.Add(new("date", "duplicate-yearly-holiday", $"\"{yearly.Name}\" is already a holiday on this day every year.",
                new Dictionary<string, string> { ["name"] = yearly.Name }));
        }
        else if (data.EveryYear && others.Where(h => !h.EveryYear && SameDayAndMonth(h) && h.Date.Year >= lookups.ThisYear).OrderBy(h => h.Date).FirstOrDefault() is { } dated)
        {
            problems.Add(new("date", "duplicate-dated-holiday", $"\"{dated.Name}\" is already a holiday on {dated.Date:yyyy-MM-dd}; delete it before repeating this day every year.",
                new Dictionary<string, string> { ["name"] = dated.Name, ["date"] = dated.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }));
        }

        return problems.Count > 0 ? (null, problems) : (data, problems);
    }

    /// <summary>
    /// Creates many holidays at once (an import): validated together (a second line on a line's day and scope is a duplicate),
    /// the guards asked once for all of them, saved in one transaction. A line the guards refuse alone is left out with its
    /// refusal; the others are saved. Answers each key.
    /// </summary>
    public async Task<IReadOnlyList<(string Key, FirmHoliday? Holiday, FieldProblem? Problem)>> CreateManyAsync(
        IReadOnlyList<(string Key, FirmHolidayInput Input, HolidaySource Source)> lines, string user, CancellationToken ct)
    {
        var (results, accepted) = await PlanAsync(lines, user, ct);
        if (accepted.Count == 0)
        {
            return results;
        }

        db.FirmHolidays.AddRange(accepted.Select(a => a.Holiday));
        try
        {
            await db.SaveChangesAsync(ct); // one transaction
            Forget();
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            var conflict = new FieldProblem("date", "duplicate-holiday", "Another holiday was saved on one of these days meanwhile; nothing was imported.");
            return [.. results, .. accepted.Select(a => (a.Key, (FirmHoliday?)null, (FieldProblem?)conflict))];
        }

        return [.. results, .. accepted.Select(a => (a.Key, (FirmHoliday?)a.Holiday, (FieldProblem?)null))];
    }

    /// <summary>The problem each line would meet if they were all created together (the import preview); null when none.</summary>
    public async Task<IReadOnlyDictionary<string, FieldProblem?>> CheckManyAsync(IReadOnlyList<(string Key, FirmHolidayInput Input)> lines, CancellationToken ct)
    {
        var (results, accepted) = await PlanAsync(lines.Select(l => (l.Key, l.Input, HolidaySource.Import)).ToList(), "preview", ct);
        return results.Select(r => (r.Key, r.Problem)).Concat(accepted.Select(a => (a.Key, (FieldProblem?)null))).ToDictionary(x => x.Key, x => x.Item2, StringComparer.Ordinal);
    }

    private async Task<(List<(string Key, FirmHoliday? Holiday, FieldProblem? Problem)> Refused, List<(string Key, FirmHoliday Holiday)> Accepted)> PlanAsync(
        IReadOnlyList<(string Key, FirmHolidayInput Input, HolidaySource Source)> lines, string user, CancellationToken ct)
    {
        var lookups = await LookupsAsync(lines.Select(l => l.Input).ToList(), ct);
        var now = time.GetUtcNow();
        var results = new List<(string Key, FirmHoliday? Holiday, FieldProblem? Problem)>();
        var accepted = new List<(string Key, FirmHoliday Holiday)>();
        foreach (var (key, input, source) in lines)
        {
            var (data, problems) = Validate(input, null, lookups);
            if (data is null)
            {
                results.Add((key, null, problems[0]));
                continue;
            }

            var holiday = FirmHoliday.Create(data, user, now, source);
            lookups.Existing.Add(holiday); // the next lines see it: one holiday per day and scope, one per code
            accepted.Add((key, holiday));
        }

        var snapshot = await SnapshotAsync(ct);
        var offices = snapshot.Offices.Select(o => o.Id).ToList();
        async Task<FieldProblem?> GuardAsync(IEnumerable<FirmHoliday> added)
        {
            var after = snapshot.Holidays.Concat(added.Select(h => new Held(h.ToDay(), h.Place))).ToList();
            return await AskGuardsAsync(snapshot.Calendars, Build(after, snapshot.Offices), offices, added.Select(h => h.ToDay()).ToList(), "date", ct);
        }

        if (accepted.Count > 0 && await GuardAsync(accepted.Select(a => a.Holiday)) is not null)
        {
            // Rare: some line would move a closed period. Each line alone says which; the others are asked again together.
            var kept = new List<(string Key, FirmHoliday Holiday)>();
            foreach (var a in accepted)
            {
                if (await GuardAsync([a.Holiday]) is { } refusal)
                {
                    results.Add((a.Key, null, refusal));
                }
                else
                {
                    kept.Add(a);
                }
            }

            if (kept.Count > 0 && await GuardAsync(kept.Select(k => k.Holiday)) is { } together)
            {
                results.AddRange(kept.Select(k => (k.Key, (FirmHoliday?)null, (FieldProblem?)together)));
                kept.Clear();
            }

            accepted = kept;
        }

        return (results, accepted);
    }

    /// <summary>What validation reads.</summary>
    /// <param name="ThisYear">The Tenant's current year: dated holidays before it never block a yearly one.</param>
    private sealed record Lookups(
        List<FirmHoliday> Existing, HashSet<string> Countries, HashSet<string> States, HashSet<string> Municipalities, HashSet<Guid> Offices, int ThisYear);

    /// <summary>A holiday as the calendars hold it: its day and where it applies.</summary>
    internal sealed record Held(FirmHolidayDay Day, HolidayPlace Place);

    private sealed record Snapshot(IReadOnlyList<Held> Holidays, IReadOnlyList<OfficePlace> Offices, BusinessCalendars Calendars);
}

/// <summary>What the User sends; null fields are reported as required (or take their default: the whole firm, the whole day).</summary>
public sealed record FirmHolidayInput(
    DateOnly? Date, bool? EveryYear, string? Name, HolidayScope? Scope = null, string? CountryCode = null, string? Uf = null,
    string? MunicipalityCode = null, Guid? OfficeId = null, decimal? HoursOff = null, bool? CountsForDeadlines = null, string? Code = null);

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
