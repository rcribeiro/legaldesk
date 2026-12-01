using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// The one rounding rule for money in Billing (ADR-0041 §1): midpoint away from zero, as Oracle's <c>ROUND</c>, SISJURI and
/// LegalDesk 12 round. Never use <see cref="Math.Round(decimal)"/> (banker's rounding) for money.
/// </summary>
public static class Money
{
    /// <summary>The scale a value is stored with when the Tenant keeps raw values (rounded only at the Pre-bill).</summary>
    public const int RawScale = 10;

    public static decimal Round(decimal value, int decimals = 2) => Math.Round(value, decimals, MidpointRounding.AwayFromZero);
}

/// <summary>How a Time Entry's value is rounded (Tenant Setting <c>billing.valuationRounding</c>; LegalDesk 12 <c>MODO_ARREDONDAMENTO_VALOR_TIMESHEET</c>).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ValuationRounding>))]
public enum ValuationRounding
{
    /// <summary>To the cent, per entry.</summary>
    TwoDecimals,

    /// <summary>Kept unrounded (10 decimal places), as SISJURI stores <c>TIME_SHEET.VALOR</c>; rounded at the Pre-bill.</summary>
    Raw,
}

/// <summary>A Time Entry as the engine values it: who it is billed as, where, which month, the Billable Time and the billable flag.</summary>
public sealed record ValuationInput(Guid BilledAsProfessionalId, Guid? CategoryId, Guid MatterId, DateOnly Month, int BillableMinutes, bool Billable);

/// <summary>What the engine knows about a Matter: its Client and legal Parent Matter (ADR-0039 §2).</summary>
public sealed record ValuationMatter(Guid Id, Guid ClientId, Guid? ParentMatterId);

/// <summary>
/// The rate data a batch of entries is valued from, loaded once (spec, Volumes and performance): the Matters and their ancestors,
/// their terms, the tables they use and every rule of their scopes. Pure data; nothing is read from the database while valuing.
/// </summary>
public sealed class RateContext(
    IReadOnlyDictionary<Guid, ValuationMatter> matters, IReadOnlyCollection<MatterRateTerms> terms, IReadOnlyDictionary<Guid, RateTable> tables,
    IReadOnlyCollection<RateRule> rules)
{
    private readonly ILookup<Guid, MatterRateTerms> _terms = terms.ToLookup(t => t.MatterId);
    private readonly ILookup<(RateScope, Guid), RateRule> _rules = rules.ToLookup(r => (r.ScopeKind, r.ScopeId));

    public IReadOnlyDictionary<Guid, ValuationMatter> Matters { get; } = matters;
    public IReadOnlyDictionary<Guid, RateTable> Tables { get; } = tables;

    /// <summary>The Matter's terms in force in <paramref name="month"/>: the latest row starting in or before it.</summary>
    public MatterRateTerms? TermsFor(Guid matterId, DateOnly month) =>
        _terms[matterId].Where(t => t.EffectiveFrom <= Months.Start(month)).MaxBy(t => t.EffectiveFrom);

    public IEnumerable<RateRule> RulesOf(RateScope scope, Guid id) => _rules[(scope, id)];
}

/// <summary>One step of a Valuation Trace (glossary): what was applied, from which record and version, and the rate before and after.</summary>
public sealed record TraceStep(string Step, Guid? SourceId = null, int? SourceVersion = null, decimal? Before = null, decimal? After = null, string? Detail = null);

/// <summary>
/// The result: the hourly rate (exact), the currency, the value, the Category used and the one to print, the trace, the inputs'
/// fingerprint and, when the rate couldn't be found, why (the entry then values at 0, ADR-0041 note; listed by the Valuation check).
/// </summary>
public sealed record ValuationResult(
    decimal Rate, string? Currency, decimal Value, int Minutes, Guid? CategoryId, Guid? InvoiceCategoryId, IReadOnlyList<TraceStep> Trace, string Fingerprint,
    string? Problem);

/// <summary>
/// Values a Time Entry from its inputs (ADR-0039 §6, ADR-0041 §1; docs/specs/rates-and-valuation.md, "Evaluation"): base from the
/// table and its personal rate, the flat tariff, Category rules, Professional rules (farthest scope first), the maximum hourly
/// rate and the floor at zero; then rate × Billable Time / 60. Decimal arithmetic only; the rate is never rounded.
/// </summary>
public static class ValuationEngine
{
    /// <summary>Changes whenever a fix changes results: a deployment with a new version revalues every Unbilled entry (ADR-0041).</summary>
    public const string Version = "1";

    public static ValuationResult Evaluate(ValuationInput input, RateContext context, ValuationRounding rounding)
    {
        var trace = new List<TraceStep>();
        var seen = new List<string> { $"engine:{Version}", $"rounding:{rounding}", $"input:{input.BilledAsProfessionalId:N}|{input.CategoryId:N}|{input.MatterId:N}|{Months.Text(input.Month)}|{input.BillableMinutes}|{input.Billable}" };
        var month = Months.Start(input.Month);

        if (!context.Matters.TryGetValue(input.MatterId, out var matter))
        {
            return Fail("unknown-matter", null);
        }

        var terms = context.TermsFor(matter.Id, month);
        if (terms is null)
        {
            return Fail("no-rate-terms", null);
        }

        seen.Add($"terms:{terms.Id:N}:{terms.Version}");
        if (!context.Tables.TryGetValue(terms.RateTableId, out var table) || table.VersionFor(month) is not { } version)
        {
            return Fail("no-table-version", table?.Currency);
        }

        var currency = table.Currency;
        if (input.CategoryId is not { } category)
        {
            return Fail("no-category", currency);
        }

        // 1. Base: the Category's rate in the table's version for the month, and the table's personal rate for the Professional.
        var categoryRate = version.RateFor(category);

        // The values used, not the table's version: renaming the table or changing another Category's rate changes nothing here.
        seen.Add($"table:{table.Id:N}:{currency}:{Months.Text(version.EffectiveFrom)}:{categoryRate}");
        trace.Add(new("base", table.Id, table.Version, null, categoryRate ?? 0m, $"{table.Code} {Months.Text(version.EffectiveFrom)}"));
        var problem = categoryRate is null ? "no-rate-for-category" : null;
        var tableRate = categoryRate ?? 0m;
        var personal = tableRate;
        foreach (var rule in InForce(context.RulesOf(RateScope.RateTable, table.Id), RateTarget.Professional, input.BilledAsProfessionalId, month, seen))
        {
            if (Skipped(rule, currency, trace))
            {
                continue;
            }

            var after = Apply(rule, personal, personal);
            trace.Add(new("table-personal-rate", rule.Id, rule.Version, personal, after));
            personal = after;

            // A personal rate on a table without the Category's rate is a rate, as SISJURI's row is (no missing rate then).
            if (categoryRate is null && rule.Adjustment == RateAdjustment.Fixed)
            {
                problem = null;
            }
        }

        // The tariff: the Matter's, or its parent's when it has none (SISJURI, CasoExcessaoProfFA.pas:186-216).
        var tariffTerms = terms;
        if (terms.HourlyTariff == HourlyTariff.None && matter.ParentMatterId is { } parentId && context.TermsFor(parentId, month) is { } parentTerms)
        {
            seen.Add($"parent-terms:{parentTerms.Id:N}:{parentTerms.Version}");
            tariffTerms = parentTerms;
        }

        // Scopes from the farthest: Client, the ancestors from the top while each inherits, the Matter.
        seen.Add($"matter:{matter.Id:N}:{matter.ClientId:N}:{matter.ParentMatterId:N}");
        var scopes = new List<(RateScope Kind, Guid Id)> { (RateScope.Client, matter.ClientId) };
        var chain = new List<Guid>();
        var current = matter;
        while (current.ParentMatterId is { } p && !chain.Contains(p) && chain.Count < 20
               && (context.TermsFor(current.Id, month)?.InheritParentRules ?? false) && context.Matters.TryGetValue(p, out var parent))
        {
            chain.Add(p);
            seen.Add($"inherits:{current.Id:N}:{p:N}:{parent.ClientId:N}:{parent.ParentMatterId:N}");
            current = parent;
        }

        chain.Reverse();
        scopes.AddRange(chain.Select(id => (RateScope.Matter, id)));
        scopes.Add((RateScope.Matter, matter.Id));

        decimal Steps2And3(decimal start, List<TraceStep>? into)
        {
            // 2. The flat tariff replaces the base.
            var v2 = start;
            if (tariffTerms.HourlyTariff == HourlyTariff.Flat && tariffTerms.TariffAmount is { } flat)
            {
                into?.Add(new("flat-tariff", tariffTerms.MatterId, tariffTerms.Version, start, flat));
                v2 = flat;
            }

            // 3. Category rules, farthest first.
            var v3 = v2;
            foreach (var (kind, id) in scopes)
            {
                foreach (var rule in InForce(context.RulesOf(kind, id), RateTarget.Category, category, month, into is null ? null : seen))
                {
                    if (Skipped(rule, currency, into))
                    {
                        continue;
                    }

                    var after = Apply(rule, v3, v2);
                    into?.Add(new("category-rule", rule.Id, rule.Version, v3, after, $"{kind}"));
                    v3 = after;
                }
            }

            return v3;
        }

        var v2 = tariffTerms.HourlyTariff == HourlyTariff.Flat && tariffTerms.TariffAmount is { } f ? f : personal;
        var v3 = Steps2And3(personal, trace);

        // 4. Professional rules, farthest first; "use the Category rate" restarts from step 3 without the personal rate.
        var v4 = v3;
        Guid? invoiceCategory = null;
        foreach (var (kind, id) in scopes)
        {
            foreach (var rule in InForce(context.RulesOf(kind, id), RateTarget.Professional, input.BilledAsProfessionalId, month, seen))
            {
                if (rule.Adjustment == RateAdjustment.UseCategoryRate)
                {
                    var after = Steps2And3(tableRate, null);
                    trace.Add(new("use-category-rate", rule.Id, rule.Version, v4, after, $"{kind}"));
                    v4 = after;
                    invoiceCategory = rule.InvoiceCategoryId ?? invoiceCategory;
                    continue;
                }

                if (Skipped(rule, currency, trace))
                {
                    continue; // a rule that doesn't apply names no Category to print either
                }

                invoiceCategory = rule.InvoiceCategoryId ?? invoiceCategory;
                var applied = Apply(rule, v4, v2);
                trace.Add(new("professional-rule", rule.Id, rule.Version, v4, applied, $"{kind}"));
                v4 = applied;
            }
        }

        // 5. The maximum hourly rate, then the floor at zero.
        if (tariffTerms.HourlyTariff == HourlyTariff.Maximum && tariffTerms.TariffAmount is { } max && v4 > max)
        {
            trace.Add(new("maximum", tariffTerms.MatterId, tariffTerms.Version, v4, max));
            v4 = max;
        }

        if (v4 < 0)
        {
            trace.Add(new("floor", null, null, v4, 0m));
            v4 = 0m;
        }

        // The rate is kept with 10 decimal places, as stored (numeric(28,10)): the value is computed from exactly the stored rate.
        v4 = Money.Round(v4, Money.RawScale);

        // 6. The value, from the stored whole minutes (never from Decimal Hours, ADR-0044 §3).
        var raw = input.Billable ? v4 * input.BillableMinutes / 60m : 0m;
        var value = rounding == ValuationRounding.TwoDecimals ? Money.Round(raw, 2) : Money.Round(raw, Money.RawScale);
        trace.Add(new("value", null, null, v4, value, input.Billable ? $"{input.BillableMinutes} min" : "not billable"));
        return new(v4, currency, value, input.BillableMinutes, category, invoiceCategory, trace, Fingerprint(seen), problem);

        ValuationResult Fail(string code, string? cur)
        {
            trace.Add(new(code));
            return new(0m, cur, 0m, input.BillableMinutes, input.CategoryId, null, trace, Fingerprint(seen.Append($"problem:{code}")), code);
        }
    }

    /// <summary>The rules of one scope for this target that apply this month, in start order (never more than one: no overlaps).</summary>
    private static IEnumerable<RateRule> InForce(IEnumerable<RateRule> rules, RateTarget kind, Guid target, DateOnly month, List<string>? seen)
    {
        foreach (var rule in rules.Where(r => r.TargetKind == kind && r.TargetId == target && r.InForce(month)).OrderBy(r => r.StartMonth).ThenBy(r => r.Id))
        {
            seen?.Add($"rule:{rule.Id:N}:{rule.Version}");
            yield return rule;
        }
    }

    /// <summary>An amount in another currency than the table's doesn't apply (ADR-0039 §4); the trace says so.</summary>
    private static bool Skipped(RateRule rule, string currency, List<TraceStep>? trace)
    {
        if (rule.Currency is null || string.Equals(rule.Currency, currency, StringComparison.Ordinal))
        {
            return false;
        }

        trace?.Add(new("skipped-currency", rule.Id, rule.Version, null, null, rule.Currency));
        return true;
    }

    /// <summary>One adjustment: fixed ignores the value so far; add and percent apply to it (stack) or to the value after the tariff (replace).</summary>
    private static decimal Apply(RateRule rule, decimal current, decimal afterTariff)
    {
        var on = rule.Combine == RateCombine.Replace ? afterTariff : current;
        return rule.Adjustment switch
        {
            RateAdjustment.Fixed => rule.Amount ?? 0m,
            RateAdjustment.AddAmount => on + (rule.Amount ?? 0m),
            RateAdjustment.AddPercent => on + on * (rule.Percent ?? 0m) / 100m,
            _ => current,
        };
    }

    private static string Fingerprint(IEnumerable<string> inputs) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', inputs)))).ToLowerInvariant();

    /// <summary>A rate or amount for a trace's text, invariant.</summary>
    public static string Text(decimal value) => value.ToString("0.##########", CultureInfo.InvariantCulture);
}
