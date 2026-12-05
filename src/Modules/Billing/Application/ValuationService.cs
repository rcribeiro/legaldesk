using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>Billing's Tenant Settings (ADR-0044): how a Time Entry's value is rounded (docs/specs/rates-and-valuation.md, Evaluation step 6).</summary>
internal sealed class BillingSettings : ITenantSettingsProvider
{
    /// <summary><c>two-decimals</c> (default, new Tenants) or <c>raw</c> (SISJURI Tenants, as SISJURI stores values).</summary>
    public const string ValuationRounding = "billing.valuationRounding";

    public const string TwoDecimals = "two-decimals";
    public const string Raw = "raw";

    /// <summary>
    /// Hold Pre-bills until time is reviewed (ADR-0053 §8; docs/specs/time-review-by-matter.md plan step 8), off by default: on,
    /// an arrangement whose items include a billable entry still Pending in Billing Review gets no Pre-bill and a Billing Issue
    /// <c>time-not-reviewed</c> (<see cref="PrebillHold"/>). No screen until the Pre-bill emission calls it.
    /// </summary>
    public const string HoldPrebillsUntilTimeReviewed = "billing.holdPrebillsUntilTimeReviewed";

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } =
        [new(ValuationRounding, TenantSettingType.Text, TwoDecimals), new(HoldPrebillsUntilTimeReviewed, TenantSettingType.Boolean, false, TemplateEligible: true)]; // ADR-0059 §4

    public Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
    {
        IReadOnlyList<ConfigurationProblem> problems = keys.Contains(ValuationRounding) && values.Text(ValuationRounding) is { } v && v is not (TwoDecimals or Raw)
            ? [new($"settings.{ValuationRounding}", "invalid-rounding", "Choose two-decimals or raw.")]
            : [];
        return Task.FromResult(problems);
    }

    public static Domain.ValuationRounding Of(TenantSettingValues values) =>
        values.Text(ValuationRounding) == Raw ? Domain.ValuationRounding.Raw : Domain.ValuationRounding.TwoDecimals;
}

/// <summary>
/// Loads the rate data for a set of Matters at once (spec, Volumes and performance): the Matters and their ancestors, their terms,
/// the tables those use and every rule of their scopes. One query per kind of data, never per entry.
/// </summary>
internal sealed class RateContextLoader(BillingDbContext db, IMatterDirectory matters)
{
    public async Task<RateContext> LoadAsync(IReadOnlyCollection<Guid> matterIds, CancellationToken ct)
    {
        var known = new Dictionary<Guid, ValuationMatter>();
        var pending = matterIds.Distinct().ToList();
        for (var depth = 0; pending.Count > 0 && depth < 20; depth++)
        {
            var found = await matters.GetAsync(pending, ct);
            foreach (var m in found.Values)
            {
                known[m.Id] = new(m.Id, m.ClientId, m.ParentMatterId);
            }

            pending = [.. found.Values.Where(m => m.ParentMatterId is { } p && !known.ContainsKey(p)).Select(m => m.ParentMatterId!.Value).Distinct()];
        }

        var ids = known.Keys.ToList();
        var terms = new List<MatterRateTerms>();
        foreach (var chunk in ids.Chunk(500))
        {
            terms.AddRange(await db.MatterRateTerms.AsNoTracking().Where(t => chunk.Contains(t.MatterId)).ToListAsync(ct));
        }

        var tableIds = terms.Select(t => t.RateTableId).Distinct().ToList();
        var tables = await db.RateTables.AsNoTracking().Where(t => tableIds.Contains(t.Id)).Include(t => t.Versions).ThenInclude(v => v.Rates)
            .AsSplitQuery().ToDictionaryAsync(t => t.Id, ct);
        var clientIds = known.Values.Select(m => m.ClientId).Distinct().ToList();
        var rules = new List<RateRule>();
        foreach (var chunk in ids.Chunk(500))
        {
            rules.AddRange(await db.RateRules.AsNoTracking().Where(r => r.ScopeKind == RateScope.Matter && chunk.Contains(r.ScopeId)).ToListAsync(ct));
        }

        foreach (var chunk in clientIds.Chunk(500))
        {
            rules.AddRange(await db.RateRules.AsNoTracking().Where(r => r.ScopeKind == RateScope.Client && chunk.Contains(r.ScopeId)).ToListAsync(ct));
        }

        rules.AddRange(await db.RateRules.AsNoTracking().Where(r => r.ScopeKind == RateScope.RateTable && tableIds.Contains(r.ScopeId)).ToListAsync(ct));
        return new RateContext(known, terms, tables, rules);
    }
}

/// <summary>"Explain this rate" (ADR-0039 §10): every step for a Matter, a Professional and a month, computed live (ADR-0041 §6).</summary>
internal sealed class ValuationService(
    RateContextLoader loader, IProfessionalPeriods periods, ITenantSettings settings, IProfessionalDirectory professionals, ICategoryDirectory categories,
    IMatterDirectory matters, BillingDbContext db)
{
    public async Task<RateExplanation?> ExplainAsync(Guid matterId, Guid professionalId, DateOnly month, int minutes, CancellationToken ct)
    {
        var found = await periods.CategoriesAsync([professionalId], ct);
        if (!found.TryGetValue(professionalId, out var history) || !(await matters.GetAsync([matterId], ct)).ContainsKey(matterId))
        {
            return null;
        }

        var context = await loader.LoadAsync([matterId], ct);
        var category = PeriodCategory.For(history, month);
        var rounding = BillingSettings.Of(await settings.GetAsync(ct));
        var result = ValuationEngine.Evaluate(new(professionalId, category, matterId, month, minutes, true), context, rounding);

        // Names for the steps' sources: rules, tables, Matters (the flat or maximum rate's Matter).
        var ruleIds = result.Trace.Where(s => s.SourceId is not null).Select(s => s.SourceId!.Value).ToHashSet();
        var rules = await db.RateRules.AsNoTracking().Where(r => ruleIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        var cats = (await categories.ListAsync(ct)).ToDictionary(c => c.Id);
        var person = (await professionals.GetAsync([professionalId], Months.Start(month), ct)).GetValueOrDefault(professionalId);
        var scopeNames = new Dictionary<Guid, string>();
        foreach (var m in (await matters.GetAsync([.. rules.Values.Where(r => r.ScopeKind == RateScope.Matter).Select(r => r.ScopeId).Concat(context.Matters.Keys)], ct)).Values)
        {
            scopeNames[m.Id] = string.IsNullOrEmpty(m.Code) ? $"{m.ClientCode}/{m.Number}" : m.Code;
        }

        foreach (var t in context.Tables.Values)
        {
            scopeNames[t.Id] = t.Code;
        }

        var steps = result.Trace.Select(s =>
        {
            var rule = s.SourceId is { } id ? rules.GetValueOrDefault(id) : null;
            var source = rule is null
                ? s.SourceId is { } sid ? scopeNames.GetValueOrDefault(sid) : null
                : rule.ScopeKind == RateScope.Client ? "client" : scopeNames.GetValueOrDefault(rule.ScopeId);
            return new RateExplanationStep(s.Step, s.SourceId, rule?.ScopeKind, source, rule?.Adjustment, rule?.Amount, rule?.Percent, rule?.Combine, s.Before, s.After, s.Detail);
        }).ToList();
        return new(matterId, professionalId, person?.Initials, Months.Start(month), category, category is { } c && cats.TryGetValue(c, out var cc) ? cc.Code : null,
            result.InvoiceCategoryId is { } ic && cats.TryGetValue(ic, out var icc) ? icc.Code : null,
            result.Rate, result.Currency, minutes, result.Value, rounding, result.Problem, steps);
    }
}

public sealed record RateExplanationStep(
    string Step, Guid? SourceId, RateScope? Scope, string? Source, RateAdjustment? Adjustment, decimal? Amount, decimal? Percent, RateCombine? Combine,
    decimal? Before, decimal? After, string? Detail);

public sealed record RateExplanation(
    Guid MatterId, Guid ProfessionalId, string? Initials, DateOnly Month, Guid? CategoryId, string? Category, string? InvoiceCategory, decimal Rate,
    string? Currency, int Minutes, decimal Value, ValuationRounding Rounding, string? Problem, IReadOnlyList<RateExplanationStep> Steps);
