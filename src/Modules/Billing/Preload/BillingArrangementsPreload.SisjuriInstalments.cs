using System.Globalization;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// SISJURI's Fixed-fee Instalments (<c>SSJR.FAT_CONDVENCIMENTOS</c>; docs/specs/prebill-emission.md §6.1.1), where SISJURI was the
/// back-office (<c>LD_BACKOFFICE</c> other than L), after the SISJURI groups gave every Matter its arrangements.
/// <list type="bullet">
/// <item>Each row (key <c>COD_CLIENTE</c>/<c>PASTA</c>/<c>SEQUENCIA</c>, legacy key <c>ssjr.fat_condvencimentos:&lt;client&gt;/&lt;pasta&gt;/&lt;seq&gt;</c>)
/// goes to its Caso's Matter, on the arrangement whose fees coverage holds that Matter in the month of <c>DATAINICIAL</c> (else of the
/// due date); outside every coverage row, the nearest one in time (<c>instalment-outside-coverage</c>). A Caso without exactly one
/// Matter, or a Matter with no fees coverage at all, is a Problem: the row stays in the Legacy Archive.</item>
/// <item><c>SITUACAO</c> N → pending (with a Draft Invoice still open in SISJURI: <c>instalment-on-open-legacy-draft</c>); F → billed,
/// its Payor invoices (<c>CONDVENCIMENTOS_FATURA</c>, valid ones) kept as invoice keys, none: <c>instalment-billed-without-invoice</c>;
/// W → written off (<c>WONCODIGO</c> kept); any other → billed with <c>instalment-situation-unknown</c>. Never billed twice.</item>
/// <item>Success-fee rows (<c>EXITO</c> S or 1) are not instalments: archived and counted for milestone 3.</item>
/// <item>Values and due dates as LegalDesk 12's instalments (<see cref="InstalmentValues"/>); numbers per arrangement, stable on a re-run;
/// new ones take the arrangement's next numbers in due-date order (the stream is sorted by due date); a pending one whose Caso moved
/// to another arrangement is re-homed there; a pending migrated one whose row is gone gets <c>instalment-removed-in-legacy</c>.</item>
/// </list>
/// One stream in pages of 500 rows; per page one query each for Casos, invoices, drafts and currencies (IN lists of ≤ 500), our
/// coverage, existing instalments and next numbers in a few queries, one save. Nothing kept across pages but the next number per
/// arrangement (≤ 50,000 entries). Reports carry codes and legacy keys only (ADR-0025).
/// </summary>
internal sealed partial class BillingArrangementsPreload
{
    public const string SisjuriInstalmentSource = "ssjr.fat_condvencimentos";

    /// <summary>Legacy rows per page (500; a test lowers it to cross pages).</summary>
    internal static int SisjuriInstalmentsPerPage { get; set; } = 500;

    /// <summary>The first licence's <c>LD_BACKOFFICE</c> (upper case), or null when it has none.</summary>
    internal static async Task<string?> BackOfficeValueAsync(PreloadContext context, string s, CancellationToken ct)
    {
        await foreach (var values in context.Source.QueryAsync(
            $"SELECT p.valor FROM {s}.sis_preferencia p WHERE p.nome = '{BackOfficePreference}' ORDER BY p.id_licenca", ct))
        {
            return (Text(values, "VALOR") ?? "").Trim().ToUpperInvariant();
        }

        return null;
    }

    private async Task SisjuriInstalmentsAsync(PreloadContext context, string s, CancellationToken ct)
    {
        var present = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var values in context.Source.QueryAsync("""
            SELECT owner, table_name FROM all_tables
            WHERE (owner = 'SSJR' AND table_name IN ('FAT_CONDVENCIMENTOS', 'CONDVENCIMENTOS_FATURA', 'CONDVENCIMENTOS_MINUTA')) OR (owner = 'RCR' AND table_name = 'FATURAMINUTA')
            """, ct))
        {
            present.Add($"{Text(values, "OWNER")}.{Text(values, "TABLE_NAME")}");
        }

        if (!present.Contains("SSJR.FAT_CONDVENCIMENTOS"))
        {
            return; // LegalDesk 12 without SISJURI
        }

        var report = context.Report.For("fixed-fee-instalment");
        if (await BackOfficeValueAsync(context, s, ct) == "L")
        {
            // LegalDesk 12's BackOffice billed: its own instalments migrate, SISJURI's are archived only (option 1B, 2026-12-01).
            await foreach (var values in context.Source.QueryAsync("SELECT COUNT(*) AS n FROM ssjr.fat_condvencimentos", ct))
            {
                report.Totals["sisjuriInstalmentsNotApplied"] = Convert.ToInt64(values["N"], CultureInfo.InvariantCulture);
            }

            return;
        }

        // Success-fee conditions (EXITO S or 1): not instalments; milestone 3 maps them from the Legacy Archive by the same key.
        await foreach (var values in context.Source.QueryAsync("SELECT COUNT(*) AS n FROM ssjr.fat_condvencimentos v WHERE NVL(TO_CHAR(v.exito), 'N') IN ('S', '1')", ct))
        {
            report.Totals["sisjuriSuccessFeeRows"] = Convert.ToInt64(values["N"], CultureInfo.InvariantCulture);
        }

        // How SISJURI sees each Caso for billing: its view RCR.VW_PASTAS_PREFAT_FAT (ATU:4156), which takes a contract child's fixed-fee
        // terms from its contract Caso (ATU:4215) and sets CONFERENCIA per branch; a copy without the view falls back to the Caso's own
        // columns (no CONFERENCIA: the Caso's column means something else).
        var view = false;
        await foreach (var _ in context.Source.QueryAsync("SELECT view_name FROM all_views WHERE owner = 'RCR' AND view_name = 'VW_PASTAS_PREFAT_FAT'", ct))
        {
            view = true;
        }

        HashSet<string> pastaColumns = view ? [] : await SisjuriColumnsAsync(context, "RCR", "PASTA", ct);
        var run = new SisjuriRun(present, view ? [.. ViewColumns] : CasoColumns.Where(pastaColumns.Contains).ToList(), view);
        report.Totals["sisjuriCasoTermsFrom:" + (view ? "VW_PASTAS_PREFAT_FAT" : "PASTA")] = 1;
        if (!context.DryRun)
        {
            run.AnyMigrated = await db.Instalments.AnyAsync(i => i.LegacySource == SisjuriInstalmentSource, ct);
        }

        var page = new List<SisjuriInstalment>(SisjuriInstalmentsPerPage);
        await foreach (var values in context.Source.QueryAsync("""
            SELECT v.cod_cliente, v.pasta, v.sequencia, v.valorbase, v.valoratualizado, TO_CHAR(v.datavencimento, 'YYYY-MM-DD') AS vencimento,
                   TO_CHAR(v.datainicial, 'YYYY-MM-DD') AS ref_inicial, TO_CHAR(v.datafinal, 'YYYY-MM-DD') AS ref_final, v.descricao, v.situacao, v.aprovado,
                   v.instrucoes_revisor, v.fatura, v.orgncodig, v.woncodigo
            FROM ssjr.fat_condvencimentos v
            WHERE NVL(TO_CHAR(v.exito), 'N') NOT IN ('S', '1')
            ORDER BY NVL(v.datavencimento, NVL(v.datafinal, v.datainicial)), v.cod_cliente, v.pasta, v.sequencia
            """, ct))
        {
            report.CountRead();
            page.Add(SisjuriInstalment.Read(values));
            if (page.Count >= SisjuriInstalmentsPerPage)
            {
                await SisjuriPageAsync(context, s, report, run, page, ct);
                page.Clear();
            }
        }

        await SisjuriPageAsync(context, s, report, run, page, ct);
        if (!context.DryRun && run.AnyMigrated)
        {
            await SisjuriRemovedAsync(context, report, ct);
        }

        context.Progress($"fixed-fee-instalment (SISJURI): {report.Read} read");
    }

    /// <summary>What one run carries across pages: the tables present, and the next number per arrangement touched.</summary>
    private static readonly string[] CasoColumns = ["MOEDACOND", "TPCOBFIXO", "ENC_HONOR", "PASCSITUACAOCADASTRO"];

    private static readonly string[] ViewColumns = ["MOEDACOND", "TPCOBFIXO", "ENC_HONOR", "PASCSITUACAOCADASTRO", "CONFERENCIA", "AGRUPADESP", "AGRUPATAB"];

    /// <summary>The columns and the values with which SISJURI offers a pending instalment for billing (OBJ:457-462).</summary>
    private static readonly (string Column, string[] Offered)[] OfferedWhen =
    [
        ("TPCOBFIXO", ["S"]), ("ENC_HONOR", ["N"]), ("PASCSITUACAOCADASTRO", ["D"]), ("CONFERENCIA", ["N", "A"]), ("AGRUPADESP", ["N"]), ("AGRUPATAB", ["N"]),
    ];

    private sealed class SisjuriRun(HashSet<string> present, List<string> casoColumns, bool view)
    {
        public HashSet<string> Present { get; } = present;
        public List<string> CasoColumns { get; } = casoColumns;

        /// <summary>Whether the Caso's terms come from SISJURI's billing view rather than RCR.PASTA.</summary>
        public bool View { get; } = view;
        public bool AnyMigrated { get; set; }
        public Dictionary<Guid, int> NextNumber { get; } = [];
    }

    private static async Task<HashSet<string>> SisjuriColumnsAsync(PreloadContext context, string owner, string table, CancellationToken ct)
    {
        var columns = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var values in context.Source.QueryAsync($"SELECT column_name FROM all_tab_columns WHERE owner = '{owner}' AND table_name = '{table}'", ct))
        {
            columns.Add(Text(values, "COLUMN_NAME")!);
        }

        return columns;
    }

    /// <summary>One page of legacy rows: their Matters, arrangements, links and existing instalments; the changes in one save.</summary>
    private async Task SisjuriPageAsync(PreloadContext context, string s, EntityReport report, SisjuriRun run, List<SisjuriInstalment> page, CancellationToken ct)
    {
        if (page.Count == 0)
        {
            return;
        }

        var triples = string.Join(", ", page.Select(r => $"('{Esc(r.ClientText)}', '{Esc(r.PastaText)}', '{Esc(r.SequenceText)}')"));

        // The LegalDesk 12 Matter of each Caso, by (client, code) as the SISJURI sync filed it; a code twice is ambiguous.
        var clients = page.Select(r => r.ClientText).Distinct(StringComparer.Ordinal).ToList();
        var pastas = page.Select(r => Code(r.PastaText)).Distinct(StringComparer.Ordinal).ToList();
        var casos = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        await foreach (var values in context.Source.QueryAsync(
            $"SELECT c.id_caso, c.cod_cliente, c.codigo FROM {s}.cad_caso c WHERE c.cod_cliente IN ({InList(clients)}) AND NVL(LTRIM(c.codigo, '0'), '0') IN ({InList(pastas)})", ct))
        {
            var key = CasoKey(Text(values, "COD_CLIENTE")!, Text(values, "CODIGO")!);
            (casos.TryGetValue(key, out var list) ? list : casos[key] = []).Add(Text(values, "ID_CASO")!);
        }

        // Payor invoices of the billed rows, and open Draft Invoices of the pending ones.
        var invoices = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (run.Present.Contains("SSJR.CONDVENCIMENTOS_FATURA"))
        {
            await foreach (var values in context.Source.QueryAsync($"""
                SELECT f.cod_cliente, f.pasta, f.sequencia, f.orgncodig, f.fatura FROM ssjr.condvencimentos_fatura f
                WHERE NVL(f.valida, 'S') = 'S' AND f.fatura IS NOT NULL AND (f.cod_cliente, f.pasta, f.sequencia) IN ({triples})
                ORDER BY f.cod_cliente, f.pasta, f.sequencia, f.orgncodig, f.fatura
                """, ct))
            {
                var key = InstalmentKey(Text(values, "COD_CLIENTE")!, Text(values, "PASTA")!, Text(values, "SEQUENCIA")!);
                (invoices.TryGetValue(key, out var list) ? list : invoices[key] = []).Add($"{Text(values, "ORGNCODIG")}/{Text(values, "FATURA")}");
            }
        }

        var drafts = new Dictionary<string, string>(StringComparer.Ordinal);
        if (run.Present.Contains("SSJR.CONDVENCIMENTOS_MINUTA") && run.Present.Contains("RCR.FATURAMINUTA"))
        {
            // As SISJURI decides a draft is still open (OBJ:470-486, the NOT EXISTS of RCR.VW_FILA_IMPRESSAO_FAT_FIXO): a valid link
            // (x.valida = 'S', minuta and orgncodig set) to a Draft Invoice in A or P, x.conferencia = z.conferencia and z.conferencia = 'N'.
            await foreach (var values in context.Source.QueryAsync($"""
                SELECT x.cod_cliente, x.pasta, x.sequencia, x.orgncodig, x.minuta FROM ssjr.condvencimentos_minuta x
                JOIN rcr.faturaminuta z ON z.numero = x.minuta AND z.orgncodig = x.orgncodig
                WHERE x.valida = 'S' AND x.conferencia = z.conferencia AND z.conferencia = 'N' AND z.situacao IN ('A', 'P')
                  AND (x.cod_cliente, x.pasta, x.sequencia) IN ({triples})
                """, ct))
            {
                drafts.TryAdd(InstalmentKey(Text(values, "COD_CLIENTE")!, Text(values, "PASTA")!, Text(values, "SEQUENCIA")!), $"{Text(values, "ORGNCODIG")}/{Text(values, "MINUTA")}");
            }
        }

        var currencies = new Dictionary<string, string>(StringComparer.Ordinal);
        var notOffered = new Dictionary<string, string>(StringComparer.Ordinal); // Caso key → the flags that keep SISJURI from offering it
        if (run.CasoColumns.Count > 0)
        {
            // Every row SISJURI has for the Caso (the view has one per branch it falls in): it offers the instalment when any row passes
            // every check, and bills it in that row's MOEDACOND. None passing: the flags of the row closest to passing.
            var byCaso = new Dictionary<string, List<(List<string> Flags, string? Currency)>>(StringComparer.Ordinal);
            var pairs = string.Join(", ", page.Select(r => (r.ClientText, r.PastaText)).Distinct().Select(p => $"('{Esc(p.ClientText)}', '{Esc(p.PastaText)}')"));
            var from = run.View ? "rcr.vw_pastas_prefat_fat" : "rcr.pasta";
            await foreach (var values in context.Source.QueryAsync(
                $"SELECT p.cod_cliente, p.pasta, {string.Join(", ", run.CasoColumns.Select(c => "p." + c.ToLowerInvariant()))} FROM {from} p WHERE (p.cod_cliente, p.pasta) IN ({pairs})", ct))
            {
                var flags = OfferedWhen.Where(o => run.CasoColumns.Contains(o.Column))
                    .Select(o => (o.Column, Value: Text(values, o.Column)?.Trim() ?? ""))
                    .Where(o => !OfferedWhen.First(w => w.Column == o.Column).Offered.Contains(o.Value))
                    .Select(o => $"{o.Column}={o.Value}").ToList();
                var key = CasoKey(Text(values, "COD_CLIENTE")!, Text(values, "PASTA")!);
                (byCaso.TryGetValue(key, out var list) ? list : byCaso[key] = []).Add((flags, run.CasoColumns.Contains("MOEDACOND") ? Text(values, "MOEDACOND")?.Trim() : null));
            }

            foreach (var (key, viewRows) in byCaso)
            {
                var best = viewRows.OrderBy(r => r.Flags.Count).First();
                if (best.Currency is { Length: > 0 } currency)
                {
                    currencies[key] = currency;
                }

                if (best.Flags.Count > 0)
                {
                    notOffered[key] = string.Join("; ", best.Flags);
                }
            }

            foreach (var caso in page.Select(r => r.CasoKey).Distinct(StringComparer.Ordinal).Where(k => run.View && !byCaso.ContainsKey(k)))
            {
                notOffered[caso] = "VW_PASTAS_PREFAT_FAT="; // SISJURI's billing view has no row for the Caso (e.g. no rate table): never offered
            }
        }

        // Rows whose Caso has no single Matter stay in the archive (a Problem: their pending fees would never be billed).
        var rows = new List<(SisjuriInstalment Row, string Matter)>();
        foreach (var row in page)
        {
            if (!casos.TryGetValue(row.CasoKey, out var ids) || ids.Count != 1)
            {
                report.Problem(ids is null ? "instalment-without-matter" : "instalment-matter-ambiguous", row.Key);
                continue;
            }

            rows.Add((row, ids[0]));
        }

        if (context.DryRun)
        {
            foreach (var (row, _) in rows)
            {
                var (status, found) = row.Interpret(invoices.GetValueOrDefault(row.Key), drafts.GetValueOrDefault(row.Key));
                if (status is null)
                {
                    report.Problem("instalment-without-due-date", row.Key);
                    continue;
                }

                foreach (var (code, _) in found)
                {
                    report.Issue(code, row.Key);
                }

                report.CountCreated();
            }

            return;
        }

        // Our side: Matters, their fees coverage, the arrangements' currencies, existing instalments and next numbers.
        var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, rows.Select(r => r.Matter).Distinct(StringComparer.Ordinal).ToList(), ct);
        var matterList = matterIds.Values.Distinct().ToList();
        var coverage = (await db.Coverage.AsNoTracking().Where(c => matterList.Contains(c.MatterId) && c.ItemKind == ItemKind.Fees)
            .Select(c => new { c.MatterId, c.ArrangementId, c.FromMonth, c.ToMonth }).ToListAsync(ct))
            .ToLookup(c => c.MatterId, c => (c.ArrangementId, c.FromMonth, c.ToMonth));
        var arrangementIds = coverage.SelectMany(g => g.Select(c => c.ArrangementId)).Distinct().ToList();
        var currencyOf = await db.Arrangements.AsNoTracking().Where(a => arrangementIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Currency, ct);
        var unknown = arrangementIds.Where(a => !run.NextNumber.ContainsKey(a)).ToList();
        if (unknown.Count > 0)
        {
            var max = await db.Instalments.AsNoTracking().Where(i => unknown.Contains(i.ArrangementId))
                .GroupBy(i => i.ArrangementId).Select(g => new { g.Key, Max = g.Max(i => i.Number) }).ToDictionaryAsync(g => g.Key, g => g.Max, ct);
            foreach (var id in unknown)
            {
                run.NextNumber[id] = max.GetValueOrDefault(id) + 1;
            }
        }

        var existing = new Dictionary<string, FixedFeeInstalment>(StringComparer.Ordinal);
        if (run.AnyMigrated)
        {
            var keys = rows.Select(r => r.Row.Key).ToList();
            foreach (var i in await db.Instalments.Where(i => i.LegacySource == SisjuriInstalmentSource && keys.Contains(i.LegacyId!)).ToListAsync(ct))
            {
                existing[i.LegacyId!] = i;
            }
        }

        var issues = new List<DataIssueInput>();
        var records = new List<Guid>();
        var now = clock.Now;
        foreach (var (row, legacyMatter) in rows)
        {
            if (!matterIds.TryGetValue(legacyMatter, out var matterId))
            {
                report.Problem("instalment-without-matter", row.Key); // Legal's step reported the Matter
                continue;
            }

            var (state, found) = row.Interpret(invoices.GetValueOrDefault(row.Key), drafts.GetValueOrDefault(row.Key));
            if (state is not { } status)
            {
                report.Problem("instalment-without-due-date", row.Key);
                continue;
            }

            // The arrangement billing the Matter's fees in the reference month; outside every row, the nearest one in time.
            var month = Months.Start(row.From ?? row.Due!.Value);
            var held = coverage[matterId].ToList();
            if (held.Count == 0)
            {
                report.Problem("instalment-without-arrangement", row.Key);
                continue;
            }

            var arrangementId = held.Where(c => c.FromMonth <= month && (c.ToMonth is null || c.ToMonth >= month)).Select(c => (Guid?)c.ArrangementId).FirstOrDefault()
                ?? held.OrderBy(c => c.FromMonth > month ? c.FromMonth.DayNumber - month.DayNumber : month.DayNumber - (c.ToMonth ?? month).DayNumber).ThenBy(c => c.FromMonth).First().ArrangementId;
            if (held.All(c => c.FromMonth > month || (c.ToMonth is not null && c.ToMonth < month)))
            {
                found.Add((BillingDataIssues.InstalmentOutsideCoverage, month.ToString("yyyy-MM", CultureInfo.InvariantCulture)));
            }

            if (status == InstalmentStatus.Pending && notOffered.TryGetValue(row.CasoKey, out var flagsText))
            {
                found.Add((BillingDataIssues.InstalmentNotOfferedInLegacy, flagsText)); // pending all the same: the firm decides
            }

            var currency = currencyOf[arrangementId];
            if (currencies.TryGetValue(row.CasoKey, out var casoCurrency) && !string.Equals(casoCurrency, currency, StringComparison.OrdinalIgnoreCase))
            {
                found.Add((BillingDataIssues.InstalmentCurrencyDiffers, $"MOEDACOND={casoCurrency}"));
            }

            foreach (var (code, _) in found)
            {
                report.Issue(code, row.Key);
            }

            var data = new InstalmentData(matterId, row.From ?? row.Due!.Value, row.To ?? row.Due!.Value, row.Due!.Value, Money.Round(row.Base),
                Clip(row.Description, FixedFeeTerms.DescriptionMaxLength), Clip(row.Note, FixedFeeInstalment.TextMaxLength));
            var corrected = row.Corrected is { } c ? Money.Round(c) : (decimal?)null;
            if (existing.TryGetValue(row.Key, out var instalment))
            {
                // Until one of our Pre-bills takes it, SISJURI decides its status on every run (ADR-0017): an invoice canceled sets it back to
                // N with no invoice (OBJ:777-782), a write-off undone too (ATU:7158-7160). One on our Pre-bill is ours.
                if (instalment.Status != InstalmentStatus.OnPrebill)
                {
                    if (instalment.ArrangementId != arrangementId)
                    {
                        instalment.MoveTo(arrangementId, run.NextNumber[arrangementId]++, currency, Actor, now);
                    }

                    instalment.Set(data, Actor, now);
                    instalment.ApplyLegacy(SisjuriInstalmentSource, row.Key, status, row.Approved, corrected, row.InvoiceKey);
                }

                report.CountUpdated();
            }
            else
            {
                instalment = FixedFeeInstalment.Create(arrangementId, run.NextNumber[arrangementId]++, data, currency, Actor, now);
                instalment.ApplyLegacy(SisjuriInstalmentSource, row.Key, status, row.Approved, corrected, row.InvoiceKey);
                db.Instalments.Add(instalment);
                report.CountCreated();
            }

            records.Add(instalment.Id);
            issues.AddRange(found.Select(f => new DataIssueInput(BillingDataIssues.Instalment, instalment.Id, f.Code, row.Key, f.Value)));
        }

        await db.SaveChangesAsync(ct);
        await dataIssues.SyncMigrationIssuesAsync(BillingDataIssues.Instalment, records, issues, ct, BillingDataIssues.InstalmentCodes.Contains);
        db.ChangeTracker.Clear();
    }

    /// <summary>
    /// Pending migrated SISJURI instalments whose legacy row is gone (or became a success fee): kept, with
    /// <c>instalment-removed-in-legacy</c>, for the firm to decide. Read by id in pages of 500, each checked in one legacy query.
    /// </summary>
    private async Task SisjuriRemovedAsync(PreloadContext context, EntityReport report, CancellationToken ct)
    {
        Guid? after = null;
        while (true)
        {
            var batch = await db.Instalments.AsNoTracking()
                .Where(i => i.LegacySource == SisjuriInstalmentSource && i.Status == InstalmentStatus.Pending && (after == null || i.Id.CompareTo(after.Value) > 0))
                .OrderBy(i => i.Id).Take(500).Select(i => new { i.Id, i.LegacyId }).ToListAsync(ct);
            if (batch.Count == 0)
            {
                return;
            }

            after = batch[^1].Id;
            var parts = batch.Select(b => b.LegacyId!.Split('/')).Where(p => p.Length == 3).ToList();
            var alive = new HashSet<string>(StringComparer.Ordinal);
            if (parts.Count > 0)
            {
                await foreach (var values in context.Source.QueryAsync($"""
                    SELECT v.cod_cliente, v.pasta, v.sequencia FROM ssjr.fat_condvencimentos v
                    WHERE NVL(TO_CHAR(v.exito), 'N') NOT IN ('S', '1') AND (v.cod_cliente, v.pasta, v.sequencia) IN ({string.Join(", ", parts.Select(p => $"('{Esc(p[0])}', '{Esc(p[1])}', '{Esc(p[2])}')"))})
                    """, ct))
                {
                    alive.Add(InstalmentKey(Text(values, "COD_CLIENTE")!, Text(values, "PASTA")!, Text(values, "SEQUENCIA")!));
                }
            }

            var gone = batch.Where(b => !alive.Contains(b.LegacyId!)).ToList();
            foreach (var g in gone)
            {
                report.Issue(BillingDataIssues.InstalmentRemovedInLegacy, g.LegacyId!);
            }

            if (gone.Count > 0)
            {
                await dataIssues.SyncMigrationIssuesAsync(BillingDataIssues.Instalment, gone.Select(g => g.Id).ToList(),
                    gone.Select(g => new DataIssueInput(BillingDataIssues.Instalment, g.Id, BillingDataIssues.InstalmentRemovedInLegacy, g.LegacyId, null)).ToList(),
                    ct, BillingDataIssues.InstalmentCodes.Contains);
            }
        }
    }

    private static string Esc(string text) => text.Replace("'", "''", StringComparison.Ordinal);

    private static string InstalmentKey(string client, string pasta, string sequence) => $"{Code(client)}/{Code(pasta)}/{Code(sequence)}";

    /// <summary>One <c>SSJR.FAT_CONDVENCIMENTOS</c> row as read; <see cref="Interpret"/> turns it into a status and its Data Issues.</summary>
    private sealed record SisjuriInstalment(
        string ClientText, string PastaText, string SequenceText, DateOnly? Due, DateOnly? From, DateOnly? To, decimal Base, decimal? Corrected,
        string? Description, string? Note, string? Situation, bool Approved, string? Invoice, string? Office, string? WriteOff)
    {
        public string Key { get; } = InstalmentKey(ClientText, PastaText, SequenceText);
        public string CasoKey { get; } = BillingArrangementsPreload.CasoKey(ClientText, PastaText);

        /// <summary>The invoice keys of a billed one (office/number, several Payors joined), or the write-off of a written-off one.</summary>
        public string? InvoiceKey { get; private set; }

        public static SisjuriInstalment Read(IReadOnlyDictionary<string, object?> values)
        {
            static DateOnly? Day(string? text) => text is null ? null : DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            decimal? Number(string column) => values.GetValueOrDefault(column) is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;
            return new(Text(values, "COD_CLIENTE")!, Text(values, "PASTA")!, Text(values, "SEQUENCIA")!, Day(Text(values, "VENCIMENTO")), Day(Text(values, "REF_INICIAL")),
                Day(Text(values, "REF_FINAL")), Number("VALORBASE") ?? 0m, Number("VALORATUALIZADO"), Text(values, "DESCRICAO"), Text(values, "INSTRUCOES_REVISOR"),
                Text(values, "SITUACAO")?.Trim().ToUpperInvariant(), Text(values, "APROVADO") == "S", Text(values, "FATURA"), Text(values, "ORGNCODIG"), Text(values, "WONCODIGO"));
        }

        /// <summary>A repaired due date (null status when it can't be), the status as SISJURI writes it, and the Data Issues.</summary>
        public (InstalmentStatus? Status, List<(string Code, string? Value)> Issues) Interpret(List<string>? invoices, string? draft)
        {
            var found = new List<(string Code, string? Value)>();
            if (Due is null)
            {
                if ((To ?? From) is not { } repaired)
                {
                    return (null, found);
                }

                Due = repaired;
                found.Add((BillingDataIssues.InstalmentDueDateRepaired, null));
            }

            Corrected = InstalmentValues(Base, Corrected, found, zeroIsNotCorrected: false);
            InstalmentStatus status;
            switch (Situation)
            {
                case "N":
                    status = InstalmentStatus.Pending;
                    if (draft is not null)
                    {
                        found.Add((BillingDataIssues.InstalmentOnOpenLegacyDraft, draft));
                    }

                    break;
                case "F":
                    status = InstalmentStatus.Billed;
                    var keys = invoices is { Count: > 0 } ? invoices : Invoice is not null ? [$"{Office}/{Invoice}"] : [];
                    if (keys.Count == 0)
                    {
                        found.Add((BillingDataIssues.InstalmentBilledWithoutInvoice, null));
                    }
                    else
                    {
                        InvoiceKey = Fit(keys);
                    }

                    break;
                case "W":
                    status = InstalmentStatus.WrittenOff;
                    InvoiceKey = WriteOff is null ? null : $"won:{WriteOff}";
                    break;
                default:
                    status = InstalmentStatus.Billed;
                    found.Add((BillingDataIssues.InstalmentSituationUnknown, Situation ?? "?"));
                    break;
            }

            return (status, found);
        }

        /// <summary>Whole invoice keys joined by "; " within the column's 100 characters.</summary>
        private static string Fit(List<string> keys)
        {
            var text = keys[0];
            foreach (var key in keys.Skip(1))
            {
                if (text.Length + 2 + key.Length > 100)
                {
                    break;
                }

                text += "; " + key;
            }

            return text.Length > 100 ? text[..100] : text;
        }

        public DateOnly? Due { get; private set; } = Due;

        public decimal? Corrected { get; private set; } = Corrected;
    }
}
