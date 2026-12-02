using System.Globalization;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Indicators.Domain;
using LegalDesk.Platform.Indicators.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Indicators.Application;

/// <summary>Correction Indexes and their monthly values (<see cref="ICorrectionIndexes"/>; docs/specs/billing-methods-m3b.md §3.3, §3.5).</summary>
internal sealed class CorrectionIndexService(IndicatorsDbContext db, TimeProvider clock) : ICorrectionIndexes
{
    public async Task<IndexSeries?> SeriesAsync(string code, DateOnly fromMonth, DateOnly toMonth, CancellationToken cancellationToken)
    {
        var index = await db.CorrectionIndexes.AsNoTracking().Where(i => i.Code == code)
            .Select(i => new { i.Id, i.Code, i.Name, i.Kind }).SingleOrDefaultAsync(cancellationToken);
        if (index is null)
        {
            return null;
        }

        var first = IndexSeries.Month(fromMonth).AddMonths(-1); // the accumulated and factor kinds read the month before
        var last = IndexSeries.Month(toMonth);
        var values = await db.CorrectionIndexValues.AsNoTracking()
            .Where(v => v.IndexId == index.Id && v.Month >= first && v.Month <= last)
            .ToDictionaryAsync(v => v.Month, v => v.Value, cancellationToken);
        return new IndexSeries(index.Id, index.Code, index.Name, index.Kind, values);
    }

    public Task<List<CorrectionIndex>> ListAsync(CancellationToken cancellationToken) =>
        db.CorrectionIndexes.AsNoTracking().OrderBy(i => i.Code).ToListAsync(cancellationToken);

    /// <summary>An index the Tenant keeps itself (its values typed or migrated).</summary>
    public async Task<Outcome<CorrectionIndex>> CreateAsync(string? code, string? name, CorrectionIndexKind? kind, string by, CancellationToken cancellationToken)
    {
        var problems = new List<FieldProblem>();
        var trimmed = code?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > CorrectionIndex.CodeMaxLength)
        {
            problems.Add(new("code", string.IsNullOrEmpty(trimmed) ? "required" : "too-long", $"A code of up to {CorrectionIndex.CodeMaxLength} characters is required."));
        }
        else if (await db.CorrectionIndexes.AnyAsync(i => i.Code == trimmed, cancellationToken))
        {
            problems.Add(new("code", "duplicate-code", "Another index has this code."));
        }

        Name(name, problems);
        if (problems.Count > 0)
        {
            return Outcome<CorrectionIndex>.Invalid(problems);
        }

        var now = clock.GetUtcNow();
        var index = CorrectionIndex.Create(trimmed!, name!.Trim(), kind ?? CorrectionIndexKind.MonthlyPercent, IndexSource.Tenant, null, by, now);
        db.CorrectionIndexes.Add(index);
        db.Changes.Add(IndicatorChange.Of("index", index.Code, null, $"{index.Kind}", by, now));
        await IndicatorChanges.SaveAsync(db, cancellationToken);
        return Outcome<CorrectionIndex>.Ok(index);
    }

    public async Task<Outcome<CorrectionIndex>> ChangeAsync(Guid id, int version, string? name, CorrectionIndexKind? kind, bool? active, string by, CancellationToken cancellationToken)
    {
        var index = await db.CorrectionIndexes.SingleOrDefaultAsync(i => i.Id == id, cancellationToken);
        if (index is null)
        {
            return Outcome<CorrectionIndex>.Missing();
        }

        if (index.Version != version)
        {
            return Outcome<CorrectionIndex>.Conflict();
        }

        var problems = new List<FieldProblem>();
        Name(name, problems);
        if (index.Source == IndexSource.BcbSgs && kind is { } k && k != index.Kind)
        {
            problems.Add(new("kind", "imported-kind", "An imported index keeps the kind its source publishes."));
        }

        if (problems.Count > 0)
        {
            return Outcome<CorrectionIndex>.Invalid(problems);
        }

        var now = clock.GetUtcNow();
        db.Changes.Add(IndicatorChange.Of("index", index.Code, $"{index.Kind} {index.Active}", $"{kind ?? index.Kind} {active ?? index.Active}", by, now));
        index.Change(name!.Trim(), kind ?? index.Kind, active ?? index.Active, by, now);
        try
        {
            await IndicatorChanges.SaveAsync(db, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<CorrectionIndex>.Conflict();
        }

        return Outcome<CorrectionIndex>.Ok(index);
    }

    /// <summary>The values of one year (12 rows at most), for the year grid.</summary>
    public async Task<IReadOnlyList<CorrectionIndexValue>?> ValuesAsync(Guid id, int year, CancellationToken cancellationToken)
    {
        if (!await db.CorrectionIndexes.AnyAsync(i => i.Id == id, cancellationToken))
        {
            return null;
        }

        var (from, to) = (new DateOnly(year, 1, 1), new DateOnly(year, 12, 1));
        return await db.CorrectionIndexValues.AsNoTracking().Where(v => v.IndexId == id && v.Month >= from && v.Month <= to)
            .OrderBy(v => v.Month).ToListAsync(cancellationToken);
    }

    /// <summary>A month's value typed by the firm (<see cref="CorrectionIndexValue.Origin"/>); the only one the API changes or deletes.</summary>
    public const string TenantOrigin = "tenant";

    /// <summary>Problem code: the month's value was imported or migrated, so the firm can't change or delete it.</summary>
    public const string NotFirmValue = "not-firm-value";

    /// <summary>
    /// Types a month's value, or with <paramref name="delete"/> deletes it; a value the firm typed before is replaced (with its history
    /// row), an imported or migrated one is refused (<see cref="NotFirmValue"/>).
    /// </summary>
    public async Task<Outcome<CorrectionIndexValue?>> SetValueAsync(Guid id, DateOnly? month, decimal? value, bool delete, string? note, string by, CancellationToken cancellationToken)
    {
        var index = await db.CorrectionIndexes.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, cancellationToken);
        if (index is null)
        {
            return Outcome<CorrectionIndexValue?>.Missing();
        }

        var problems = new List<FieldProblem>();
        if (month is null)
        {
            problems.Add(new("month", "required", "The month is required."));
        }

        if (!delete && value is null)
        {
            problems.Add(new("value", "required", "The value is required."));
        }
        else if (value is { } v && (decimal.Round(v, 10) != v || Math.Abs(v) >= 100_000_000m))
        {
            problems.Add(new("value", "too-precise", "A value keeps at most 8 digits before and 10 after the decimal point."));
        }

        if (note is { Length: > CorrectionIndexValue.NoteMaxLength })
        {
            problems.Add(new("note", "too-long", $"At most {CorrectionIndexValue.NoteMaxLength} characters."));
        }

        if (problems.Count > 0)
        {
            return Outcome<CorrectionIndexValue?>.Invalid(problems);
        }

        var key = IndexSeries.Month(month!.Value);
        var now = clock.GetUtcNow();
        var row = await db.CorrectionIndexValues.SingleOrDefaultAsync(x => x.IndexId == id && x.Month == key, cancellationToken);
        var subject = $"{index.Code} {key:yyyy-MM}";

        // Imported (SGS) and migrated values are the record of what was published and used: the firm neither deletes nor
        // overwrites them (spec §3.5; the guide says so). It adds the months that have no value.
        if (row is not null && row.Origin != TenantOrigin)
        {
            return Outcome<CorrectionIndexValue?>.Invalid([new("month", NotFirmValue, "Only values the firm entered can be changed or deleted.")]);
        }

        if (delete)
        {
            if (row is null)
            {
                return Outcome<CorrectionIndexValue?>.Ok(null);
            }

            db.CorrectionIndexValues.Remove(row);
            db.Changes.Add(IndicatorChange.Of("index-value", subject, Text(row.Value), null, by, now));
        }
        else if (row is null)
        {
            row = CorrectionIndexValue.Create(id, key, value!.Value, TenantOrigin, note, by, now);
            db.CorrectionIndexValues.Add(row);
            db.Changes.Add(IndicatorChange.Of("index-value", subject, null, Text(value.Value), by, now));
        }
        else
        {
            db.Changes.Add(IndicatorChange.Of("index-value", subject, Text(row.Value), Text(value!.Value), by, now));
            row.Change(value.Value, TenantOrigin, note, by, now);
        }

        await IndicatorChanges.SaveAsync(db, cancellationToken);
        return Outcome<CorrectionIndexValue?>.Ok(delete ? null : row);
    }

    private static void Name(string? name, List<FieldProblem> problems)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > CorrectionIndex.NameMaxLength)
        {
            problems.Add(new("name", string.IsNullOrWhiteSpace(name) ? "required" : "too-long", $"A name of up to {CorrectionIndex.NameMaxLength} characters is required."));
        }
    }

    private static string Text(decimal value) => value.ToString(CultureInfo.InvariantCulture);
}
