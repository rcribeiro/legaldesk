using System.Globalization;
using System.Text.Json;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// Pre-load of SISJURI's Payment Terms and invoice preferences (docs/specs/invoices.md §6.2):
/// <list type="bullet">
/// <item><c>SSJR.CAD_CLI_DIASVENC</c> → the Client's default Payment Terms; the Client's own <c>SUGVENCNAC</c> / <c>SUGVENCINTER</c>
/// (<c>CAD_PREFEXCECAO</c>, <c>CODIGO1</c> = its code) → its own days for Invoices without terms in the Functional Currency / another
/// currency (owner decision 2026-12-03, §7 D5: SISJURI's old rule, ATU:10437-10441);</item>
/// <item><c>SSJR.CAD_CAS_DIASVENC</c> → the Payment Terms of the arrangement billing the Caso's Matter's fees; an arrangement whose
/// Casos have none takes its Client's (as <c>SSJR.FAT_FN_DATAVENC</c> falls back to the Client's rows at issue, ATU:9885-10157); a group
/// whose Casos differ takes its lead (mother) Caso's, or the Client's when the mother has none (owner decision 2026-12-03, §7 D7), and
/// reports <c>payment-terms-member-differs</c>;</item>
/// <item>the general <c>SUGVENCNAC</c> / <c>SUGVENCINTER</c> → <c>billing.defaultDueDays.national</c> / <c>.foreign</c>;
/// <c>APROVACAOMINUTA</c> → <c>billing.draftApprovalRequired</c>.</item>
/// </list>
/// Rows read: type <c>D</c> (days after issue; <c>DIASUTEIS</c> = business days), <c>M</c> (days of the month), <c>S</c> (weekdays,
/// SISJURI's <c>TO_CHAR(date, 'd')</c> numbering, 1 = Sunday; <c>ULTIMO</c> = the last such weekday of the month). Terms with both
/// month days and weekdays keep the month days (SISJURI reads weekdays only without them) and report <c>payment-terms-weekdays-ignored</c>.
/// A row with a value missing or out of range is left out and the rest kept (as SISJURI's <c>MIN</c> ignores a missing D value); a
/// Data Issue <c>payment-terms-invalid</c> on the Client or the arrangement names the rows left out (none left: the firm's default
/// days). Month days whose rows differ in <c>DIASUTEIS</c> (SISJURI reads it per row, ATU:10191) count as business days only when all
/// are, reported as <c>payment-terms-business-mixed</c>. Arrangements and Clients whose terms a User set are left alone; comparisons
/// are by value (<see cref="PaymentTermsCodec.Same"/>), so a re-run writes nothing. Reports carry codes only (ADR-0025).
/// </summary>
internal sealed class PaymentTermsPreload(
    BillingDbContext db, BillingClock clock, ITenantSettings settings, IClientDirectory clients, IMatterDirectory matters, IDataIssues dataIssues) : IPreloadStep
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
        new("payment-terms-member-differs", "spec:invoices"), // the Casos of one arrangement have different terms: the lead Caso's apply
        new("payment-terms-weekdays-ignored", "spec:invoices"), // month days and weekdays together: SISJURI used only the month days
        new("payment-terms-not-migrated", "spec:invoices"), // a Client or Caso not brought over (or a Caso whose Matter no arrangement bills)
        new("payment-terms-business-mixed", "spec:invoices"), // month days whose rows differ in DIASUTEIS: business days only when all are
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("payment-terms");
        report.RowForRow = false;
        await SettingsAsync(context, report, ct);

        var clientRows = await RowsAsync(context, "CAD_CLI_DIASVENC", withCaso: false, report, ct);
        var casoRows = await RowsAsync(context, "CAD_CAS_DIASVENC", withCaso: true, report, ct);
        var clientTerms = clientRows.ToDictionary(g => g.Key, g => Terms(g.Value, $"client {g.Key}", report), StringComparer.Ordinal);
        // The Client's own SUGVENCNAC / SUGVENCINTER: its days by the Invoice's currency when there are no terms (§7 D5).
        var clientDays = await ClientDaysAsync(context, ct);
        var clientCodes = clientTerms.Keys.Union(clientDays.Keys, StringComparer.Ordinal).ToList();

        if (context.DryRun)
        {
            report.Totals["clientsWithTerms"] = clientTerms.Count;
            report.Totals["clientsWithDays"] = clientDays.Count;
            report.Totals["casosWithTerms"] = casoRows.Count;
            return;
        }

        // Clients: SISJURI code → LegalDesk 12 Clients → platform Clients.
        var codes = new LegacyCodes(context.Source);
        var clientIdsByCode = new Dictionary<string, List<Guid>>(StringComparer.Ordinal);
        foreach (var chunk in clientCodes.Concat(casoRows.Keys.Select(k => k.Split('/')[0])).Distinct(StringComparer.Ordinal).Chunk(LegacyCodes.PageSize))
        {
            var legacyOf = await codes.ClientsAsync(chunk, ct);
            var ids = await clients.FindByLegacyIdsAsync(LegalLegacySources.Client, legacyOf.Values.SelectMany(v => v).Distinct(StringComparer.Ordinal).ToList(), ct);
            foreach (var code in chunk)
            {
                clientIdsByCode[code] = codes.IsAmbiguous(code) ? [] : [.. (legacyOf.GetValueOrDefault(code) ?? []).Where(ids.ContainsKey).Select(l => ids[l])];
            }
        }

        var now = clock.Now;
        var defaults = new Dictionary<Guid, PaymentTerms>(); // the Client terms a new or unset arrangement takes
        var wantedClients = new Dictionary<Guid, (PaymentTerms? Terms, int? National, int? Foreign)>();
        var clientIssues = new List<DataIssueInput>();
        foreach (var code in clientCodes)
        {
            var targets = clientIdsByCode.GetValueOrDefault(code) ?? [];
            if (targets.Count == 0)
            {
                report.Warning("payment-terms-not-migrated", $"client {code}");
                continue;
            }

            var (terms, invalid) = clientTerms.GetValueOrDefault(code);
            var days = clientDays.GetValueOrDefault(code);
            invalid = string.Join(", ", new[] { invalid, days.Invalid }.Where(x => x is not null)) is { Length: > 0 } all ? all : null;
            foreach (var id in targets)
            {
                if (terms is not null)
                {
                    defaults[id] = terms;
                }

                if (terms is not null || days.National is not null || days.Foreign is not null)
                {
                    wantedClients[id] = (terms, days.National, days.Foreign);
                }

                if (invalid is not null)
                {
                    clientIssues.Add(new(BillingDataIssues.Client, id, BillingDataIssues.PaymentTermsInvalid, code, invalid));
                }
            }
        }

        var existing = await db.ClientPaymentTerms.ToListAsync(ct); // one row per Client with terms or days: thousands at most
        var setByUser = existing.Where(e => e.LegacySource is null).Select(e => e.ClientId).ToHashSet();
        await dataIssues.SyncMigrationIssuesAsync(
            BillingDataIssues.Client, [.. clientIdsByCode.Values.SelectMany(v => v).Distinct().Where(id => !setByUser.Contains(id))],
            [.. clientIssues.Where(i => !setByUser.Contains(i.RecordId)).DistinctBy(i => i.RecordId)], ct, c => c == BillingDataIssues.PaymentTermsInvalid);
        foreach (var row in existing)
        {
            if (row.LegacySource is null)
            {
                continue; // a User's: kept
            }

            if (!wantedClients.TryGetValue(row.ClientId, out var w))
            {
                db.ClientPaymentTerms.Remove(row);
                report.CountUpdated();
            }
            else if (row.ApplyLegacy(ClientSource, w.Terms, w.National, w.Foreign, User, now))
            {
                report.CountUpdated();
            }
        }

        var had = existing.Select(e => e.ClientId).ToHashSet();
        foreach (var (clientId, w) in wantedClients.Where(d => !had.Contains(d.Key)))
        {
            db.ClientPaymentTerms.Add(ClientPaymentTerms.Create(clientId, w.Terms, w.National, w.Foreign, User, now, ClientSource));
            report.CountCreated();
        }

        await db.SaveChangesAsync(ct);

        // Arrangements: each Caso's Matter → the arrangement billing its fees now.
        var casoTerms = new Dictionary<Guid, List<(string Caso, PaymentTerms Terms)>>();
        var legacyCasos = await codes.CasosAsync(casoRows.Keys.Select(k => (k.Split('/')[0], k.Split('/')[1])), ct);
        var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, legacyCasos.Values.SelectMany(v => v).Distinct(StringComparer.Ordinal).ToList(), ct);
        var today = clock.Today;
        var month = new DateOnly(today.Year, today.Month, 1);
        var casoMatter = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var key in casoRows.Keys)
        {
            var found = (legacyCasos.GetValueOrDefault(key) ?? []).Where(matterIds.ContainsKey).Select(l => matterIds[l]).Distinct().ToList();
            if (found.Count == 1)
            {
                casoMatter[key] = found[0];
            }
        }

        // The arrangement billing each Matter's fees this month: one query per 500 Matters (Oracle's IN limit is 1,000), never one per Caso.
        var feesArrangement = new Dictionary<Guid, Guid>();
        foreach (var page in casoMatter.Values.Distinct().Chunk(500))
        {
            foreach (var c in await db.Coverage.AsNoTracking()
                         .Where(c => page.Contains(c.MatterId) && c.ItemKind == ItemKind.Fees && c.FromMonth <= month && (c.ToMonth == null || c.ToMonth >= month))
                         .Select(c => new { c.MatterId, c.ArrangementId }).ToListAsync(ct))
            {
                feesArrangement.TryAdd(c.MatterId, c.ArrangementId); // Billing Coverage never overlaps: one per Matter and month
            }
        }

        var arrangementIssues = new Dictionary<Guid, DataIssueInput>();
        foreach (var (key, rows) in casoRows.OrderBy(r => r.Key, StringComparer.Ordinal))
        {
            var (terms, invalid) = Terms(rows, $"caso {key}", report);
            if (!casoMatter.TryGetValue(key, out var matterId) || !feesArrangement.TryGetValue(matterId, out var a))
            {
                report.Warning("payment-terms-not-migrated", $"caso {key}");
                continue;
            }

            if (invalid is not null)
            {
                arrangementIssues.TryAdd(a, new(BillingDataIssues.Arrangement, a, BillingDataIssues.PaymentTermsInvalid, key, invalid));
            }

            if (terms is not null)
            {
                (casoTerms.TryGetValue(a, out var list) ? list : casoTerms[a] = []).Add((key, terms));
            }
        }

        // Every arrangement not set by a User, read as a small projection (≈ 100 bytes each), compared in memory; only those whose
        // terms change are loaded and saved, 500 at a time (Oracle's IN limit is 1,000).
        var wanted = new Dictionary<Guid, PaymentTerms?>();
        var considered = new HashSet<Guid>();
        foreach (var x in await db.Arrangements.AsNoTracking().Where(x => !x.PaymentTermsSetByUser)
                     .Select(x => new { x.Id, x.Code, x.ClientId, x.PaymentTermsJson, x.LegacySource, x.LegacyId }).ToListAsync(ct))
        {
            considered.Add(x.Id);
            PaymentTerms? terms;
            if (casoTerms.TryGetValue(x.Id, out var own))
            {
                // A group's lead (mother) Caso wins (owner decision 2026-12-03, §7 D7): a group arrangement's legacy id is
                // "<client>/<group key>", and its mother is the Caso the key names; else the first Caso by code.
                var mother = x.LegacySource == BillingArrangementsPreload.GroupSource && x.LegacyId?.Split('/') is [var c, var k]
                    ? LegacyCodes.CasoKey(c, k)
                    : null;
                // A mother without rows of its own has its Client's terms, as SISJURI reads the Client's rows for a Caso without any.
                terms = mother is null ? own[0].Terms : own.FirstOrDefault(o => o.Caso == mother).Terms ?? defaults.GetValueOrDefault(x.ClientId);
                if (own.Any(o => !o.Terms.Equals(terms)))
                {
                    report.Warning("payment-terms-member-differs", x.Code);
                }
            }
            else
            {
                terms = defaults.GetValueOrDefault(x.ClientId);
            }

            // Values, not text: jsonb returns its own canonical text, never the one written (ADR-0017: a re-run writes nothing).
            if (!PaymentTermsCodec.Same(x.PaymentTermsJson, terms))
            {
                wanted[x.Id] = terms;
            }
        }

        await dataIssues.SyncMigrationIssuesAsync(
            BillingDataIssues.Arrangement, considered, [.. arrangementIssues.Values.Where(i => considered.Contains(i.RecordId))], ct,
            c => c == BillingDataIssues.PaymentTermsInvalid);

        foreach (var page in wanted.Keys.Chunk(500))
        {
            foreach (var arrangement in await db.Arrangements.Where(x => page.Contains(x.Id)).ToListAsync(ct))
            {
                if (arrangement.SetPaymentTerms(wanted[arrangement.Id]))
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

    /// <summary>
    /// One Client's or Caso's rows as Payment Terms, and the rows left out because their value is missing or out of range ("M:35, S:"),
    /// null when none. Terms are null when no row is left (the firm's default days apply), never a guess.
    /// </summary>
    private static (PaymentTerms? Terms, string? Invalid) Terms(List<Row> rows, string key, EntityReport report)
    {
        static int? Int(string? text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
        static bool Valid(Row r) => Int(r.Value) is { } n && r.Type switch
        {
            "D" => n <= PaymentTerms.MaxDays,
            "M" => n is >= 1 and <= 31,
            "S" => n is >= 1 and <= 7,
            _ => false,
        };

        // SISJURI's MIN(valor) over the D rows ignores a missing value (nvl(min(valor), 0), ATU:9901, 10159): such a row is no problem.
        var bad = rows.Where(r => !Valid(r) && !(r.Type == "D" && r.Value is null)).ToList();
        var invalid = bad.Count == 0 ? null : string.Join(", ", bad.Select(r => $"{r.Type}:{r.Value}"));
        var good = rows.Where(Valid).ToList();
        if (good.Count == 0)
        {
            return (null, invalid);
        }

        var d = good.Where(r => r.Type == "D").ToList();
        var m = good.Where(r => r.Type == "M").ToList();
        var s = good.Where(r => r.Type == "S").ToList();
        if (m.Count > 0 && s.Count > 0)
        {
            report.Warning("payment-terms-weekdays-ignored", key);
            s = [];
        }

        if (m.Any(r => r.Business) && !m.All(r => r.Business))
        {
            report.Warning("payment-terms-business-mixed", key);
        }

        // As FAT_FN_DATAVENC: MIN(valor) and MIN(diasuteis) of the D rows; 0 days when none.
        return (new PaymentTerms(
            d.Count == 0 ? 0 : d.Min(r => Int(r.Value)!.Value), d.Count > 0 && d.All(r => r.Business),
            [.. m.Select(r => Int(r.Value)!.Value).Distinct().Order()], m.Count > 0 && m.All(r => r.Business),
            [.. s.Select(r => (Weekday)(Int(r.Value)!.Value - 1)).Distinct().Order()], s.Count > 0 && s.All(r => r.Last)), invalid);
    }

    /// <summary>
    /// The Clients' own SUGVENCNAC / SUGVENCINTER (days after issue in the Functional Currency / another currency), by SISJURI Client
    /// code. A value that is not a number of days is left out (the firm's days apply) and named in <c>Invalid</c> for a Data Issue.
    /// </summary>
    private static async Task<Dictionary<string, (int? National, int? Foreign, string? Invalid)>> ClientDaysAsync(PreloadContext context, CancellationToken ct)
    {
        var result = new Dictionary<string, (int? National, int? Foreign, string? Invalid)>(StringComparer.Ordinal);
        if (!await ExistsAsync(context, "CAD_PREFEXCECAO", ct))
        {
            return result;
        }

        await foreach (var r in context.Source.QueryAsync("""
            SELECT p.nome, e.codigo1, e.valor FROM ssjr.cad_prefexcecao e JOIN ssjr.cad_preferencia p ON p.id_preferencia = e.id_preferencia
            WHERE p.nome IN ('SUGVENCNAC', 'SUGVENCINTER') AND e.codigo1 IS NOT NULL AND e.codigo2 IS NULL ORDER BY e.codigo1, p.nome
            """, ct))
        {
            var (raw, name, code) = (Text(r, "VALOR"), Text(r, "NOME"), LegacyCodes.Code(Text(r, "CODIGO1")));
            int? days = int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n <= PaymentTerms.MaxDays ? n : null;
            var current = result.GetValueOrDefault(code);
            var invalid = days is null ? string.Join(", ", new[] { current.Invalid, $"{name}:{raw}" }.Where(x => x is not null)) : current.Invalid;
            result[code] = name == "SUGVENCNAC" ? (current.National ?? days, current.Foreign, invalid) : (current.National, current.Foreign ?? days, invalid);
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
