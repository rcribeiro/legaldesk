using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Time &amp; Expense's Tenant Settings (ADR-0044; docs/specs/time-entries.md, "Tenant Settings"). Values live in the Tenant's
/// versioned configuration; read them with <see cref="ITenantSettings"/>.
/// </summary>
internal sealed class TimeExpenseSettings(IClientDirectory clients, IMatterDirectory matters) : ITenantSettingsProvider
{
    /// <summary>The Billing Increment in minutes, 1 to 60, default 10 (LegalDesk 12 <c>UT_QUANT_MINUTOS</c>; SISJURI v11 always 10).</summary>
    public const string BillingIncrementMinutes = "timeExpense.billingIncrementMinutes";

    /// <summary>The Complementary Time Client: Time Entries on its Matters may be on future days (LegalDesk 12 <c>CLIENTE_TEMPOCOMP</c>).</summary>
    public const string ComplementaryTimeClientId = "timeExpense.complementaryTimeClientId";

    /// <summary>The Vacation Matter, one of the Complementary Time Client's Matters (LegalDesk 12 <c>CASO_FERIAS</c>).</summary>
    public const string VacationMatterId = "timeExpense.vacationMatterId";

    /// <summary>The Activity Type of the entries a Scheduled Vacation creates (docs/specs/timesheet-productivity.md §3.9).</summary>
    public const string VacationActivityTypeId = "timeExpense.vacationActivityTypeId";

    public const int DefaultBillingIncrementMinutes = 10;

    /// <summary>The Cut-off (ADR-0042): monthly close on or off (LegalDesk 12 <c>PERIODO_CORTE_MENSAL</c>).</summary>
    public const string CutoffMonthly = "timeExpense.cutoff.monthly";

    /// <summary>Semi-monthly close (1st to 15th, 16th to the end) on or off.</summary>
    public const string CutoffSemiMonthly = "timeExpense.cutoff.semiMonthly";

    /// <summary>Close on day D of each month, 1 to 31; unset is off (<c>PERIODO_CORTE_DATA</c>).</summary>
    public const string CutoffDayOfMonth = "timeExpense.cutoff.dayOfMonth";

    /// <summary>Weekly close: the weekday the next week starts on (<c>monday</c> … <c>sunday</c>); unset is off (<c>PERIODO_CORTE_SEMANAL</c>).</summary>
    public const string CutoffWeekly = "timeExpense.cutoff.weekly";

    /// <summary>Rolling close: a day closes N business days later, 1 to 60; unset is off (<c>PERIODO_CORTE_N_DIAS</c>).</summary>
    public const string CutoffRollingBusinessDays = "timeExpense.cutoff.rollingBusinessDays";

    /// <summary>The tolerance keys of a period kind: business days (0 to 30) and an optional time of day, <c>HH:mm</c>.</summary>
    public static string ToleranceDays(string kindKey) => kindKey + "ToleranceDays";

    public static string ToleranceTime(string kindKey) => kindKey + "ToleranceTime";

    /// <summary>The period kinds that take a tolerance (the rolling close has none).</summary>
    public static readonly string[] CutoffKindsWithTolerance = [CutoffMonthly, CutoffSemiMonthly, CutoffDayOfMonth, CutoffWeekly];

    /// <summary>The weekdays <see cref="CutoffWeekly"/> accepts, as stored.</summary>
    public static readonly IReadOnlyDictionary<string, DayOfWeek> Weekdays = Enum.GetValues<DayOfWeek>()
        .ToDictionary(d => d.ToString().ToLowerInvariant(), d => d, StringComparer.Ordinal);

    /// <summary>
    /// The Grace Window: business days after a rejection during which a Rejected Time Entry may be fixed even in a closed period,
    /// 0 to 30, default 2; 0 = until the end of the rejection day (ADR-0042 §4; LegalDesk 12 <c>CORTE_FLUXO_REVISAO</c>).
    /// </summary>
    public const string RejectedGraceDays = "timeExpense.rejectedGraceDays";

    /// <summary>Missing Time Reminders and the Leader digest on or off for the firm (docs/specs/timesheet-productivity.md §3.3), default on.</summary>
    public const string MissingTimeReminders = "timeExpense.missingTimeReminders";

    /// <summary>Minutes a day may lack and still not count as Missing Time for the reminders, 0 to 120, default 0.</summary>
    public const string MissingTimeToleranceMinutes = "timeExpense.missingTimeToleranceMinutes";

    public const int MaxMissingTimeToleranceMinutes = 120;

    public const int DefaultRejectedGraceDays = 2;
    public const int MaxRejectedGraceDays = 30;

    /// <summary>
    /// Retired (owner, 2026-12-01; docs/specs/access-by-permission.md §7): who sees Billable Time depends on the role, so the
    /// Permissions <c>time-entries.view-billing</c> and <c>time-entries.view-own-billable-time</c> replace this Tenant Setting.
    /// The definition stays so that a configuration that stored it still publishes; nothing reads it.
    /// </summary>
    public const string ShowBillableTimeOnTimesheet = "timeExpense.showBillableTimeOnTimesheet";

    /// <summary>
    /// Lowering Billable Time below the Worked Time needs a justification, kept on the history row (LegalDesk 12
    /// <c>JUSTIFICA_CORTE_HORAS</c>, default N; ADR-0053 §9).
    /// </summary>
    public const string JustifyBillableCuts = "timeExpense.justifyBillableCuts";

    /// <summary>
    /// Productive Time is shown on the Timesheet, Revisão por caso and the Pre-bill (LegalDesk 12 <c>EXIBIR_TEMPO_PRODUTIVO_PREFAT</c>,
    /// default N; docs/specs/time-entries.md, amendment 2026-12-02). Off hides it; the value is kept and still counted by reports.
    /// </summary>
    public const string ShowProductiveTime = "timeExpense.showProductiveTime";

    public const int MaxToleranceDays = 30;
    public const int MaxRollingBusinessDays = 60;

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } =
    [
        new(BillingIncrementMinutes, TenantSettingType.Integer, (long)DefaultBillingIncrementMinutes, Min: 1, Max: 60),
        new(ComplementaryTimeClientId, TenantSettingType.Id),
        new(VacationMatterId, TenantSettingType.Id),
        new(VacationActivityTypeId, TenantSettingType.Id),
        new(CutoffMonthly, TenantSettingType.Boolean, false),
        new(CutoffSemiMonthly, TenantSettingType.Boolean, false),
        new(CutoffDayOfMonth, TenantSettingType.Integer, Min: 1, Max: 31),
        new(CutoffWeekly, TenantSettingType.Text),
        new(CutoffRollingBusinessDays, TenantSettingType.Integer, Min: 1, Max: MaxRollingBusinessDays),
        new(RejectedGraceDays, TenantSettingType.Integer, (long)DefaultRejectedGraceDays, Min: 0, Max: MaxRejectedGraceDays),
        new(MissingTimeReminders, TenantSettingType.Boolean, true),
        new(MissingTimeToleranceMinutes, TenantSettingType.Integer, 0L, Min: 0, Max: MaxMissingTimeToleranceMinutes),
        new(ShowBillableTimeOnTimesheet, TenantSettingType.Boolean, false),
        new(JustifyBillableCuts, TenantSettingType.Boolean, false),
        new(ShowProductiveTime, TenantSettingType.Boolean, false),
        .. CutoffKindsWithTolerance.SelectMany(k => new TenantSettingDefinition[]
        {
            new(ToleranceDays(k), TenantSettingType.Integer, 0L, Min: 0, Max: MaxToleranceDays),
            new(ToleranceTime(k), TenantSettingType.Text),
        }),
    ];

    /// <summary>
    /// Checks the Complementary Time Client when it is in <paramref name="keys"/>, and the Vacation Matter when either is. Clients
    /// and Matters are never deleted (ADR-0031) and a Person merge moves a Client to the kept Person with its id (ADR-0028), so
    /// a stored id stays valid; a failure here means a damaged copy, shown as a warning on the settings screen.
    /// </summary>
    public async Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        var problems = new List<ConfigurationProblem>();
        var clientId = values.Id(ComplementaryTimeClientId);
        if (keys.Contains(ComplementaryTimeClientId) && clientId is { } c && !(await clients.GetAsync([c], ct)).ContainsKey(c))
        {
            problems.Add(new($"settings.{ComplementaryTimeClientId}", "client-not-found", "This Client doesn't exist."));
        }

        if ((keys.Contains(VacationMatterId) || keys.Contains(ComplementaryTimeClientId)) && values.Id(VacationMatterId) is { } m)
        {
            var matter = (await matters.GetAsync([m], ct)).GetValueOrDefault(m);
            if (matter is null)
            {
                problems.Add(new($"settings.{VacationMatterId}", "matter-not-found", "This Matter doesn't exist."));
            }
            else if (matter.ClientId != clientId)
            {
                // LegalDesk 12 picks CASO_FERIAS among the Complementary Time Client's Matters (Sync com Sisjuri.sql:5955-5963).
                problems.Add(new($"settings.{VacationMatterId}", "vacation-matter-not-of-client", "The Vacation Matter must be a Matter of the Complementary Time Client."));
            }
        }

        if (keys.Contains(CutoffWeekly) && values.Text(CutoffWeekly) is { } weekday && !Weekdays.ContainsKey(weekday))
        {
            problems.Add(new($"settings.{CutoffWeekly}", "invalid-weekday", "Choose a weekday: monday to sunday."));
        }

        foreach (var key in CutoffKindsWithTolerance.Select(ToleranceTime).Where(keys.Contains))
        {
            if (values.Text(key) is { } time && CutoffPolicy.ParseTime(time) is null)
            {
                problems.Add(new($"settings.{key}", "invalid-time", "Enter a time of day as HH:mm, from 00:00 to 23:59."));
            }
        }

        return problems;
    }
}

/// <summary>The Cut-off in force (ADR-0042), read from the Tenant Settings; values a damaged document holds are ignored.</summary>
internal static class CutoffPolicy
{
    public static async Task<IReadOnlyList<CutoffRule>> ReadAsync(ITenantSettings settings, CancellationToken ct) => From(await settings.GetAsync(ct));

    public static IReadOnlyList<CutoffRule> From(TenantSettingValues values)
    {
        CutoffTolerance Tolerance(string kind)
        {
            var days = values.Integer(TimeExpenseSettings.ToleranceDays(kind));
            return new(days is >= 0 and <= TimeExpenseSettings.MaxToleranceDays ? (int)days : 0,
                values.Text(TimeExpenseSettings.ToleranceTime(kind)) is { } t ? ParseTime(t) : null);
        }

        var rules = new List<CutoffRule>();
        if (values.Boolean(TimeExpenseSettings.CutoffMonthly))
        {
            rules.Add(CutoffRule.Monthly(Tolerance(TimeExpenseSettings.CutoffMonthly)));
        }

        if (values.Boolean(TimeExpenseSettings.CutoffSemiMonthly))
        {
            rules.Add(CutoffRule.SemiMonthly(Tolerance(TimeExpenseSettings.CutoffSemiMonthly)));
        }

        if (values.Integer(TimeExpenseSettings.CutoffDayOfMonth) is >= 1 and <= 31 and var day)
        {
            rules.Add(CutoffRule.DayOfMonth((int)day, Tolerance(TimeExpenseSettings.CutoffDayOfMonth)));
        }

        if (values.Text(TimeExpenseSettings.CutoffWeekly) is { } w && TimeExpenseSettings.Weekdays.TryGetValue(w, out var weekday))
        {
            rules.Add(CutoffRule.Weekly(weekday, Tolerance(TimeExpenseSettings.CutoffWeekly)));
        }

        if (values.Integer(TimeExpenseSettings.CutoffRollingBusinessDays) is >= 1 and <= TimeExpenseSettings.MaxRollingBusinessDays and var n)
        {
            rules.Add(CutoffRule.Rolling((int)n));
        }

        return rules;
    }

    /// <summary>A time of day typed as <c>HH:mm</c> (00:00 to 23:59); null when it isn't one.</summary>
    public static TimeOnly? ParseTime(string text) =>
        text.Length == 5 && text[2] == ':' && int.TryParse(text.AsSpan(0, 2), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var h)
        && int.TryParse(text.AsSpan(3, 2), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var m) && h < 24 && m < 60
            ? new TimeOnly(h, m)
            : null;
}

/// <summary>The Grace Window of Rejected entries (ADR-0042 §4), from the Tenant Settings.</summary>
internal static class GraceWindow
{
    public static async Task<int> DaysAsync(ITenantSettings settings, CancellationToken ct)
    {
        var days = (await settings.GetAsync(ct)).Integer(TimeExpenseSettings.RejectedGraceDays);
        return days is >= 0 and <= TimeExpenseSettings.MaxRejectedGraceDays ? (int)days : TimeExpenseSettings.DefaultRejectedGraceDays;
    }

    /// <summary>
    /// The first instant after the Grace Window of an entry rejected at <paramref name="rejectedAt"/>: the start of the day after
    /// the <paramref name="days"/>-th business day after the rejection day (that day itself when 0), in the calendar's time zone.
    /// </summary>
    public static DateTimeOffset Ends(DateTimeOffset rejectedAt, int days, LegalDesk.Platform.Calendar.Contracts.BusinessCalendar calendar) =>
        calendar.StartOf(calendar.AddBusinessDays(calendar.DayOf(rejectedAt), days).AddDays(1));
}

/// <summary>The Time &amp; Expense settings a save needs, read once per request.</summary>
internal sealed record TimeEntryPolicy(int IncrementMinutes, Guid? ComplementaryTimeClientId, Guid? VacationMatterId)
{
    public static async Task<TimeEntryPolicy> ReadAsync(ITenantSettings settings, CancellationToken ct)
    {
        var values = await settings.GetAsync(ct);
        // Validation keeps the increment within 1 to 60; anything else read here (a damaged document) falls back to the default.
        var increment = values.Integer(TimeExpenseSettings.BillingIncrementMinutes);
        return new(increment is >= 1 and <= 60 ? (int)increment : TimeExpenseSettings.DefaultBillingIncrementMinutes,
            values.Id(TimeExpenseSettings.ComplementaryTimeClientId), values.Id(TimeExpenseSettings.VacationMatterId));
    }

    /// <summary>
    /// Future days are accepted only on the Complementary Time Client's Matters (LegalDesk 12 <c>TimesheetFuturo.cs:55-72</c>).
    /// With no Client set, or one no Matter belongs to (a stale id, flagged on the settings screen), no Matter accepts them.
    /// </summary>
    public bool AcceptsFutureDays(Guid matterClientId) => ComplementaryTimeClientId == matterClientId;

    public int RoundUp(int minutes) => TimeEntryRules.RoundUp(minutes, IncrementMinutes);
}

/// <summary>
/// Who sees how time is billed (ADR-0036 §11; docs/specs/access-by-permission.md §3.3, §7): with <c>time-entries.view-billing</c>,
/// every billing detail of the entries the User sees (Billable Time, billed-as, billing status, on a Pre-bill, fixed-fee
/// reviewed), and filters, sorts, totals, exports and Dataset fields by them; with <c>time-entries.view-own-billable-time</c>, the
/// Billable Time of one's own entries only (<see cref="OwnBillable"/>). The plain billable flag is shown to everyone.
/// </summary>
internal sealed record BillingVisibility(bool All, Guid? OwnBillable)
{
    public static bool SeesAll(IReadOnlySet<string>? permissions) =>
        permissions?.Contains(LegalDesk.Platform.Identity.Contracts.Permissions.TimeEntriesViewBilling) == true;

    public static BillingVisibility Of(IReadOnlySet<string>? permissions, Guid? ownProfessional) =>
        new(SeesAll(permissions),
            permissions?.Contains(LegalDesk.Platform.Identity.Contracts.Permissions.TimeEntriesViewOwnBillableTime) == true ? ownProfessional : null);

    /// <summary>Whether the Billable Time of <paramref name="professionalId"/>'s entries is shown.</summary>
    public bool SeesBillableTimeOf(Guid professionalId) => All || OwnBillable == professionalId;
}
