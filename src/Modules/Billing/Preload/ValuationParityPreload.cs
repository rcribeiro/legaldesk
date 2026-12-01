using System.Globalization;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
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
    IDataIssues dataIssues) : IPreloadStep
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
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("valuation-parity");
        report.RowForRow = false;
        var s = context.Source.Schema;
        var sisjuri = await ReadableAsync(context, "SELECT COUNT(*) AS n FROM rcr.time_sheet", ct);
        var currencies = await CurrencyCodesAsync(context, s, ct);
        var rounding = BillingSettings.Of(await settings.GetAsync(ct));
        var mismatches = await PersonalRateMismatchesAsync(ct);
        var runId = context.RunId;
        var runAt = clock.Now;
        if (!context.DryRun)
        {
            // Keep the previous run and this one (spec: the last two runs).
            var previous = await db.ValuationParity.AsNoTracking().OrderByDescending(p => p.RunAt).Select(p => (Guid?)p.RunId).FirstOrDefaultAsync(ct);
            await db.ValuationParity.Where(p => p.RunId != previous && p.RunId != runId).ExecuteDeleteAsync(ct);
        }

        var totals = new Dictionary<string, decimal>(StringComparer.Ordinal);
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
            foreach (var e in page)
            {
                report.CountRead();
                var category = history.TryGetValue(e.BilledAsProfessionalId, out var ps) ? PeriodCategory.For(ps, e.WorkedOn) : null;
                var ours = ValuationEngine.Evaluate(new(e.BilledAsProfessionalId, category, e.MatterId, e.WorkedOn, e.BillableMinutes, e.Billable), rate, rounding);
                var old = legacy.GetValueOrDefault(e.LegacyId ?? "");
                var outcome = Classify(e, ours, old, mismatches.Contains((e.BilledAsProfessionalId, Months.Start(e.WorkedOn))));
                report.Count($"outcome:{outcome}");
                if (e.BillingStatus == "Unbilled")
                {
                    Add(totals, $"legacy:{old?.Currency ?? "?"}", old?.Value ?? 0m);
                    Add(totals, $"ours:{ours.Currency ?? "?"}", ours.Value);
                }

                if (ParityOutcome.Flagged.Contains(outcome))
                {
                    flaggedIds.Add(e.Id);
                    issues.Add(new(BillingDataIssueRecords.ValuationEntity, e.Id, outcome, e.LegacyId,
                        string.Create(CultureInfo.InvariantCulture, $"{old?.Rate} {old?.Currency} → {ours.Rate} {ours.Currency}")));
                    report.Issue(outcome, e.LegacyId ?? e.Id.ToString());
                }
                else
                {
                    // Literal codes, so the catalogue test sees each one (IntentionalDivergenceCatalogueTests).
                    var legacyId = e.LegacyId ?? e.Id.ToString();
                    switch (outcome)
                    {
                        case ParityOutcome.Rounding:
                            report.Warning("valuation-rounding", legacyId);
                            break;
                        case ParityOutcome.LegacyZero:
                            report.Warning("valuation-legacy-zero", legacyId);
                            break;
                        case ParityOutcome.PersonalRateCategory:
                            report.Warning("valuation-personal-rate-category", legacyId);
                            break;
                        case ParityOutcome.BilledKept:
                            report.Warning("valuation-billed-kept", legacyId);
                            break;
                    }
                }

                rows.Add(new ValuationParityRow
                {
                    Id = Guid.CreateVersion7(runAt),
                    RunId = runId,
                    RunAt = runAt,
                    TimeEntryId = e.Id,
                    LegacyId = e.LegacyId,
                    MatterId = e.MatterId,
                    ProfessionalId = e.BilledAsProfessionalId,
                    Month = Months.Start(e.WorkedOn),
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
                await db.ValuationParity.Where(p => p.RunId == runId && page.Select(x => x.Id).Contains(p.TimeEntryId)).ExecuteDeleteAsync(ct);
                db.ValuationParity.AddRange(rows);
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }
        }

        // Totals of Unbilled entries per currency, in cents (the report keeps whole numbers): what will be billed after Cutover.
        foreach (var (key, value) in totals)
        {
            report.Totals[$"{key}:cents"] = (long)Money.Round(value * 100m, 0);
        }

        if (!context.DryRun)
        {
            await dataIssues.SyncMigrationIssuesAsync(BillingDataIssueRecords.ValuationEntity, flaggedIds, issues, ct);
        }
    }

    /// <summary>
    /// One outcome per entry, the first that applies (spec, Valuation Parity Run). Compared: currency exactly, rate at 4 decimals
    /// (LegalDesk 12's VALOR_HORA), value at 2.
    /// </summary>
    internal static string Classify(TimeEntryFact entry, ValuationResult ours, LegacyValuation? old, bool personalRateCategory)
    {
        var legacyValue = old?.Value ?? 0m;
        var legacyRate = old?.Rate ?? 0m;
        var sameRate = Money.Round(legacyRate, 4) == Money.Round(ours.Rate, 4);
        var sameValue = Money.Round(legacyValue, 2) == Money.Round(ours.Value, 2);
        var sameCurrency = old?.Currency is null || ours.Currency is null || string.Equals(old.Currency, ours.Currency, StringComparison.Ordinal);
        if (ours.Value == 0m && legacyValue == 0m && legacyRate == 0m || sameRate && sameValue && sameCurrency)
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

        if (ours.Problem == "no-rate-for-category" && legacyValue > 0m)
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

        return sameCurrency ? ParityOutcome.Differs : ParityOutcome.Currency;
    }

    private static void Add(Dictionary<string, decimal> totals, string key, decimal value) =>
        totals[key] = totals.GetValueOrDefault(key) + value;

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

    /// <summary>The legacy rate, value and currency of these entries: SISJURI's VALOR when readable, else LegalDesk 12's rate × revised minutes / 60.</summary>
    private static async Task<Dictionary<string, LegacyValuation>> LegacyValuesAsync(
        PreloadContext context, string s, bool sisjuri, Dictionary<string, string> currencies, IReadOnlyList<string> ids, CancellationToken ct)
    {
        var result = new Dictionary<string, LegacyValuation>(StringComparer.Ordinal);
        foreach (var chunk in ids.Chunk(500))
        {
            var list = string.Join(", ", chunk.Select(id => $"'{id.Replace("'", "''", StringComparison.Ordinal)}'"));
            var sql = sisjuri
                ? $"""
                  SELECT t.id_timesheet, t.valor_hora, t.id_moedatabh, t.hora_revisada, ts.valor AS valor_ssjr, ts.moeda_tabh
                  FROM {s}.fat_timesheet t LEFT JOIN rcr.time_sheet ts ON TO_CHAR(ts.numero) = t.codigo
                  WHERE t.id_timesheet IN ({list})
                  """
                : $"SELECT t.id_timesheet, t.valor_hora, t.id_moedatabh, t.hora_revisada FROM {s}.fat_timesheet t WHERE t.id_timesheet IN ({list})";
            await foreach (var r in context.Source.QueryAsync(sql, ct))
            {
                var rate = RatesPreload.Decimal(r, "VALOR_HORA");
                var currencyId = RatesPreload.Text(r, "ID_MOEDATABH");
                var currency = RatesPreload.Text(r, "MOEDA_TABH") ?? (currencyId is null ? null : currencies.GetValueOrDefault(currencyId, currencyId));
                var value = RatesPreload.Decimal(r, "VALOR_SSJR") ?? (rate ?? 0m) * (RatesPreload.Decimal(r, "HORA_REVISADA") ?? 0m) / 60m;
                result[RatesPreload.Text(r, "ID_TIMESHEET")!] = new(rate, value, currency);
            }
        }

        return result;
    }

    /// <summary>
    /// (Professional, month) pairs whose personal rate row named another Category than the Professional Period (the Rate Rules'
    /// <c>personal-rate-category-differs</c> issue): SISJURI valued them by the row's Category.
    /// </summary>
    private async Task<HashSet<(Guid, DateOnly)>> PersonalRateMismatchesAsync(CancellationToken ct)
    {
        var flagged = await db.RateRules.AsNoTracking().Where(r => r.LegacySource == RatesPreload.PersonalRateSource).ToListAsync(ct);
        var result = new HashSet<(Guid, DateOnly)>();
        var issueKeys = new HashSet<string>(StringComparer.Ordinal);
        // The rules themselves carry the months; only those with the issue count.
        foreach (var rule in flagged)
        {
            var open = await dataIssues.ForRecordAsync(RatesPreload.RuleEntity, rule.Id, ct);
            if (!open.Any(i => i.Code == "personal-rate-category-differs" && i.Status == DataIssueStatus.Open))
            {
                continue;
            }

            var end = rule.EndMonth ?? Months.Start(clock.Today);
            for (var m = rule.StartMonth; m <= end; m = m.AddMonths(1))
            {
                result.Add((rule.TargetId, m));
            }
        }

        _ = issueKeys;
        return result;
    }
}

/// <summary>A legacy valuation: the rate (VALOR_HORA), the value (VALOR, or rate × revised time) and the currency.</summary>
internal sealed record LegacyValuation(decimal? Rate, decimal Value, string? Currency);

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

    /// <summary>Differences nobody explained: Data Issues the Tenant reviews before accepting the Pre-load.</summary>
    public static readonly IReadOnlySet<string> Flagged = new HashSet<string>(StringComparer.Ordinal) { NoRate, Currency, Differs };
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
