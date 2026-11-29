using System.Globalization;
using System.Text.Json;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Migration.Contracts;

namespace LegalDesk.Modules.TimeExpense.Preload;

/// <summary>
/// Pre-load of the Cut-off (ADR-0042 §7; docs/specs/timesheet-policies.md, "Pre-load") from LegalDesk 12's general preferences
/// <c>PERIODO_CORTE_*</c>. Tolerances <c>d/hh:mm</c>: monthly and day of month T = d with the time; weekly T = d + 1 (LegalDesk 12
/// counts from the closing weekday). Until the Cutover the legacy system is authoritative (ADR-0017): every run sets every Cut-off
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

    private static readonly string[] Preferences = [Monthly, DayOfMonth, Rolling, Weekly, Tolerance, WeeklyTolerance, IncompleteDays];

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
        new("cutoff-weekly-holiday", "adr-0042"), // the weekly tolerance counts business days after the week: a holiday on the closing weekday moves the close
        new("cutoff-incomplete-days-later", "adr-0042"), // blocking while days are incomplete arrives with Cut-off Unlocks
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
                case "cutoff-weekly-holiday":
                    report.Warning("cutoff-weekly-holiday", preference);
                    break;
                case "cutoff-incomplete-days-later":
                    report.Warning("cutoff-incomplete-days-later", preference);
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

        void SetTolerance(string kind, string preference, int extraDays)
        {
            if (Value(preference) is not { } text)
            {
                return; // LegalDesk 12 reads a missing tolerance as 0/00:00
            }

            var parts = text.Split('/');
            if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var days)
                && CutoffPolicy.ParseTime(parts[1].Trim().PadLeft(5, '0')) is { } time && days + extraDays <= TimeExpenseSettings.MaxToleranceDays)
            {
                values[TimeExpenseSettings.ToleranceDays(kind)] = TenantSettingValues.ToJson((long)(days + extraDays));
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
            SetTolerance(TimeExpenseSettings.CutoffMonthly, Tolerance, 0);
        }

        if (Value(DayOfMonth) is { } dayText)
        {
            // LegalDesk 12 ignores a day of 0 or less (PeriodoCorteHelper.GetDateTimeCorteData).
            if (int.TryParse(dayText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var day) && day <= 31)
            {
                if (day >= 1)
                {
                    values[TimeExpenseSettings.CutoffDayOfMonth] = TenantSettingValues.ToJson((long)day);
                    SetTolerance(TimeExpenseSettings.CutoffDayOfMonth, Tolerance, 0);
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
                SetTolerance(TimeExpenseSettings.CutoffWeekly, WeeklyTolerance, 1);
                if (Value(WeeklyTolerance) is null)
                {
                    // No tolerance in LegalDesk 12 (0/00:00) closes at the start of the weekday: one business day here, at 00:00.
                    values[TimeExpenseSettings.ToleranceDays(TimeExpenseSettings.CutoffWeekly)] = TenantSettingValues.ToJson(1L);
                    values[TimeExpenseSettings.ToleranceTime(TimeExpenseSettings.CutoffWeekly)] = TenantSettingValues.ToJson("00:00");
                }

                warnings.Add(("cutoff-weekly-holiday", Weekly));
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

        return (values, warnings);
    }
}
