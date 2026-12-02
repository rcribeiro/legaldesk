using System.Globalization;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// The cap Pre-load (docs/specs/billing-methods-m3.md §6, step 6b+c), after the SISJURI groups set each arrangement's caps:
/// <list type="bullet">
/// <item><b>Consumed.</b> What SISJURI had invoiced against each capped Caso's overall cap, as its <c>RCR.FN_RETORNAVALFATURADO</c> computes
/// it (OBJ:2812-3060): Σ over the Caso's <c>RCR.FATPASTA</c> rows of invoices with <c>CALCULARVLDISP = 'S'</c> of
/// <c>round(VALORH_FATURADO, 2) − round(DESCONTO2, 2)</c>, less the same over cancelled ones, in the cap currency at each invoice's own rate
/// (<c>SSJR.FAT_FN_INDICE_FATURA_CONV</c>, OBJ:2659: 1 in the same currency, else <c>SSJR.FAT_CAMBIOFATURA</c> direct or inverted). An
/// invoice with no rate of its own is left out with warning <c>cap-consumed-rate-missing</c> (SISJURI falls back to the day's rate,
/// <c>RCR.INDICE_CONV2</c>, which the copy may not hold). The arrangement's <see cref="BillingArrangement.CapLegacyConsumed"/> is the sum over
/// the Casos whose fees it bills (one cap for a group: warning <c>cap-shared-by-group</c> when two or more capped Casos share it, §7 question 7).</item>
/// <item><b>Carried balance.</b> SISJURI's per-invoice cap balance (<c>SSJR.FAT_SALDOBANCOHORAS_MOEDA</c>, ATU:9136-9249): Σ of
/// <c>SALDOFATPROXFAT − FATSALDOANT</c> over the Caso's <c>FATPASTA</c> rows with a balance, less cancelled invoices, less what multi-payer
/// invoices used (<c>SSJR.FAT_LIMITE_MULTIPAYER</c>, situation not N, valid), summed over Payors and offices (Divergence
/// <c>invoice-cap-balance-per-payor</c>). Brought as a Carry ledger row per Caso, legacy key <c>ssjr.fat_saldolimite:&lt;client&gt;/&lt;pasta&gt;</c>;
/// a re-run writes the difference as another Carry row (the ledger is append-only). A balance on a Caso with no per-invoice cap is not
/// brought (SISJURI ignores it once <c>VALORLIMITEFAT</c> is cleared, ATU:9158-9159): warning <c>invoice-cap-balance-orphaned</c>.</item>
/// </list>
/// Capped Casos are a few thousand at most: read in pages of 500, their invoice rows in one query per page, rates and multi-payer rows in
/// one more each; our side by legacy key and coverage, 500 at a time. Reports carry codes and legacy keys only (ADR-0025).
/// </summary>
internal sealed partial class BillingArrangementsPreload
{
    public const string CarrySource = "ssjr.fat_saldolimite";

    /// <summary>Capped Casos per page (500; a test lowers it).</summary>
    internal static int CappedCasosPerPage { get; set; } = 500;

    private async Task SisjuriCapsAsync(PreloadContext context, string s, CancellationToken ct)
    {
        if (!await CapTablesAsync(context, ct))
        {
            return; // LegalDesk 12 without SISJURI's invoices
        }

        var report = context.Report.For("billing-cap");
        report.RowForRow = false; // per arrangement, summed from invoices
        var codes = new LegacyCodes(context.Source);
        var page = new List<CappedCaso>(CappedCasosPerPage);
        var consumedBy = new Dictionary<Guid, decimal>();
        var casosBy = new Dictionary<Guid, int>();
        var balanceBy = new Dictionary<Guid, List<(string Key, decimal Amount, string Currency)>>();
        await foreach (var r in context.Source.QueryAsync("""
            SELECT p.cod_cliente, p.pasta, p.moedalimitehora, p.moeda, p.valorlimitehora, p.valorlimitefat
            FROM rcr.pasta p
            WHERE NVL(p.valorlimitehora, 0) > 0 OR NVL(p.valorlimitefat, 0) <> 0
               OR EXISTS (SELECT 1 FROM rcr.fatpasta b WHERE b.cliente = p.cod_cliente AND b.pasta = p.pasta AND (b.fatsaldoant > 0 OR b.saldofatproxfat > 0))
            ORDER BY p.cod_cliente, p.pasta
            """, ct))
        {
            report.CountRead();
            page.Add(CappedCaso.Read(r));
            if (page.Count >= CappedCasosPerPage)
            {
                await CapPageAsync(context, codes, report, page, consumedBy, casosBy, balanceBy, ct);
                page.Clear();
            }
        }

        await CapPageAsync(context, codes, report, page, consumedBy, casosBy, balanceBy, ct);
        if (context.DryRun)
        {
            return;
        }

        await WriteCapsAsync(report, consumedBy, casosBy, balanceBy, ct);
    }

    private static async Task<bool> CapTablesAsync(PreloadContext context, CancellationToken ct)
    {
        try
        {
            await foreach (var _ in context.Source.QueryAsync(
                "SELECT b.valorh_faturado, b.desconto2, b.saldofatproxfat, b.fatsaldoant, f.calcularvldisp, f.situacao FROM rcr.fatpasta b, rcr.fatura f WHERE 1 = 0", ct))
            {
            }

            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>One page of capped Casos: their consumption and balance from the invoices, then the arrangement that bills each one's fees.</summary>
    private async Task CapPageAsync(
        PreloadContext context, LegacyCodes codes, EntityReport report, List<CappedCaso> page, Dictionary<Guid, decimal> consumedBy, Dictionary<Guid, int> casosBy,
        Dictionary<Guid, List<(string Key, decimal Amount, string Currency)>> balanceBy, CancellationToken ct)
    {
        if (page.Count == 0)
        {
            return;
        }

        var pairs = string.Join(", ", page.Select(c => $"('{Esc(c.ClientText)}', '{Esc(c.PastaText)}')"));
        var byKey = page.ToDictionary(c => c.Key, StringComparer.Ordinal);

        // The Casos' invoice rows: consumption (CALCULARVLDISP = 'S') and balance (rows with one), each with its invoice and currency.
        var rows = new List<(string Caso, long Org, long Invoice, string Currency, string Situation, decimal Consumed, decimal Balance, bool Counts)>();
        await foreach (var r in context.Source.QueryAsync($"""
            SELECT b.cliente, b.pasta, {RatesPreload.Num("f.orgncodig", "orgncodig")}, {RatesPreload.Num("f.numero", "numero")}, f.moeda, f.situacao, f.calcularvldisp,
                   {RatesPreload.Num("ROUND(NVL(b.valorh_faturado, 0), 2) - ROUND(NVL(b.desconto2, 0), 2)", "consumido")},
                   {RatesPreload.Num("NVL(b.saldofatproxfat, 0) - NVL(b.fatsaldoant, 0)", "saldo")}
            FROM rcr.fatpasta b JOIN rcr.fatura f ON f.orgncodig = b.orgncodig AND f.numero = b.fatura
            WHERE (b.cliente, b.pasta) IN ({pairs})
            """, ct))
        {
            var key = CasoKey(Text(r, "CLIENTE")!, Text(r, "PASTA")!);
            rows.Add((key, (long)(RatesPreload.Decimal(r, "ORGNCODIG") ?? 0m), (long)(RatesPreload.Decimal(r, "NUMERO") ?? 0m), Text(r, "MOEDA")?.Trim() ?? "",
                Text(r, "SITUACAO")?.Trim() ?? "", RatesPreload.Decimal(r, "CONSUMIDO") ?? 0m, RatesPreload.Decimal(r, "SALDO") ?? 0m, Text(r, "CALCULARVLDISP") == "S"));
        }

        // Each invoice's own rate to the cap currency (SSJR.FAT_CAMBIOFATURA by RCR.TABCONV, direct, else inverted), when it differs.
        var rates = new Dictionary<(long Org, long Invoice, string From, string To), decimal>();
        var foreign = rows.Where(x => byKey[x.Caso].CapCurrency is { } cap && !string.Equals(x.Currency, cap, StringComparison.Ordinal)).Select(x => (x.Org, x.Invoice)).Distinct().ToList();
        foreach (var chunk in foreign.Chunk(500))
        {
            var invoices = string.Join(", ", chunk.Select(i => $"({i.Org}, {i.Invoice})"));
            await foreach (var r in context.Source.QueryAsync($"""
                SELECT {RatesPreload.Num("tv.orgncodig", "orgncodig")}, {RatesPreload.Num("tv.fatura", "fatura")}, tc.codigo, tc.codigo2, {RatesPreload.Num("tv.valor", "valor")}
                FROM ssjr.fat_cambiofatura tv JOIN rcr.tabconv tc ON tc.cod_conv = tv.cod_conv
                WHERE tc.tipo = 'D' AND (tv.orgncodig, tv.fatura) IN ({invoices})
                """, ct))
            {
                if (RatesPreload.Decimal(r, "VALOR") is { } v and not 0m)
                {
                    rates[((long)(RatesPreload.Decimal(r, "ORGNCODIG") ?? 0m), (long)(RatesPreload.Decimal(r, "FATURA") ?? 0m), Text(r, "CODIGO")!.Trim(), Text(r, "CODIGO2")!.Trim())] = v;
                }
            }
        }

        decimal? Rate(long org, long invoice, string from, string to) =>
            string.Equals(from, to, StringComparison.Ordinal) ? 1m
            : rates.TryGetValue((org, invoice, to, from), out var direct) ? direct // fat_fn_indice_fatura_conv(cap, invoice currency): Codigo = cap currency
            : rates.TryGetValue((org, invoice, from, to), out var inverse) ? 1m / inverse
            : null;

        // What multi-payer invoices used of each Caso's balance (SSJR.FAT_LIMITE_MULTIPAYER, situation not N, valid).
        var usedByMultipayer = new Dictionary<string, decimal>(StringComparer.Ordinal);
        if (await TableReadableAsync(context, "SELECT valor FROM ssjr.fat_limite_multipayer WHERE 1 = 0", ct))
        {
            await foreach (var r in context.Source.QueryAsync(
                $"SELECT a.cod_cliente, a.pasta, a.moeda, {RatesPreload.Num("SUM(a.valor)", "valor")} FROM ssjr.fat_limite_multipayer a WHERE a.situacao <> 'N' AND a.valida = 'S' AND (a.cod_cliente, a.pasta) IN ({pairs}) GROUP BY a.cod_cliente, a.pasta, a.moeda", ct))
            {
                var key = CasoKey(Text(r, "COD_CLIENTE")!, Text(r, "PASTA")!);
                usedByMultipayer[key] = usedByMultipayer.GetValueOrDefault(key) + (RatesPreload.Decimal(r, "VALOR") ?? 0m);
            }
        }

        var consumed = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var balance = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var x in rows)
        {
            var caso = byKey[x.Caso];
            var cap = caso.CapCurrency ?? caso.Currency ?? x.Currency;
            var cancelled = x.Situation == "C";
            if (Rate(x.Org, x.Invoice, x.Currency, cap) is not { } rate)
            {
                if ((x.Counts && x.Consumed != 0m) || x.Balance != 0m)
                {
                    report.Warning("cap-consumed-rate-missing", $"{x.Org}/{x.Invoice}");
                }

                continue;
            }

            if (x.Counts && !cancelled)
            {
                consumed[x.Caso] = consumed.GetValueOrDefault(x.Caso) + x.Consumed * rate;
            }

            if (x.Balance != 0m && !cancelled)
            {
                balance[x.Caso] = balance.GetValueOrDefault(x.Caso) + x.Balance * rate;
            }
        }

        // Our side: each Caso's Matter (LegalDesk 12 Casos by SISJURI code) and the arrangement billing its fees now.
        var casos = await codes.CasosAsync(page.Select(c => (c.ClientText, c.PastaText)), ct);
        var legacyIds = casos.Where(c => c.Value.Count == 1).ToDictionary(c => c.Key, c => c.Value[0], StringComparer.Ordinal);
        if (context.DryRun)
        {
            report.Totals["cappedCasos"] = report.Totals.GetValueOrDefault("cappedCasos") + page.Count(c => c.OverallCap || c.InvoiceCap);
            return;
        }

        var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, legacyIds.Values.Distinct(StringComparer.Ordinal).ToList(), ct);
        var ids = matterIds.Values.Distinct().ToList();
        var month = Months.Start(clock.Today);
        var feesOf = new Dictionary<Guid, Guid>();
        foreach (var chunk in ids.Chunk(500))
        {
            var list = chunk.ToList();
            foreach (var c in await db.Coverage.AsNoTracking().Where(c => list.Contains(c.MatterId) && c.ItemKind == ItemKind.Fees).ToListAsync(ct))
            {
                if (c.Covers(month) || !feesOf.ContainsKey(c.MatterId))
                {
                    feesOf[c.MatterId] = c.ArrangementId;
                }
            }
        }

        foreach (var caso in page)
        {
            if (!legacyIds.TryGetValue(caso.Key, out var legacy) || !matterIds.TryGetValue(legacy, out var matter) || !feesOf.TryGetValue(matter, out var arrangement))
            {
                report.Count("cappedCasosWithoutArrangement");
                continue;
            }

            if (caso.OverallCap)
            {
                consumedBy[arrangement] = consumedBy.GetValueOrDefault(arrangement) + Money.Round(consumed.GetValueOrDefault(caso.Key));
                casosBy[arrangement] = casosBy.GetValueOrDefault(arrangement) + 1;
            }

            var carried = Money.Round(balance.GetValueOrDefault(caso.Key) - usedByMultipayer.GetValueOrDefault(caso.Key));
            if (carried == 0m)
            {
                continue;
            }

            if (!caso.InvoiceCap)
            {
                report.Warning("invoice-cap-balance-orphaned", caso.Key);
                continue;
            }

            (balanceBy.TryGetValue(arrangement, out var l) ? l : balanceBy[arrangement] = []).Add((caso.Key, carried, caso.CapCurrency ?? caso.Currency ?? ""));
        }
    }

    /// <summary>The arrangements' SISJURI consumption, and each Caso's carried balance as a Carry row (a difference on a re-run).</summary>
    private async Task WriteCapsAsync(
        EntityReport report, Dictionary<Guid, decimal> consumedBy, Dictionary<Guid, int> casosBy, Dictionary<Guid, List<(string Key, decimal Amount, string Currency)>> balanceBy,
        CancellationToken ct)
    {
        var now = clock.Now;
        foreach (var chunk in consumedBy.Keys.Union(balanceBy.Keys).Chunk(500))
        {
            var ids = chunk.ToList();
            var arrangements = await db.Arrangements.Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
            // The Carry rows earlier runs brought, for these arrangements (a few per capped Caso).
            var existing = await db.CapLedger.AsNoTracking()
                .Where(e => ids.Contains(e.ArrangementId) && e.LegacySource == CarrySource)
                .Select(e => new { e.LegacyId, e.Amount }).ToListAsync(ct);
            var carriedSoFar = existing.GroupBy(e => e.LegacyId!.Split('#')[0], StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => (Sum: g.Sum(e => e.Amount), Rows: g.Count()), StringComparer.Ordinal);
            foreach (var id in ids)
            {
                if (!arrangements.TryGetValue(id, out var arrangement))
                {
                    continue;
                }

                if (consumedBy.TryGetValue(id, out var consumed) && arrangement.CapsFromPreload && arrangement.CapOverallAmount is not null)
                {
                    if (arrangement.SetCapLegacyConsumed(consumed))
                    {
                        report.CountUpdated();
                    }

                    if (casosBy.GetValueOrDefault(id) > 1)
                    {
                        report.Warning("cap-shared-by-group", arrangement.LegacyId ?? arrangement.Code);
                    }
                }

                foreach (var (key, amount, currency) in balanceBy.GetValueOrDefault(id) ?? [])
                {
                    if (arrangement.CapInvoiceAmount is null)
                    {
                        report.Warning("invoice-cap-balance-orphaned", key);
                        continue;
                    }

                    var (sum, count) = carriedSoFar.GetValueOrDefault(key);
                    if (amount == sum)
                    {
                        continue; // nothing changed since the last run
                    }

                    var entry = CapLedgerEntry.Create(id, null, CapLedgerKind.Carry, amount - sum, arrangement.CapCurrency ?? currency, Actor, now,
                        (CarrySource, count == 0 ? key : $"{key}#{count + 1}"));
                    db.CapLedger.Add(entry);
                    arrangement.Apply(entry);
                    report.CountCreated();
                }
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    private static async Task<bool> TableReadableAsync(PreloadContext context, string sql, CancellationToken ct)
    {
        try
        {
            await foreach (var _ in context.Source.QueryAsync(sql, ct))
            {
            }

            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>A Caso with an overall or per-invoice cap, or a balance, as <c>RCR.PASTA</c> has it.</summary>
    private sealed record CappedCaso(string ClientText, string PastaText, string? CapCurrency, string? Currency, bool OverallCap, bool InvoiceCap)
    {
        public string Key { get; } = CasoKey(ClientText, PastaText);

        public static CappedCaso Read(IReadOnlyDictionary<string, object?> r) => new(
            Text(r, "COD_CLIENTE")!, Text(r, "PASTA")!, Text(r, "MOEDALIMITEHORA")?.Trim().ToUpperInvariant(), Text(r, "MOEDA")?.Trim().ToUpperInvariant(),
            (RatesPreload.Decimal(r, "VALORLIMITEHORA") ?? 0m) > 0m, (RatesPreload.Decimal(r, "VALORLIMITEFAT") ?? 0m) != 0m);
    }
}
