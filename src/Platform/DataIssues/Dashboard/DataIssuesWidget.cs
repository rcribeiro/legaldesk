using LegalDesk.Platform.Dashboard.Contracts;

namespace LegalDesk.Platform.DataIssues.Dashboard;

/// <summary>
/// <c>admin.data-issues</c>, "Pendências de cadastro" (docs/specs/home-dashboard.md §4): the open Data Issues, their total and
/// a bar per kind (the record type and the code's wording, as the Data Issues screen's type chips count them), the 7 largest
/// and "Outros". Codes that share a wording (<see cref="WordingOf"/>) are one bar, folded here before the top 7 so bars and
/// links agree. The browser names each kind with that screen's wording. Each bar opens the list filtered by that kind; the
/// Widget opens the list of open issues.
/// </summary>
internal sealed class DataIssuesWidget : IWidgetDefinition
{
    public const string WidgetKey = "admin.data-issues";

    public const string Link = "/data-issues?status=Open";

    public string Key => WidgetKey;
    public WidgetArea Area => WidgetArea.Administration;
    public WidgetVisual Visual => WidgetVisual.Kpi;
    public IReadOnlyList<WidgetSize> Sizes => [WidgetSize.M, WidgetSize.L];
    public WidgetSize DefaultSize => WidgetSize.M;
    public IReadOnlyList<WidgetSetting> Settings => [];
    public IReadOnlyList<string> Datasets => [DataIssuesDataset.DatasetKey];
    public IReadOnlyList<string> ExtraPermissions => [];

    /// <summary>
    /// The wording a code shares with others on the Data Issues screen (web <c>features/data-issues/messages.ts</c>, <c>issueKey</c>):
    /// every <c>truncated-*</c> code is "truncated", the two payor address codes are "payor-address", any other is itself.
    /// </summary>
    public static string WordingOf(string code) =>
        code.StartsWith(TruncatedPrefix, StringComparison.Ordinal) ? "truncated"
        : code is "payor-contact-address-of-other-person" or "payor-address-not-found" ? "payor-address"
        : code;

    private const string TruncatedPrefix = "truncated-";

    /// <summary>
    /// The open issues of one kind: its code, or for the truncated codes every code starting with <c>truncated-</c>; for the
    /// payor address pair, which no single list filter selects, the record type's open issues.
    /// </summary>
    private static string KindLink(string entity, IReadOnlyList<string> codes)
    {
        var list = $"/data-issues?entity={Uri.EscapeDataString(entity)}&status=Open";
        return codes.Count == 1 ? $"{list}&code={Uri.EscapeDataString(codes[0])}"
            : codes.All(c => c.StartsWith(TruncatedPrefix, StringComparison.Ordinal)) ? $"{list}&f=code:startsWith:{TruncatedPrefix}"
            : list;
    }

    public async Task<WidgetResult> RunAsync(WidgetRun run, CancellationToken cancellationToken)
    {
        var result = await run.Data.QueryAsync(DataIssuesDataset.DatasetKey, new DatasetQuery(
            [new DatasetGroup("entity"), new DatasetGroup("code")], [DatasetMeasure.Count], [new DatasetFilter("status", ["Open"])]), cancellationToken);
        var kinds = result.Rows
            .GroupBy(r => (Entity: r.Dimensions[0].Key, Wording: WordingOf(r.Dimensions[1].Key)))
            .Select(g => new BarCategory($"{g.Key.Entity}:{g.Key.Wording}", null, g.Sum(r => r.Measures[0]), KindLink(g.Key.Entity, [.. g.Select(r => r.Dimensions[1].Key)])))
            .ToList();
        return new WidgetResult(
            new BarData(ValueUnit.Count, result.Rows.Sum(r => r.Measures[0]), kinds.Count, CategoryFold.Fold(kinds)),
            result.AsOf,
            Link);
    }
}
