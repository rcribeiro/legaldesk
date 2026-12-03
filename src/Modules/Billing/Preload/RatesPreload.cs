using System.Globalization;
using System.Text.Json;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// Pre-load of SISJURI v11's rate tables, Professionals' personal rates, Matter tariffs and hourly-rate exceptions
/// (docs/specs/rates-and-valuation.md, "Pre-load"). SISJURI values time, and its monthly snapshots are what it valued each month
/// with, so they are read month by month and merged into versions, terms and rules. Re-runnable: tables are matched by legacy
/// key; the versions of migrated tables, the migrated terms and the migrated rules are rebuilt from the legacy rows each run.
/// Reports carry codes and legacy keys only (ADR-0025).
/// </summary>
internal sealed class RatesPreload(
    BillingDbContext db, BillingClock clock, IDataIssues dataIssues, IMatterDirectory matters, IProfessionalDirectory professionals,
    ICategoryDirectory categories, IProfessionalPeriods periods, ITenantSettings settings, ICurrencies tenantCurrencies) : IPreloadStep
{
    internal const string TableSource = "rcr.tabhonor";
    internal const string TermsSource = "rcr.pasta_anomes";
    internal const string PersonalRateSource = "rcr.dethonor_anomes";
    internal const string CategoryRuleSource = "ssjr.cad_exchoncateg_hist";
    internal const string ProfessionalRuleSource = "ssjr.cad_exchonprof_hist";
    private const string Actor = "migration";

    /// <summary>Data Issue entities this step raises on (described by <see cref="BillingDataIssueRecords"/>).</summary>
    public const string TableEntity = "rate-table";
    public const string RuleEntity = "rate-rule";
    public const string TermsEntity = "matter-rate-terms";

    public string Name => "billing.rates";

    /// <summary>After Time &amp; Expense (Categories, Professionals and their Periods, Time Entries).</summary>
    public int Order => 400;

    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        "RCR.TABHONOR.TABELA", "RCR.TABHONOR.MOEDA", "RCR.TABHONOR.OBSERVACAO", "RCR.TABHONOR.STATUS",
        "RCR.HONORARIO_ANOMES.ANO_MES", "RCR.HONORARIO_ANOMES.TABELA", "RCR.HONORARIO_ANOMES.CATEG_ADVG", "RCR.HONORARIO_ANOMES.VALOR_HORA",
        "RCR.DETHONOR_ANOMES.ANO_MES", "RCR.DETHONOR_ANOMES.DTHCTABELA", "RCR.DETHONOR_ANOMES.DTHCCODADVG", "RCR.DETHONOR_ANOMES.DTHCCATEGORIA",
        "RCR.DETHONOR_ANOMES.DTHNVALOR",
        "RCR.PASTA_ANOMES.ANO_MES", "RCR.PASTA_ANOMES.COD_CLIENTE", "RCR.PASTA_ANOMES.PASTA", "RCR.PASTA_ANOMES.TABELA",
        "RCR.PASTA_ANOMES.TPVALORHORA", "RCR.PASTA_ANOMES.VALOR_HORA",
        "SSJR.CAD_EXCHONCATEG_HIST.COD_CLIENTE", "SSJR.CAD_EXCHONCATEG_HIST.PASTA", "SSJR.CAD_EXCHONCATEG_HIST.CATEGORIA", "SSJR.CAD_EXCHONCATEG_HIST.REGRA",
        "SSJR.CAD_EXCHONCATEG_HIST.VALOR", "SSJR.CAD_EXCHONCATEG_HIST.ANO_MES", "SSJR.CAD_EXCHONCATEG_HIST.ANOMES_FIM",
        "SSJR.CAD_EXCHONPROF_HIST.COD_CLIENTE", "SSJR.CAD_EXCHONPROF_HIST.PASTA", "SSJR.CAD_EXCHONPROF_HIST.COD_ADVG", "SSJR.CAD_EXCHONPROF_HIST.CATEGORIA",
        "SSJR.CAD_EXCHONPROF_HIST.CUMULATIVO", "SSJR.CAD_EXCHONPROF_HIST.REGRA", "SSJR.CAD_EXCHONPROF_HIST.VALOR", "SSJR.CAD_EXCHONPROF_HIST.ANO_MES",
        "SSJR.CAD_EXCHONPROF_HIST.ANOMES_FIM",
    ];

    /// <summary>Every rate table of both legacy systems, and the exceptions' current grids (archived only: billing reads the history ones).</summary>
    public IReadOnlyCollection<string> ArchivedTables { get; } =
    [
        "RCR.TABHONOR", "RCR.HONORARIO", "RCR.HONORARIO_ANOMES", "RCR.DETALHETABHONOR", "RCR.DETHONOR_ANOMES", "RCR.PASTA_ANOMES",
        "SSJR.FAT_EXCHONCATEG", "SSJR.FAT_EXCHONPROF", "SSJR.CAD_EXCHONCATEG_HIST", "SSJR.CAD_EXCHONPROF_HIST",
        "CAD_TABHONOR", "CAD_TABHONOR_HIST", "CAD_TABHONOR_CAT_HIST", "CAD_CASO_HIST",
    ];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("rates-source-missing", "spec:rates-and-valuation"),
        new("rate-row-unknown-reference", "spec:rates-and-valuation"),
        new("rate-row-ambiguous-matter", "spec:rates-and-valuation"),
        new("valuation-rounding-raw", "spec:rates-and-valuation"),
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("rate-table");
        db.SuppressOutbox = true; // the Parity Run values every migrated entry right after this step
        if (!await SisjuriReadableAsync(context, ct))
        {
            // A LegalDesk 12 Tenant without SISJURI: its synced copies (CAD_TABHONOR*) carry no exceptions; mapping them is a later step.
            report.Warning("rates-source-missing", "RCR.TABHONOR");
            return;
        }

        var s = context.Source.Schema;
        var codes = await LegacyCodesAsync(context, s, ct);

        // 1. Tables.
        var tables = await LoadTablesAsync(context, report, ct);

        // 2. Versions from the monthly snapshots; the Category rates are kept for the personal rates' comparison.
        var categoryRates = await LoadVersionsAsync(context, tables, codes, ct);

        // 3. Personal rates (Rate Table rules), 4. Matter terms, 5. exceptions (Matter rules).
        var rules = new List<RateRule>();
        List<DataIssueInput> issues = [];
        await LoadPersonalRatesAsync(context, tables, categoryRates, codes, rules, issues, ct);
        await LoadTermsAsync(context, tables, codes, issues, ct);
        await LoadExceptionsAsync(context, codes, rules, issues, ct);

        if (!context.DryRun)
        {
            // Rules are matched by legacy key, so a rerun keeps their ids (and history): unchanged ones stay, ones the Pre-load wrote
            // are refreshed from the legacy rows, ones a User changed since are left as the User left them (ADR-0017), and migrated
            // rules whose legacy rows are gone are removed unless a User changed them.
            var existing = await db.RateRules
                .Where(r => r.LegacySource == PersonalRateSource || r.LegacySource == CategoryRuleSource || r.LegacySource == ProfessionalRuleSource)
                .ToDictionaryAsync(r => (r.LegacySource!, r.LegacyId!), ct);
            var ids = new Dictionary<Guid, Guid>();
            foreach (var rule in rules)
            {
                if (existing.Remove((rule.LegacySource!, rule.LegacyId!), out var stored))
                {
                    ids[rule.Id] = stored.Id;
                    if (stored.UpdatedBy == Actor && stored.Data != rule.Data)
                    {
                        stored.Update(rule.Data, Actor, clock.Now);
                    }
                }
                else
                {
                    db.RateRules.Add(rule);
                }
            }

            db.RateRules.RemoveRange(existing.Values.Where(r => r.UpdatedBy == Actor));
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            issues = [.. issues.Select(i => i.Entity == RuleEntity && ids.TryGetValue(i.RecordId, out var kept) ? i with { RecordId = kept } : i)];
            var ruleIds = await db.RateRules.Where(r => r.LegacySource != null).Select(r => r.Id).ToListAsync(ct);
            await dataIssues.SyncMigrationIssuesAsync(RuleEntity, ruleIds, [.. issues.Where(i => i.Entity == RuleEntity)], ct);
            await dataIssues.SyncMigrationIssuesAsync(TableEntity, [.. tables.Values.Select(t => t.Id)], [.. issues.Where(i => i.Entity == TableEntity)], ct);
            var termMatters = await db.MatterRateTerms.Where(t => t.LegacySource == TermsSource).Select(t => t.MatterId).Distinct().ToListAsync(ct);
            await dataIssues.SyncMigrationIssuesAsync(TermsEntity, termMatters, [.. issues.Where(i => i.Entity == TermsEntity)], ct);

            // SISJURI stores values unrounded (TIME_SHEET.VALOR): the Tenant starts that way on its first Pre-load; a rerun never
            // resets a choice the Tenant made since (spec, Pre-load).
            if (_firstRun)
            {
                await settings.ChangeAsync(null, new Dictionary<string, JsonElement> { [BillingSettings.ValuationRounding] = JsonSerializer.SerializeToElement(BillingSettings.Raw) },
                    Actor, "Pre-load: SISJURI stores values unrounded", ct);
            }
        }

        context.Report.For("rate-rule").RowForRow = false; // rules are runs of months rebuilt from monthly rows and exception history
        context.Report.For("rate-rule").Warning("valuation-rounding-raw", "SSJR.TIME_SHEET.VALOR");
        context.Report.For("rate-rule").AddCreated(rules.Count);
        foreach (var issue in issues)
        {
            context.Report.For(issue.Entity).Issue(issue.Code, issue.LegacyId ?? "");
        }
    }

    private static async Task<bool> SisjuriReadableAsync(PreloadContext context, CancellationToken ct)
    {
        try
        {
            await foreach (var _ in context.Source.QueryAsync("SELECT tabela FROM rcr.tabhonor WHERE 1 = 0", ct))
            {
            }

            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>SISJURI codes → ids here: Categories (CATEG_ADVG = CAD_CATEGORIA.CODIGO), Professionals (COD_ADVG = CODIGO), Matters ((COD_CLIENTE, PASTA)).</summary>
    private async Task<LegacyCodes> LegacyCodesAsync(PreloadContext context, string s, CancellationToken ct)
    {
        var categoryIds = (await categories.ListAsync(ct)).Where(c => c.LegacyId is not null).ToDictionary(c => c.LegacyId!, c => c.Id, StringComparer.Ordinal);
        var cats = new Dictionary<string, Guid>(StringComparer.Ordinal);
        await foreach (var r in context.Source.QueryAsync($"SELECT id_categoria, codigo, sigla FROM {s}.cad_categoria", ct))
        {
            if (categoryIds.TryGetValue(Text(r, "ID_CATEGORIA")!, out var id))
            {
                cats[Text(r, "CODIGO") ?? Text(r, "SIGLA")!] = id;
            }
        }

        var profLegacy = new Dictionary<string, string>(StringComparer.Ordinal);
        await foreach (var r in context.Source.QueryAsync($"SELECT id_profissional, codigo FROM {s}.cad_profissional", ct))
        {
            profLegacy[Text(r, "CODIGO")!] = Text(r, "ID_PROFISSIONAL")!;
        }

        var profIds = await professionals.FindByLegacyIdsAsync("ldesk.cad_profissional", profLegacy.Values.ToList(), ct);
        var profs = profLegacy.Where(p => profIds.ContainsKey(p.Value)).ToDictionary(p => p.Key, p => profIds[p.Value], StringComparer.Ordinal);

        // Every Caso by its SISJURI key, codes compared normalised (COD_CASO first; the Client's code when the Caso has none).
        var matterLegacy = await Preload.LegacyCodes.AllCasosAsync(context.Source, ct);

        var matterIds = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var chunk in matterLegacy.Values.Where(l => l.Count == 1).Select(l => l[0]).Chunk(1000))
        {
            foreach (var (legacy, id) in await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, chunk, ct))
            {
                matterIds[legacy] = id;
            }
        }

        var byKey = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var ambiguous = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, list) in matterLegacy)
        {
            if (list.Count > 1)
            {
                ambiguous.Add(key);
            }
            else if (matterIds.TryGetValue(list[0], out var id))
            {
                byKey[key] = id;
            }
        }

        var summaries = await matters.GetAsync([.. byKey.Values], ct);
        return new(cats, profs, byKey, ambiguous, summaries);
    }

    private async Task<Dictionary<string, RateTable>> LoadTablesAsync(PreloadContext context, EntityReport report, CancellationToken ct)
    {
        var existing = context.DryRun
            ? []
            : await db.RateTables.Include(t => t.Versions).ThenInclude(v => v.Rates).Where(t => t.LegacySource == TableSource)
                .AsSplitQuery().ToDictionaryAsync(t => t.LegacyId!, StringComparer.Ordinal, ct);
        var result = new Dictionary<string, RateTable>(StringComparer.Ordinal);
        _firstRun = existing.Count == 0;
        var legacyCurrencies = await LegacyCurrencies.LoadAsync(tenantCurrencies, CurrencyLegacySources.Sisjuri, context, ct);
        await foreach (var r in context.Source.QueryAsync("SELECT tabela, moeda, observacao, status FROM rcr.tabhonor ORDER BY tabela", ct))
        {
            report.CountRead();
            var code = Text(r, "TABELA")!.Trim();
            var name = Text(r, "OBSERVACAO") is { Length: > 0 } o ? o[..Math.Min(o.Length, RateTable.NameMaxLength)] : code;
            var data = new RateTableData(code[..Math.Min(code.Length, RateTable.CodeMaxLength)], name, Text(r, "STATUS") is not ("I" or "N"));
            // The table's currency through Indicators' legacy currencies (R → BRL). None with an ISO code: a Problem (the Cutover waits
            // for the firm to give it one in Indicators) and a Data Issue with the legacy code; the table keeps the currency it had (a new
            // one the firm's default, as a placeholder until the re-run), never a guess.
            var legacyCurrency = Text(r, "MOEDA");
            var iso = legacyCurrencies.IsoFor(legacyCurrency);
            if (legacyCurrencies.Unmapped(legacyCurrency) && !(existing.TryGetValue(code, out var confirmed) && confirmed.CurrencyCheck == CurrencyCheck.Confirmed))
            {
                report.Problem(LegacyCurrencies.NotIso, code);
            }

            if (existing.TryGetValue(code, out var table))
            {
                table.Update(data, Actor, clock.Now);
                if (iso is not null && table.CurrencyCheck != CurrencyCheck.Confirmed)
                {
                    table.CurrencyFromPreload(iso); // a table an earlier run created with the legacy code gets its ISO code
                }

                report.CountUpdated();
            }
            else
            {
                table = RateTable.Create(data, iso ?? BillingArrangement.DefaultCurrency, new DateOnly(1900, 1, 1), Actor, clock.Now);
                table.SetLegacyKey(TableSource, code);
                if (!context.DryRun)
                {
                    db.RateTables.Add(table);
                }

                report.CountCreated();
            }

            result[code] = table;
            if (legacyCurrencies.Unmapped(legacyCurrency) && table.CurrencyCheck != CurrencyCheck.Confirmed)
            {
                table.MarkCurrencyUnconfirmed(); // emission refuses the arrangements valued with it until a User confirms the currency
                _issues.Add(new(TableEntity, table.Id, LegacyCurrencies.NotIso, code, $"MOEDA={legacyCurrency}"));
            }
        }

        if (!context.DryRun)
        {
            await db.SaveChangesAsync(ct);
        }

        return result;
    }

    /// <summary>
    /// One version per month whose rates differ from the month before (consecutive equal months merge). A month missing between two
    /// with rows is a Data Issue: the version before continues, where SISJURI found no row and valued 0.
    /// </summary>
    private async Task<Dictionary<(string Table, string Month, Guid Category), decimal>> LoadVersionsAsync(
        PreloadContext context, Dictionary<string, RateTable> tables, LegacyCodes codes, CancellationToken ct)
    {
        var rates = new Dictionary<(string, string, Guid), decimal>();
        var byTable = new Dictionary<string, SortedDictionary<string, Dictionary<Guid, decimal>>>(StringComparer.Ordinal);
        var unknown = context.Report.For("rate-table-version");
        unknown.RowForRow = false; // versions are rebuilt from the monthly snapshots, not one per legacy row
        await foreach (var r in context.Source.QueryAsync($"SELECT ano_mes, tabela, categ_advg, {Num("valor_hora")} FROM rcr.honorario_anomes ORDER BY tabela, ano_mes", ct))
        {
            unknown.CountRead();
            var table = Text(r, "TABELA")!.Trim();
            var month = Text(r, "ANO_MES")!;
            if (!codes.Categories.TryGetValue(Text(r, "CATEG_ADVG")!, out var category) || !tables.ContainsKey(table))
            {
                unknown.Warning("rate-row-unknown-reference", $"{table}/{month}/{Text(r, "CATEG_ADVG")}");
                continue;
            }

            if (!byTable.TryGetValue(table, out var months))
            {
                byTable[table] = months = new(StringComparer.Ordinal);
            }

            if (!months.TryGetValue(month, out var row))
            {
                months[month] = row = [];
            }

            var value = Amount(r, "VALOR_HORA", TableEntity, tables[table].Id, $"{table}/{month}/{Text(r, "CATEG_ADVG")}", _issues) ?? 0m;
            row[category] = value;
            rates[(table, month, category)] = value;
        }

        foreach (var (code, table) in tables)
        {
            if (!byTable.TryGetValue(code, out var months) || months.Count == 0)
            {
                continue;
            }

            table.ClearVersions();
            if (!context.DryRun)
            {
                await db.SaveChangesAsync(ct);
            }

            Dictionary<Guid, decimal>? previous = null;
            DateOnly? previousMonth = null;
            var versions = 0;
            foreach (var (text, row) in months)
            {
                var month = Month(text)!.Value;
                if (previousMonth is { } p && p.AddMonths(1) < month)
                {
                    _issues.Add(new(TableEntity, table.Id, "rate-table-gap", code, Months.Text(p.AddMonths(1))));
                }

                if (previous is null || !Same(previous, row))
                {
                    var version = table.SetVersion(month, [.. row.Select(x => new CategoryRate(x.Key, x.Value))], Actor, clock.Now);
                    if (!context.DryRun)
                    {
                        db.Entry(version).State = EntityState.Added;
                        foreach (var rate in version.Rates)
                        {
                            db.Entry(rate).State = EntityState.Added;
                        }
                    }

                    versions++;
                }

                previous = row;
                previousMonth = month;
            }

            unknown.AddCreated(versions);
            if (!context.DryRun)
            {
                await db.SaveChangesAsync(ct);
            }
        }

        return rates;
    }

    private readonly List<DataIssueInput> _issues = [];

    /// <summary>No migrated table existed before this run: the Tenant's first Pre-load of rates.</summary>
    private bool _firstRun;

    /// <summary>
    /// Personal rates month by month (research §6.4): a rule only where the Professional's row differs from the Category's rate of
    /// that table and month; consecutive months with the same value merge into one dated fixed rule.
    /// </summary>
    private async Task LoadPersonalRatesAsync(
        PreloadContext context, Dictionary<string, RateTable> tables, Dictionary<(string, string, Guid), decimal> categoryRates, LegacyCodes codes,
        List<RateRule> rules, List<DataIssueInput> issues, CancellationToken ct)
    {
        var report = context.Report.For("rate-rule");
        var history = await periods.CategoriesAsync([.. codes.Professionals.Values.Distinct()], ct);
        var runs = new List<(string Table, string Advg, DateOnly Start, DateOnly End, decimal Value, bool CategoryDiffers)>();
        (string Table, string Advg, DateOnly Start, DateOnly End, decimal Value, bool CategoryDiffers)? open = null;
        await foreach (var r in context.Source.QueryAsync(
            $"SELECT ano_mes, dthctabela, dthccodadvg, dthccategoria, {Num("dthnvalor")} FROM rcr.dethonor_anomes ORDER BY dthctabela, dthccodadvg, ano_mes", ct))
        {
            report.CountRead();
            var table = Text(r, "DTHCTABELA")!.Trim();
            var advg = Text(r, "DTHCCODADVG")!;
            var monthText = Text(r, "ANO_MES")!;
            var month = Month(monthText)!.Value;
            if (!tables.ContainsKey(table) || !codes.Professionals.TryGetValue(advg, out var professional)
                || !codes.Categories.TryGetValue(Text(r, "DTHCCATEGORIA") ?? "", out var rowCategory))
            {
                report.Warning("rate-row-unknown-reference", $"{table}/{monthText}/{advg}");
                continue;
            }

            var value = Amount(r, "DTHNVALOR", TableEntity, tables[table].Id, $"{table}/{monthText}/{advg}", issues) ?? 0m;
            var personal = !categoryRates.TryGetValue((table, monthText, rowCategory), out var categoryRate) || categoryRate != value;
            var periodCategory = history.TryGetValue(professional, out var ps) ? PeriodCategory.For(ps, month) : null;
            var differs = periodCategory is { } pc && pc != rowCategory;
            if (open is { } o && o.Table == table && o.Advg == advg && o.Value == value && o.End.AddMonths(1) == month && personal)
            {
                open = o with { End = month, CategoryDiffers = o.CategoryDiffers || differs };
                continue;
            }

            if (open is { } done)
            {
                runs.Add(done);
                open = null;
            }

            if (personal)
            {
                open = (table, advg, month, month, value, differs);
            }
        }

        if (open is { } last)
        {
            runs.Add(last);
        }

        // An open-ended last run: SISJURI keeps the row until it changes, so the rule stays open while the snapshots reach the
        // latest month they hold.
        var latest = categoryRates.Keys.Select(k => k.Item2).DefaultIfEmpty("0000-00").Max(StringComparer.Ordinal)!;
        foreach (var run in runs)
        {
            var key = $"{run.Table}/{run.Advg}/{Months.Text(run.Start)}";
            var rule = RateRule.Create(new(RateScope.RateTable, tables[run.Table].Id, RateTarget.Professional, codes.Professionals[run.Advg], RateAdjustment.Fixed,
                run.Value, null, tables[run.Table].Currency, null, null, run.Start, Months.Text(run.End) == latest ? null : run.End, null), Actor, clock.Now);
            rule.SetLegacyKey(PersonalRateSource, key);
            rules.Add(rule);
            if (run.CategoryDiffers)
            {
                issues.Add(new(RuleEntity, rule.Id, "personal-rate-category-differs", key, null));
            }
        }

        issues.AddRange(_issues);
    }

    /// <summary>Matter Rate Terms by month, consecutive equal months merged; a tariff without its amount is kept as none, with a Data Issue.</summary>
    private async Task LoadTermsAsync(PreloadContext context, Dictionary<string, RateTable> tables, LegacyCodes codes, List<DataIssueInput> issues, CancellationToken ct)
    {
        var report = context.Report.For("matter-rate-terms");
        report.RowForRow = false; // terms are rebuilt from the monthly rows of PASTA_ANOMES
        var batch = new List<MatterRateTerms>();
        var batchMatters = new List<Guid>();
        string? current = null;
        (string Table, string? Tariff, decimal? Amount)? previous = null;
        DateOnly? previousMonth = null;

        async Task FlushAsync()
        {
            if (!context.DryRun && batchMatters.Count > 0)
            {
                foreach (var chunk in batchMatters.Chunk(500))
                {
                    await db.MatterRateTerms.Where(t => chunk.Contains(t.MatterId) && t.LegacySource == TermsSource).ExecuteDeleteAsync(ct);
                }

                db.MatterRateTerms.AddRange(batch);
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }

            report.AddCreated(batch.Count);
            batch.Clear();
            batchMatters.Clear();
        }

        await foreach (var r in context.Source.QueryAsync(
            $"SELECT ano_mes, cod_cliente, pasta, tabela, tpvalorhora, {Num("valor_hora")} FROM rcr.pasta_anomes ORDER BY cod_cliente, pasta, ano_mes", ct))
        {
            report.CountRead();
            var key = MatterKey(Text(r, "COD_CLIENTE")!, Text(r, "PASTA")!);
            var monthText = Text(r, "ANO_MES")!;
            var month = Month(monthText)!.Value;
            if (key != current)
            {
                current = key;
                previous = null;
                previousMonth = null;
                if (batchMatters.Count >= 500)
                {
                    await FlushAsync();
                }
            }

            if (!codes.Matters.TryGetValue(key, out var matterId))
            {
                UnknownMatter(report, codes, key, $"{key}/{monthText}");
                continue;
            }

            var tableCode = Text(r, "TABELA")?.Trim();
            if (tableCode is null || !tables.TryGetValue(tableCode, out var table))
            {
                report.Warning("rate-row-unknown-reference", $"{key}/{monthText}");
                continue;
            }

            if (previousMonth is { } p && p.AddMonths(1) < month)
            {
                issues.Add(new(TermsEntity, matterId, "matter-terms-gap", $"{key}/{Months.Text(p.AddMonths(1))}", null));
            }

            var tariff = Text(r, "TPVALORHORA");
            var amount = Amount(r, "VALOR_HORA", TermsEntity, matterId, $"{key}/{monthText}", issues);
            var now = (tableCode, tariff, amount);
            if (previous != now)
            {
                var kind = tariff switch { "F" => HourlyTariff.Flat, "L" => HourlyTariff.Maximum, _ => HourlyTariff.None };
                if (kind != HourlyTariff.None && amount is null)
                {
                    issues.Add(new(TermsEntity, matterId, "tariff-without-amount", $"{key}/{monthText}", tariff));
                    kind = HourlyTariff.None;
                }

                // Migrated child Matters don't inherit their parent's rules: SISJURI applies a child's own exceptions only (ADR-0039 §2).
                var child = codes.Summaries.GetValueOrDefault(matterId)?.ParentMatterId is not null;
                var terms = MatterRateTerms.Create(matterId, new(month, table.Id, kind, kind == HourlyTariff.None ? null : amount, !child), Actor, clock.Now);
                terms.SetLegacyKey(TermsSource, $"{key}/{monthText}");
                batch.Add(terms);
                if (!_termCurrencies.TryGetValue(matterId, out var currencies))
                {
                    _termCurrencies[matterId] = currencies = [];
                }

                currencies.Add((month, table.Currency));
                if (!batchMatters.Contains(matterId))
                {
                    batchMatters.Add(matterId);
                }
            }

            previous = now;
            previousMonth = month;
        }

        await FlushAsync();
    }

    /// <summary>
    /// The Matters' exceptions, month by month: months covered by two rows take MAX of each column, as SISJURI does
    /// (<c>fat_fn_calculavalorhora</c>, ATU:10477, 10510), with the Data Issue <c>overlapping-legacy-rules</c>; consecutive months
    /// with the same values merge into one rule; open rows stay open.
    /// </summary>
    private async Task LoadExceptionsAsync(PreloadContext context, LegacyCodes codes, List<RateRule> rules, List<DataIssueInput> issues, CancellationToken ct)
    {
        var report = context.Report.For("rate-rule");
        var latest = Months.Start(clock.Today);
        var rows = new List<LegacyRule>();
        await foreach (var r in context.Source.QueryAsync(
            $"SELECT cod_cliente, pasta, categoria, regra, {Num("valor")}, ano_mes, anomes_fim FROM ssjr.cad_exchoncateg_hist", ct))
        {
            report.CountRead();
            rows.Add(new(CategoryRuleSource, Text(r, "COD_CLIENTE")!, Text(r, "PASTA")!, Text(r, "CATEGORIA")!, null, Text(r, "REGRA"), Decimal(r, "VALOR", out var overflow), null,
                Text(r, "ANO_MES")!, Text(r, "ANOMES_FIM"), overflow ? Text(r, "VALOR") : null));
        }

        await foreach (var r in context.Source.QueryAsync(
            $"SELECT cod_cliente, pasta, cod_advg, categoria, cumulativo, regra, {Num("valor")}, ano_mes, anomes_fim FROM ssjr.cad_exchonprof_hist", ct))
        {
            report.CountRead();
            rows.Add(new(ProfessionalRuleSource, Text(r, "COD_CLIENTE")!, Text(r, "PASTA")!, Text(r, "COD_ADVG")!, Text(r, "CATEGORIA"), Text(r, "REGRA"),
                Decimal(r, "VALOR", out var overflow), Text(r, "CUMULATIVO"), Text(r, "ANO_MES")!, Text(r, "ANOMES_FIM"), overflow ? Text(r, "VALOR") : null));
        }

        var history = await periods.CategoriesAsync([.. codes.Professionals.Values.Distinct()], ct);
        foreach (var group in rows.GroupBy(x => (x.Source, x.Client, x.Pasta, x.Target)))
        {
            var (source, client, pasta, target) = group.Key;
            var matterKey = MatterKey(client, pasta);
            var legacy = $"{matterKey}/{target}";
            if (!codes.Matters.TryGetValue(matterKey, out var matterId))
            {
                UnknownMatter(report, codes, matterKey, legacy);
                continue;
            }

            var professional = source == ProfessionalRuleSource;
            Guid targetId;
            if (professional ? !codes.Professionals.TryGetValue(target, out targetId) : !codes.Categories.TryGetValue(target, out targetId))
            {
                report.Warning("rate-row-unknown-reference", legacy);
                continue;
            }

            // A value beyond the platform's range can't be a rule: the Matter gets a Data Issue with the raw value, the row stays archived.
            foreach (var bad in group.Where(x => x.OutOfRange is not null))
            {
                issues.Add(new(TermsEntity, matterId, "legacy-value-out-of-range", $"{legacy}/{bad.Start}", bad.OutOfRange));
            }

            // Month by month, as SISJURI evaluates: every month from the earliest start to the latest end (or this month when open).
            var first = group.Min(x => Month(x.Start)!.Value);
            var openEnded = group.Any(x => x.End is null);
            // The true last month: the latest closed row's end (even after this month); with an open row, at least this month and the
            // month after the last closed end, so the run the open row leaves after the closed ones end is the one that stays open.
            var lastClosed = group.Where(x => x.End is not null).Select(x => Month(x.End!)!.Value).DefaultIfEmpty(DateOnly.MinValue).Max();
            var last = openEnded
                ? Max(Max(latest, group.Max(x => Month(x.Start)!.Value)), lastClosed == DateOnly.MinValue ? lastClosed : lastClosed.AddMonths(1))
                : lastClosed;
            var overlap = false;
            (DateOnly Start, DateOnly End, string? Rule, decimal? Value, string? Cumulative, string? Category, bool Open)? run = null;
            var runs = new List<(DateOnly Start, DateOnly End, string? Rule, decimal? Value, string? Cumulative, string? Category, bool Open)>();
            for (var m = first; m <= last; m = m.AddMonths(1))
            {
                var inForce = group.Where(x => x.OutOfRange is null && Month(x.Start)!.Value <= m && (x.End is null || Month(x.End)!.Value >= m)).ToList();
                if (inForce.Count > 1)
                {
                    overlap = true;
                }

                if (inForce.Count == 0)
                {
                    if (run is { } r)
                    {
                        runs.Add(r with { Open = false }); // a gap: it ended the month before
                        run = null;
                    }

                    continue;
                }

                var rule = inForce.Max(x => x.Rule);
                var value = inForce.Max(x => x.Value);
                var cumulative = inForce.Max(x => x.Cumulative);
                var category = inForce.Max(x => x.Category);
                var stillOpen = inForce.Any(x => x.End is null);
                if (run is { } cur && cur.Rule == rule && cur.Value == value && cur.Cumulative == cumulative && cur.Category == category)
                {
                    run = cur with { End = m, Open = stillOpen };
                }
                else
                {
                    if (run is { } prev)
                    {
                        runs.Add(prev with { Open = false }); // the values changed: only the last run may stay open
                    }

                    run = (m, m, rule, value, cumulative, category, stillOpen);
                }
            }

            if (run is { } tail)
            {
                runs.Add(tail);
            }

            foreach (var raw in runs)
            {
                var x = raw;
                if (x.Value is { } exact && Ten(exact) != exact)
                {
                    issues.Add(new(TermsEntity, matterId, "legacy-value-rounded", $"{legacy}/{Months.Text(x.Start)}", exact.ToString(CultureInfo.InvariantCulture)));
                    x = x with { Value = Ten(exact) };
                }

                var (adjustment, amount, percent) = x.Rule switch
                {
                    "F" => (RateAdjustment.Fixed, (decimal?)(x.Value ?? 0m), (decimal?)null),
                    "V" => (RateAdjustment.AddAmount, (decimal?)(x.Value ?? 0m), (decimal?)null),
                    "P" => (RateAdjustment.AddPercent, (decimal?)null, x.Value ?? 0m),
                    "C" when professional => (RateAdjustment.UseCategoryRate, (decimal?)null, (decimal?)null),
                    _ => (RateAdjustment.AddAmount, (decimal?)0m, (decimal?)null), // unknown rule: reported below, not created
                };
                var key = $"{legacy}/{Months.Text(x.Start)}";
                if (x.Rule is not ("F" or "V" or "P" or "C") || x.Rule == "C" && !professional)
                {
                    report.Warning("rate-row-unknown-reference", key);
                    continue;
                }

                Guid? invoiceCategory = null;
                if (professional && x.Category is { } printed && codes.Categories.TryGetValue(printed, out var printedId))
                {
                    var own = history.TryGetValue(targetId, out var ps) ? PeriodCategory.For(ps, x.Start) : null;
                    invoiceCategory = printedId != own ? printedId : null;
                }

                // Category exceptions apply to the value after the tariff, as legacy (replace); a Professional's follow CUMULATIVO.
                RateCombine? combine = adjustment is RateAdjustment.AddAmount or RateAdjustment.AddPercent
                    ? professional && x.Cumulative == "S" ? RateCombine.Stack : RateCombine.Replace
                    : null;
                var currency = adjustment is RateAdjustment.Fixed or RateAdjustment.AddAmount ? MatterCurrency(matterId, x.Start) : null;
                var end = x.Open ? (DateOnly?)null : x.End;
                var newRule = RateRule.Create(new(RateScope.Matter, matterId, professional ? RateTarget.Professional : RateTarget.Category, targetId, adjustment,
                    amount, percent, currency, combine, invoiceCategory, x.Start, end, null), Actor, clock.Now);
                newRule.SetLegacyKey(source, key);
                rules.Add(newRule);
                if (overlap)
                {
                    issues.Add(new(RuleEntity, newRule.Id, "overlapping-legacy-rules", key, null));
                }
            }
        }
    }

    /// <summary>The terms this run built, per Matter (start month, table currency), so the currency is right in a dry run too.</summary>
    private readonly Dictionary<Guid, List<(DateOnly From, string Currency)>> _termCurrencies = [];

    /// <summary>The currency of the Matter's table in a month (legacy amounts are in it); null when the Matter has no terms then.</summary>
    private string? MatterCurrency(Guid matterId, DateOnly month) =>
        _termCurrencies.TryGetValue(matterId, out var list)
            ? list.Where(t => t.From <= month).OrderByDescending(t => t.From).Select(t => (string?)t.Currency).FirstOrDefault()
            : null;

    /// <summary>A legacy row whose Matter isn't here: ambiguous (two Matters share the code) or unknown.</summary>
    private static void UnknownMatter(EntityReport report, LegacyCodes codes, string key, string legacyId)
    {
        if (codes.Ambiguous.Contains(key))
        {
            report.Warning("rate-row-ambiguous-matter", legacyId);
        }
        else
        {
            report.Warning("rate-row-unknown-reference", legacyId);
        }
    }

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;

    /// <summary>A Caso's key, codes compared normalised (<see cref="Preload.LegacyCodes.CasoKey"/>): SISJURI's are numbers, LegalDesk 12's may be padded text.</summary>
    internal static string MatterKey(string client, string pasta) => Preload.LegacyCodes.CasoKey(client, pasta);

    internal static DateOnly? Month(string? text) =>
        text is { Length: >= 7 } && DateOnly.TryParseExact(text[..7] + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    internal static string? Text(IReadOnlyDictionary<string, object?> row, string column) => row.GetValueOrDefault(column) switch
    {
        null or DBNull => null,
        string text => text,
        var other => Convert.ToString(other, CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// A legacy number, read as text (<see cref="Num"/>) so no value is lost: null when the column is null or doesn't fit a decimal
    /// (<paramref name="overflow"/> then says so; the caller raises it, never crashes).
    /// </summary>
    internal static decimal? Decimal(IReadOnlyDictionary<string, object?> row, string column, out bool overflow)
    {
        overflow = false;
        switch (row.GetValueOrDefault(column))
        {
            case null or DBNull:
                return null;
            case decimal d:
                return d;
            case var other:
                var text = Convert.ToString(other, CultureInfo.InvariantCulture)!.Trim();
                if (decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                {
                    return value;
                }

                overflow = true;
                return null;
        }
    }

    internal static decimal? Decimal(IReadOnlyDictionary<string, object?> row, string column) => Decimal(row, column, out _);

    /// <summary>An Oracle NUMBER column as exact text (any precision), aliased to its name: decimals beyond .NET's range don't break the read.</summary>
    internal static string Num(string column, string? alias = null) =>
        $"TO_CHAR({column}, 'TM9', 'NLS_NUMERIC_CHARACTERS=''.,''') AS {alias ?? column[(column.LastIndexOf('.') + 1)..]}";

    /// <summary>
    /// A legacy amount for <paramref name="entity"/>'s record: a value beyond the platform's range is a Data Issue
    /// (<c>legacy-value-out-of-range</c>, null here); one with more than 10 decimal places is rounded to them, with a Data Issue
    /// (<c>legacy-value-rounded</c>) carrying the raw value. Never silently changed, never a crash.
    /// </summary>
    private static decimal? Amount(
        IReadOnlyDictionary<string, object?> row, string column, string entity, Guid recordId, string legacyKey, List<DataIssueInput> issues)
    {
        var value = Decimal(row, column, out var overflow);
        if (overflow)
        {
            issues.Add(new(entity, recordId, "legacy-value-out-of-range", legacyKey, Text(row, column)));
            return null;
        }

        if (value is { } v && Ten(v) != v)
        {
            issues.Add(new(entity, recordId, "legacy-value-rounded", legacyKey, Text(row, column)));
            return Ten(v);
        }

        return value;
    }

    /// <summary>Rates keep 10 decimal places: a legacy value with more is rounded to them, with a Data Issue carrying the raw value.</summary>
    internal static decimal Ten(decimal value) => Math.Round(value, 10, MidpointRounding.AwayFromZero);

    private static bool Same(Dictionary<Guid, decimal> a, Dictionary<Guid, decimal> b) => a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var v) && v == x.Value);

    private sealed record LegacyRule(
        string Source, string Client, string Pasta, string Target, string? Category, string? Rule, decimal? Value, string? Cumulative, string Start, string? End,
        string? OutOfRange);

    private sealed record LegacyCodes(
        Dictionary<string, Guid> Categories, Dictionary<string, Guid> Professionals, Dictionary<string, Guid> Matters, HashSet<string> Ambiguous,
        IReadOnlyDictionary<Guid, MatterSummary> Summaries);
}
