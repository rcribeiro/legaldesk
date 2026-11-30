using System.Globalization;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Modules.TimeExpense.Dashboard;

/// <summary>Whether the session User has a Professional, looked up once per scope (the catalogue asks for every time Widget).</summary>
internal sealed class OwnProfessional(TimeExpenseDbContext db)
{
    private Task<Guid?>? _id;

    public Task<Guid?> IdAsync(string login, CancellationToken ct) => _id ??= TimeEntryScope.OwnProfessionalIdAsync(db, login, ct);
}

/// <summary>The Widgets about the User's own time are offered only to a User linked to a Professional (spec §4).</summary>
internal abstract class OwnTimeWidget(OwnProfessional own) : IWidgetDefinition
{
    public abstract string Key { get; }
    public WidgetArea Area => WidgetArea.Time;
    public abstract WidgetVisual Visual { get; }
    public abstract IReadOnlyList<WidgetSize> Sizes { get; }
    public WidgetSize DefaultSize => Sizes[0];
    public virtual IReadOnlyList<WidgetSetting> Settings => [];
    public abstract IReadOnlyList<string> Datasets { get; }
    public IReadOnlyList<string> ExtraPermissions => [];

    /// <summary>"My" data: never shared in the cache with another User, even one who sees everyone's time.</summary>
    public string ScopeKey(AccessSnapshot access) => "me:" + access.Login;

    public async Task<bool> IsOfferedAsync(AccessSnapshot access, CancellationToken cancellationToken) =>
        await own.IdAsync(access.Login, cancellationToken) is not null;

    public abstract Task<WidgetResult> RunAsync(WidgetRun run, CancellationToken cancellationToken);

    protected static DatasetFilter Mine { get; } = new("professional", [TimeEntriesDataset.Me]);

    /// <summary>
    /// The User's own days from the <c>professional-days</c> Dataset. Every own-time Widget asks the same query for the same
    /// period, so in one batch it runs once (spec §7.3).
    /// </summary>
    protected static async Task<List<(Guid Professional, DateOnly Day, decimal Expected, decimal Recorded, decimal Missing)>> DaysAsync(
        WidgetRun run, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var result = await run.Data.QueryAsync(ProfessionalDaysDataset.DatasetKey, new DatasetQuery(
            [new DatasetGroup("professional"), new DatasetGroup("workedOn")],
            [DatasetMeasure.Sum("expectedMinutes"), DatasetMeasure.Sum("recordedMinutes"), DatasetMeasure.Sum("missingMinutes")],
            [Mine],
            new DateRange(from, to)), ct);
        return [.. result.Rows.Select(r => (
            Guid.Parse(r.Dimensions[0].Key),
            DateOnly.ParseExact(r.Dimensions[1].Key, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            r.Measures[0], r.Measures[1], r.Measures[2]))];
    }


    protected static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The time entries list from <paramref name="from"/> to <paramref name="to"/>: the same days, so the same total.</summary>
    protected static string TimesheetLink(DateOnly from, DateOnly to) => $"/time-entries?from={Iso(from)}&to={Iso(to)}";

    /// <summary>The Timesheet with one day selected.</summary>
    protected static string DayLink(DateOnly day) => $"/time-entries?from={Iso(day)}&day={Iso(day)}";
}

/// <summary>
/// <c>time.my-hours-target</c>, "Minhas horas x meta" (spec §4): recorded minutes against the Hours Target of this week
/// (Monday to Sunday) or month, with the target to date (working days up to and including today). "Na meta" when recorded
/// reaches the target to date.
/// </summary>
internal sealed class MyHoursTargetWidget(OwnProfessional own, TimeExpenseClock clock) : OwnTimeWidget(own)
{
    public const string WidgetKey = "time.my-hours-target";

    public override string Key => WidgetKey;
    public override WidgetVisual Visual => WidgetVisual.Progress;
    public override IReadOnlyList<WidgetSize> Sizes => [WidgetSize.S, WidgetSize.M];
    public override IReadOnlyList<WidgetSetting> Settings => [new("period", ["week", "month"], "week")];
    public override IReadOnlyList<string> Datasets => [ProfessionalDaysDataset.DatasetKey];

    public override async Task<WidgetResult> RunAsync(WidgetRun run, CancellationToken ct)
    {
        var today = clock.Today;
        var (from, to) = run.Setting("period") == "month"
            ? (Professional.Month(today), Professional.Month(today).AddMonths(1).AddDays(-1))
            : (today.AddDays(-(((int)today.DayOfWeek + 6) % 7)), today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).AddDays(6));
        var days = await DaysAsync(run, from, to, ct);
        var recorded = HoursTarget.WholeMinutes(days.Sum(d => d.Recorded));
        var target = HoursTarget.WholeMinutes(days.Sum(d => d.Expected));
        var toDate = HoursTarget.WholeMinutes(days.Where(d => d.Day <= today).Sum(d => d.Expected));
        var onTarget = recorded >= toDate;
        return new WidgetResult(
            new ProgressData(recorded, target, toDate, onTarget ? "on-target" : "behind", onTarget ? 0 : toDate - recorded, Iso(from), Iso(to)),
            clock.Now,
            TimesheetLink(from, to));
    }
}

/// <summary>The <c>progress</c> visual's data (web <c>components/charts/chart-data.ts</c> <c>ProgressData</c>).</summary>
internal sealed record ProgressData(int RecordedMinutes, int TargetMinutes, int TargetToDateMinutes, string Status, int BehindMinutes, string From, string To);

/// <summary>
/// <c>time.missing-time</c>, "Timesheets atrasados" (spec §4): the User's past working days with Missing Time in the Missing
/// Time window, newest first, at most 8, then how many more. The window starts at <see cref="IOpenPeriods"/>' first open day
/// (the month of yesterday until a Cut-off exists), never before the first Professional Period, and ends yesterday: today
/// and future days never count.
/// </summary>
internal sealed class MissingTimeWidget(OwnProfessional own, TimeExpenseClock clock, IOpenPeriods openPeriods) : OwnTimeWidget(own)
{
    public const string WidgetKey = "time.missing-time";
    public const int MaxItems = 8;

    public override string Key => WidgetKey;
    public override WidgetVisual Visual => WidgetVisual.List;
    public override IReadOnlyList<WidgetSize> Sizes => [WidgetSize.S, WidgetSize.M];
    public override IReadOnlyList<string> Datasets => [ProfessionalDaysDataset.DatasetKey];

    public override async Task<WidgetResult> RunAsync(WidgetRun run, CancellationToken ct)
    {
        var today = clock.Today;
        var yesterday = today.AddDays(-1);

        // Whole months, so the query is the same as "Minhas horas x meta" for this month and runs once in a batch (spec §7.3).
        var from = Professional.Month(yesterday);
        var windowStart = from;
        var days = await DaysAsync(run, from, Professional.Month(yesterday).AddMonths(1).AddDays(-1), ct);
        if (days.Count > 0)
        {
            // Never more than about a year back: the query stays within the Dataset's limit whatever the open periods say.
            var earliest = Professional.Month(yesterday.AddDays(-366));
            var start = await openPeriods.FirstOpenDayAsync(days[0].Professional, today, ct);
            start = start < earliest ? earliest : start;
            windowStart = start;
            if (start < from)
            {
                days = [.. await DaysAsync(run, Professional.Month(start), from.AddDays(-1), ct), .. days];
            }

            days = [.. days.Where(d => d.Day >= start)];
        }

        var missing = days
            .Where(d => d.Day <= yesterday && d.Expected > 0 && d.Missing > 0)
            .OrderByDescending(d => d.Day)
            .Select(d => new MissingDay(Iso(d.Day), HoursTarget.WholeMinutes(d.Recorded), HoursTarget.WholeMinutes(d.Missing), DayLink(d.Day)))
            .ToList();
        var asOf = clock.Now;
        return new WidgetResult(new MissingTimeData([.. missing.Take(MaxItems)], Math.Max(0, missing.Count - MaxItems)), asOf, TimesheetLink(windowStart, yesterday));
    }
}

internal sealed record MissingDay(string Day, int RecordedMinutes, int MissingMinutes, string Link);

internal sealed record MissingTimeData(IReadOnlyList<MissingDay> Days, int More);

/// <summary>
/// <c>time.my-hours-by-matter</c>, "Minhas horas por caso" (spec §4): the User's minutes this month by Matter, longest first,
/// the top 7 and "Outros". Each bar links to the Timesheet filtered by the month and the Matter.
/// </summary>
internal sealed class MyHoursByMatterWidget(OwnProfessional own, TimeExpenseClock clock) : OwnTimeWidget(own)
{
    public const string WidgetKey = "time.my-hours-by-matter";

    public override string Key => WidgetKey;
    public override WidgetVisual Visual => WidgetVisual.Bar;
    public override IReadOnlyList<WidgetSize> Sizes => [WidgetSize.M, WidgetSize.L];
    public override IReadOnlyList<string> Datasets => [TimeEntriesDataset.DatasetKey];

    public override async Task<WidgetResult> RunAsync(WidgetRun run, CancellationToken ct)
    {
        var from = Professional.Month(clock.Today);
        var to = from.AddMonths(1).AddDays(-1);
        var result = await run.Data.QueryAsync(TimeEntriesDataset.DatasetKey, new DatasetQuery(
            [new DatasetGroup("matter")], [DatasetMeasure.Sum("minutes")], [Mine], new DateRange(from, to)), ct);
        var categories = result.Rows.Select(r => new BarCategory(r.Dimensions[0].Key, r.Dimensions[0].Label, r.Measures[0], $"{TimesheetLink(from, to)}&matterId={r.Dimensions[0].Key}"));
        return new WidgetResult(
            new BarData(ValueUnit.Minutes, result.Rows.Sum(r => r.Measures[0]), result.Rows.Count, CategoryFold.Fold(categories)),
            result.AsOf,
            TimesheetLink(from, to));
    }
}
