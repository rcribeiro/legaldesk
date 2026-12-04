using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Localities.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Legal.Application;

public static class ReferenceLists
{
    /// <summary>The URL name of each list (<c>/api/reference-lists/{list}</c>).</summary>
    public static readonly IReadOnlyDictionary<string, ReferenceList> BySlug = new Dictionary<string, ReferenceList>(StringComparer.Ordinal)
    {
        ["offices"] = ReferenceList.Office,
        ["practice-areas"] = ReferenceList.PracticeArea,
        ["practice-subareas"] = ReferenceList.PracticeSubarea,
        ["practice-groups"] = ReferenceList.PracticeGroup,
        ["client-groups"] = ReferenceList.ClientGroup,
    };
}

/// <summary>The fields every Reference List screen may be sorted and filtered by (docs/ux/list-parity.md).</summary>
internal static class ReferenceListFields<T>
    where T : ReferenceListEntry
{
    public static readonly ListFields<T> Fields = typeof(T) == typeof(Office) ? (ListFields<T>)(object)OfficeFields() : Common<T>();

    private static ListFields<TEntry> Common<TEntry>()
        where TEntry : ReferenceListEntry => new ListFields<TEntry>()
        .Code("code", e => e.Code)
        .Text("name", e => e.Name, key: e => e.NameSearch)
        .Text("nameEn", e => e.NameEn)
        .Text("nameEs", e => e.NameEs)
        .Boolean("active", e => e.Active)
        .ThenBy(e => e.Id)
        .SortByDefault("name");

    /// <summary>Offices also filter by their location (ADR-0054 §2); the UF is the Municipality's, shown but not stored.</summary>
    private static ListFields<Office> OfficeFields() => Common<Office>()
        .Code("countryCode", o => o.CountryCode)
        .Code("municipalityCode", o => o.MunicipalityCode, sortable: false);
}

/// <summary>
/// Reads and changes the Reference Lists. Changes need <c>configuration.manage</c> (the endpoints check it). Entries are never
/// deleted: deactivate instead.
/// </summary>
internal sealed class ReferenceListService(
    LegalDbContext db, LegalClock clock, ILocalities localities, IDataIssues dataIssues, IServiceProvider services)
{
    public async Task<ReferenceEntryPage> ListAsync<T>(ReferenceEntryQuery q, ListCriteria<T> criteria, CancellationToken ct)
        where T : ReferenceListEntry
    {
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        var query = Filtered(q, criteria);
        int? total = q.Count ? await query.CountAsync(ct) : null; // the first page only: the next ones keep its total
        // Keyset pages in the order asked for, never OFFSET (ADR-0048): the rows after the previous page's last one.
        var keyset = await criteria.PageAsync(query, db.Database, e => e, q.After, pageSize, ct);
        return new ReferenceEntryPage(await ViewsAsync(keyset.Items, ct), total, keyset.Next, pageSize);
    }

    /// <summary>The list's entries with these filters, in its order, as a CSV export (a few thousand rows at most).</summary>
    public async Task<ListExport> ExportAsync<T>(ReferenceEntryQuery q, ListCriteria<T> criteria, CancellationToken ct)
        where T : ReferenceListEntry
    {
        var query = Filtered(q, criteria);
        var rows = await ViewsAsync(await criteria.Order(query, db.Database).ToListAsync(ct), ct);
        return ListExport.Of(rows.Count, () => ListCsv.From(rows), [
            ("code", r => r.Code), ("name", r => r.Name), ("name_en", r => r.NameEn), ("name_es", r => r.NameEs), ("active", r => r.Active),
            ("practice_area", r => r.PracticeArea?.Name), ("country", r => r.CountryCode), ("municipality_code", r => r.MunicipalityCode),
            ("municipality", r => r.MunicipalityName), ("uf", r => r.Uf)]);
    }

    /// <summary>Views of entries; a sub-area carries its Practice Area's names (screens show "Área › Subárea").</summary>
    private async Task<IReadOnlyList<ReferenceEntryView>> ViewsAsync<T>(IReadOnlyList<T> entries, CancellationToken ct)
        where T : ReferenceListEntry
    {
        var areaIds = entries.OfType<PracticeSubarea>().Select(s => s.PracticeAreaId).Distinct().ToList();
        var areas = areaIds.Count == 0
            ? new Dictionary<Guid, AreaNames>()
            : await db.PracticeAreas.AsNoTracking().Where(a => areaIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => new AreaNames(a.Name, a.NameEn, a.NameEs), ct);
        var places = await PlacesAsync(entries, ct);
        return entries.Select(e => ReferenceEntryView.From(e, e is PracticeSubarea sub ? areas.GetValueOrDefault(sub.PracticeAreaId) : null, places)).ToList();
    }

    /// <summary>The Municipalities of these Offices (one query per page); empty for other lists.</summary>
    private async Task<IReadOnlyDictionary<string, MunicipalityView>> PlacesAsync<T>(IReadOnlyList<T> entries, CancellationToken ct)
        where T : ReferenceListEntry
    {
        var codes = entries.OfType<Office>().Select(o => o.MunicipalityCode).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        return codes.Count == 0 ? new Dictionary<string, MunicipalityView>() : await localities.MunicipalitiesAsync(codes, ct);
    }

    private IQueryable<T> Filtered<T>(ReferenceEntryQuery q, ListCriteria<T> criteria)
        where T : ReferenceListEntry
    {
        var query = db.Set<T>().AsNoTracking();
        if (q.Active is { } active)
        {
            query = query.Where(e => e.Active == active);
        }

        if (q.Ids is { Count: > 0 } ids)
        {
            query = query.Where(e => ids.Contains(e.Id)); // the labels of chosen filter values (at most 100)
        }

        if (q.PracticeAreaId is { } areaId)
        {
            query = InArea(query, areaId);
        }

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            // Typed % and _ match literally; upper-case LIKE works on PostgreSQL and Oracle (ADR-0026).
            var key = ListText.Contains(ListText.SearchKey(q.Search) ?? "");
            var code = ListText.Contains(q.Search.Trim().ToUpperInvariant());
            query = query.Where(e => EF.Functions.Like(e.NameSearch, key, ListText.LikeEscape)
                || (e.Code != null && EF.Functions.Like(e.Code.ToUpper(), code, ListText.LikeEscape)));
        }

        return criteria.Filter(query);
    }

    /// <summary>Sub-areas of one Practice Area; other lists have no area and are returned as they are.</summary>
    private static IQueryable<T> InArea<T>(IQueryable<T> query, Guid areaId)
        where T : ReferenceListEntry =>
        query is IQueryable<PracticeSubarea> subareas ? (IQueryable<T>)subareas.Where(s => s.PracticeAreaId == areaId) : query;

    public async Task<ReferenceEntryView?> GetAsync<T>(Guid id, CancellationToken ct)
        where T : ReferenceListEntry =>
        await db.Set<T>().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct) is { } entry ? (await ViewsAsync([entry], ct))[0] : null;

    public async Task<Outcome<ReferenceEntryView>> CreateAsync<T>(
        ReferenceEntryData data, Guid? practiceAreaId, OfficeLocationInput? location, Actor actor, CancellationToken ct)
        where T : ReferenceListEntry, new()
    {
        var problems = await ValidateAsync<T>(data, exceptId: null, practiceAreaId, current: null, ct);
        var place = typeof(T) == typeof(Office) ? await ValidateLocationAsync(location ?? new(Office.DefaultCountry, null), problems, ct) : null;
        if (typeof(T) == typeof(PracticeSubarea))
        {
            if (practiceAreaId is null)
            {
                problems.Insert(0, new("practiceAreaId", "required", "Choose the Practice Area this sub-area belongs to."));
            }
            else if (!await db.PracticeAreas.AnyAsync(a => a.Id == practiceAreaId, ct))
            {
                problems.Insert(0, new("practiceAreaId", "not-found", "This Practice Area does not exist."));
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<ReferenceEntryView>.Invalid(problems);
        }

        var entry = new T();
        entry.Initialize(actor.Login, clock.Now);
        if (entry is PracticeSubarea subarea)
        {
            subarea.PracticeAreaId = practiceAreaId!.Value;
        }

        entry.Update(data, actor.Login, clock.Now);
        if (entry is Office office && place is { } p)
        {
            office.SetLocation(p.CountryCode!, p.MunicipalityCode, actor.Login, clock.Now);
        }

        db.Set<T>().Add(entry);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Duplicate(); // another User saved the same code or name in between (the unique indexes, ADR-0003: integrity)
        }

        if (entry is Office)
        {
            services.GetService<IBusinessDays>()?.Forget(); // a new Office has its own calendar at once on this instance
        }

        return Outcome<ReferenceEntryView>.Ok((await ViewsAsync([entry], ct))[0]);
    }

    /// <summary>
    /// Changes an entry. An Office's location changes only when <paramref name="location"/> is sent (null keeps it), so
    /// activating or deactivating an Office never moves it.
    /// </summary>
    public async Task<Outcome<ReferenceEntryView>> UpdateAsync<T>(
        Guid id, int version, ReferenceEntryData data, OfficeLocationInput? location, Actor actor, CancellationToken ct)
        where T : ReferenceListEntry
    {
        var entry = await db.Set<T>().FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null)
        {
            return Outcome<ReferenceEntryView>.Missing();
        }

        if (entry.Version != version)
        {
            return Outcome<ReferenceEntryView>.Conflict();
        }

        var problems = await ValidateAsync<T>(data, id, (entry as PracticeSubarea)?.PracticeAreaId, entry, ct);
        var place = entry is Office && location is not null ? await ValidateLocationAsync(location, problems, ct) : null;
        if (problems.Count > 0)
        {
            return Outcome<ReferenceEntryView>.Invalid(problems);
        }

        var moved = entry is Office office && place is { } p && !office.IsAt(p.CountryCode!, p.MunicipalityCode);
        if (moved && services.GetService<IOfficeCalendarGuard>() is { } guard
            && await guard.CheckMoveAsync(entry.Id, place!.CountryCode!, place.MunicipalityCode, ct) is { } refusal)
        {
            // Its calendar there would move or reopen a closed Cut-off period (ADR-0054 §6).
            return Outcome<ReferenceEntryView>.Invalid([new FieldProblem("municipalityCode", refusal.Code, refusal.Message, refusal.Params)]);
        }

        entry.Update(data, actor.Login, clock.Now);
        if (moved)
        {
            ((Office)(ReferenceListEntry)entry).SetLocation(place!.CountryCode!, place.MunicipalityCode, actor.Login, clock.Now);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ReferenceEntryView>.Conflict();
        }
        catch (DbUpdateException)
        {
            return Duplicate();
        }

        if (entry is Office saved && place is not null)
        {
            await LegalDataIssues.ResolveAfterOfficeSaveAsync(dataIssues, saved, actor.Login, ct);
        }

        if (moved)
        {
            services.GetService<IBusinessDays>()?.Forget(); // its calendar changes at once on this instance
        }

        return Outcome<ReferenceEntryView>.Ok((await ViewsAsync([entry], ct))[0]);
    }

    /// <summary>
    /// A known country, and for Brazil an optional known Municipality (ADR-0032, ADR-0054 §2); a Municipality abroad is
    /// refused. Returns the normalized location, or null with problems added.
    /// </summary>
    private async Task<OfficeLocationInput?> ValidateLocationAsync(OfficeLocationInput location, List<FieldProblem> problems, CancellationToken ct)
    {
        var country = string.IsNullOrWhiteSpace(location.CountryCode) ? Office.DefaultCountry : location.CountryCode.Trim().ToUpperInvariant();
        var municipality = string.IsNullOrWhiteSpace(location.MunicipalityCode) ? null : location.MunicipalityCode.Trim();
        var before = problems.Count;
        if (country != Office.DefaultCountry && !(await localities.CountriesAsync(ct)).Any(c => c.IsoCode == country))
        {
            problems.Add(new("countryCode", "unknown-country", "Choose a country from the list."));
        }

        if (municipality is not null)
        {
            if (country != Office.DefaultCountry)
            {
                problems.Add(new("municipalityCode", "municipality-only-in-brazil", "Only an Office in Brazil has an IBGE Municipality."));
            }
            else if (!(await localities.MunicipalitiesAsync([municipality], ct)).ContainsKey(municipality))
            {
                problems.Add(new("municipalityCode", "unknown-municipality", "Choose the Municipality from the list."));
            }
        }

        return problems.Count > before ? null : new(country, municipality);
    }

    private static Outcome<ReferenceEntryView> Duplicate() =>
        Outcome<ReferenceEntryView>.Invalid("name", "duplicate-name", "Another entry of this list already has this code or name.");


    /// <summary>
    /// Lengths, and uniqueness of the code and name in the list (a sub-area's name within its Practice Area), checked only when
    /// they are new or changed: migrated duplicates stay editable until renamed (ADR-0028).
    /// </summary>
    private async Task<List<FieldProblem>> ValidateAsync<T>(ReferenceEntryData data, Guid? exceptId, Guid? practiceAreaId, T? current, CancellationToken ct)
        where T : ReferenceListEntry
    {
        var problems = new List<FieldProblem>();
        var code = data.Code?.Trim() ?? "";
        var name = data.Name?.Trim() ?? "";
        if (code.Length > ReferenceListEntry.CodeMaxLength)
        {
            problems.Add(new("code", "too-long", $"At most {ReferenceListEntry.CodeMaxLength} characters."));
        }
        else if (code.Length > 0 && !string.Equals(code, current?.Code, StringComparison.OrdinalIgnoreCase))
        {
            var upper = code.ToUpperInvariant();
            if (await db.Set<T>().AnyAsync(e => e.Id != exceptId && e.Code != null && e.Code.ToUpper() == upper, ct))
            {
                problems.Add(new("code", "duplicate-code", "Another entry of this list already has this code."));
            }
        }

        if (name.Length == 0)
        {
            problems.Add(new("name", "required", "The name is required."));
        }
        else if (name.Length > ReferenceListEntry.NameMaxLength)
        {
            problems.Add(new("name", "too-long", $"At most {ReferenceListEntry.NameMaxLength} characters."));
        }
        else
        {
            var key = ListText.SearchKey(name) ?? "";
            if (key != current?.NameSearch)
            {
                var same = db.Set<T>().Where(e => e.Id != exceptId && e.NameSearch == key);
                if (practiceAreaId is { } areaId)
                {
                    same = InArea(same, areaId);
                }

                if (await same.AnyAsync(ct))
                {
                    problems.Add(new("name", "duplicate-name", "Another entry of this list already has this name."));
                }
            }
        }

        foreach (var (path, value) in new[] { ("nameEn", data.NameEn), ("nameEs", data.NameEs) })
        {
            if (value?.Trim().Length > ReferenceListEntry.NameMaxLength)
            {
                problems.Add(new(path, "too-long", $"At most {ReferenceListEntry.NameMaxLength} characters."));
            }
        }

        return problems;
    }
}

public sealed record ReferenceEntryQuery(string? Search, bool? Active, Guid? PracticeAreaId, string? After, int PageSize, IReadOnlyList<Guid>? Ids = null, bool Count = true);

/// <summary>A Practice Area's names, as a sub-area shows them.</summary>
public sealed record AreaNames(string Name, string? NameEn, string? NameEs);

/// <summary>An entry as the API returns it; <paramref name="PracticeAreaId"/> only for sub-areas.</summary>
/// <remarks>The location fields are an Office's only: its country, its Municipality's IBGE code, name and UF.</remarks>
public sealed record ReferenceEntryView(
    Guid Id, int Version, string? Code, string Name, string? NameEn, string? NameEs, bool Active, Guid? PracticeAreaId, string? LegacyId,
    AreaNames? PracticeArea = null, string? CountryCode = null, string? MunicipalityCode = null, string? MunicipalityName = null, string? Uf = null)
{
    public static ReferenceEntryView From(ReferenceListEntry e, AreaNames? area = null, IReadOnlyDictionary<string, MunicipalityView>? places = null)
    {
        var view = new ReferenceEntryView(e.Id, e.Version, e.Code, e.Name, e.NameEn, e.NameEs, e.Active, (e as PracticeSubarea)?.PracticeAreaId, e.LegacyId, area);
        if (e is not Office office)
        {
            return view;
        }

        var place = office.MunicipalityCode is { } code ? places?.GetValueOrDefault(code) : null;
        return view with { CountryCode = office.CountryCode, MunicipalityCode = office.MunicipalityCode, MunicipalityName = place?.Name, Uf = place?.Uf };
    }
}

/// <summary>An Office's location as sent: the country (default Brazil) and, in Brazil, the IBGE Municipality (optional).</summary>
public sealed record OfficeLocationInput(string? CountryCode, string? MunicipalityCode);

/// <summary>
/// A page of a Reference List: <paramref name="Next"/> is the cursor of the next page (<c>after=</c>), null on the last one;
/// <paramref name="Total"/> only when counted (the first page, or <c>count=true</c>), null otherwise.
/// </summary>
public sealed record ReferenceEntryPage(IReadOnlyList<ReferenceEntryView> Items, int? Total, string? Next, int PageSize);

/// <summary>Legal's <see cref="IReferenceLists"/> and <see cref="IOfficeLocations"/>: the Reference Lists for other modules, read-only.</summary>
internal sealed class ReferenceListDirectory(LegalDbContext db, ILocalities localities) : IReferenceLists, IOfficeLocations
{
    public async Task<IReadOnlyList<OfficeLocation>> ListOfficesAsync(CancellationToken cancellationToken)
    {
        var offices = await db.Offices.AsNoTracking()
            .Select(o => new { o.Id, o.Code, o.Name, o.Active, o.CountryCode, o.MunicipalityCode }).ToListAsync(cancellationToken);
        var codes = offices.Select(o => o.MunicipalityCode).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        var places = codes.Count == 0 ? new Dictionary<string, MunicipalityView>() : await localities.MunicipalitiesAsync(codes, cancellationToken);
        return offices.Select(o => new OfficeLocation(o.Id, o.Code, o.Name, o.Active, o.CountryCode, o.MunicipalityCode,
            o.MunicipalityCode is { } c && places.TryGetValue(c, out var m) ? m.Uf : null)).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, ReferenceEntrySummary>> GetAsync(ReferenceList list, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, ReferenceEntrySummary>();
        foreach (var chunk in ids.Distinct().Chunk(500))
        {
            var entries = await Entries(db, list).Where(e => chunk.Contains(e.Id)).ToListAsync(cancellationToken);
            foreach (var e in entries)
            {
                result[e.Id] = new ReferenceEntrySummary(e.Id, e.Code, e.Name, e.NameEn, e.NameEs, e.Active);
            }
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<Guid, ReferenceEntrySummary>> ListAsync(ReferenceList list, CancellationToken cancellationToken) =>
        await Entries(db, list).ToDictionaryAsync(e => e.Id, e => new ReferenceEntrySummary(e.Id, e.Code, e.Name, e.NameEn, e.NameEs, e.Active), cancellationToken);

    public async Task<IReadOnlyDictionary<string, Guid>> FindByLegacyIdsAsync(
        ReferenceList list, string legacySource, IReadOnlyCollection<string> legacyIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var chunk in legacyIds.Distinct().Chunk(500))
        {
            var found = await Entries(db, list).Where(e => e.LegacySource == legacySource && chunk.Contains(e.LegacyId!))
                .Select(e => new { e.LegacyId, e.Id }).ToListAsync(cancellationToken);
            foreach (var f in found)
            {
                result[f.LegacyId!] = f.Id;
            }
        }

        return result;
    }

    internal static IQueryable<ReferenceListEntry> Entries(LegalDbContext db, ReferenceList list) => list switch
    {
        ReferenceList.Office => db.Offices.AsNoTracking(),
        ReferenceList.PracticeArea => db.PracticeAreas.AsNoTracking(),
        ReferenceList.PracticeSubarea => db.PracticeSubareas.AsNoTracking(),
        ReferenceList.PracticeGroup => db.PracticeGroups.AsNoTracking(),
        _ => db.ClientGroups.AsNoTracking(),
    };
}
