using System.Globalization;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Indicators.Application;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Indicators.Domain;
using LegalDesk.Platform.Indicators.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Indicators.Preload;

/// <summary>
/// Pre-load of the Indicators (docs/specs/billing-methods-m3b.md §6.1, step 3 of §8): the firm's currencies, Exchange Rate history
/// and Correction Indexes with their monthly values, matched by legacy key (rates and values by their natural key) so it runs again.
/// <list type="bullet">
/// <item><b>Where from.</b> Currencies and rates come from SISJURI (<c>RCR.MOEDA</c>, <c>RCR.TABCONV</c> daily tables and
/// <c>RCR.TABVAL_D</c>) unless LegalDesk 12 was the back-office (<c>LD_BACKOFFICE = L</c>): then from its own <c>CAD_MOEDA</c>,
/// <c>CAD_TABELACONVERSAO</c> and <c>CAD_VALORCOTACAO</c>, and SISJURI's are archived only. Indexes come from SISJURI's
/// <c>RCR.TABIND</c> / <c>RCR.TABIND_M</c> whenever they exist (LegalDesk 12's <c>CAD_INDICE</c> serves the legal side, archived).</item>
/// <item><b>Currencies: the ISO code wins</b> (owner, 2026-12-02). A legacy currency whose ISO code is known becomes the Tenant's
/// currency of that code (SISJURI's <c>R</c> is the seeded BRL), with the legacy code as its legacy key, so a re-run finds it and
/// every rate of the legacy code lands on the ISO one. Without an ISO code it is created with its legacy code, with Data Issue
/// <c>currency-iso-unknown</c>. A row of type <c>I</c> is an index, never a currency (<c>currency-is-index</c> when no index has its code).</item>
/// <item><b>Rates</b> are streamed ordered by the Tenant's pair and day, in batches of at most 1,000 rows of one pair, each matched,
/// saved and its Data Issues synchronised before the next, so memory stays one batch. A rate of zero or below is not stored
/// (Data Issue on the pair's currency); two tables of one pair on a day keep the first table's (lowest <c>COD_CONV</c>).</item>
/// </list>
/// Every write bumps the Indicators stamp once at the end, so caches built on rates and indices see the new history at once. Reports
/// carry codes and legacy keys only (ADR-0025).
/// </summary>
internal sealed class IndicatorsPreload(IndicatorsDbContext db, TimeProvider clock, IDataIssues dataIssues) : IPreloadStep
{
    /// <summary>Rows per batch of rates: at most 1,000, as Oracle's IN lists allow (a test lowers it to cross batches).</summary>
    internal static int BatchSize { get; set; } = 1000;

    public const string SisjuriCurrencySource = CurrencyLegacySources.Sisjuri;
    public const string Ld12CurrencySource = CurrencyLegacySources.LegalDesk12;
    public const string SisjuriRateSource = "rcr.tabval_d";
    public const string Ld12RateSource = "ldesk.cad_valorcotacao";
    public const string IndexLegacySource = CorrectionIndexLegacy.Sisjuri;

    private const string Actor = "migration";

    public string Name => "indicators.legacy";

    /// <summary>After the Calendar (95) and before every Billing step (215 on), which convert and correct with what this step brings.</summary>
    public int Order => 96;

    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        "RCR.MOEDA.CODIGO", "RCR.MOEDA.SIGLA", "RCR.MOEDA.TIPO", "RCR.MOEDA.DATA_FIM", "RCR.MOEDA.MOEDAINTEGRACAO",
        "RCR.TABCONV.COD_CONV", "RCR.TABCONV.CODIGO", "RCR.TABCONV.CODIGO2", "RCR.TABCONV.TIPO",
        "RCR.TABVAL_D.COD_CONV", "RCR.TABVAL_D.DATA", "RCR.TABVAL_D.VALOR", "RCR.TABVAL_D.FONTE", "RCR.TABVAL_D.OBS",
        "RCR.TABIND.CODIGO", "RCR.TABIND_M.MESANO", "RCR.TABIND_M.CODIGO", "RCR.TABIND_M.VALOR", "RCR.TABIND_M.FONTE", "RCR.TABIND_M.OBS",
        "CAD_MOEDA.ID_MOEDA", "CAD_MOEDA.SIGLA", "CAD_MOEDA.DESCRICAO", "CAD_MOEDA.TIPO", "CAD_MOEDA.ATIVO", "CAD_MOEDA.CODIGO", "CAD_MOEDA.ISO",
        "CAD_TABELACONVERSAO.ID_TABELACONVERSAO", "CAD_TABELACONVERSAO.ID_MOEDA1", "CAD_TABELACONVERSAO.ID_MOEDA2", "CAD_TABELACONVERSAO.TIPO",
        "CAD_VALORCOTACAO.ID_VALORCOTACAO", "CAD_VALORCOTACAO.ID_TABELACONVERSAO", "CAD_VALORCOTACAO.DATA", "CAD_VALORCOTACAO.VALOR",
    ];

    /// <summary>The legacy currencies, conversion tables and indices, and LegalDesk 12's legal-side indices (archived until the Claims Spec).</summary>
    public IReadOnlyCollection<string> ArchivedTables { get; } =
    [
        "RCR.MOEDA", "RCR.TABCONV", "RCR.TABVAL_D", "RCR.TABIND", "RCR.TABIND_M",
        "CAD_MOEDA", "CAD_TABELACONVERSAO", "CAD_VALORCOTACAO", "CAD_INDICE", "CAD_INDICE_VALOR",
    ];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("currency-is-index", "spec:billing-methods-m3b"), // a "currency" of type I: an index, not migrated as a currency
        new("currency-iso-shared", "spec:billing-methods-m3b"), // a second legacy currency of an ISO code another one already took
        new("exchange-rate-duplicate", "spec:billing-methods-m3b"), // the same rate for a pair and day in a second table: kept once
        new("exchange-rate-unit-not-currency", "spec:billing-methods-m3b"), // rates of a unit that is no currency (an index), kept by its code
        new("exchange-rate-lookback", "spec:billing-methods-m3b"), // behaviour: a day without a rate looks back over Business Days (§3.4)
        new("index-value-same-month", "spec:billing-methods-m3b"), // two equal legacy values of one index in one month: kept once
        new("correction-index-conflict", "spec:billing-methods-m3b"), // two rows of a monthly % in one month: compounded, as SISJURI (§7 question 14)
        new("correction-index-kept-first", "spec:billing-methods-m3b"), // two different levels of an accumulated or factor index in a month: the first
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var s = context.Source.Schema.ToUpperInvariant();
        var present = await PresentTablesAsync(context, s, ct);
        var ld12 = present.Contains($"{s}.SIS_PREFERENCIA") && await BackOfficeAsync(context, s, ct) == "L";
        var now = clock.GetUtcNow();
        var wrote = false;

        var indexCodes = new HashSet<string>(StringComparer.Ordinal);
        if (present.Contains("RCR.TABIND") || present.Contains("RCR.TABIND_M"))
        {
            wrote |= await IndexesAsync(context, present, indexCodes, now, ct);
        }

        foreach (var index in await db.CorrectionIndexes.AsNoTracking().Select(i => i.Code).ToListAsync(ct))
        {
            indexCodes.Add(IndicatorsMapping.NormaliseCode(index));
        }

        Dictionary<string, string>? currencies = null;
        if (ld12 && present.Contains($"{s}.CAD_MOEDA"))
        {
            currencies = await CurrenciesAsync(context, Ld12CurrencySource, LegacyCurrencyMatching.Ld12Sql(s), indexCodes, now, ct);
        }
        else if (!ld12 && present.Contains("RCR.MOEDA"))
        {
            currencies = await CurrenciesAsync(context, SisjuriCurrencySource, LegacyCurrencyMatching.SisjuriSql, indexCodes, now, ct);
        }

        currencies ??= [];
        wrote |= currencies.Count > 0;
        // The Tenant's currencies, with those this run created (in a Readiness Scan they aren't saved), so the scan matches the Pre-load.
        var known = (await db.Currencies.AsNoTracking().Select(c => c.Code).ToListAsync(ct)).Concat(currencies.Values).ToHashSet(StringComparer.Ordinal);
        if (ld12 && present.Contains($"{s}.CAD_TABELACONVERSAO") && present.Contains($"{s}.CAD_VALORCOTACAO"))
        {
            wrote |= await RatesAsync(context, Ld12RateSource, currencies, known, m => $"""
                SELECT v.id_valorcotacao AS chave, t.id_tabelaconversao AS tabela, t.id_moeda2 AS de, t.id_moeda1 AS para, TO_CHAR(v.data, 'YYYY-MM-DD') AS dia,
                       {Num("v.valor", "valor")}, NULL AS fonte, NULL AS obs
                FROM {s}.cad_valorcotacao v JOIN {s}.cad_tabelaconversao t ON t.id_tabelaconversao = v.id_tabelaconversao
                WHERE t.tipo = 'D'
                ORDER BY {m("t.id_moeda2")}, {m("t.id_moeda1")}, v.data, t.id_tabelaconversao, v.id_valorcotacao
                """, $"SELECT COUNT(*) AS n FROM {s}.cad_valorcotacao v JOIN {s}.cad_tabelaconversao t ON t.id_tabelaconversao = v.id_tabelaconversao WHERE t.tipo <> 'D'",
                now, ct);
        }
        else if (!ld12 && present.Contains("RCR.TABCONV") && present.Contains("RCR.TABVAL_D"))
        {
            wrote |= await RatesAsync(context, SisjuriRateSource, currencies, known, m => $"""
                SELECT TO_CHAR(tv.cod_conv) || '/' || TO_CHAR(tv.data, 'YYYY-MM-DD') AS chave, TO_CHAR(tv.cod_conv) AS tabela, tc.codigo2 AS de, tc.codigo AS para,
                       TO_CHAR(tv.data, 'YYYY-MM-DD') AS dia, {Num("tv.valor", "valor")}, tv.fonte, tv.obs
                FROM rcr.tabval_d tv JOIN rcr.tabconv tc ON tc.cod_conv = tv.cod_conv
                WHERE tc.tipo = 'D'
                ORDER BY {m("tc.codigo2")}, {m("tc.codigo")}, tv.data, tv.cod_conv
                """, "SELECT COUNT(*) AS n FROM rcr.tabval_d tv JOIN rcr.tabconv tc ON tc.cod_conv = tv.cod_conv WHERE tc.tipo <> 'D'", now, ct);
        }

        if (ld12 && present.Contains("RCR.TABVAL_D"))
        {
            // LegalDesk 12 was the back-office: SISJURI's rates are its synced copy, archived only (spec §6.1).
            context.Report.For("exchange-rate").Totals["sisjuriRatesNotApplied"] = await CountAsync(context, "SELECT COUNT(*) AS n FROM rcr.tabval_d", ct);
        }

        await SyncCurrencyIssuesAsync(context, currencies, ct);
        if (!context.DryRun && wrote)
        {
            // One bump for the whole run: every cache keyed by the Indicators stamp reloads (CLAUDE.md "every cache is bounded").
            await db.Stamps.Where(x => x.Id == IndicatorStamp.SingleId).ExecuteUpdateAsync(x => x.SetProperty(v => v.Value, v => v.Value + 1), ct);
        }
    }

    // ---------------------------------------------------------------- Correction Indexes

    /// <summary>
    /// <c>RCR.TABIND</c> as Correction Indexes, matched to the seeded ones by normalised code (<c>IGP-M</c> = <c>IGPM</c>), then
    /// <c>RCR.TABIND_M</c> as their monthly values (≤ 15,000 rows, one query, spec §4). Returns whether anything was read.
    /// </summary>
    private async Task<bool> IndexesAsync(PreloadContext context, HashSet<string> present, HashSet<string> codes, DateTimeOffset now, CancellationToken ct)
    {
        var report = context.Report.For("correction-index");
        var all = await db.CorrectionIndexes.ToListAsync(ct);
        var byLegacy = all.Where(i => i.LegacySource == IndexLegacySource).ToDictionary(i => i.LegacyId!, StringComparer.Ordinal);
        var result = new Dictionary<string, CorrectionIndex>(StringComparer.Ordinal); // legacy code → index

        CorrectionIndex? Resolve(string legacyCode, bool fromTabind)
        {
            if (fromTabind)
            {
                report.CountRead();
            }

            if (byLegacy.TryGetValue(legacyCode, out var index))
            {
                if (fromTabind)
                {
                    report.CountUpdated();
                }

                return index;
            }

            var normalised = IndicatorsMapping.NormaliseCode(legacyCode);
            index = all.FirstOrDefault(i => i.LegacySource is null && IndicatorsMapping.NormaliseCode(i.Code) == normalised);
            if (index is not null)
            {
                report.Count("matched:" + index.Code);
                if (fromTabind)
                {
                    report.CountUpdated();
                }
            }
            else
            {
                var code = legacyCode.Length > CorrectionIndex.CodeMaxLength ? legacyCode[..CorrectionIndex.CodeMaxLength] : legacyCode;
                if (all.Any(i => string.Equals(i.Code, code, StringComparison.Ordinal)))
                {
                    report.Problem("index-code-taken", legacyCode); // another legacy index already has this code: rename one in the source
                    return null;
                }

                index = CorrectionIndex.Create(code, code, IndicatorsMapping.KindFor(legacyCode), IndexSource.Tenant, null, Actor, now);
                db.CorrectionIndexes.Add(index);
                all.Add(index);
                if (fromTabind)
                {
                    report.CountCreated();
                }
                else
                {
                    report.Count("createdFromValues"); // TABIND_M values of a code TABIND doesn't list: the index is created anyway
                }
            }

            index.ApplyLegacy(IndexLegacySource, legacyCode);
            byLegacy[legacyCode] = index;
            return index;
        }

        if (present.Contains("RCR.TABIND"))
        {
            await foreach (var r in context.Source.QueryAsync("SELECT codigo FROM rcr.tabind ORDER BY codigo", ct))
            {
                if (Text(r, "CODIGO") is { } code && Resolve(code, true) is { } index)
                {
                    result[code] = index;
                }
            }
        }

        foreach (var code in result.Keys)
        {
            codes.Add(IndicatorsMapping.NormaliseCode(code));
        }

        if (!present.Contains("RCR.TABIND_M"))
        {
            await SaveAsync(context, ct);
            return result.Count > 0;
        }

        var values = context.Report.For("correction-index-value");
        var ids = all.Select(i => i.Id).ToList();
        var existing = (await db.CorrectionIndexValues.Where(v => ids.Contains(v.IndexId)).ToListAsync(ct)).ToDictionary(v => (v.IndexId, v.Month));
        var issues = new Dictionary<(Guid Index, string Code), List<string>>();
        void Issue(CorrectionIndex index, string code, string item) =>
            (issues.TryGetValue((index.Id, code), out var list) ? list : issues[(index.Id, code)] = []).Add(item);

        // ≤ 15,000 rows (spec §4): read at once, then one month of one index at a time (SISJURI's key is the day, so a month can have two).
        var rows = new List<(string Code, DateOnly Day, string Key, string? Raw, string? Source, string? Note)>();
        await foreach (var r in context.Source.QueryAsync(
            $"SELECT TO_CHAR(m.mesano, 'YYYY-MM-DD') AS mes, m.codigo, {Num("m.valor", "valor")}, m.fonte, m.obs FROM rcr.tabind_m m ORDER BY m.codigo, m.mesano", ct))
        {
            values.CountRead();
            var code = Text(r, "CODIGO") ?? "";
            var day = DateOnly.ParseExact(Text(r, "MES")!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            rows.Add((code, day, $"{code}/{day:yyyy-MM-dd}", Text(r, "VALOR"), Text(r, "FONTE"), Text(r, "OBS")));
        }

        foreach (var group in rows.GroupBy(r => (r.Code, Month: IndexSeries.Month(r.Day))))
        {
            var (code, month) = group.Key;
            var monthRows = group.ToList();
            var head = monthRows[0];
            var index = result.TryGetValue(code, out var known) ? known : Resolve(code, false);
            if (index is null)
            {
                foreach (var row in monthRows)
                {
                    values.Problem("index-code-taken", row.Key);
                }

                continue;
            }

            result[code] = index;
            var monthText = month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var parsed = monthRows.Select(row => (Row: row, Number: IndicatorsMapping.Number(row.Raw))).ToList();
            for (var k = 1; k < monthRows.Count; k++)
            {
                values.CountMerged(); // one value per month here; every legacy row stays in the Legacy Archive
            }

            decimal? value;
            var outcome = parsed[0].Number.Outcome;
            if (monthRows.Count > 1 && index.Kind == CorrectionIndexKind.MonthlyPercent)
            {
                // SISJURI applies every row of a month (RCR.FN_IGPM multiplies (1 + valor/100) over all of them, spec §7 question 14): the
                // month keeps the compounded equivalent, with an informational Data Issue listing the rows.
                // The rows at full precision (never pre-rounded), rounded once in CompoundRounded.
                var exact = monthRows.Select(row => IndicatorsMapping.Exact(row.Raw)).ToList();
                var rates = exact.Where(x => x.Value is not null).Select(x => x.Value!.Value).ToList();
                var tooLarge = exact.Any(x => x.OutOfRange || (x.Value is { } e && Math.Abs(e) > IndicatorsMapping.MaxValue));
                var compounded = tooLarge || rates.Count == 0 ? null : IndicatorsMapping.CompoundRounded(rates);
                tooLarge |= rates.Count > 0 && compounded is null; // the product overflows decimal: out of range, the rows stay archived
                value = compounded?.Value;
                outcome = tooLarge ? NumberOutcome.OutOfRange : compounded is null ? NumberOutcome.Missing
                    : compounded.Value.Rounded ? NumberOutcome.Rounded : NumberOutcome.Exact;
                if (value is { } v && Math.Abs(v) > IndicatorsMapping.MaxValue)
                {
                    (value, outcome) = (null, NumberOutcome.OutOfRange);
                }

                Issue(index, IndicatorsDataIssues.ValueConflict, $"{monthText}: " + string.Join(" × ", monthRows.Select(row => $"{row.Raw ?? "null"} [{row.Key}]"))
                    + (value is { } c ? $" = {IndicatorsMapping.Plain(c)}" : ""));
            }
            else
            {
                value = parsed[0].Number.Value;
                if (monthRows.Count > 1)
                {
                    // Accumulated and factor kinds hold a level, not a rate: the first day's is kept (spec §6.1).
                    if (parsed.Skip(1).All(x => x.Number.Value == value))
                    {
                        values.Warning("index-value-same-month", monthRows[1].Key);
                    }
                    else
                    {
                        Issue(index, IndicatorsDataIssues.ValueKeptFirst, $"{monthText}: " + string.Join(" / ", monthRows.Select(row => $"{row.Raw ?? "null"} [{row.Key}]")));
                    }
                }
            }

            switch (outcome)
            {
                case NumberOutcome.OutOfRange:
                    // Beyond numeric(28,10): not stored (the row stays in the Legacy Archive), with its raw value.
                    Issue(index, IndicatorsDataIssues.ValueOutOfRange, $"{monthText}: {string.Join(" × ", monthRows.Select(row => row.Raw))} [{head.Key}]");
                    values.CountMerged();
                    continue;
                case NumberOutcome.Missing:
                    // SISJURI read a blank month as 0 % (NVL(valor, 0)); here it is missing, so emission says so (missing-correction-index).
                    Issue(index, IndicatorsDataIssues.ValueMissing, monthText);
                    values.CountMerged();
                    continue;
                case NumberOutcome.Rounded:
                    Issue(index, IndicatorsDataIssues.ValueRounded, monthRows.Count == 1 || index.Kind != CorrectionIndexKind.MonthlyPercent
                        ? $"{monthText}: {head.Raw}"
                        : $"{monthText}: {string.Join(" × ", monthRows.Select(row => row.Raw ?? "null"))} = {IndicatorsMapping.Plain(value!.Value)}");
                    break;
            }

            var note = IndicatorsMapping.Note(CorrectionIndexValue.NoteMaxLength, head.Source, head.Note);
            if (existing.TryGetValue((index.Id, month), out var current))
            {
                if (current.Origin == "tenant")
                {
                    values.Count("kept:changed-by-tenant"); // typed by the firm after an earlier run: theirs stays
                }
                else
                {
                    if (current.Origin == "sgs" && current.Value != value)
                    {
                        // The legacy value is kept, so amounts billed with it stay explainable (spec §6.1).
                        Issue(index, IndicatorsDataIssues.ValueDiffers, string.Create(CultureInfo.InvariantCulture, $"{monthText}: {IndicatorsMapping.Plain(value!.Value)} (SGS {IndicatorsMapping.Plain(current.Value)})"));
                    }

                    if (current.Value != value || current.Origin != "legacy" || current.Note != note)
                    {
                        current.Change(value!.Value, "legacy", note, Actor, now);
                    }
                }

                values.CountUpdated();
            }
            else
            {
                db.CorrectionIndexValues.Add(CorrectionIndexValue.Create(index.Id, month, value!.Value, "legacy", note, Actor, now));
                values.CountCreated();
            }
        }

        await SaveAsync(context, ct);
        if (!context.DryRun)
        {
            var migrated = await db.CorrectionIndexes.AsNoTracking().Where(i => i.LegacySource == IndexLegacySource).Select(i => i.Id).ToListAsync(ct);
            await dataIssues.SyncMigrationIssuesAsync(IndicatorsDataIssues.Index, migrated,
                issues.Select(i => new DataIssueInput(IndicatorsDataIssues.Index, i.Key.Index, i.Key.Code, null, IndicatorsMapping.List(i.Value))).ToList(), ct,
                IndicatorsDataIssues.IndexCodes.Contains);
        }

        return true;
    }

    // ---------------------------------------------------------------- Currencies

    /// <summary>Currencies to raise or settle at the end: code → issues (its rates of zero or below are found later).</summary>
    private readonly Dictionary<string, Dictionary<string, List<string>>> _currencyIssues = new(StringComparer.Ordinal);

    private void CurrencyIssue(string currency, string code, string item)
    {
        var byCode = _currencyIssues.TryGetValue(currency, out var c) ? c : _currencyIssues[currency] = new(StringComparer.Ordinal);
        (byCode.TryGetValue(code, out var list) ? list : byCode[code] = []).Add(item);
    }

    /// <summary>The legacy currencies (type M) as the Tenant's, the ISO code winning. Returns legacy key → the Tenant's code.</summary>
    private async Task<Dictionary<string, string>> CurrenciesAsync(
        PreloadContext context, string source, string sql, HashSet<string> indexCodes, DateTimeOffset now, CancellationToken ct)
    {
        var report = context.Report.For("currency");
        // Matching runs on candidates (LegacyCurrencyMatching, shared with other modules' Readiness Scans); each stands for an entity.
        var entities = new Dictionary<LegacyCurrencyMatching.Candidate, Currency>();
        var all = new List<LegacyCurrencyMatching.Candidate>();
        foreach (var c in await db.Currencies.ToListAsync(ct))
        {
            var candidate = new LegacyCurrencyMatching.Candidate
            {
                Code = c.Code,
                IsoCode = c.IsoCode,
                LegacySource = c.LegacySource,
                LegacyId = c.LegacyId,
                ChangedByTenant = c.UpdatedBy is not ("system" or Actor),
            };
            all.Add(candidate);
            entities[candidate] = c;
        }

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        await foreach (var r in context.Source.QueryAsync(sql, ct))
        {
            var key = Text(r, "CHAVE")!;
            var legacyCode = Text(r, "CODIGO") ?? key;
            var symbol = Text(r, "SIGLA");
            if (string.Equals(Text(r, "TIPO"), "I", StringComparison.OrdinalIgnoreCase))
            {
                // An index kept as a "currency" (TIPO = 'I'): never a currency. Matched to the Correction Index of its code when there is one.
                report.Count("indexRows");
                if (!indexCodes.Contains(IndicatorsMapping.NormaliseCode(legacyCode)) && (symbol is null || !indexCodes.Contains(IndicatorsMapping.NormaliseCode(symbol))))
                {
                    report.Warning("currency-is-index", key);
                }

                continue;
            }

            report.CountRead();
            var iso = IndicatorsMapping.IsoFor(Text(r, "INTEGRACAO"), symbol);
            var ended = Text(r, "FIM") is { } end && DateOnly.ParseExact(end, "yyyy-MM-dd", CultureInfo.InvariantCulture) < today;
            var active = !ended && !string.Equals(Text(r, "ATIVO"), "N", StringComparison.OrdinalIgnoreCase);

            var decision = LegacyCurrencyMatching.Decide(source, key, legacyCode, iso, all);
            Currency currency;
            LegacyCurrencyMatching.Candidate candidateOf;
            if (decision.Outcome == LegacyCurrencyMatching.Outcome.Matched)
            {
                candidateOf = decision.Match!;
                currency = entities[candidateOf];
                if (currency.UpdatedBy is "system" or Actor)
                {
                    if (currency.Active != active || (currency.IsoCode is null && iso is not null) || currency.UpdatedBy != Actor)
                    {
                        currency.Change(currency.IsoCode ?? iso, currency.Name, currency.Symbol, currency.Decimals, active, Actor, now);
                    }
                }
                else
                {
                    report.Count("kept:changed-by-tenant"); // a User changed it since: its ISO code and state stay theirs
                }

                report.CountUpdated();
            }
            else if (decision.Outcome == LegacyCurrencyMatching.Outcome.CodeTaken)
            {
                report.Problem("currency-code-taken", key); // two legacy currencies end on one code: change one in the source
                continue;
            }
            else
            {
                // ISO known: the ISO code (unless another legacy currency took it); else the legacy code (spec §6.1; owner, 2026-12-02).
                var code = decision.NewCode!;
                if (decision.IsoShared)
                {
                    report.Warning("currency-iso-shared", key);
                }

                var name = Text(r, "DESCRICAO") ?? symbol ?? code;
                currency = Currency.Create(code, iso, name.Length > Currency.NameMaxLength ? name[..Currency.NameMaxLength] : name,
                    symbol is { Length: <= Currency.SymbolMaxLength } ? symbol : null, 2, active, Actor, now);
                db.Currencies.Add(currency);
                candidateOf = new LegacyCurrencyMatching.Candidate { Code = code };
                all.Add(candidateOf);
                entities[candidateOf] = currency;
                report.CountCreated();
            }

            currency.ApplyLegacy(source, key);
            (candidateOf.IsoCode, candidateOf.LegacySource, candidateOf.LegacyId) = (currency.IsoCode, source, key);
            map[key] = currency.Code;
            report.Count(currency.IsoCode is null ? "iso:unknown" : "iso:" + currency.IsoCode);
            if (currency.IsoCode is null)
            {
                CurrencyIssue(currency.Code, IndicatorsDataIssues.IsoUnknown, symbol ?? legacyCode);
            }
        }

        await SaveAsync(context, ct);
        return map;
    }

    private async Task SyncCurrencyIssuesAsync(PreloadContext context, Dictionary<string, string> currencies, CancellationToken ct)
    {
        if (context.DryRun)
        {
            return;
        }

        // Every currency the legacy brought, and those its rates' issues name: the issues of the others are settled.
        var records = currencies.Values.Concat(_currencyIssues.Keys).Distinct(StringComparer.Ordinal).Select(IndicatorsDataIssues.CurrencyRecordId).ToList();
        var issues = _currencyIssues.SelectMany(c => c.Value.Select(i => new DataIssueInput(
            IndicatorsDataIssues.Currency, IndicatorsDataIssues.CurrencyRecordId(c.Key), i.Key, null, IndicatorsMapping.List(i.Value)))).ToList();
        await dataIssues.SyncMigrationIssuesAsync(IndicatorsDataIssues.Currency, records, issues, ct, IndicatorsDataIssues.CurrencyCodes.Contains);
    }

    // ---------------------------------------------------------------- Exchange Rates

    /// <summary>
    /// The daily rates of the legacy conversion tables (from = the table's second currency, to = its first: "1 B = v A", research §b),
    /// streamed ordered by the Tenant's pair and day, so the same pair and day of two tables are adjacent. Monthly tables are archived only.
    /// </summary>
    private async Task<bool> RatesAsync(
        PreloadContext context, string source, Dictionary<string, string> currencies, HashSet<string> known, Func<Func<string, string>, string> sql,
        string monthlySql, DateTimeOffset now, CancellationToken ct)
    {
        var report = context.Report.For("exchange-rate");
        report.Totals["monthlyTableRows"] = await CountAsync(context, monthlySql, ct); // no converter reads monthly tables (STR:467-802)

        // The Tenant's code of a legacy one, in SQL, so the stream is ordered by the pair rates are stored under.
        string Mapped(string column) => currencies.Count == 0 ? column
            : $"CASE {column} {string.Concat(currencies.Select(c => $"WHEN '{c.Key.Replace("'", "''", StringComparison.Ordinal)}' THEN '{c.Value.Replace("'", "''", StringComparison.Ordinal)}' "))}ELSE {column} END";
        string Code(string legacy) => currencies.TryGetValue(legacy, out var code) ? code : legacy;

        var batch = new List<RateRow>(BatchSize);
        RateRow? last = null;
        var warnedUnits = new HashSet<string>(StringComparer.Ordinal);
        var any = false;
        await foreach (var r in context.Source.QueryAsync(sql(Mapped), ct))
        {
            report.CountRead();
            var key = Text(r, "CHAVE")!;
            var from = Code(Text(r, "DE")!);
            var to = Code(Text(r, "PARA")!);
            var day = DateOnly.ParseExact(Text(r, "DIA")!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var raw = Text(r, "VALOR");
            if (from == to)
            {
                report.Problem("exchange-rate-same-currency", key); // two legacy codes of one currency in one table: fix the table in the source
                continue;
            }

            foreach (var unit in new[] { from, to })
            {
                if (!known.Contains(unit) && warnedUnits.Add(unit))
                {
                    report.Warning("exchange-rate-unit-not-currency", unit); // e.g. an index kept as a "currency": its rates keep its code
                }
            }

            var (value, outcome) = IndicatorsMapping.Number(r.GetValueOrDefault("VALOR"));
            if (outcome == NumberOutcome.OutOfRange)
            {
                // Beyond numeric(28,10): not stored (the row stays in the Legacy Archive), a Data Issue on the pair's currency with the raw value.
                CurrencyIssue(known.Contains(from) ? from : to, IndicatorsDataIssues.RateOutOfRange, $"{from}→{to} {day:yyyy-MM-dd}: {raw} [{key}]");
                report.CountMerged();
                continue;
            }

            if (value is not > 0m)
            {
                // Not stored (a rate is positive; SISJURI fails on it, -20007): emission on that day looks back or says it is missing.
                CurrencyIssue(known.Contains(from) ? from : to, IndicatorsDataIssues.RateNotPositive, $"{from}→{to} {day:yyyy-MM-dd}: {raw ?? "null"} [{key}]");
                report.CountMerged();
                continue;
            }

            if (last is not null && last.From == from && last.To == to && last.Day == day)
            {
                // Two tables (or LegalDesk 12 rows) of one pair on one day: the first is stored (spec §6.1; SISJURI's FAT_FN_TABCONV fails there).
                report.CountMerged();
                if (last.Value == value)
                {
                    report.Warning("exchange-rate-duplicate", key);
                }
                else
                {
                    last.Issues.Add((IndicatorsDataIssues.RateConflict, $"{raw} [{key}]"));
                }

                continue;
            }

            if (batch.Count > 0 && (batch[0].From != from || batch[0].To != to || batch.Count >= BatchSize))
            {
                await SaveRatesAsync(context, report, source, batch, now, ct);
                batch.Clear();
            }

            last = new RateRow(from, to, day, value.Value, IndicatorsMapping.Note(ExchangeRate.NoteMaxLength, Text(r, "FONTE"), Text(r, "OBS")), key, []);
            if (outcome == NumberOutcome.Rounded)
            {
                last.Issues.Add((IndicatorsDataIssues.RateRounded, raw!));
            }

            batch.Add(last);
            any = true;
        }

        if (batch.Count > 0)
        {
            await SaveRatesAsync(context, report, source, batch, now, ct);
        }

        if (any)
        {
            report.Warning("exchange-rate-lookback", source == SisjuriRateSource ? "RCR.TABVAL_D" : "CAD_VALORCOTACAO");
        }

        return any;
    }

    /// <summary>One pair's rows: matched to the stored Legacy rates of that pair and days (one query), saved, Data Issues synchronised.</summary>
    private async Task SaveRatesAsync(PreloadContext context, EntityReport report, string source, List<RateRow> batch, DateTimeOffset now, CancellationToken ct)
    {
        var (from, to) = (batch[0].From, batch[0].To);
        var (first, lastDay) = (batch.Min(b => b.Day), batch.Max(b => b.Day));
        var existing = await db.ExchangeRates
            .Where(r => r.Source == ExchangeRateSource.Legacy && r.FromCurrency == from && r.ToCurrency == to && r.RateDate >= first && r.RateDate <= lastDay)
            .ToDictionaryAsync(r => r.RateDate, ct);
        var ids = new List<Guid>(batch.Count);
        var issues = new List<DataIssueInput>();
        foreach (var row in batch)
        {
            if (existing.TryGetValue(row.Day, out var rate))
            {
                if (rate.Rate != row.Value || rate.Note != row.Note)
                {
                    rate.Change(row.Value, row.Note, Actor, now);
                }

                report.CountUpdated();
            }
            else
            {
                rate = ExchangeRate.Create(from, to, row.Day, row.Value, ExchangeRateSource.Legacy, null, row.Note, Actor, now);
                db.ExchangeRates.Add(rate);
                report.CountCreated();
            }

            if (rate.LegacySource != source || rate.LegacyId != row.Key)
            {
                rate.ApplyLegacy(source, row.Key);
            }

            ids.Add(rate.Id);
            issues.AddRange(row.Issues.Select(i => new DataIssueInput(IndicatorsDataIssues.ExchangeRate, rate.Id, i.Code, row.Key, i.Value)));
        }

        if (!context.DryRun)
        {
            await db.SaveChangesAsync(ct);
            await dataIssues.SyncMigrationIssuesAsync(IndicatorsDataIssues.ExchangeRate, ids, issues, ct, IndicatorsDataIssues.RateCodes.Contains);
        }

        db.ChangeTracker.Clear(); // memory stays one batch
    }

    private sealed record RateRow(string From, string To, DateOnly Day, decimal Value, string? Note, string Key, List<(string Code, string Value)> Issues);

    // ---------------------------------------------------------------- helpers

    private async Task SaveAsync(PreloadContext context, CancellationToken ct)
    {
        if (!context.DryRun)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    private static async Task<HashSet<string>> PresentTablesAsync(PreloadContext context, string schema, CancellationToken ct)
    {
        var present = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var r in context.Source.QueryAsync($"""
            SELECT owner, table_name FROM all_tables
            WHERE (owner = 'RCR' AND table_name IN ('MOEDA', 'TABCONV', 'TABVAL_D', 'TABIND', 'TABIND_M'))
               OR (owner = '{schema.Replace("'", "''", StringComparison.Ordinal)}' AND table_name IN ('SIS_PREFERENCIA', 'CAD_MOEDA', 'CAD_TABELACONVERSAO', 'CAD_VALORCOTACAO'))
            """, ct))
        {
            present.Add($"{Text(r, "OWNER")}.{Text(r, "TABLE_NAME")}");
        }

        return present;
    }

    /// <summary>The first licence's <c>LD_BACKOFFICE</c> (upper case), or null.</summary>
    private static async Task<string?> BackOfficeAsync(PreloadContext context, string schema, CancellationToken ct)
    {
        await foreach (var r in context.Source.QueryAsync($"SELECT p.valor FROM {schema}.sis_preferencia p WHERE p.nome = 'LD_BACKOFFICE' ORDER BY p.id_licenca", ct))
        {
            return LegacyCurrencyMatching.BackOffice(Text(r, "VALOR"));
        }

        return null;
    }

    private static async Task<long> CountAsync(PreloadContext context, string sql, CancellationToken ct)
    {
        await foreach (var r in context.Source.QueryAsync(sql, ct))
        {
            return Convert.ToInt64(r["N"], CultureInfo.InvariantCulture);
        }

        return 0;
    }

    private static string? Text(IReadOnlyDictionary<string, object?> row, string column) => row.GetValueOrDefault(column) switch
    {
        null or DBNull => null,
        string text => string.IsNullOrWhiteSpace(text) ? null : text.Trim(),
        var other => Convert.ToString(other, CultureInfo.InvariantCulture),
    };

    /// <summary>An Oracle NUMBER as exact text (any precision), so a value beyond .NET's range doesn't break the read.</summary>
    private static string Num(string column, string alias) => $"TO_CHAR({column}, 'TM9', 'NLS_NUMERIC_CHARACTERS=''.,''') AS {alias}";
}
