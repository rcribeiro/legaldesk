using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Dashboard;

/// <summary>
/// The <c>billing-issues</c> Dataset (spec billing-arrangements §13a): Billing Issues counted by <c>code</c>, <c>state</c> and
/// <c>itemKind</c>. Row scope is the Billing Issues list's: every issue of the Tenant, for a Profile with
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

        if (query.Period is not null)
        {
            throw new DatasetQueryException("billing-issues has no date field.");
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

        var counted = await issues.GroupBy(i => new { i.Code, i.State, i.ItemKind }).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var rows = counted
            .GroupBy(c => string.Join('\u001f', groups.Select(field => field switch
            {
                "code" => c.Key.Code,
                "state" => c.Key.State.ToString(),
                _ => c.Key.ItemKind.ToString(),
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
}
