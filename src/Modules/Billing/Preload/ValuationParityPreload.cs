using System.Globalization;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// The valuation Parity Run (docs/specs/rates-and-valuation.md, "Valuation Parity Run"; glossary: Parity Run): every migrated
/// Time Entry valued by the engine from the migrated rates and compared with the value SISJURI stored (<c>RCR.TIME_SHEET.VALOR</c>,
/// or LegalDesk 12's rate × revised time). Each entry gets one outcome; explained ones are Intentional Divergences, flagged ones
/// Data Issues on the entry's valuation. Runs in the worker's Pre-load pass, a page of 1,000 entries at a time.
/// </summary>
internal sealed class ValuationParityPreload(
    BillingDbContext db, BillingClock clock, ITimeEntryFacts entries, RateContextLoader loader, IProfessionalPeriods periods, ITenantSettings settings,
    IDataIssues dataIssues, ICategoryDirectory categories, IProfessionalDirectory professionals, ICurrencies tenantCurrencies) : IPreloadStep
{
    private const string EntrySource = "ldesk.fat_timesheet";

    public string Name => "billing.valuation-parity";

    /// <summary>After the rates (400): every input is migrated.</summary>
    public int Order => 410;

    public IReadOnlyCollection<string> MappedColumns { get; } =
        ["FAT_TIMESHEET.VALOR_HORA", "FAT_TIMESHEET.ID_MOEDATABH", "FAT_TIMESHEET.CODIGO", "RCR.TIME_SHEET.NUMERO", "RCR.TIME_SHEET.VALOR", "RCR.TIME_SHEET.MOEDA_TABH"];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new(ParityOutcome.Rounding, "adr-0041"),
        new(ParityOutcome.LegacyZero, "adr-0041"),
        new(ParityOutcome.PersonalRateCategory, "adr-0039"),
        new(ParityOutcome.BilledKept, "adr-0041"),
        new(ParityOutcome.LegacyCodeShared, "adr-0041"),
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("valuation-parity");
        report.RowForRow = false;
        db.SuppressOutbox = true;
        var s = context.Source.Schema;
        var sisjuri = await ReadableAsync(context, "SELECT numero FROM rcr.time_sheet WHERE 1 = 0", ct);
        var currencies = await CurrencyCodesAsync(context, s, ct);
        // Legacy currency codes compared as ISO codes, as the rates step stored them (SISJURI's R is BRL).
        var legacyCurrencies = await LegacyCurrencies.LoadAsync(tenantCurrencies, sisjuri ? CurrencyLegacySources.Sisjuri : CurrencyLegacySources.LegalDesk12, context.DryRun, ct);

        // A Readiness Scan values as the Pre-load will: SISJURI Tenants start with raw values (the rates step sets it).
        var rounding = sisjuri && context.DryRun ? ValuationRounding.Raw : BillingSettings.Of(await settings.GetAsync(ct));
        var mismatches = sisjuri ? await PersonalRateMismatchesAsync(context, s, ct) : [];
        var runId = context.RunId;
        var runAt = clock.Now;
        if (!context.DryRun)
        {
            // Keep the previous run and this one (spec: the last two runs).
            var previous = await db.ValuationParity.AsNoTracking().OrderByDescending(p => p.RunAt).Select(p => (Guid?)p.RunId).FirstOrDefaultAsync(ct);
            await db.ValuationParity.Where(p => p.RunId != previous && p.RunId != runId).ExecuteDeleteAsync(ct);
        }

        var flaggedIds = new List<Guid>();
        var issues = new List<DataIssueInput>();
        Guid? after = null;
        while (true)
        {
            var page = await entries.PageAsync(after, 1000, EntrySource, ct);
            if (page.Count == 0)
            {
                break;
            }

            after = page[^1].Id;
            var legacy = await LegacyValuesAsync(context, s, sisjuri, currencies, [.. page.Select(e => e.LegacyId!).Where(id => id is not null)], ct);
            var rate = await loader.LoadAsync([.. page.Select(e => e.MatterId).Distinct()], ct);
            var history = await periods.CategoriesAsync([.. page.Select(e => e.BilledAsProfessionalId).Distinct()], ct);
            var rows = new List<ValuationParityRow>();
            var valuations = new List<TimeEntryValuation>();
            foreach (var e in page)
            {
                report.CountRead();
                var month = Months.Start(e.WorkedOn);
                var category = history.TryGetValue(e.BilledAsProfessionalId, out var ps) ? PeriodCategory.For(ps, e.WorkedOn) : null;
                var ours = ValuationEngine.Evaluate(new(e.BilledAsProfessionalId, category, e.MatterId, e.WorkedOn, e.BillableMinutes, e.Billable), rate, rounding);
                var old = legacy.GetValueOrDefault(e.LegacyId ?? "");
                var table = rate.TermsFor(e.MatterId, month)?.RateTableId;
                var outcome = Classify(e, ours, old is { Currency: { } legacyCurrency } ? old with { Currency = legacyCurrencies.IsoFor(legacyCurrency) ?? legacyCurrency } : old, table is { } t && mismatches.Contains((e.BilledAsProfessionalId, month, t)));
                var legacyId = e.LegacyId ?? e.Id.ToString();

                // Literal codes, so the catalogue test sees each one (IntentionalDivergenceCatalogueTests).
                switch (outcome)
                {
                    case ParityOutcome.Equal:
                        report.Count("outcome:equal");
                        break;
                    case ParityOutcome.Rounding:
                        report.Count("outcome:valuation-rounding");
                        report.Warning("valuation-rounding", legacyId);
                        break;
                    case ParityOutcome.LegacyZero:
                        report.Count("outcome:valuation-legacy-zero");
                        report.Warning("valuation-legacy-zero", legacyId);
                        break;
                    case ParityOutcome.PersonalRateCategory:
                        report.Count("outcome:valuation-personal-rate-category");
                        report.Warning("valuation-personal-rate-category", legacyId);
                        break;
                    case ParityOutcome.BilledKept:
                        report.Count("outcome:valuation-billed-kept");
                        report.Warning("valuation-billed-kept", legacyId);
                        break;
                    case ParityOutcome.LegacyCodeShared:
                        report.Count("outcome:valuation-legacy-code-shared");
                        report.Warning("valuation-legacy-code-shared", legacyId);
                        break;
                    default:
                        // Flagged: a Data Issue on the entry's valuation (its legacy value needs billing.view-amounts to be read).
                        report.Count($"outcome:{outcome}");
                        report.Issue(outcome, legacyId);
                        flaggedIds.Add(e.Id);
                        issues.Add(new(BillingDataIssueRecords.ValuationEntity, e.Id, outcome, e.LegacyId,
                            string.Create(CultureInfo.InvariantCulture, $"{old?.Rate} {old?.Currency} → {ours.Rate} {ours.Currency}")));
                        break;
                }

                // The entry's valuation (spec, Pre-load): billed ones frozen at the legacy value, the rest as the engine values them.
                // A SISJURI value another entry shares is never taken as this one's: the engine's stands.
                valuations.Add(e.BillingStatus != "Unbilled" && old is { Shared: false, Rate: { } legacyRate, Value: { } legacyValue }
                    ? TimeEntryValuation.Legacy(e.Id, legacyRate, legacyValue, old.Currency, e.BillableMinutes, runAt)
                    : TimeEntryValuation.From(e.Id, ours, e.BillingStatus == "Unbilled" ? ValuationState.Current : ValuationState.Frozen, "pre-load", runAt));
                rows.Add(new ValuationParityRow
                {
                    Id = Guid.CreateVersion7(runAt),
                    RunId = runId,
                    RunAt = runAt,
                    TimeEntryId = e.Id,
                    LegacyId = e.LegacyId,
                    MatterId = e.MatterId,
                    ProfessionalId = e.BilledAsProfessionalId,
                    Month = month,
                    Minutes = e.BillableMinutes,
                    BillingStatus = e.BillingStatus,
                    Outcome = outcome,
                    LegacyRate = old?.Rate,
                    LegacyValue = old?.Value,
                    LegacyCurrency = old?.Currency,
                    Rate = ours.Rate,
                    Value = ours.Value,
                    Currency = ours.Currency,
                    Problem = ours.Problem,
                });
            }

            if (!context.DryRun)
            {
                // Replace the page's rows and valuations in one transaction: a failure part-way leaves the page as it was.
                var pageIds = page.Select(x => x.Id).ToList();
                await using (var transaction = await db.Database.BeginTransactionAsync(ct))
                {
                    await db.ValuationParity.Where(p => p.RunId == runId && pageIds.Contains(p.TimeEntryId)).ExecuteDeleteAsync(ct);
                    db.ValuationParity.AddRange(rows);
                    await db.Valuations.Where(v => pageIds.Contains(v.TimeEntryId)).ExecuteDeleteAsync(ct);
                    db.Valuations.AddRange(valuations);
                    await db.SaveChangesAsync(ct);
                    await transaction.CommitAsync(ct);
                }

                db.ChangeTracker.Clear();
            }
        }

        // Money stays out of the report (Migration Report readers may not see amounts): totals per currency are in the "Valorização"
        // section, behind billing.view-amounts (GET /api/migration/valuation-parity).
        if (!context.DryRun)
        {
            await dataIssues.SyncMigrationIssuesAsync(BillingDataIssueRecords.ValuationEntity, flaggedIds, issues, ct);
        }
    }

    /// <summary>
    /// One outcome per entry, the first that applies (spec, Valuation Parity Run). Compared: currency exactly (a missing one never
    /// matches), rate at 4 decimals (LegalDesk 12's VALOR_HORA), value at 2. A legacy value missing altogether (no row, or SISJURI's
    /// value null) is flagged: never computed from something else.
    /// </summary>
    internal static string Classify(TimeEntryFact entry, ValuationResult ours, LegacyValuation? old, bool personalRateCategory)
    {
        // LegalDesk 12's CODIGO is unique per licence (FAT_TIMESHEET_CODIGO_UK on CODIGO, ID_LICENCA), so one SISJURI NUMERO can be
        // several entries' only across licences or in a damaged copy: never compared as if it were this entry's own value.
        if (old is { Shared: true })
        {
            return ParityOutcome.LegacyCodeShared;
        }

        if (old?.Value is not { } legacyValue)
        {
            return ours.Value == 0m && entry.BillableMinutes == 0 ? ParityOutcome.Equal : ParityOutcome.LegacyMissing;
        }

        var legacyRate = old.Rate ?? 0m;
        var sameRate = Money.Round(legacyRate, 4) == Money.Round(ours.Rate, 4);
        var sameValue = Money.Round(legacyValue, 2) == Money.Round(ours.Value, 2);
        var sameCurrency = old.Currency is not null && ours.Currency is not null && string.Equals(old.Currency, ours.Currency, StringComparison.Ordinal);
        if (ours.Value == 0m && legacyValue == 0m || sameRate && sameValue && sameCurrency)
        {
            return ParityOutcome.Equal;
        }

        if (sameRate && sameCurrency && Math.Abs(legacyValue - ours.Value) < 0.01m)
        {
            return ParityOutcome.Rounding;
        }

        if (legacyValue == 0m && legacyRate == 0m && ours.Value > 0m && entry.BillableMinutes > 0 && entry.Billable)
        {
            return ParityOutcome.LegacyZero;
        }

        if (ours.Problem is "no-rate-for-category" or "no-table-version" or "no-rate-terms" && legacyValue > 0m)
        {
            return ParityOutcome.NoRate;
        }

        if (personalRateCategory)
        {
            return ParityOutcome.PersonalRateCategory;
        }

        if (entry.BillingStatus != "Unbilled")
        {
            return ParityOutcome.BilledKept;
        }

        return old.Currency is not null && ours.Currency is not null && !sameCurrency ? ParityOutcome.Currency : ParityOutcome.Differs;
    }

    private static async Task<bool> ReadableAsync(PreloadContext context, string sql, CancellationToken ct)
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

    /// <summary>LegalDesk 12 keeps the currency as a CAD_MOEDA id; its code is what SISJURI and the rate tables use. Without the table, the id is the code.</summary>
    private static async Task<Dictionary<string, string>> CurrencyCodesAsync(PreloadContext context, string s, CancellationToken ct)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            await foreach (var r in context.Source.QueryAsync($"SELECT id_moeda, codigo FROM {s}.cad_moeda", ct))
            {
                result[RatesPreload.Text(r, "ID_MOEDA")!] = RatesPreload.Text(r, "CODIGO") ?? RatesPreload.Text(r, "ID_MOEDA")!;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // No CAD_MOEDA (the synthetic database): ids are codes.
        }

        return result;
    }

    /// <summary>
    /// The legacy rate, value and currency of these entries. With SISJURI: its stored value (TIME_SHEET.VALOR, read by its key NUMERO =
    /// LegalDesk 12's CODIGO); a missing or null one stays missing (flagged). Without SISJURI: LegalDesk 12's rate × revised minutes / 60.
    /// </summary>
    /// <summary>Entries whose legacy values are read per query (500; a test lowers it to put a shared code's entries in different chunks).</summary>
    internal static int LegacyChunk { get; set; } = 500;

    private static async Task<Dictionary<string, LegacyValuation>> LegacyValuesAsync(
        PreloadContext context, string s, bool sisjuri, Dictionary<string, string> currencies, IReadOnlyList<string> ids, CancellationToken ct)
    {
        var result = new Dictionary<string, LegacyValuation>(StringComparer.Ordinal);
        foreach (var chunk in ids.Chunk(LegacyChunk))
        {
            var list = string.Join(", ", chunk.Select(id => $"'{id.Replace("'", "''", StringComparison.Ordinal)}'"));
            // A number can be LegalDesk 12's CODIGO of more than one entry: each of them gets SISJURI's row, whatever the read order.
            var numbers = new Dictionary<long, List<string>>();
            var codes = new HashSet<string>(StringComparer.Ordinal);
            await foreach (var r in context.Source.QueryAsync(
                $"SELECT t.id_timesheet, t.codigo, t.id_moedatabh, {RatesPreload.Num("t.valor_hora")}, {RatesPreload.Num("t.hora_revisada")} FROM {s}.fat_timesheet t WHERE t.id_timesheet IN ({list})", ct))
            {
                var id = RatesPreload.Text(r, "ID_TIMESHEET")!;
                var rate = RatesPreload.Decimal(r, "VALOR_HORA");
                var currencyId = RatesPreload.Text(r, "ID_MOEDATABH");
                var currency = currencyId is null ? null : currencies.GetValueOrDefault(currencyId, currencyId);
                decimal? value = sisjuri ? null : (rate ?? 0m) * (RatesPreload.Decimal(r, "HORA_REVISADA") ?? 0m) / 60m;
                result[id] = new(rate, value, currency);
                if (sisjuri && long.TryParse(RatesPreload.Text(r, "CODIGO"), NumberStyles.None, CultureInfo.InvariantCulture, out var numero))
                {
                    (numbers.TryGetValue(numero, out var sharing) ? sharing : numbers[numero] = []).Add(id);
                    codes.Add(RatesPreload.Text(r, "CODIGO")!);
                }
            }

            // A CODIGO another entry has too, anywhere in LegalDesk 12 (another licence, or a damaged copy), not only in this chunk:
            // one grouped query per chunk, so memory stays bounded by the chunk.
            var shared = new HashSet<long>();
            if (codes.Count > 0)
            {
                var codeList = string.Join(", ", codes.Select(c => $"'{c.Replace("'", "''", StringComparison.Ordinal)}'"));
                await foreach (var r in context.Source.QueryAsync(
                    $"SELECT t.codigo FROM {s}.fat_timesheet t WHERE t.codigo IN ({codeList}) GROUP BY t.codigo HAVING COUNT(*) > 1", ct))
                {
                    if (long.TryParse(RatesPreload.Text(r, "CODIGO"), NumberStyles.None, CultureInfo.InvariantCulture, out var numero))
                    {
                        shared.Add(numero);
                    }
                }
            }

            if (numbers.Count > 0)
            {
                var keys = string.Join(", ", numbers.Keys.Select(n => n.ToString(CultureInfo.InvariantCulture)));
                await foreach (var r in context.Source.QueryAsync($"SELECT numero, {RatesPreload.Num("valor")}, moeda_tabh FROM rcr.time_sheet WHERE numero IN ({keys})", ct))
                {
                    if (long.TryParse(RatesPreload.Text(r, "NUMERO"), NumberStyles.None, CultureInfo.InvariantCulture, out var numero) && numbers.TryGetValue(numero, out var entryIds))
                    {
                        foreach (var id in entryIds)
                        {
                            result[id] = result[id] with
                            {
                                Value = RatesPreload.Decimal(r, "VALOR"),
                                Currency = RatesPreload.Text(r, "MOEDA_TABH") ?? result[id].Currency,
                                Shared = entryIds.Count > 1 || shared.Contains(numero),
                            };
                        }
                    }
                }
            }
        }

        return result;
    }

    /// <summary>
    /// (Professional, month, Rate Table) where SISJURI's row for the Professional named another Category than the Professional
    /// Period: SISJURI valued that month by the row's Category (ADR-0039 §6.1; spec question 2). One pass over the monthly rows.
    /// </summary>
    private async Task<HashSet<(Guid, DateOnly, Guid)>> PersonalRateMismatchesAsync(PreloadContext context, string s, CancellationToken ct)
    {
        var tables = await db.RateTables.AsNoTracking().Where(t => t.LegacySource == RatesPreload.TableSource).ToDictionaryAsync(t => t.LegacyId!, t => t.Id, ct);
        var categoryIds = (await categories.ListAsync(ct)).Where(c => c.LegacyId is not null).ToDictionary(c => c.LegacyId!, c => c.Id, StringComparer.Ordinal);
        var catByCode = new Dictionary<string, Guid>(StringComparer.Ordinal);
        await foreach (var r in context.Source.QueryAsync($"SELECT id_categoria, codigo, sigla FROM {s}.cad_categoria", ct))
        {
            if (categoryIds.TryGetValue(RatesPreload.Text(r, "ID_CATEGORIA")!, out var id))
            {
                catByCode[RatesPreload.Text(r, "CODIGO") ?? RatesPreload.Text(r, "SIGLA")!] = id;
            }
        }

        var profLegacy = new Dictionary<string, string>(StringComparer.Ordinal);
        await foreach (var r in context.Source.QueryAsync($"SELECT id_profissional, codigo FROM {s}.cad_profissional", ct))
        {
            profLegacy[RatesPreload.Text(r, "CODIGO")!] = RatesPreload.Text(r, "ID_PROFISSIONAL")!;
        }

        var profIds = await professionals.FindByLegacyIdsAsync("ldesk.cad_profissional", [.. profLegacy.Values], ct);
        var history = await periods.CategoriesAsync([.. profIds.Values], ct);
        var result = new HashSet<(Guid, DateOnly, Guid)>();
        await foreach (var r in context.Source.QueryAsync("SELECT ano_mes, dthctabela, dthccodadvg, dthccategoria FROM rcr.dethonor_anomes", ct))
        {
            if (RatesPreload.Month(RatesPreload.Text(r, "ANO_MES")) is { } month
                && tables.TryGetValue(RatesPreload.Text(r, "DTHCTABELA")!.Trim(), out var table)
                && profLegacy.TryGetValue(RatesPreload.Text(r, "DTHCCODADVG")!, out var legacyProf) && profIds.TryGetValue(legacyProf, out var prof)
                && catByCode.TryGetValue(RatesPreload.Text(r, "DTHCCATEGORIA") ?? "", out var rowCategory)
                && history.TryGetValue(prof, out var ps) && PeriodCategory.For(ps, month) is { } own && own != rowCategory)
            {
                result.Add((prof, month, table));
            }
        }

        return result;
    }
}

/// <summary>A legacy valuation: the rate (VALOR_HORA), the value (VALOR, or rate × revised time) and the currency.</summary>
/// <param name="Shared">SISJURI's row is also another entry's (their LegalDesk 12 CODIGO is the same): an explained outcome, never compared.</param>
internal sealed record LegacyValuation(decimal? Rate, decimal? Value, string? Currency, bool Shared = false);

/// <summary>The Parity Run's outcomes (spec, Valuation Parity Run), as stored and reported.</summary>
public static class ParityOutcome
{
    public const string Equal = "equal";
    public const string Rounding = "valuation-rounding";
    public const string LegacyZero = "valuation-legacy-zero";
    public const string NoRate = "valuation-no-rate";
    public const string PersonalRateCategory = "valuation-personal-rate-category";
    public const string BilledKept = "valuation-billed-kept";
    public const string Currency = "valuation-currency";
    public const string Differs = "valuation-differs";
    public const string LegacyMissing = "valuation-legacy-missing";
    public const string LegacyCodeShared = "valuation-legacy-code-shared";

    /// <summary>Differences nobody explained: Data Issues the Tenant reviews before accepting the Pre-load.</summary>
    public static readonly IReadOnlySet<string> Flagged = new HashSet<string>(StringComparer.Ordinal) { NoRate, Currency, Differs, LegacyMissing };
}

/// <summary>One migrated Time Entry's comparison in a Parity Run (table <c>valuation_parity</c>; the last two runs are kept).</summary>
public sealed class ValuationParityRow
{
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public DateTimeOffset RunAt { get; set; }
    public Guid TimeEntryId { get; set; }
    public string? LegacyId { get; set; }
    public Guid MatterId { get; set; }
    public Guid ProfessionalId { get; set; }
    public DateOnly Month { get; set; }
    public int Minutes { get; set; }
    public string BillingStatus { get; set; } = "";
    public string Outcome { get; set; } = "";
    public decimal? LegacyRate { get; set; }
    public decimal? LegacyValue { get; set; }
    public string? LegacyCurrency { get; set; }
    public decimal Rate { get; set; }
    public decimal Value { get; set; }
    public string? Currency { get; set; }
    public string? Problem { get; set; }
}
