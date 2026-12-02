using System.Globalization;
using System.Text.Json;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Migration.Contracts;

namespace LegalDesk.Modules.TimeExpense.Preload;

/// <summary>
/// Pre-load of Time &amp; Expense's Tenant Settings from LegalDesk 12 preferences (ADR-0044; docs/specs/time-entries.md,
/// "Tenant Settings"): the Billing Increment (<c>UT_QUANT_MINUTOS</c>), the Complementary Time Client (<c>CLIENTE_TEMPOCOMP</c>,
/// a <c>CAD_CLIENTE</c> id) and the Vacation Matter (<c>CASO_FERIAS</c>, a <c>CAD_CASO</c> id). None of them has profile or
/// User exceptions in LegalDesk 12 (<c>EXCECAO_*</c> = 'N', Dados Oficiais.sql:5923, 5977, 6956), so the general value is
/// the Tenant's. <c>JUSTIFICA_CORTE_HORAS</c> and <c>EXIBIR_TEMPO_PRODUTIVO_PREFAT</c> (Productive Time shown; its per-User
/// exceptions are not mapped) take their general value too. Until the Cutover the legacy system is authoritative (ADR-0017): every
/// run sets these settings again, and a run that changes nothing publishes nothing. Reports carry preference names only.
/// </summary>
internal sealed class TimeExpenseSettingsPreload(ITenantSettings settings, IClientDirectory clients, IMatterDirectory matters) : IPreloadStep
{
    private const string Increment = "UT_QUANT_MINUTOS";
    private const string ComplementaryClient = "CLIENTE_TEMPOCOMP";
    private const string VacationMatter = "CASO_FERIAS";
    private const string JustifyCuts = "JUSTIFICA_CORTE_HORAS"; // O4:6039, default N (docs/specs/time-review-by-matter.md §6)
    private const string ShowRevisedTime = "TIMESHEET_EXIBIR_TEMPO_REVISADO"; // O4:4989, default N
    private const string ShowProductive = "EXIBIR_TEMPO_PRODUTIVO_PREFAT"; // O4:7065, default N (docs/specs/prebill-review.md §6)

    /// <summary>
    /// Every problem code this step reports, each explained on the Migration Report (<c>problem:&lt;code&gt;</c>, checked by
    /// <c>IntentionalDivergenceCatalogueTests</c>): the settings checks it relays, and an unexpected one as <c>settings-invalid</c>.
    /// </summary>
    internal static readonly IReadOnlyList<string> ProblemCodes =
    [
        "settings-changed-during-run", "settings-invalid", "client-not-found", "matter-not-found", "vacation-matter-not-of-client",
        "invalid-setting", "unknown-setting", "out-of-range",
    ];

    public string Name => "time-expense.settings";

    /// <summary>After Legal's Clients and Matters (100), which the settings name.</summary>
    public int Order => 210;

    public IReadOnlyCollection<string> MappedColumns { get; } = ["SIS_PREFERENCIA.NOME", "SIS_PREFERENCIA.VALOR"];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("billing-increment-not-mapped", "adr-0044"), // not a whole number of 1 to 60 minutes: the default (10) applies
        new("complementary-time-client-not-migrated", "adr-0044"), // the Client wasn't migrated: no Complementary Time Client
        new("vacation-matter-not-mapped", "adr-0044"), // not migrated, or not a Matter of that Client: no Vacation Matter
        // LegalDesk 12 showed revised time to every timekeeper: here a Permission per Profile (time-entries.view-own-billable-time,
        // owner 2026-12-01), which the Tenant Admin grants to the Profiles that should see it (no Profiles Pre-load yet).
        new("billable-time-shown-to-timekeepers", "adr-0036"),
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("tenant-setting");
        var preferences = new Dictionary<string, string?>(StringComparer.Ordinal);
        // One licence per installation in practice; the lowest licence wins if a copy has more (as every other step reads all).
        await foreach (var row in context.Source.QueryAsync(
            $"SELECT p.nome, p.valor FROM {context.Source.Schema}.sis_preferencia p WHERE p.nome IN ('{Increment}', '{ComplementaryClient}', '{VacationMatter}', '{JustifyCuts}', '{ShowRevisedTime}', '{ShowProductive}') ORDER BY p.id_licenca, p.nome", ct))
        {
            var name = Convert.ToString(row["NOME"], CultureInfo.InvariantCulture)!;
            if (!preferences.ContainsKey(name))
            {
                report.CountRead();
                preferences[name] = row["VALOR"] is { } v and not DBNull ? Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() : null;
            }
        }

        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            [TimeExpenseSettings.BillingIncrementMinutes] = TenantSettingValues.ToJson(null),
            [TimeExpenseSettings.ComplementaryTimeClientId] = TenantSettingValues.ToJson(null),
            [TimeExpenseSettings.VacationMatterId] = TenantSettingValues.ToJson(null),
            // S is on; N or empty off (general level only; other levels are a Readiness Scan finding, as the Cut-off's). The
            // revised-time preference is reported, not mapped: the view-billing Permissions replace it (ADR-0036).
            [TimeExpenseSettings.JustifyBillableCuts] = TenantSettingValues.ToJson(preferences.GetValueOrDefault(JustifyCuts) == "S"),
            [TimeExpenseSettings.ShowProductiveTime] = TenantSettingValues.ToJson(preferences.GetValueOrDefault(ShowProductive) == "S"),
        };

        var increment = preferences.GetValueOrDefault(Increment);
        if (increment is not null)
        {
            if (int.TryParse(increment, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) && minutes is >= 1 and <= 60)
            {
                values[TimeExpenseSettings.BillingIncrementMinutes] = TenantSettingValues.ToJson((long)minutes);
            }
            else
            {
                report.Warning("billing-increment-not-mapped", Increment);
            }
        }

        if (string.Equals(preferences.GetValueOrDefault(ShowRevisedTime), "S", StringComparison.OrdinalIgnoreCase))
        {
            report.Warning("billable-time-shown-to-timekeepers", ShowRevisedTime);
        }

        // In a dry run Legal's step wrote nothing yet, so the Client and Matter can't be looked up: nothing to check or write.
        if (context.DryRun)
        {
            report.AddUpdated(preferences.Count); // each preference read sets its setting (or leaves the default, with a warning)
            return;
        }

        Guid? clientId = null;
        if (preferences.GetValueOrDefault(ComplementaryClient) is { Length: > 0 } legacyClient)
        {
            clientId = (await clients.FindByLegacyIdsAsync(LegalLegacySources.Client, [legacyClient], ct)).TryGetValue(legacyClient, out var c) ? c : null;
            if (clientId is null)
            {
                report.Warning("complementary-time-client-not-migrated", ComplementaryClient);
            }
            else
            {
                values[TimeExpenseSettings.ComplementaryTimeClientId] = TenantSettingValues.ToJson(clientId);
            }
        }

        if (preferences.GetValueOrDefault(VacationMatter) is { Length: > 0 } legacyMatter)
        {
            var matterId = (await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, [legacyMatter], ct)).TryGetValue(legacyMatter, out var m) ? m : (Guid?)null;
            var matter = matterId is { } id ? (await matters.GetAsync([id], ct)).GetValueOrDefault(id) : null;
            if (matter is null || clientId is null || matter.ClientId != clientId)
            {
                report.Warning("vacation-matter-not-mapped", VacationMatter);
            }
            else
            {
                values[TimeExpenseSettings.VacationMatterId] = TenantSettingValues.ToJson(matter.Id);
            }
        }

        var result = await settings.ChangeAsync(null, values, "migration", "Pre-load: LegalDesk 12 preferences", ct);
        if (result.ConflictMessage is not null)
        {
            report.Problem("settings-changed-during-run", "settings"); // someone published at the same instant: run again
        }
        else if (result.Version is null)
        {
            // The checks above mirror TimeExpenseSettings.ValidateAsync, so this means a damaged copy or a bug: it blocks the Cutover.
            foreach (var problem in result.Problems)
            {
                report.Problem(ProblemCodes.Contains(problem.Code) ? problem.Code : "settings-invalid", problem.Path);
            }
        }
        else
        {
            // Settings are updated in place, never created: each preference read set its setting (or left the default, with a
            // warning), whether or not a new version was needed.
            report.AddUpdated(preferences.Count);
        }
    }
}
