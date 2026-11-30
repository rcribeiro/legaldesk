using LegalDesk.Platform.Dashboard.Contracts;

namespace LegalDesk.Platform.DataIssues.Dashboard;

/// <summary>
/// <c>admin.data-issues</c>, "Pendências de cadastro" (docs/specs/home-dashboard.md §4): the open Data Issues, their total and
/// a bar per kind (the record type and the code, as the Data Issues list counts them), the 7 largest and "Outros". The browser
/// names each kind with the Data Issues screen's wording. Each bar opens the list filtered by that kind; the Widget opens the
/// list of open issues.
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

    public async Task<WidgetResult> RunAsync(WidgetRun run, CancellationToken cancellationToken)
    {
        var result = await run.Data.QueryAsync(DataIssuesDataset.DatasetKey, new DatasetQuery(
            [new DatasetGroup("entity"), new DatasetGroup("code")], [DatasetMeasure.Count], [new DatasetFilter("status", ["Open"])]), cancellationToken);
        var categories = result.Rows.Select(r =>
        {
            var (entity, code) = (r.Dimensions[0].Key, r.Dimensions[1].Key);
            return new BarCategory($"{entity}:{code}", null, r.Measures[0], $"/data-issues?entity={Uri.EscapeDataString(entity)}&code={Uri.EscapeDataString(code)}&status=Open");
        });
        return new WidgetResult(
            new BarData(ValueUnit.Count, result.Rows.Sum(r => r.Measures[0]), result.Rows.Count, CategoryFold.Fold(categories)),
            result.AsOf,
            Link);
    }
}
