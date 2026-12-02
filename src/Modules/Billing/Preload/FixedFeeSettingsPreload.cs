using System.Globalization;
using System.Text.Json;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// Pre-load of SISJURI's fixed-fee rules into the settings emission reads (owner decision 8, 2026-12-02; prebill-emission.md §6.1):
/// <list type="bullet">
/// <item><c>VINCTSFATFIXO</c> (S: billable time in an instalment's reference period goes on its Pre-bill at 0,00, OBJ:14584-14898)
/// → Tenant Setting <c>billing.fixedFeeConsumesTime</c>;</item>
/// <item><c>SUGVENCNAC</c> / <c>SUGVENCINTER</c> (days before its due date an instalment is billed, national and foreign currency, OBJ:463-470)
/// → <c>billing.instalmentLeadDays</c> / <c>billing.instalmentLeadDaysForeign</c>, the general value (<c>SSJR.CAD_PREFERENCIA.VALOR</c>);</item>
/// <item><c>EMIPREFATLIMTOTALEXCEDIDO</c> (S: a Caso whose overall cap is used up still gets a pre-bill, its fees cut to the remaining 0,00,
/// OBJ:6959-6960, 7437; billing-methods-m3.md §3.4, §6) → <c>billing.billWhenCapExhausted</c>;</item>
/// <item>their per-Client values (<c>SSJR.CAD_PREFEXCECAO</c>, <c>CODIGO1</c> = <c>COD_CLIENTE</c>, as
/// <c>CAD_FN_PREFERENCIA(nome, COD_CLIENTE, NULL)</c> reads them) → the Client's own lead days, on every LegalDesk 12 Client the
/// SISJURI sync filed that code under (<c>CAD_CASO.COD_CLIENTE</c>).</item>
/// </list>
/// Only where SISJURI was the back-office (<c>LD_BACKOFFICE</c> other than L); with L the Tenant's settings are left as they are.
/// Until the Cutover the legacy is authoritative (ADR-0017): every run sets them again, and a run that changes nothing publishes nothing;
/// a Client's lead days a User changed are left alone. Reports carry preference names and client codes only.
/// </summary>
internal sealed class FixedFeeSettingsPreload(BillingDbContext db, BillingClock clock, ITenantSettings settings, IClientDirectory clients) : IPreloadStep
{
    public const string Source = "ssjr.cad_prefexcecao";
    private const string ConsumesTime = "VINCTSFATFIXO";
    private const string LeadNational = "SUGVENCNAC";
    private const string LeadForeign = "SUGVENCINTER";
    private const string BillWhenCapExhausted = "EMIPREFATLIMTOTALEXCEDIDO";

    internal static readonly IReadOnlyList<string> ProblemCodes = ["settings-changed-during-run", "settings-invalid", "out-of-range", "invalid-setting", "unknown-setting"];

    public string Name => "billing.fixed-fee-settings";

    /// <summary>After Legal's Clients (100), whose lead days it sets; before the arrangements (250).</summary>
    public int Order => 215;

    public IReadOnlyCollection<string> MappedColumns { get; } =
        ["SSJR.CAD_PREFERENCIA.NOME", "SSJR.CAD_PREFERENCIA.VALOR", "SSJR.CAD_PREFEXCECAO.ID_PREFERENCIA", "SSJR.CAD_PREFEXCECAO.CODIGO1", "SSJR.CAD_PREFEXCECAO.VALOR"];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("instalment-lead-days-not-mapped", "spec:prebill-emission"), // not a whole number of 0 to 365 days: the default (0) applies
        new("client-lead-days-not-migrated", "spec:prebill-emission"), // the Client's value names no migrated Client, or isn't 0 to 365 days
        new("client-lead-days-conflict", "spec:prebill-emission"), // one Client under two SISJURI codes with different values: the firm's apply
        new("client-code-ambiguous", "spec:clients-matters"), // one SISJURI code, two LegalDesk 12 Clients with different codes: neither
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var s = context.Source.Schema;
        if (await BillingArrangementsPreload.BackOfficeValueAsync(context, s, ct) == "L")
        {
            context.Progress("billing.fixed-fee-settings: LegalDesk 12 was the back-office (LD_BACKOFFICE = L), SISJURI preferences not applied");
            return;
        }

        var present = false;
        await foreach (var _ in context.Source.QueryAsync("SELECT table_name FROM all_tables WHERE owner = 'SSJR' AND table_name IN ('CAD_PREFERENCIA', 'CAD_PREFEXCECAO')", ct))
        {
            present = true;
        }

        if (!present)
        {
            return; // LegalDesk 12 without SISJURI
        }

        var report = context.Report.For("fixed-fee-setting");
        report.RowForRow = false; // preferences become a few settings and per-Client rows

        var general = new Dictionary<string, string?>(StringComparer.Ordinal);
        await foreach (var row in context.Source.QueryAsync(
            $"SELECT p.nome, p.valor FROM ssjr.cad_preferencia p WHERE p.nome IN ('{ConsumesTime}', '{LeadNational}', '{LeadForeign}', '{BillWhenCapExhausted}') ORDER BY p.nome, p.id_preferencia", ct))
        {
            var name = Text(row, "NOME")!.Trim();
            if (general.TryAdd(name, Text(row, "VALOR")?.Trim()))
            {
                report.CountRead();
            }
        }

        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (general.TryGetValue(ConsumesTime, out var consumes))
        {
            values[FixedFeeSettings.FixedFeeConsumesTime] = TenantSettingValues.ToJson(string.Equals(consumes, "S", StringComparison.OrdinalIgnoreCase));
        }

        if (general.TryGetValue(BillWhenCapExhausted, out var exhausted))
        {
            values[CapSettings.BillWhenCapExhausted] = TenantSettingValues.ToJson(string.Equals(exhausted, "S", StringComparison.OrdinalIgnoreCase));
        }

        foreach (var (preference, key) in new[] { (LeadNational, FixedFeeSettings.InstalmentLeadDays), (LeadForeign, FixedFeeSettings.InstalmentLeadDaysForeign) })
        {
            if (!general.TryGetValue(preference, out var text))
            {
                continue;
            }

            if (Days(text) is { } days)
            {
                values[key] = TenantSettingValues.ToJson((long)days);
            }
            else
            {
                values[key] = TenantSettingValues.ToJson(null); // the default
                report.Warning("instalment-lead-days-not-mapped", preference);
            }
        }

        // Per-Client values: SISJURI client code → (national, foreign).
        var byClient = new Dictionary<string, (string? National, string? Foreign)>(StringComparer.Ordinal);
        await foreach (var row in context.Source.QueryAsync($"""
            SELECT p.nome, e.codigo1, e.valor FROM ssjr.cad_prefexcecao e JOIN ssjr.cad_preferencia p ON p.id_preferencia = e.id_preferencia
            WHERE p.nome IN ('{LeadNational}', '{LeadForeign}') AND e.codigo1 IS NOT NULL AND e.codigo2 IS NULL
            ORDER BY e.codigo1, p.nome
            """, ct))
        {
            report.CountRead();
            var code = ClientCode(Text(row, "CODIGO1")!);
            var current = byClient.GetValueOrDefault(code);
            byClient[code] = Text(row, "NOME")!.Trim() == LeadNational ? current with { National = Text(row, "VALOR")?.Trim() } : current with { Foreign = Text(row, "VALOR")?.Trim() };
        }

        if (context.DryRun)
        {
            report.AddUpdated(values.Count);
            report.Totals["clientsWithLeadDays"] = byClient.Count;
            return;
        }

        if (values.Count > 0)
        {
            var result = await settings.ChangeAsync(null, values, "migration", "Pre-load: SISJURI fixed-fee preferences", ct);
            if (result.ConflictMessage is not null)
            {
                report.Problem("settings-changed-during-run", "settings");
            }
            else if (result.Version is null)
            {
                foreach (var problem in result.Problems)
                {
                    report.Problem(ProblemCodes.Contains(problem.Code) ? problem.Code : "settings-invalid", problem.Path);
                }
            }
            else
            {
                report.AddUpdated(values.Count);
            }
        }

        await ClientsAsync(context, report, byClient, ct);
    }

    /// <summary>The Clients' own lead days: each SISJURI client code onto its LegalDesk 12 Clients, 500 codes at a time.</summary>
    private async Task ClientsAsync(PreloadContext context, EntityReport report, Dictionary<string, (string? National, string? Foreign)> byClient, CancellationToken ct)
    {
        var wanted = new Dictionary<Guid, (int? National, int? Foreign)>();
        var codeOf = new Dictionary<Guid, string>(); // the SISJURI code that set each Client's value
        var conflicted = new HashSet<Guid>();
        var codes = new LegacyCodes(context.Source);
        foreach (var chunk in byClient.Keys.Chunk(500))
        {
            // client code → LegalDesk 12 id_cliente, codes compared normalised on both sides (LegacyCodes).
            var legacyOf = await codes.ClientsAsync(chunk, ct);

            var ids = await clients.FindByLegacyIdsAsync(LegalLegacySources.Client, legacyOf.Values.SelectMany(v => v).Distinct(StringComparer.Ordinal).ToList(), ct);
            foreach (var code in chunk)
            {
                var (national, foreign) = byClient[code];
                int? n = national is null ? null : Days(national);
                int? f = foreign is null ? null : Days(foreign);
                if (codes.IsAmbiguous(code))
                {
                    // Two LegalDesk 12 Clients with different codes ('0102', '102') for one SISJURI code: neither gets the value.
                    report.Warning("client-code-ambiguous", code);
                    continue;
                }

                var targets = (legacyOf.GetValueOrDefault(code) ?? []).Where(ids.ContainsKey).Select(l => ids[l]).ToList();
                if (targets.Count == 0 || (national is not null && n is null) || (foreign is not null && f is null))
                {
                    report.Warning("client-lead-days-not-migrated", code);
                }

                foreach (var target in targets)
                {
                    // One LegalDesk 12 Client filed under two SISJURI codes whose exceptions differ: neither is chosen (no "last one wins");
                    // the Client keeps the firm's lead days and the Migration Report names both codes.
                    if (wanted.TryGetValue(target, out var other) && other != (n, f))
                    {
                        if (conflicted.Add(target))
                        {
                            report.Warning("client-lead-days-conflict", $"{codeOf[target]}, {code}");
                        }

                        continue;
                    }

                    wanted[target] = (n, f);
                    codeOf.TryAdd(target, code);
                }
            }
        }

        foreach (var target in conflicted)
        {
            wanted.Remove(target);
        }

        // Existing rows: the migrated ones are updated or removed; one a User changed (no legacy source) is left alone.
        var existing = await db.ClientLeadDays.ToListAsync(ct); // one row per Client with an exception: hundreds at most
        var now = clock.Now;
        foreach (var row in existing)
        {
            if (row.LegacySource is null)
            {
                wanted.Remove(row.ClientId);
            }
            else if (!wanted.TryGetValue(row.ClientId, out var days) || (days.National is null && days.Foreign is null))
            {
                db.ClientLeadDays.Remove(row);
                report.CountUpdated();
            }
            else if (row.ApplyLegacy(Source, days.National, days.Foreign, "migration", now))
            {
                report.CountUpdated();
            }
        }

        var have = existing.Select(r => r.ClientId).ToHashSet();
        foreach (var (clientId, days) in wanted.Where(w => !have.Contains(w.Key) && (w.Value.National is not null || w.Value.Foreign is not null)))
        {
            var row = ClientInstalmentLeadDays.Create(clientId, days.National, days.Foreign, "migration", now);
            row.ApplyLegacy(Source, days.National, days.Foreign, "migration", now);
            db.ClientLeadDays.Add(row);
            report.CountCreated();
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    /// <summary>Whole days from 0 to 365, else null.</summary>
    private static int? Days(string? text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days is >= 0 and <= ClientInstalmentLeadDays.MaxDays ? days : null;

    /// <summary>A SISJURI client code: trimmed, without leading zeros when numeric.</summary>
    private static string ClientCode(string text) => LegacyCodes.Code(text);

    private static string? Text(IReadOnlyDictionary<string, object?> values, string column) =>
        values.GetValueOrDefault(column) is { } v and not DBNull ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;
}
