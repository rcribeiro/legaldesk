using System.Globalization;
using System.Text.Json;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Migration.Contracts;

namespace LegalDesk.Modules.TimeExpense.Preload;

/// <summary>
/// Pre-load of the Cut-off (ADR-0042 §7; docs/specs/timesheet-policies.md, "Pre-load") from LegalDesk 12's general preferences
/// <c>PERIODO_CORTE_*</c>. Tolerances <c>d/hh:mm</c> map as they are: monthly and day of month count after the period's last day,
/// weekly from its closing weekday, as LegalDesk 12 does. Until the Cutover the legacy system is authoritative (ADR-0017): every run sets every Cut-off
/// setting again, and a run that changes nothing publishes nothing. Profile- and User-level overrides become Permissions on the
/// Profiles the identity Pre-load creates (a later step). Reports carry preference names only.
/// </summary>
internal sealed class CutoffSettingsPreload(ITenantSettings settings) : IPreloadStep
{
    internal const string Monthly = "PERIODO_CORTE_MENSAL";
    internal const string DayOfMonth = "PERIODO_CORTE_DATA";
    internal const string Rolling = "PERIODO_CORTE_N_DIAS";
    internal const string Weekly = "PERIODO_CORTE_SEMANAL";
    internal const string Tolerance = "PERIODO_CORTE_TOLERANCIA";
    internal const string WeeklyTolerance = "PERIODO_CORTE_TOLERANCIA_SEMANAL";
    internal const string IncompleteDays = "PERIODO_CORTE_N_DIAS_BLOQUEIO_POR_LACUNAS";

    /// <summary>The Grace Window of rejected entries, business days; empty or N: none (<c>TimesheetPeriodoCorteData.ValidaFluxoRevisao</c>).</summary>
    internal const string RejectedGrace = "CORTE_FLUXO_REVISAO";

    private static readonly string[] Preferences = [Monthly, DayOfMonth, Rolling, Weekly, Tolerance, WeeklyTolerance, IncompleteDays, RejectedGrace];

    /// <summary>LegalDesk 12's weekday codes (<c>PeriodoCorteHelper.ParsePrefPeriodoCorteSemanal</c>).</summary>
    private static readonly Dictionary<string, DayOfWeek> LegacyWeekdays = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DOM"] = DayOfWeek.Sunday,
        ["SEG"] = DayOfWeek.Monday,
        ["TER"] = DayOfWeek.Tuesday,
        ["QUA"] = DayOfWeek.Wednesday,
        ["QUI"] = DayOfWeek.Thursday,
        ["SEX"] = DayOfWeek.Friday,
        ["SAB"] = DayOfWeek.Saturday,
    };

    /// <summary>Problem codes this step reports, each explained on the Migration Report (<c>problem:&lt;code&gt;</c>).</summary>
    internal static readonly IReadOnlyList<string> ProblemCodes = ["settings-changed-during-run", "settings-invalid"];

    public string Name => "time-expense.cutoff";

    /// <summary>After the other Time &amp; Expense settings (210); it needs nothing else.</summary>
    public int Order => 211;

    public IReadOnlyCollection<string> MappedColumns { get; } = ["SIS_PREFERENCIA.NOME", "SIS_PREFERENCIA.VALOR"];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("cutoff-not-mapped", "adr-0042"), // a value LegalDesk 12 can't have meant (or out of range): that kind stays off
        new("cutoff-incomplete-days-later", "adr-0042"), // blocking while days are incomplete arrives with Cut-off Unlocks
        new("cutoff-monthly-grace", "adr-0042"), // the Grace Window now applies with the monthly close too
        new("rejected-grace-off", "adr-0042"), // LegalDesk 12 had no Grace Window: here it lasts until the end of the rejection day
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("tenant-setting");
        var preferences = new Dictionary<string, string?>(StringComparer.Ordinal);
        var names = string.Join(", ", Preferences.Select(p => $"'{p}'"));
        // One licence per installation in practice; the lowest licence wins if a copy has more, as in TimeExpenseSettingsPreload.
        await foreach (var row in context.Source.QueryAsync(
            $"SELECT p.nome, p.valor FROM {context.Source.Schema}.sis_preferencia p WHERE p.nome IN ({names}) ORDER BY p.id_licenca, p.nome", ct))
        {
            var name = Convert.ToString(row["NOME"], CultureInfo.InvariantCulture)!;
            if (!preferences.ContainsKey(name))
            {
                report.CountRead();
                preferences[name] = row["VALOR"] is { } v and not DBNull ? Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() : null;
            }
        }

        var (values, warnings) = Map(preferences);
        // Literal codes, so the Migration Report catalogue test sees each one.
        foreach (var (code, preference) in warnings)
        {
            switch (code)
            {
                case "cutoff-incomplete-days-later":
                    report.Warning("cutoff-incomplete-days-later", preference);
                    break;
                case "cutoff-monthly-grace":
                    report.Warning("cutoff-monthly-grace", preference);
                    break;
                case "rejected-grace-off":
                    report.Warning("rejected-grace-off", preference);
                    break;
                default:
                    report.Warning("cutoff-not-mapped", preference);
                    break;
            }
        }

        if (context.DryRun)
        {
            report.AddUpdated(preferences.Count);
            return;
        }

        var result = await settings.ChangeAsync(null, values, "migration", "Pre-load: LegalDesk 12 cut-off preferences", ct);
        if (result.ConflictMessage is not null)
        {
            report.Problem("settings-changed-during-run", "settings");
        }
        else if (result.Version is null)
        {
            // Map only produces values the settings accept: this means a damaged copy or a bug, and it blocks the Cutover.
            foreach (var problem in result.Problems)
            {
                report.Problem("settings-invalid", problem.Path);
            }
        }
        else
        {
            report.AddUpdated(preferences.Count);
        }
    }

    /// <summary>
    /// The Cut-off settings for LegalDesk 12's preferences (a missing or empty preference turns its kind off, as LegalDesk 12
    /// does), and the warnings, by preference name. Every Cut-off setting gets a value, so a kind turned off there is off here.
    /// </summary>
    internal static (Dictionary<string, JsonElement> Values, List<(string Code, string Preference)> Warnings) Map(IReadOnlyDictionary<string, string?> preferences)
    {
        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            [TimeExpenseSettings.CutoffMonthly] = TenantSettingValues.ToJson(false),
            [TimeExpenseSettings.CutoffSemiMonthly] = TenantSettingValues.ToJson(false), // new: LegalDesk 12 has no semi-monthly close
            [TimeExpenseSettings.CutoffDayOfMonth] = TenantSettingValues.ToJson(null),
            [TimeExpenseSettings.CutoffWeekly] = TenantSettingValues.ToJson(null),
            [TimeExpenseSettings.CutoffRollingBusinessDays] = TenantSettingValues.ToJson(null),
        };
        foreach (var kind in TimeExpenseSettings.CutoffKindsWithTolerance)
        {
            values[TimeExpenseSettings.ToleranceDays(kind)] = TenantSettingValues.ToJson(null);
            values[TimeExpenseSettings.ToleranceTime(kind)] = TenantSettingValues.ToJson(null);
        }

        var warnings = new List<(string, string)>();
        string? Value(string name) => preferences.GetValueOrDefault(name) is { Length: > 0 } v && !v.Equals("N", StringComparison.OrdinalIgnoreCase) ? v : null;

        void SetTolerance(string kind, string preference)
        {
            if (Value(preference) is not { } text)
            {
                return; // LegalDesk 12 reads a missing tolerance as 0/00:00
            }

            var parts = text.Split('/');
            if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var days)
                && CutoffPolicy.ParseTime(parts[1].Trim().PadLeft(5, '0')) is { } time && days <= TimeExpenseSettings.MaxToleranceDays)
            {
                values[TimeExpenseSettings.ToleranceDays(kind)] = TenantSettingValues.ToJson((long)days);
                values[TimeExpenseSettings.ToleranceTime(kind)] = TenantSettingValues.ToJson(time.ToString("HH:mm", CultureInfo.InvariantCulture));
            }
            else
            {
                warnings.Add(("cutoff-not-mapped", preference));
            }
        }

        if (preferences.GetValueOrDefault(Monthly) is { } monthly && monthly.Equals("S", StringComparison.OrdinalIgnoreCase))
        {
            values[TimeExpenseSettings.CutoffMonthly] = TenantSettingValues.ToJson(true);
            SetTolerance(TimeExpenseSettings.CutoffMonthly, Tolerance);
        }

        if (Value(DayOfMonth) is { } dayText)
        {
            // LegalDesk 12 ignores a day of 0 or less (PeriodoCorteHelper.GetDateTimeCorteData).
            if (int.TryParse(dayText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var day) && day <= 31)
            {
                if (day >= 1)
                {
                    values[TimeExpenseSettings.CutoffDayOfMonth] = TenantSettingValues.ToJson((long)day);
                    SetTolerance(TimeExpenseSettings.CutoffDayOfMonth, Tolerance);
                }
            }
            else
            {
                warnings.Add(("cutoff-not-mapped", DayOfMonth));
            }
        }

        if (Value(Weekly) is { } weekdayText)
        {
            if (LegacyWeekdays.TryGetValue(weekdayText, out var weekday))
            {
                values[TimeExpenseSettings.CutoffWeekly] = TenantSettingValues.ToJson(weekday.ToString().ToLowerInvariant());
                SetTolerance(TimeExpenseSettings.CutoffWeekly, WeeklyTolerance); // counted from the closing weekday, as LegalDesk 12
            }
            else
            {
                warnings.Add(("cutoff-not-mapped", Weekly));
            }
        }

        if (Value(Rolling) is { } rollingText)
        {
            if (int.TryParse(rollingText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) && n <= TimeExpenseSettings.MaxRollingBusinessDays)
            {
                if (n >= 1)
                {
                    values[TimeExpenseSettings.CutoffRollingBusinessDays] = TenantSettingValues.ToJson((long)n);
                    if (preferences.GetValueOrDefault(IncompleteDays)?.Equals("S", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        warnings.Add(("cutoff-incomplete-days-later", IncompleteDays));
                    }
                }
            }
            else
            {
                warnings.Add(("cutoff-not-mapped", Rolling));
            }
        }

        // The Grace Window (ADR-0042 §4). LegalDesk 12 left it out of the monthly close (its seed text says so); here it applies to
        // every period kind. Without one there, the closest here is 0: until the end of the rejection day.
        if (Value(RejectedGrace) is { } graceText)
        {
            if (int.TryParse(graceText, NumberStyles.None, CultureInfo.InvariantCulture, out var grace) && grace <= TimeExpenseSettings.MaxRejectedGraceDays)
            {
                values[TimeExpenseSettings.RejectedGraceDays] = TenantSettingValues.ToJson((long)grace);
                if (values[TimeExpenseSettings.CutoffMonthly].ValueKind == JsonValueKind.True)
                {
                    warnings.Add(("cutoff-monthly-grace", RejectedGrace));
                }
            }
            else
            {
                values[TimeExpenseSettings.RejectedGraceDays] = TenantSettingValues.ToJson(0L);
                warnings.Add(("cutoff-not-mapped", RejectedGrace));
            }
        }
        else
        {
            values[TimeExpenseSettings.RejectedGraceDays] = TenantSettingValues.ToJson(0L);
            warnings.Add(("rejected-grace-off", RejectedGrace));
        }

        return (values, warnings);
    }
}
