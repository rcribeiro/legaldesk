using LegalDesk.Platform.Dashboard.Contracts;

namespace LegalDesk.Modules.Billing.Dashboard;

/// <summary>
/// <c>billing.billing-issues</c>, "Pendências de faturamento" (spec billing-arrangements §13a): the open Billing Issues, their total
/// and a bar per code (the 7 largest and "Outros"), each opening the list filtered by that code; the Widget opens the open ones.
/// The browser names each code with the Billing Issues screen's wording.
/// </summary>
internal sealed class BillingIssuesWidget : IWidgetDefinition
{
    public const string WidgetKey = "billing.billing-issues";

    public const string Link = "/billing-issues?state=Open";

    public string Key => WidgetKey;
    public WidgetArea Area => WidgetArea.Administration;
    public WidgetVisual Visual => WidgetVisual.Kpi;
    public IReadOnlyList<WidgetSize> Sizes => [WidgetSize.M, WidgetSize.L];
    public WidgetSize DefaultSize => WidgetSize.M;
    public IReadOnlyList<WidgetSetting> Settings => [];
    public IReadOnlyList<string> Datasets => [BillingIssuesDataset.DatasetKey];
    public IReadOnlyList<string> ExtraPermissions => [];

    public async Task<WidgetResult> RunAsync(WidgetRun run, CancellationToken cancellationToken)
    {
        var result = await run.Data.QueryAsync(BillingIssuesDataset.DatasetKey, new DatasetQuery(
            [new DatasetGroup("code")], [DatasetMeasure.Count], [new DatasetFilter("state", ["Open"])]), cancellationToken);
        var codes = result.Rows
            .Select(r => new BarCategory(r.Dimensions[0].Key, null, r.Measures[0], $"{Link}&code={Uri.EscapeDataString(r.Dimensions[0].Key)}"))
            .ToList();
        return new WidgetResult(
            new BarData(ValueUnit.Count, result.Rows.Sum(r => r.Measures[0]), codes.Count, CategoryFold.Fold(codes)),
            result.AsOf,
            Link);
    }
}
