using System.Globalization;
using System.Text.Json;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// Pre-load of SISJURI's Payment Terms and invoice preferences (docs/specs/invoices.md §6.2):
/// <list type="bullet">
/// <item><c>SSJR.CAD_CLI_DIASVENC</c> → the Client's default Payment Terms; a Client without rows but with its own <c>SUGVENCNAC</c>
/// (<c>CAD_PREFEXCECAO</c>, <c>CODIGO1</c> = its code) gets "that many days after issue", the old rule as terms;</item>
/// <item><c>SSJR.CAD_CAS_DIASVENC</c> → the Payment Terms of the arrangement billing the Caso's Matter's fees; an arrangement whose
/// Casos have none takes its Client's (as <c>SSJR.FAT_FN_DATAVENC</c> falls back to the Client's rows at issue, ATU:9885-10157); a group
/// whose Casos differ keeps the first Caso's (by code) and reports <c>payment-terms-member-differs</c>;</item>
/// <item>the general <c>SUGVENCNAC</c> / <c>SUGVENCINTER</c> → <c>billing.defaultDueDays.national</c> / <c>.foreign</c>;
/// <c>APROVACAOMINUTA</c> → <c>billing.draftApprovalRequired</c>.</item>
/// </list>
/// Rows read: type <c>D</c> (days after issue; <c>DIASUTEIS</c> = business days), <c>M</c> (days of the month), <c>S</c> (weekdays,
/// SISJURI's <c>TO_CHAR(date, 'd')</c> numbering, 1 = Sunday; <c>ULTIMO</c> = the last such weekday of the month). Terms with both
/// month days and weekdays keep the month days (SISJURI reads weekdays only without them) and report <c>payment-terms-weekdays-ignored</c>.
/// Arrangements and Clients whose terms a User set are left alone. Reports carry codes only (ADR-0025).
/// </summary>
internal sealed class PaymentTermsPreload(BillingDbContext db, BillingClock clock, ITenantSettings settings, IClientDirectory clients, IMatterDirectory matters) : IPreloadStep
{
    public const string ClientSource = "ssjr.cad_cli_diasvenc";
    public const string CasoSource = "ssjr.cad_cas_diasvenc";
    private const string User = "migration";

    public string Name => "billing.payment-terms";

    /// <summary>After the arrangements (250), whose terms it sets.</summary>
    public int Order => 255;

    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        "SSJR.CAD_CLI_DIASVENC.COD_CLIENTE", "SSJR.CAD_CLI_DIASVENC.TIPO", "SSJR.CAD_CLI_DIASVENC.VALOR", "SSJR.CAD_CLI_DIASVENC.DIASUTEIS", "SSJR.CAD_CLI_DIASVENC.ULTIMO",
        "SSJR.CAD_CAS_DIASVENC.COD_CLIENTE", "SSJR.CAD_CAS_DIASVENC.PASTA", "SSJR.CAD_CAS_DIASVENC.TIPO", "SSJR.CAD_CAS_DIASVENC.VALOR",
        "SSJR.CAD_CAS_DIASVENC.DIASUTEIS", "SSJR.CAD_CAS_DIASVENC.ULTIMO",
    ];

    public IReadOnlyCollection<string> ArchivedTables { get; } = ["SSJR.CAD_CLI_DIASVENC", "SSJR.CAD_CAS_DIASVENC"];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("payment-terms-member-differs", "spec:invoices"), // the Casos of one arrangement have different terms: the first Caso's apply
        new("payment-terms-weekdays-ignored", "spec:invoices"), // month days and weekdays together: SISJURI used only the month days
        new("payment-terms-not-migrated", "spec:invoices"), // a value out of range, or a Client or Caso not brought over
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("payment-terms");
        report.RowForRow = false;
        await SettingsAsync(context, report, ct);

        var clientRows = await RowsAsync(context, "CAD_CLI_DIASVENC", withCaso: false, report, ct);
        var casoRows = await RowsAsync(context, "CAD_CAS_DIASVENC", withCaso: true, report, ct);
        var clientTerms = clientRows.ToDictionary(g => g.Key, g => Terms(g.Value, $"client {g.Key}", report), StringComparer.Ordinal);
        foreach (var (code, days) in await ClientDaysAsync(context, ct))
        {
            clientTerms.TryAdd(code, PaymentTerms.DaysOnly(days));
        }

        if (context.DryRun)
        {
            report.Totals["clientsWithTerms"] = clientTerms.Count;
            report.Totals["casosWithTerms"] = casoRows.Count;
            return;
        }

        // Clients: SISJURI code → LegalDesk 12 Clients → platform Clients.
        var codes = new LegacyCodes(context.Source);
        var clientIdsByCode = new Dictionary<string, List<Guid>>(StringComparer.Ordinal);
        foreach (var chunk in clientTerms.Keys.Concat(casoRows.Keys.Select(k => k.Split('/')[0])).Distinct(StringComparer.Ordinal).Chunk(LegacyCodes.PageSize))
        {
            var legacyOf = await codes.ClientsAsync(chunk, ct);
            var ids = await clients.FindByLegacyIdsAsync(LegalLegacySources.Client, legacyOf.Values.SelectMany(v => v).Distinct(StringComparer.Ordinal).ToList(), ct);
            foreach (var code in chunk)
            {
                clientIdsByCode[code] = codes.IsAmbiguous(code) ? [] : [.. (legacyOf.GetValueOrDefault(code) ?? []).Where(ids.ContainsKey).Select(l => ids[l])];
            }
        }

        var now = clock.Now;
        var defaults = new Dictionary<Guid, PaymentTerms>();
        foreach (var (code, terms) in clientTerms)
        {
            var targets = clientIdsByCode.GetValueOrDefault(code) ?? [];
            if (targets.Count == 0 || terms is null)
            {
                report.Warning("payment-terms-not-migrated", $"client {code}");
                continue;
            }

            foreach (var id in targets)
            {
                defaults[id] = terms;
            }
        }

        var existing = await db.ClientPaymentTerms.ToListAsync(ct); // one row per Client with terms: thousands at most
        foreach (var row in existing)
        {
            if (row.LegacySource is null)
            {
                continue; // a User's: kept
            }

            if (!defaults.TryGetValue(row.ClientId, out var terms))
            {
                db.ClientPaymentTerms.Remove(row);
                report.CountUpdated();
            }
            else if (row.ApplyLegacy(ClientSource, terms, User, now))
            {
                report.CountUpdated();
            }
        }

        foreach (var (clientId, terms) in defaults.Where(d => existing.All(e => e.ClientId != d.Key)))
        {
            db.ClientPaymentTerms.Add(ClientPaymentTerms.Create(clientId, terms, User, now, ClientSource));
            report.CountCreated();
        }

        await db.SaveChangesAsync(ct);

        // Arrangements: each Caso's Matter → the arrangement billing its fees now.
        var casoTerms = new Dictionary<Guid, List<(string Caso, PaymentTerms Terms)>>();
        var legacyCasos = await codes.CasosAsync(casoRows.Keys.Select(k => (k.Split('/')[0], k.Split('/')[1])), ct);
        var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, legacyCasos.Values.SelectMany(v => v).Distinct(StringComparer.Ordinal).ToList(), ct);
        var today = clock.Today;
        var month = new DateOnly(today.Year, today.Month, 1);
        foreach (var (key, rows) in casoRows.OrderBy(r => r.Key, StringComparer.Ordinal))
        {
            var found = (legacyCasos.GetValueOrDefault(key) ?? []).Where(matterIds.ContainsKey).Select(l => matterIds[l]).Distinct().ToList();
            var terms = Terms(rows, $"caso {key}", report);
            if (found.Count != 1 || terms is null)
            {
                report.Warning("payment-terms-not-migrated", $"caso {key}");
                continue;
            }

            var arrangementId = await db.Coverage.AsNoTracking()
                .Where(c => c.MatterId == found[0] && c.ItemKind == ItemKind.Fees && c.FromMonth <= month && (c.ToMonth == null || c.ToMonth >= month))
                .Select(c => (Guid?)c.ArrangementId).FirstOrDefaultAsync(ct);
            if (arrangementId is { } a)
            {
                (casoTerms.TryGetValue(a, out var list) ? list : casoTerms[a] = []).Add((key, terms));
            }
            else
            {
                report.Warning("payment-terms-not-migrated", $"caso {key}");
            }
        }

        // Every arrangement not set by a User, read as a small projection (≈ 100 bytes each), compared in memory; only those whose
        // terms change are loaded and saved, 500 at a time (Oracle's IN limit is 1,000).
        var wanted = new Dictionary<Guid, string?>();
        foreach (var x in await db.Arrangements.AsNoTracking().Where(x => !x.PaymentTermsSetByUser)
                     .Select(x => new { x.Id, x.Code, x.ClientId, x.PaymentTermsJson }).ToListAsync(ct))
        {
            PaymentTerms? terms;
            if (casoTerms.TryGetValue(x.Id, out var own))
            {
                terms = own[0].Terms;
                if (own.Skip(1).Any(o => !o.Terms.Equals(terms)))
                {
                    report.Warning("payment-terms-member-differs", x.Code);
                }
            }
            else
            {
                terms = defaults.GetValueOrDefault(x.ClientId);
            }

            if (PaymentTermsCodec.Write(terms) != x.PaymentTermsJson)
            {
                wanted[x.Id] = PaymentTermsCodec.Write(terms);
            }
        }

        foreach (var page in wanted.Keys.Chunk(500))
        {
            foreach (var arrangement in await db.Arrangements.Where(x => page.Contains(x.Id)).ToListAsync(ct))
            {
                if (arrangement.SetPaymentTerms(PaymentTermsCodec.Read(wanted[arrangement.Id])))
                {
                    report.CountUpdated();
                }
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    private sealed record Row(string Type, string? Value, bool Business, bool Last);

    /// <summary>The rows of one table, grouped by Client code (or Client/Caso key); empty when the table doesn't exist.</summary>
    private static async Task<Dictionary<string, List<Row>>> RowsAsync(PreloadContext context, string table, bool withCaso, EntityReport report, CancellationToken ct)
    {
        var result = new Dictionary<string, List<Row>>(StringComparer.Ordinal);
        if (!await ExistsAsync(context, table, ct))
        {
            return result;
        }

        await foreach (var r in context.Source.QueryAsync(
            $"SELECT TO_CHAR(cod_cliente) AS cod_cliente{(withCaso ? ", TO_CHAR(pasta) AS pasta" : "")}, tipo, TO_CHAR(valor) AS valor, diasuteis, ultimo FROM ssjr.{table.ToLowerInvariant()} ORDER BY cod_cliente{(withCaso ? ", pasta" : "")}, tipo, valor", ct))
        {
            report.CountRead();
            var key = withCaso ? LegacyCodes.CasoKey(Text(r, "COD_CLIENTE")!, Text(r, "PASTA")!) : LegacyCodes.Code(Text(r, "COD_CLIENTE"));
            (result.TryGetValue(key, out var list) ? list : result[key] = []).Add(new(
                (Text(r, "TIPO") ?? "").ToUpperInvariant(), Text(r, "VALOR"), Text(r, "DIASUTEIS") == "S", Text(r, "ULTIMO") == "S"));
        }

        return result;
    }

    /// <summary>One Client's or Caso's rows as Payment Terms (null when a value is out of range).</summary>
    private static PaymentTerms? Terms(List<Row> rows, string key, EntityReport report)
    {
        static int? Int(string? text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
        var d = rows.Where(r => r.Type == "D").ToList();
        var m = rows.Where(r => r.Type == "M").ToList();
        var s = rows.Where(r => r.Type == "S").ToList();
        // As FAT_FN_DATAVENC: MIN(valor) and MIN(diasuteis) of the D rows; 0 days when none.
        var days = d.Count == 0 ? 0 : d.Select(r => Int(r.Value)).Min();
        var monthDays = m.Select(r => Int(r.Value)).ToList();
        var weekdays = s.Select(r => Int(r.Value)).ToList();
        if (days is null or < 0 or > PaymentTerms.MaxDays || monthDays.Any(x => x is null or < 1 or > 31) || weekdays.Any(x => x is null or < 1 or > 7))
        {
            return null;
        }

        if (m.Count > 0 && s.Count > 0)
        {
            report.Warning("payment-terms-weekdays-ignored", key);
            s = [];
            weekdays = [];
        }

        return new PaymentTerms(
            days.Value, d.Count > 0 && d.All(r => r.Business),
            [.. monthDays.Select(x => x!.Value).Distinct().Order()], m.Count > 0 && m.All(r => r.Business),
            [.. weekdays.Select(x => (Weekday)(x!.Value - 1)).Distinct().Order()], s.Count > 0 && s.All(r => r.Last));
    }

    /// <summary>The Clients' own SUGVENCNAC (days after issue in the national currency), by SISJURI Client code.</summary>
    private static async Task<Dictionary<string, int>> ClientDaysAsync(PreloadContext context, CancellationToken ct)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!await ExistsAsync(context, "CAD_PREFEXCECAO", ct))
        {
            return result;
        }

        await foreach (var r in context.Source.QueryAsync("""
            SELECT e.codigo1, e.valor FROM ssjr.cad_prefexcecao e JOIN ssjr.cad_preferencia p ON p.id_preferencia = e.id_preferencia
            WHERE p.nome = 'SUGVENCNAC' AND e.codigo1 IS NOT NULL AND e.codigo2 IS NULL ORDER BY e.codigo1
            """, ct))
        {
            if (int.TryParse(Text(r, "VALOR"), NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days <= PaymentTerms.MaxDays)
            {
                result.TryAdd(LegacyCodes.Code(Text(r, "CODIGO1")), days);
            }
        }

        return result;
    }

    private async Task SettingsAsync(PreloadContext context, EntityReport report, CancellationToken ct)
    {
        if (!await ExistsAsync(context, "CAD_PREFERENCIA", ct))
        {
            return;
        }

        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        await foreach (var r in context.Source.QueryAsync(
            "SELECT nome, valor FROM ssjr.cad_preferencia WHERE nome IN ('SUGVENCNAC', 'SUGVENCINTER', 'APROVACAOMINUTA') ORDER BY nome, id_preferencia", ct))
        {
            var value = Text(r, "VALOR");
            switch (Text(r, "NOME"))
            {
                case "SUGVENCNAC" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n <= PaymentTerms.MaxDays:
                    values.TryAdd(InvoiceSettings.DefaultDueDays, TenantSettingValues.ToJson((long)n));
                    break;
                case "SUGVENCINTER" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var f) && f <= PaymentTerms.MaxDays:
                    values.TryAdd(InvoiceSettings.DefaultDueDaysForeign, TenantSettingValues.ToJson((long)f));
                    break;
                case "APROVACAOMINUTA":
                    values.TryAdd(InvoiceSettings.DraftApprovalRequired, TenantSettingValues.ToJson(string.Equals(value, "S", StringComparison.OrdinalIgnoreCase)));
                    break;
            }
        }

        if (values.Count == 0 || context.DryRun)
        {
            return;
        }

        var result = await settings.ChangeAsync(null, values, User, "Pre-load: SISJURI invoice preferences", ct);
        if (result.ConflictMessage is not null)
        {
            report.Problem("settings-changed-during-run", "settings");
        }
        else if (result.Version is null)
        {
            foreach (var problem in result.Problems)
            {
                report.Problem("settings-invalid", problem.Path);
            }
        }
    }

    private static async Task<bool> ExistsAsync(PreloadContext context, string table, CancellationToken ct)
    {
        await foreach (var _ in context.Source.QueryAsync($"SELECT table_name FROM all_tables WHERE owner = 'SSJR' AND table_name = '{table}'", ct))
        {
            return true;
        }

        return false;
    }

    private static string? Text(IReadOnlyDictionary<string, object?> values, string column) =>
        values.GetValueOrDefault(column) is { } v and not DBNull ? Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() : null;
}
