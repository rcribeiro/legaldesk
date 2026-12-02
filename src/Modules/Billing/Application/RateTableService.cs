using System.Globalization;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// Rate Tables and their versions by month (ADR-0039; docs/specs/rates-and-valuation.md, "Rate Table"). Read with <c>rates.view</c>,
/// changed with <c>rates.edit</c>. Every change is a <see cref="RateChange"/> row.
/// </summary>
internal sealed class RateTableService(BillingDbContext db, BillingClock clock, ICategoryDirectory categories, BillingCurrencies currencies, IDataIssues dataIssues)
{
    /// <summary>The largest rate a table accepts: numeric(18,4) leaves 14 integer digits.</summary>
    public const decimal MaxRate = 99_999_999_999_999m;

    /// <summary>The fields the Rate Tables list may be sorted and filtered by (docs/ux/list-parity.md).</summary>
    public static readonly ListFields<RateTable> Fields = new ListFields<RateTable>()
        .Code("code", t => t.Code)
        .Text("name", t => t.Name, key: t => t.NameSearch)
        .Code("currency", t => t.Currency)
        .Boolean("active", t => t.Active)
        .Date("latestVersion", t => t.LatestVersionFrom)
        .ThenBy(t => t.Id)
        .SortByDefault("code");

    public async Task<IReadOnlyList<RateTable>> ListAsync(bool? active, ListCriteria<RateTable> criteria, CancellationToken ct)
    {
        var query = db.RateTables.AsNoTracking();
        if (active is { } a)
        {
            query = query.Where(t => t.Active == a);
        }

        return await criteria.Order(criteria.Filter(query), db.Database).ToListAsync(ct);
    }

    /// <summary>Every table the list shows with these filters, in its order, as a CSV export: one column per Category of the latest version.</summary>
    public async Task<ListExport> ExportAsync(bool? active, ListCriteria<RateTable> criteria, CancellationToken ct)
    {
        var rows = await ListAsync(active, criteria, ct);
        var ids = rows.Select(r => r.Id).ToList();
        var latest = await db.RateTableVersions.AsNoTracking().Where(v => ids.Contains(v.RateTableId)).Include(v => v.Rates).ToListAsync(ct);
        var latestByTable = latest.GroupBy(v => v.RateTableId).ToDictionary(g => g.Key, g => g.MaxBy(v => v.EffectiveFrom)!);
        var all = await categories.ListAsync(ct);
        var columns = new List<(string, Func<RateTable, object?>)>
        {
            ("code", t => t.Code), ("name", t => t.Name), ("currency", t => t.Currency), ("active", t => t.Active),
            ("latest_version", t => Months.Text(t.LatestVersionFrom)),
        };
        foreach (var category in all)
        {
            var id = category.Id;
            columns.Add(($"rate_{category.Code}", t => latestByTable.GetValueOrDefault(t.Id)?.RateFor(id)));
        }

        return ListExport.Of(rows.Count, () => rows.ToAsyncEnumerable(), [.. columns]);
    }

    public Task<IReadOnlyList<CategorySummary>> CategoriesAsync(CancellationToken ct) => categories.ListAsync(ct);

    public async Task<RateTable?> GetAsync(Guid id, CancellationToken ct) =>
        await db.RateTables.AsNoTracking().Include(t => t.Versions).ThenInclude(v => v.Rates).AsSplitQuery().FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<RateChange>> HistoryAsync(RateSubject subject, Guid id, CancellationToken ct) =>
        await db.RateChanges.AsNoTracking().Where(c => c.Subject == subject && c.SubjectId == id).OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id).Take(500).ToListAsync(ct);

    public async Task<Outcome<RateTable>> CreateAsync(RateTableData data, string? currency, DateOnly? firstMonth, Actor actor, CancellationToken ct)
    {
        var problems = await ValidateAsync(data, null, ct);
        var code = currency?.Trim().ToUpperInvariant() ?? "";
        if (code.Length == 0)
        {
            problems.Add(new("currency", "required", "Choose the table's currency."));
        }
        else if (await currencies.CheckAsync("currency", code, null, ct) is { } unknown)
        {
            problems.Add(unknown);
        }

        if (firstMonth is null)
        {
            problems.Add(new("effectiveFrom", "required", "Choose the month the first rates start in."));
        }

        if (problems.Count > 0)
        {
            return Outcome<RateTable>.Invalid(problems);
        }

        var table = RateTable.Create(data, code, firstMonth!.Value, actor.Login, clock.Now);
        db.RateTables.Add(table);
        db.RateChanges.Add(RateChange.Record(RateSubject.RateTable, table.Id, RateChangeKind.Created, Months.Start(firstMonth.Value),
            $"code: → {table.Code}\nname: → {table.Name}\ncurrency: → {table.Currency}", actor.Login, clock.Now));
        return await SaveAsync(table, ct);
    }

    /// <summary>
    /// "Confirmar moeda" on a table the Pre-load flagged (its legacy currency had no ISO code): the currency shown or another active ISO one.
    /// The flag and its Data Issue are settled only here (or by a Pre-load re-run that finds the ISO code), never by another save.
    /// </summary>
    public async Task<Outcome<RateTable>> ConfirmCurrencyAsync(Guid id, int version, string? currency, Actor actor, CancellationToken ct)
    {
        var table = await db.RateTables.Include(t => t.Versions).ThenInclude(v => v.Rates).AsSplitQuery().FirstOrDefaultAsync(t => t.Id == id, ct);
        if (table is null)
        {
            return Outcome<RateTable>.Missing();
        }

        if (table.Version != version)
        {
            return Outcome<RateTable>.Conflict();
        }

        if (table.CurrencyCheck != CurrencyCheck.Unconfirmed)
        {
            return Outcome<RateTable>.Invalid("currency", "currency-already-confirmed", "This table's currency needs no confirmation.");
        }

        var code = currency?.Trim().ToUpperInvariant() ?? "";
        if (code.Length == 0)
        {
            return Outcome<RateTable>.Invalid("currency", "required", "Choose the table's currency.");
        }

        if (await currencies.CheckAsync("currency", code, null, ct) is { } unknown)
        {
            return Outcome<RateTable>.Invalid([unknown]);
        }

        var before = table.Currency;
        table.ConfirmCurrency(code, actor.Login, clock.Now);
        db.RateChanges.Add(RateChange.Record(RateSubject.RateTable, table.Id, RateChangeKind.Updated, null, $"currency: {before} → {code} (confirmed)", actor.Login, clock.Now));
        var saved = await SaveAsync(table, ct);
        if (saved.Value is not null)
        {
            await dataIssues.ResolveAsync(Preload.RatesPreload.TableEntity, table.Id, [BillingDataIssues.CurrencyNotIso], actor.Login, ct);
        }

        return saved;
    }

    public async Task<Outcome<RateTable>> UpdateAsync(Guid id, int version, RateTableData data, Actor actor, CancellationToken ct)
    {
        var table = await db.RateTables.Include(t => t.Versions).ThenInclude(v => v.Rates).AsSplitQuery().FirstOrDefaultAsync(t => t.Id == id, ct);
        if (table is null)
        {
            return Outcome<RateTable>.Missing();
        }

        if (table.Version != version)
        {
            return Outcome<RateTable>.Conflict();
        }

        var problems = await ValidateAsync(data, table, ct);
        if (problems.Count > 0)
        {
            return Outcome<RateTable>.Invalid(problems);
        }

        var before = (table.Code, table.Name, table.Active);
        table.Update(data, actor.Login, clock.Now);
        var detail = Detail(("code", before.Code, table.Code), ("name", before.Name, table.Name), ("active", Yes(before.Active), Yes(table.Active)));
        if (detail is not null)
        {
            db.RateChanges.Add(RateChange.Record(RateSubject.RateTable, table.Id, RateChangeKind.Updated, null, detail, actor.Login, clock.Now));
        }

        return await SaveAsync(table, ct);
    }

    /// <summary>
    /// Creates or replaces the version of <paramref name="month"/> with these rates. A Category left out has no rate in those months.
    /// Billed entries are never revalued (ADR-0041 §5), so a past month is allowed.
    /// </summary>
    public async Task<Outcome<RateTable>> SetVersionAsync(Guid id, int version, DateOnly month, IReadOnlyList<CategoryRateInput> rates, Actor actor, CancellationToken ct)
    {
        var table = await db.RateTables.Include(t => t.Versions).ThenInclude(v => v.Rates).AsSplitQuery().FirstOrDefaultAsync(t => t.Id == id, ct);
        if (table is null)
        {
            return Outcome<RateTable>.Missing();
        }

        if (table.Version != version)
        {
            return Outcome<RateTable>.Conflict();
        }

        var problems = new List<FieldProblem>();
        var known = (await categories.ListAsync(ct)).ToDictionary(c => c.Id);
        var seen = new HashSet<Guid>();
        for (var i = 0; i < rates.Count; i++)
        {
            var rate = rates[i];
            if (rate.CategoryId is not { } categoryId || !known.ContainsKey(categoryId))
            {
                problems.Add(new($"rates[{i}].categoryId", "unknown-category", "Choose one of the Tenant's Categories."));
            }
            else if (!seen.Add(categoryId))
            {
                problems.Add(new($"rates[{i}].categoryId", "duplicate-category", "Each Category has one rate per version."));
            }

            if (rate.Rate is not { } value)
            {
                problems.Add(new($"rates[{i}].rate", "required", "Type the hourly rate, or leave the Category out."));
            }
            else if (value < 0 || value > MaxRate || value.Scale > 4 && decimal.Round(value, 4) != value)
            {
                problems.Add(new($"rates[{i}].rate", "invalid-rate", "A rate is zero or more, with at most 4 decimal places."));
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<RateTable>.Invalid(problems);
        }

        var start = Months.Start(month);
        var existing = table.Versions.FirstOrDefault(v => v.EffectiveFrom == start);
        var before = existing?.Rates.ToDictionary(r => r.CategoryId, r => r.Rate) ?? [];
        var after = rates.ToDictionary(r => r.CategoryId!.Value, r => r.Rate!.Value);
        var lines = known.Values.Where(c => before.ContainsKey(c.Id) || after.ContainsKey(c.Id))
            .Select(c => ($"rate.{c.Code}", (string?)Amount(before.GetValueOrDefault(c.Id, -1m)), (string?)Amount(after.GetValueOrDefault(c.Id, -1m))))
            .ToArray();
        var detail = Detail(lines);
        if (existing is not null && detail is null)
        {
            return Outcome<RateTable>.Ok(table); // nothing changed: no history, no new version number
        }

        var saved = table.SetVersion(start, [.. after.Select(r => new CategoryRate(r.Key, r.Value))], actor.Login, clock.Now);
        MarkNew(saved, existing is null, before.Keys);
        db.RateChanges.Add(RateChange.Record(RateSubject.RateTable, table.Id, RateChangeKind.VersionSaved, start, detail, actor.Login, clock.Now));
        return await SaveAsync(table, ct);
    }

    public async Task<Outcome<RateTable>> RemoveVersionAsync(Guid id, int version, DateOnly month, Actor actor, CancellationToken ct)
    {
        var table = await db.RateTables.Include(t => t.Versions).ThenInclude(v => v.Rates).AsSplitQuery().FirstOrDefaultAsync(t => t.Id == id, ct);
        if (table is null)
        {
            return Outcome<RateTable>.Missing();
        }

        if (table.Version != version)
        {
            return Outcome<RateTable>.Conflict();
        }

        if (table.Versions.All(v => v.EffectiveFrom != Months.Start(month)))
        {
            return Outcome<RateTable>.Missing();
        }

        if (table.RemoveVersion(month, actor.Login, clock.Now) is not { } removed)
        {
            return Outcome<RateTable>.Invalid("effectiveFrom", "last-version", "A table keeps at least one version; deactivate the table instead.");
        }

        db.Remove(removed);
        db.RateChanges.Add(RateChange.Record(RateSubject.RateTable, table.Id, RateChangeKind.VersionRemoved, removed.EffectiveFrom, null, actor.Login, clock.Now));
        return await SaveAsync(table, ct);
    }

    /// <summary>
    /// Rows with keys the application sets (ValueGeneratedNever) reached through a tracked aggregate are taken as existing rows;
    /// a new version and new rates are inserts.
    /// </summary>
    private void MarkNew(RateTableVersion version, bool newVersion, IEnumerable<Guid> existingCategories)
    {
        db.ChangeTracker.DetectChanges();
        if (newVersion)
        {
            db.Entry(version).State = EntityState.Added;
        }

        var known = existingCategories.ToHashSet();
        foreach (var rate in version.Rates.Where(r => newVersion || !known.Contains(r.CategoryId)))
        {
            db.Entry(rate).State = EntityState.Added;
        }
    }

    private async Task<Outcome<RateTable>> SaveAsync(RateTable table, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<RateTable>.Conflict();
        }
        catch (DbUpdateException)
        {
            if (await CodeTakenAsync(table, ct))
            {
                return Outcome<RateTable>.Invalid("code", "duplicate-code", "Another Rate Table already has this code.");
            }

            throw;
        }

        return Outcome<RateTable>.Ok(table);
    }

    /// <summary>Two saves with the same code at once: the unique index refuses the second, which gets the usual answer.</summary>
    private async Task<bool> CodeTakenAsync(RateTable table, CancellationToken ct)
    {
        var upper = table.Code.ToUpperInvariant();
        var id = table.Id;
        db.ChangeTracker.Clear();
        return await db.RateTables.AsNoTracking().AnyAsync(t => t.Id != id && t.Code.ToUpper() == upper, ct);
    }

    private async Task<List<FieldProblem>> ValidateAsync(RateTableData data, RateTable? existing, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var code = data.Code?.Trim() ?? "";
        if (code.Length == 0)
        {
            problems.Add(new("code", "required", "The code is required."));
        }
        else if (code.Length > RateTable.CodeMaxLength)
        {
            problems.Add(new("code", "too-long", $"At most {RateTable.CodeMaxLength} characters."));
        }
        else
        {
            var upper = code.ToUpperInvariant();
            var exceptId = existing?.Id;
            if (await db.RateTables.AnyAsync(t => t.Id != exceptId && t.Code.ToUpper() == upper, ct))
            {
                problems.Add(new("code", "duplicate-code", "Another Rate Table already has this code."));
            }
        }

        if (string.IsNullOrWhiteSpace(data.Name))
        {
            problems.Add(new("name", "required", "The name is required."));
        }
        else if (data.Name.Trim().Length > RateTable.NameMaxLength)
        {
            problems.Add(new("name", "too-long", $"At most {RateTable.NameMaxLength} characters."));
        }

        return problems;
    }

    internal static string Yes(bool value) => value ? "yes" : "no";

    internal static string Amount(decimal value) => value < 0 ? "" : value.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>The changed fields, one per line as <c>field: before → after</c>; null when nothing changed.</summary>
    internal static string? Detail(params (string Field, string? Before, string? After)[] fields)
    {
        var lines = fields.Where(f => !string.Equals(f.Before ?? "", f.After ?? "", StringComparison.Ordinal))
            .Select(f => $"{f.Field}: {f.Before} → {f.After}").ToList();
        return lines.Count == 0 ? null : string.Join('\n', lines);
    }
}

/// <summary>A Category's rate as sent; both are required (problems name the missing one).</summary>
public sealed record CategoryRateInput(Guid? CategoryId, decimal? Rate);
