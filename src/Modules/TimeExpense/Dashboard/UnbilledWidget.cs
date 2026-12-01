using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Modules.TimeExpense.Dashboard;

/// <summary>
/// <c>time.unbilled</c>, "Horas não faturadas" (docs/specs/home-dashboard.md §4): billable, Unbilled Time Entries that are not
/// on a Pre-bill, whatever their date: the total Billable Time (ADR-0053 §1: what will be billed, a reviewer's cut included), the
/// number of Matters, and the minutes by Client (the 7 largest and "Outros").
/// <b>Hours only:</b> its value needs rates, which Billing defines. For Profiles that see everyone's time
/// (<c>time-entries.view-all</c>); the link opens the time entries list with the same filters, so it shows the same total.
/// </summary>
internal sealed class UnbilledWidget : IWidgetDefinition
{
    public const string WidgetKey = "time.unbilled";

    /// <summary>The time entries list over every date, everyone's time, with the Widget's filters (docs/ux/list-parity.md).</summary>
    public const string Link = "/time-entries?range=all&professionalId=all&f=billable:eq:true&f=billingStatus:in:Unbilled&f=onPreBill:eq:false";

    /// <summary>The Widget's filters on the <c>time-entries</c> Dataset; the link's <c>f</c> conditions say the same.</summary>
    public static IReadOnlyList<DatasetFilter> Filters { get; } =
    [
        new("billable", ["true"]),
        new("billingStatus", [nameof(BillingStatus.Unbilled)]),
        new("onPreBill", ["false"]),
    ];

    public string Key => WidgetKey;
    public WidgetArea Area => WidgetArea.Time;
    public WidgetVisual Visual => WidgetVisual.Kpi;
    public IReadOnlyList<WidgetSize> Sizes => [WidgetSize.M, WidgetSize.L];
    public WidgetSize DefaultSize => WidgetSize.L;
    public IReadOnlyList<WidgetSetting> Settings => [];
    public IReadOnlyList<string> Datasets => [TimeEntriesDataset.DatasetKey];
    public IReadOnlyList<string> ExtraPermissions => [Permissions.TimeEntriesViewAll, Permissions.TimeEntriesViewBilling];

    public async Task<WidgetResult> RunAsync(WidgetRun run, CancellationToken cancellationToken)
    {
        var result = await run.Data.QueryAsync(TimeEntriesDataset.DatasetKey, new DatasetQuery(
            [new DatasetGroup("client")], [DatasetMeasure.Sum("billableMinutes"), new DatasetMeasure(MeasureKind.Count, "matters")], Filters), cancellationToken);
        var categories = result.Rows.Select(r => new BarCategory(r.Dimensions[0].Key, r.Dimensions[0].Label, r.Measures[0]));
        return new WidgetResult(
            new BarData(ValueUnit.Minutes, result.Rows.Sum(r => r.Measures[0]), (int)result.Rows.Sum(r => r.Measures[1]), CategoryFold.Fold(categories)),
            result.AsOf,
            Link);
    }
}
