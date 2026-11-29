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

    public const int DefaultBillingIncrementMinutes = 10;

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } =
    [
        new(BillingIncrementMinutes, TenantSettingType.Integer, (long)DefaultBillingIncrementMinutes, Min: 1, Max: 60),
        new(ComplementaryTimeClientId, TenantSettingType.Id),
        new(VacationMatterId, TenantSettingType.Id),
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

        return problems;
    }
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
