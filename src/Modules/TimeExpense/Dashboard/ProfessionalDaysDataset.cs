using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Dashboard;

/// <summary>
/// The <c>professional-days</c> Dataset (docs/specs/home-dashboard.md §4): one row per Professional and working day of the
/// period, with the minutes expected (<see cref="HoursTarget"/>, from the Professional Period of that month), recorded and
/// missing. A day outside the working days that has recorded time also gets a row, with nothing expected, so every recorded
/// minute counts towards the target. Same Permission and row scope as <c>time-entries</c>; a period is required. Two queries:
/// the Professionals with their periods, and the minutes per Professional and day.
/// </summary>
internal sealed class ProfessionalDaysDataset(TimeExpenseDbContext db, IWorkingDays workingDays, TimeExpenseClock clock, IWorkGroupDirectory workGroups, WorkGroupDirectory directory) : IDataset, IDatasetKey
{
    public static string DatasetKey => "professional-days";

    /// <summary>A period longer than this is refused: the rows are computed per day in memory.</summary>
    public const int MaxDays = 400;

    public string Key => DatasetKey;

    public IReadOnlyList<string> PermissionsAnyOf => [Permissions.TimeEntriesRecord, Permissions.TimeEntriesViewAll];

    public DatasetFreshness Freshness => DatasetFreshness.Live;

    public IReadOnlyList<DatasetField> Fields { get; } =
    [
        DatasetField.Dimension("professional", FieldType.Reference),
        DatasetField.Dimension("workedOn", FieldType.Date),
        DatasetField.Measure("expectedMinutes", FieldType.Minutes, MeasureKind.Sum),
        DatasetField.Measure("recordedMinutes", FieldType.Minutes, MeasureKind.Sum),
        DatasetField.Measure("missingMinutes", FieldType.Minutes, MeasureKind.Sum),
    ];

    public string ScopeKey(AccessSnapshot access) => TimeEntryScope.SeesAll(access.Permissions) ? "all" : "own:" + access.Login;

    public async Task<DatasetResult> QueryAsync(DatasetQuery query, AccessSnapshot access, CancellationToken ct)
    {
        if (query.Period is not { } period || period.To < period.From || period.To.DayNumber - period.From.DayNumber > MaxDays)
        {
            throw new DatasetQueryException($"professional-days needs a period of at most {MaxDays} days.");
        }

        var asOf = clock.Now;
        var login = Professional.NormalizeLogin(access.Login) ?? "";
        var professionals = db.Professionals.AsNoTracking();
        var entries = db.TimeEntries.AsNoTracking().Where(e => e.WorkedOn >= period.From && e.WorkedOn <= period.To);
        if (!TimeEntryScope.SeesAll(access.Permissions) && TimeEntriesDataset.OwnOnly(query))
        {
            professionals = professionals.Where(p => p.Login == login); // the "My …" Widgets: no team to read
            entries = entries.Where(e => db.Professionals.Any(p => p.Id == e.ProfessionalId && p.Login == login));
        }
        else if (!TimeEntryScope.SeesAll(access.Permissions))
        {
            // The list's rule: the User's own time and their Work Groups' (ADR-0043).
            // Recorded time: each entry checked against its day. Expected time: the User and the team they lead at the period's
            // end (today, if sooner); a member who joined or left mid-period is counted for the whole period (spec, "Volumes").
            var own = await TimeEntryScope.OwnProfessionalIdAsync(db, login, ct);
            var teamDay = period.To < clock.Today ? period.To : clock.Today;
            var team = own is null ? [] : (await workGroups.ManagedAsync(access.Login, WorkGroupPurpose.TimeEntries, teamDay, ct)).Keys.Append(own.Value).ToList();
            professionals = professionals.WhereIn(p => p.Id, team);
            entries = await TimeEntryScope.VisibleAsync(db, directory, access.Login, ct, recorded: TimeEntryScope.SeesRecorded(access.Permissions)) is { } visible
                ? entries.Where(visible)
                : entries.Where(_ => false);
        }

        foreach (var filter in query.AllFilters)
        {
            if (filter.Field != "professional")
            {
                throw new DatasetQueryException($"Field '{filter.Field}' can't filter professional-days.");
            }

            if (filter.AnyOf.SequenceEqual([TimeEntriesDataset.Me]))
            {
                professionals = professionals.Where(p => p.Login == login);
                entries = entries.Where(e => db.Professionals.Any(p => p.Id == e.ProfessionalId && p.Login == login));
            }
            else
            {
                var ids = filter.AnyOf.Select(v => Guid.TryParse(v, out var id) ? id : Guid.Empty).ToList();
                professionals = professionals.Where(p => ids.Contains(p.Id));
                entries = entries.Where(e => ids.Contains(e.ProfessionalId));
            }
        }

        var people = await professionals.ToListAsync(ct);
        var recorded = (await entries.GroupBy(e => new { e.ProfessionalId, e.WorkedOn })
                .Select(g => new { g.Key.ProfessionalId, g.Key.WorkedOn, Minutes = g.Sum(e => (long)e.WorkedMinutes) })
                .ToListAsync(ct))
            .ToDictionary(r => (r.ProfessionalId, r.WorkedOn), r => (decimal)r.Minutes);
        var calendars = await workingDays.GetAsync(ct);

        var days = new List<Day>();
        foreach (var professional in people)
        {
            var expected = HoursTarget.ExpectedDays(professional, period.From, period.To, calendars).ToDictionary(d => d.Day, d => d.ExpectedMinutes);
            var recordedDays = recorded.Keys.Where(k => k.ProfessionalId == professional.Id).Select(k => k.WorkedOn);
            foreach (var day in expected.Keys.Union(recordedDays).Order())
            {
                var e = expected.GetValueOrDefault(day);
                var r = recorded.GetValueOrDefault((professional.Id, day));
                days.Add(new Day(professional.Id, professional.DisplayName ?? professional.Initials, day, e, r, HoursTarget.Missing(e, r)));
            }
        }

        var rows = days
            .GroupBy(d => string.Join('|', query.GroupBy.Select(g => KeyOf(g, d))))
            .Select(g =>
            {
                var first = g.First();
                return new DatasetRow(
                    [.. query.GroupBy.Select(dim => dim.Field == "professional" ? new DimensionValue(first.ProfessionalId.ToString(), first.Label) : new DimensionValue(KeyOf(dim, first)))],
                    [.. query.Measures.Select(m => Measure(m, g))]);
            })
            .OrderBy(r => string.Join('|', r.Dimensions.Select(d => d.Key)), StringComparer.Ordinal)
            .ToList();
        return new DatasetResult(rows, asOf);
    }

    private static string KeyOf(DatasetGroup group, Day day) => group.Field switch
    {
        "professional" => day.ProfessionalId.ToString(),
        "workedOn" => (group.Grain switch
        {
            DateGrain.Month => Professional.Month(day.WorkedOn),
            DateGrain.Week => day.WorkedOn.AddDays(-(((int)day.WorkedOn.DayOfWeek + 6) % 7)),
            _ => day.WorkedOn,
        }).ToString("yyyy-MM-dd", null),
        _ => throw new DatasetQueryException($"Field '{group.Field}' can't group professional-days."),
    };

    private static decimal Measure(DatasetMeasure measure, IEnumerable<Day> days) => (measure.Kind, measure.Field) switch
    {
        (MeasureKind.Sum, "expectedMinutes") => days.Sum(d => d.Expected),
        (MeasureKind.Sum, "recordedMinutes") => days.Sum(d => d.Recorded),
        (MeasureKind.Sum, "missingMinutes") => days.Sum(d => d.Missing),
        (MeasureKind.Count, _) => days.Count(),
        _ => throw new DatasetQueryException($"Measure {measure.Kind} of '{measure.Field}' isn't available."),
    };

    private sealed record Day(Guid ProfessionalId, string Label, DateOnly WorkedOn, decimal Expected, decimal Recorded, decimal Missing);
}
