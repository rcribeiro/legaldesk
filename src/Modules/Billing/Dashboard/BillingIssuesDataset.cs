using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Dashboard;

/// <summary>
/// The <c>billing-issues</c> Dataset (spec billing-arrangements §13a): Billing Issues counted by <c>code</c>, <c>state</c> and
/// <c>itemKind</c>, and by the day raised (<c>openedOn</c>, the Tenant's day; by day, week or month). Row scope is the Billing Issues list's: every issue of the Tenant, for a Profile with
/// <c>billing-issues.view</c>. One grouped query (at most a few dozen rows), served by the <c>(state, …)</c> indexes.
/// </summary>
internal sealed class BillingIssuesDataset(BillingDbContext db, TimeProvider clock) : IDataset, IDatasetKey
{
    public static string DatasetKey => "billing-issues";

    public string Key => DatasetKey;

    public IReadOnlyList<string> PermissionsAnyOf => [Permissions.BillingIssuesView];

    public DatasetFreshness Freshness => DatasetFreshness.Live;

    public IReadOnlyList<DatasetField> Fields { get; } =
    [
        DatasetField.Dimension("code", FieldType.Text),
        DatasetField.Dimension("state", FieldType.Enum),
        DatasetField.Dimension("itemKind", FieldType.Enum),
        DatasetField.Dimension("openedOn", FieldType.Date),
    ];

    /// <summary>Everyone with the Permission sees every issue: one scope.</summary>
    public string ScopeKey(AccessSnapshot access) => "all";

    public async Task<DatasetResult> QueryAsync(DatasetQuery query, AccessSnapshot access, CancellationToken ct)
    {
        var asOf = clock.GetUtcNow();
        if (!access.Has(Permissions.BillingIssuesView))
        {
            return new DatasetResult([], asOf); // the list's rule: no Permission, no rows
        }

        if (query.Measures.Any(m => m.Kind != MeasureKind.Count || m.Field is not null))
        {
            throw new DatasetQueryException("billing-issues is measured by count only.");
        }

        var groups = query.GroupBy.Select(g => g.Field).ToList();
        if (groups.Except(Fields.Select(f => f.Name)).FirstOrDefault() is { } unknown)
        {
            throw new DatasetQueryException($"Unknown field '{unknown}'.");
        }

        var issues = db.Issues.AsNoTracking();
        foreach (var filter in query.AllFilters)
        {
            var values = filter.AnyOf.ToList();
            var states = values.Select(v => Enum.TryParse<BillingIssueState>(v, true, out var s) ? s : (BillingIssueState)(-1)).ToList();
            var kinds = values.Select(v => Enum.TryParse<Contracts.ItemKind>(v, true, out var k) ? k : (Contracts.ItemKind)(-1)).ToList();
            issues = filter.Field switch
            {
                "code" => issues.Where(i => values.Contains(i.Code)),
                "state" => issues.Where(i => states.Contains(i.State)),
                "itemKind" => issues.Where(i => kinds.Contains(i.ItemKind)),
                _ => throw new DatasetQueryException($"Field '{filter.Field}' can't filter."),
            };
        }

        if (query.Period is { } period)
        {
            issues = issues.Where(i => i.OpenedOn >= period.From && i.OpenedOn <= period.To);
        }

        // Grouped in the database (by the stored day only when asked: a few rows per code and day), then into weeks or months here.
        List<(string Code, BillingIssueState State, Contracts.ItemKind Kind, DateOnly? Day, int Count)> counted = groups.Contains("openedOn")
            ? [.. (await issues.GroupBy(i => new { i.Code, i.State, i.ItemKind, i.OpenedOn }).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct))
                .Select(g => (g.Key.Code, g.Key.State, g.Key.ItemKind, (DateOnly?)g.Key.OpenedOn, g.Count))]
            : [.. (await issues.GroupBy(i => new { i.Code, i.State, i.ItemKind }).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct))
                .Select(g => (g.Key.Code, g.Key.State, g.Key.ItemKind, (DateOnly?)null, g.Count))];
        var grain = query.GroupBy.FirstOrDefault(g => g.Field == "openedOn")?.Grain ?? DateGrain.Day;
        var rows = counted
            .GroupBy(c => string.Join('\u001f', groups.Select(field => field switch
            {
                "code" => c.Code,
                "state" => c.State.ToString(),
                "itemKind" => c.Kind.ToString(),
                _ => Bucket(c.Day!.Value, grain),
            })), StringComparer.Ordinal)
            .Select(g => (Keys: groups.Count == 0 ? [] : g.Key.Split('\u001f'), Count: g.Sum(c => c.Count)))
            .OrderByDescending(r => r.Count)
            .ThenBy(r => string.Join('\u001f', r.Keys), StringComparer.Ordinal)
            .ToList();

        var truncated = false;
        if (query.TopN is { } top && rows.Count > top)
        {
            var rest = rows.Skip(top).Sum(r => r.Count);
            rows = [.. rows.Take(top), (Keys: groups.Select(_ => DimensionValue.OthersKey).ToArray(), Count: rest)];
            truncated = true;
        }

        return new DatasetResult(
            [.. rows.Select(r => new DatasetRow(
                [.. r.Keys.Select(k => k == DimensionValue.OthersKey ? DimensionValue.Others : new DimensionValue(k))],
                [.. query.Measures.Select(_ => (decimal)r.Count)]))],
            asOf,
            truncated);
    }

    /// <summary>A day as itself, its week (from Monday) or its month.</summary>
    private static string Bucket(DateOnly day, DateGrain grain)
    {
        var start = grain switch
        {
            DateGrain.Month => new DateOnly(day.Year, day.Month, 1),
            DateGrain.Week => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
            _ => day,
        };
        return start.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    }
}
