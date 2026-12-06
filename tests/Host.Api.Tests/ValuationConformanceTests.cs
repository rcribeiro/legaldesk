using System.Globalization;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Runs tests/conformance/valuation.json (SISJURI's <c>fat_fn_calculavalorhora_CAD</c> cases) and the Spec's Acceptance Examples 1
/// to 9 and 13 against the pure valuation engine (ADR-0039 §6, ADR-0041 §1). No database.
/// </summary>
public sealed class ValuationConformanceTests
{
    private static readonly JsonNode File = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "conformance", "valuation.json")))!;
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Nov = new(2026, 11, 1);

    public static TheoryData<string> RateCases() => [.. File["rates"]!.AsArray().Select(c => (string)c!["name"]!)];

    public static TheoryData<string> ValueCases() => [.. File["values"]!.AsArray().Select(c => (string)c!["name"]!)];

    [Theory]
    [MemberData(nameof(RateCases))]
    public void The_rate_is_SISJURIs(string name)
    {
        var c = File["rates"]!.AsArray().Single(x => (string)x!["name"]! == name)!;
        var w = new World();
        w.Rate(w.Sr, (decimal)c["category"]!);
        if ((decimal)c["personal"]! != (decimal)c["category"]!)
        {
            w.Rule(RateScope.RateTable, w.Table.Id, RateTarget.Professional, w.Cf, RateAdjustment.Fixed, amount: (decimal)c["personal"]!);
        }

        if ((string?)c["tariff"] is { } tariff)
        {
            w.Terms(w.M1, tariff == "F" ? HourlyTariff.Flat : HourlyTariff.Maximum, (decimal)c["tariffAmount"]!);
        }

        if ((string?)c["categoryRule"] is { } categoryRule)
        {
            var (adjustment, amount, percent) = Legacy(categoryRule, (decimal)c["categoryValue"]!);
            w.Rule(RateScope.Matter, w.M1, RateTarget.Category, w.Sr, adjustment, amount, percent, RateCombine.Replace);
        }

        if ((string?)c["professionalRule"] is { } professionalRule)
        {
            var (adjustment, amount, percent) = Legacy(professionalRule, (decimal?)c["professionalValue"] ?? 0m);
            w.Rule(RateScope.Matter, w.M1, RateTarget.Professional, w.Cf, adjustment, amount, percent,
                (string?)c["cumulative"] == "S" ? RateCombine.Stack : RateCombine.Replace);
        }

        Assert.Equal((decimal)c["expected"]!, w.Value(w.Cf, w.Sr, w.M1).Rate);
    }

    [Theory]
    [MemberData(nameof(ValueCases))]
    public void The_value_is_the_rate_times_Billable_Time_rounded_by_the_one_rule(string name)
    {
        var c = File["values"]!.AsArray().Single(x => (string)x!["name"]! == name)!;
        var w = new World();
        w.Rate(w.Sr, (decimal)c["rate"]!);
        var result = w.Value(w.Cf, w.Sr, w.M1, (int)c["minutes"]!, Enum.Parse<ValuationRounding>((string)c["rounding"]!), (bool?)c["billable"] ?? true);
        Assert.Equal(decimal.Parse((string)c["expected"]!, CultureInfo.InvariantCulture), result.Value);
    }

    [Fact]
    public void Acceptance_examples_1_to_8()
    {
        var w = new World();
        w.Rate(w.Sr, 600m);
        w.Rate(w.Adv, 400m);
        w.Rate(w.Est, 150m);
        var personal = w.Rule(RateScope.RateTable, w.Table.Id, RateTarget.Professional, w.Cf, RateAdjustment.Fixed, amount: 650m);

        // 1. Base and the personal rate, traced.
        Assert.Equal(400m, w.Value(w.Bf, w.Adv, w.M1).Rate);
        var cf = w.Value(w.Cf, w.Sr, w.M1);
        Assert.Equal(650m, cf.Rate);
        Assert.Contains(cf.Trace, s => s.Step == "table-personal-rate" && s.SourceId == personal.Id && s.Before == 600m && s.After == 650m);

        // 2. Client rule ADV −10% stack from 2026-11: November 360, October 400.
        w.Rule(RateScope.Client, w.Client, RateTarget.Category, w.Adv, RateAdjustment.AddPercent, percent: -10m);
        Assert.Equal(360m, w.Value(w.Bf, w.Adv, w.M1).Rate);
        Assert.Equal(360m, w.Value(w.Bf, w.Adv, w.M2).Rate);
        Assert.Equal(400m, w.Value(w.Bf, w.Adv, w.M1, month: new(2026, 10, 1)).Rate);

        // 3. Replace vs stack on M1.
        var m1Rule = w.Rule(RateScope.Matter, w.M1, RateTarget.Category, w.Adv, RateAdjustment.AddAmount, amount: 50m, combine: RateCombine.Replace);
        Assert.Equal(450m, w.Value(w.Bf, w.Adv, w.M1).Rate);
        Assert.Equal(360m, w.Value(w.Bf, w.Adv, w.M2).Rate);

        // 4. M3 inherits M1's rules; without inheritance only the Client's.
        Assert.Equal(450m, w.Value(w.Bf, w.Adv, w.M3).Rate);
        w.Terms(w.M3, inherit: false);
        Assert.Equal(360m, w.Value(w.Bf, w.Adv, w.M3).Rate);
        w.Rules.Remove(m1Rule);
        w.Rule(RateScope.Matter, w.M1, RateTarget.Category, w.Adv, RateAdjustment.AddAmount, amount: 50m, combine: RateCombine.Stack);
        Assert.Equal(410m, w.Value(w.Bf, w.Adv, w.M1).Rate);

        // 7. Tariffs on M2 (with the Client rule −10%): flat 500 → 450; maximum 380 → 360 stays (below); maximum 300 → 300.
        w.Terms(w.M2, HourlyTariff.Flat, 500m);
        Assert.Equal(450m, w.Value(w.Bf, w.Adv, w.M2).Rate);
        w.Terms(w.M2, HourlyTariff.Maximum, 300m);
        Assert.Equal(300m, w.Value(w.Bf, w.Adv, w.M2).Rate);

        // 8. Floor.
        w.Terms(w.M2);
        w.Rule(RateScope.Matter, w.M2, RateTarget.Category, w.Adv, RateAdjustment.AddAmount, amount: -500m);
        Assert.Equal(0m, w.Value(w.Bf, w.Adv, w.M2).Rate);
    }

    [Fact]
    public void Acceptance_examples_5_6_and_13()
    {
        var w = new World();
        w.Rate(w.Sr, 600m);
        w.Rate(w.Adv, 400m);
        w.Rate(w.Est, 150m);
        w.Rule(RateScope.RateTable, w.Table.Id, RateTarget.Professional, w.Cf, RateAdjustment.Fixed, amount: 650m);

        // 6. A legacy rule C printing EST: CF values at SR's 600, prints EST.
        var c = w.Rule(RateScope.Matter, w.M1, RateTarget.Professional, w.Cf, RateAdjustment.UseCategoryRate, invoiceCategory: w.Est);
        var six = w.Value(w.Cf, w.Sr, w.M1);
        Assert.Equal((600m, w.Est), (six.Rate, six.InvoiceCategoryId));
        w.Rules.Remove(c);

        // 5. SR fixed 700 on M1 and a CF +10%: stack 770, replace 715; CF fixed 680; CF "use the Category rate" 700.
        w.Rule(RateScope.Matter, w.M1, RateTarget.Category, w.Sr, RateAdjustment.Fixed, amount: 700m);
        var cfRule = w.Rule(RateScope.Matter, w.M1, RateTarget.Professional, w.Cf, RateAdjustment.AddPercent, percent: 10m, combine: RateCombine.Stack);
        Assert.Equal(770m, w.Value(w.Cf, w.Sr, w.M1).Rate);
        w.Rules.Remove(cfRule);
        cfRule = w.Rule(RateScope.Matter, w.M1, RateTarget.Professional, w.Cf, RateAdjustment.AddPercent, percent: 10m, combine: RateCombine.Replace);
        Assert.Equal(715m, w.Value(w.Cf, w.Sr, w.M1).Rate);
        w.Rules.Remove(cfRule);
        cfRule = w.Rule(RateScope.Matter, w.M1, RateTarget.Professional, w.Cf, RateAdjustment.Fixed, amount: 680m);
        Assert.Equal(680m, w.Value(w.Cf, w.Sr, w.M1).Rate);
        w.Rules.Remove(cfRule);
        w.Rule(RateScope.Matter, w.M1, RateTarget.Professional, w.Cf, RateAdjustment.UseCategoryRate);
        Assert.Equal(700m, w.Value(w.Cf, w.Sr, w.M1).Rate);

        // 13. An M2 ADV fixed USD 100 doesn't apply and the trace says so.
        var usd = w.Rule(RateScope.Matter, w.M2, RateTarget.Category, w.Adv, RateAdjustment.Fixed, amount: 100m, currency: "USD");
        var thirteen = w.Value(w.Bf, w.Adv, w.M2);
        Assert.Equal(400m, thirteen.Rate);
        Assert.Contains(thirteen.Trace, s => s.Step == "skipped-currency" && s.SourceId == usd.Id);

        // A Professional rule in another currency doesn't apply, so it prints no Category either.
        w.Rule(RateScope.Matter, w.M2, RateTarget.Professional, w.Bf, RateAdjustment.Fixed, amount: 90m, invoiceCategory: w.Est, currency: "USD");
        Assert.Null(w.Value(w.Bf, w.Adv, w.M2).InvoiceCategoryId);

        // A personal rate on a table without the Category's rate is a rate: no problem named.
        var personalOnly = w.Value(w.Cf, Guid.CreateVersion7(), w.M2);
        Assert.Equal((650m, (string?)null), (personalOnly.Rate, personalOnly.Problem));

        // No rate for the Category: value 0, with the problem named.
        var none = w.Value(w.Bf, Guid.CreateVersion7(), w.M1);
        Assert.Equal((0m, 0m, "no-rate-for-category"), (none.Rate, none.Value, none.Problem));
    }

    [Fact]
    public void The_fingerprint_changes_with_any_input_and_only_then()
    {
        var w = new World();
        w.Rate(w.Adv, 400m);
        var first = w.Value(w.Bf, w.Adv, w.M1).Fingerprint;
        Assert.Equal(first, w.Value(w.Bf, w.Adv, w.M1).Fingerprint);
        Assert.NotEqual(first, w.Value(w.Bf, w.Adv, w.M1, minutes: 70).Fingerprint);
        w.Rule(RateScope.Client, w.Client, RateTarget.Category, w.Adv, RateAdjustment.AddPercent, percent: 0m);
        Assert.NotEqual(first, w.Value(w.Bf, w.Adv, w.M1).Fingerprint); // a new rule in scope, even with no effect
    }

    /// <summary>A Matter's terms in force in a month are the latest row starting in or before it (the row starting in the month included).</summary>
    [Fact]
    public void The_terms_in_force_are_the_latest_starting_in_or_before_the_month()
    {
        var w = new World();
        w.Rate(w.Adv, 400m);
        w.TermsFrom(w.M2, Nov, HourlyTariff.Flat, 500m);
        w.TermsFrom(w.M2, new(2026, 12, 1), HourlyTariff.Flat, 900m);
        Assert.Equal(400m, w.Value(w.Bf, w.Adv, w.M2, month: new(2026, 10, 1)).Rate);
        var november = w.Value(w.Bf, w.Adv, w.M2, month: new(2026, 11, 20));
        Assert.Equal((500m, (string?)null), (november.Rate, november.Problem));
        Assert.Equal(900m, w.Value(w.Bf, w.Adv, w.M2, month: new(2026, 12, 1)).Rate);
        Assert.Equal(900m, w.Value(w.Bf, w.Adv, w.M2, month: new(2027, 3, 1)).Rate);
    }

    /// <summary>The tariff is the Matter's own; only a Matter without one takes its Parent Matter's (SISJURI CasoExcessaoProfFA.pas:186-216).</summary>
    [Fact]
    public void A_Matter_without_a_tariff_takes_its_parents_and_its_own_wins()
    {
        var w = new World();
        w.Rate(w.Adv, 400m);
        w.Terms(w.M1, HourlyTariff.Flat, 500m);
        Assert.Equal(500m, w.Value(w.Bf, w.Adv, w.M3).Rate);
        Assert.Equal(400m, w.Value(w.Bf, w.Adv, w.M2).Rate);
        w.Terms(w.M3, HourlyTariff.Flat, 300m);
        Assert.Equal(300m, w.Value(w.Bf, w.Adv, w.M3).Rate);
        w.Terms(w.M3, HourlyTariff.Maximum, 350m);
        Assert.Equal(350m, w.Value(w.Bf, w.Adv, w.M3).Rate);
    }

    /// <summary>Inherited rules apply from the farthest ancestor down: M1's fixed 100, then M3's +10 on it, for M4 (M1 › M3 › M4).</summary>
    [Fact]
    public void Inherited_rules_apply_from_the_farthest_ancestor()
    {
        var w = new World();
        w.Rate(w.Adv, 400m);
        w.Rule(RateScope.Matter, w.M1, RateTarget.Category, w.Adv, RateAdjustment.Fixed, amount: 100m);
        w.Rule(RateScope.Matter, w.M3, RateTarget.Category, w.Adv, RateAdjustment.AddAmount, amount: 10m, combine: RateCombine.Stack);
        Assert.Equal(110m, w.Value(w.Bf, w.Adv, w.M4).Rate);
    }

    /// <summary>The Category to print comes from the nearest Professional rule that names one; a nearer rule naming none keeps the farther one's.</summary>
    [Fact]
    public void The_Category_to_print_comes_from_the_nearest_rule_that_names_one()
    {
        var w = new World();
        w.Rate(w.Sr, 600m);
        w.Rate(w.Adv, 400m);
        w.Rule(RateScope.Client, w.Client, RateTarget.Professional, w.Bf, RateAdjustment.AddAmount, amount: 0m, combine: RateCombine.Stack, invoiceCategory: w.Est);
        var near = w.Rule(RateScope.Matter, w.M1, RateTarget.Professional, w.Bf, RateAdjustment.AddAmount, amount: 10m, combine: RateCombine.Stack, invoiceCategory: w.Sr);
        Assert.Equal((410m, (Guid?)w.Sr), (w.Value(w.Bf, w.Adv, w.M1).Rate, w.Value(w.Bf, w.Adv, w.M1).InvoiceCategoryId));
        w.Rules.Remove(near);
        w.Rule(RateScope.Matter, w.M1, RateTarget.Professional, w.Bf, RateAdjustment.AddAmount, amount: 10m, combine: RateCombine.Stack);
        Assert.Equal((410m, (Guid?)w.Est), (w.Value(w.Bf, w.Adv, w.M1).Rate, w.Value(w.Bf, w.Adv, w.M1).InvoiceCategoryId));

        // The same with "use the Category rate" rules, which restart from the table's rate and are traced as such, not as an adjustment.
        var u = new World();
        u.Rate(u.Adv, 400m);
        u.Rule(RateScope.RateTable, u.Table.Id, RateTarget.Professional, u.Bf, RateAdjustment.Fixed, amount: 650m);
        u.Rule(RateScope.Client, u.Client, RateTarget.Professional, u.Bf, RateAdjustment.UseCategoryRate, invoiceCategory: u.Est);
        var nearUse = u.Rule(RateScope.Matter, u.M1, RateTarget.Professional, u.Bf, RateAdjustment.UseCategoryRate, invoiceCategory: u.Sr);
        var used = u.Value(u.Bf, u.Adv, u.M1);
        Assert.Equal((400m, (Guid?)u.Sr), (used.Rate, used.InvoiceCategoryId));
        Assert.Equal(["base", "table-personal-rate", "use-category-rate", "use-category-rate", "value"], used.Trace.Select(t => t.Step));
        u.Rules.Remove(nearUse);
        u.Rule(RateScope.Matter, u.M1, RateTarget.Professional, u.Bf, RateAdjustment.UseCategoryRate);
        Assert.Equal((400m, (Guid?)u.Est), (u.Value(u.Bf, u.Adv, u.M1).Rate, u.Value(u.Bf, u.Adv, u.M1).InvoiceCategoryId));
    }

    /// <summary>A personal rate other than a fixed amount, on a table without the Category's rate, is no rate: the problem stays named.</summary>
    [Fact]
    public void Only_a_fixed_personal_rate_stands_for_a_missing_Category_rate()
    {
        var w = new World();
        w.Rate(w.Adv, 400m);
        w.Rule(RateScope.RateTable, w.Table.Id, RateTarget.Professional, w.Cf, RateAdjustment.AddPercent, percent: 10m);
        var missing = w.Value(w.Cf, Guid.CreateVersion7(), w.M1);
        Assert.Equal((0m, "no-rate-for-category"), (missing.Rate, missing.Problem));
        var found = w.Value(w.Cf, w.Adv, w.M1);
        Assert.Equal((440m, (string?)null), (found.Rate, found.Problem));
    }

    /// <summary>A personal rate in another currency than the table's doesn't apply (ADR-0039 §4); a valuation that can't start says why.</summary>
    [Fact]
    public void A_personal_rate_in_another_currency_does_not_apply_and_a_failure_is_traced()
    {
        var w = new World();
        w.Rate(w.Adv, 400m);
        w.Rule(RateScope.RateTable, w.Table.Id, RateTarget.Professional, w.Bf, RateAdjustment.Fixed, amount: 999m, currency: "USD");
        var result = w.Value(w.Bf, w.Adv, w.M1);
        Assert.Equal((400m, (string?)null), (result.Rate, result.Problem));
        Assert.Equal(["base", "skipped-currency", "value"], result.Trace.Select(t => t.Step));

        var unknown = w.Value(w.Bf, w.Adv, Guid.CreateVersion7());
        Assert.Equal((0m, 0m, "unknown-matter"), (unknown.Rate, unknown.Value, unknown.Problem));
        Assert.Equal(["unknown-matter"], unknown.Trace.Select(t => t.Step));
    }

    /// <summary>The Valuation Trace (glossary) lists every step with the rate before and after, in order, down to the value.</summary>
    [Fact]
    public void The_trace_lists_every_step_in_order()
    {
        var w = new World();
        w.Rate(w.Adv, 400m);
        w.Terms(w.M1, HourlyTariff.Maximum, 380m);
        w.Rule(RateScope.Client, w.Client, RateTarget.Category, w.Adv, RateAdjustment.AddPercent, percent: 10m, combine: RateCombine.Stack);
        w.Rule(RateScope.Matter, w.M1, RateTarget.Professional, w.Bf, RateAdjustment.AddAmount, amount: 20m, combine: RateCombine.Stack);
        Assert.Equal<(string, decimal?, decimal?, string?)>(
            [("base", null, 400m, "PAD 2026-01"), ("category-rule", 400m, 440m, "Client"), ("professional-rule", 440m, 460m, "Matter"),
             ("maximum", 460m, 380m, null), ("value", 380m, 570.00m, "90 min")],
            w.Value(w.Bf, w.Adv, w.M1, minutes: 90).Trace.Select(t => (t.Step, t.Before, t.After, t.Detail)));

        w.Rule(RateScope.Matter, w.M2, RateTarget.Category, w.Adv, RateAdjustment.AddAmount, amount: -500m, combine: RateCombine.Stack);
        Assert.Equal<(string, decimal?, decimal?, string?)>(
            [("base", null, 400m, "PAD 2026-01"), ("category-rule", 400m, 440m, "Client"), ("category-rule", 440m, -60m, "Matter"),
             ("floor", -60m, 0m, null), ("value", 0m, 0m, "not billable")],
            w.Value(w.Bf, w.Adv, w.M2, billable: false).Trace.Select(t => (t.Step, t.Before, t.After, t.Detail)));

        // A Category with no rate in the table shows a base of 0.
        Assert.Equal(("base", (decimal?)0m), w.Value(w.Bf, Guid.CreateVersion7(), w.M2).Trace.Select(t => (t.Step, t.After)).First());
    }

    /// <summary>The fingerprint (ADR-0041) changes with the Matter's terms, the table's rate used, the Matter's Client and its ancestors'.</summary>
    [Fact]
    public void The_fingerprint_follows_the_terms_the_table_rate_and_the_Matter_hierarchy()
    {
        var w = new World();
        w.Rate(w.Adv, 400m);
        var first = w.Value(w.Bf, w.Adv, w.M2).Fingerprint;
        w.Terms(w.M2); // new terms, same values
        var renewed = w.Value(w.Bf, w.Adv, w.M2).Fingerprint;
        Assert.NotEqual(first, renewed);
        w.Rate(w.Sr, 600m); // another Category's rate: the rate used is the same
        Assert.Equal(renewed, w.Value(w.Bf, w.Adv, w.M2).Fingerprint);
        w.Rate(w.Adv, 410m);
        Assert.NotEqual(renewed, w.Value(w.Bf, w.Adv, w.M2).Fingerprint);

        var own = w.Value(w.Bf, w.Adv, w.M2).Fingerprint;
        w.Matters[w.M2] = (Guid.CreateVersion7(), null); // another Client, with no rules
        Assert.NotEqual(own, w.Value(w.Bf, w.Adv, w.M2).Fingerprint);

        var inherited = w.Value(w.Bf, w.Adv, w.M3).Fingerprint;
        w.Matters[w.M1] = (Guid.CreateVersion7(), null); // M3 inherits from M1, whose Client changed
        Assert.NotEqual(inherited, w.Value(w.Bf, w.Adv, w.M3).Fingerprint);
    }

    private static (RateAdjustment, decimal?, decimal?) Legacy(string rule, decimal value) => rule switch
    {
        "F" => (RateAdjustment.Fixed, value, null),
        "V" => (RateAdjustment.AddAmount, value, null),
        "P" => (RateAdjustment.AddPercent, null, value),
        _ => (RateAdjustment.UseCategoryRate, null, null),
    };

    /// <summary>The Spec's Acceptance Examples setting: table PAD (BRL), Categories SR, ADV, EST; BF and CF; M1, M2, M3 child of M1.</summary>
    private sealed class World
    {
        public readonly Guid Sr = Guid.CreateVersion7(), Adv = Guid.CreateVersion7(), Est = Guid.CreateVersion7();
        public readonly Guid Bf = Guid.CreateVersion7(), Cf = Guid.CreateVersion7();
        public readonly Guid Client = Guid.CreateVersion7(), M1 = Guid.CreateVersion7(), M2 = Guid.CreateVersion7(), M3 = Guid.CreateVersion7(), M4 = Guid.CreateVersion7();
        public readonly RateTable Table = RateTable.Create(new("PAD", "Padrão", true), "BRL", new(2026, 1, 1), "test", Now);
        public readonly List<RateRule> Rules = [];

        /// <summary>Each Matter's Client and Parent Matter: M3 is M1's child, M4 is M3's.</summary>
        public readonly Dictionary<Guid, (Guid Client, Guid? Parent)> Matters = [];

        /// <summary>Later rows of a Matter's terms, each in force from its month (<see cref="TermsFrom"/>).</summary>
        private readonly List<MatterRateTerms> _history = [];
        private readonly Dictionary<Guid, decimal> _rates = [];
        private readonly Dictionary<Guid, MatterRateTerms> _terms = [];

        public World()
        {
            Matters[M1] = (Client, null);
            Matters[M2] = (Client, null);
            Matters[M3] = (Client, M1);
            Matters[M4] = (Client, M3);
            foreach (var m in Matters.Keys)
            {
                Terms(m);
            }
        }

        public void TermsFrom(Guid matter, DateOnly from, HourlyTariff tariff, decimal? amount) =>
            _history.Add(MatterRateTerms.Create(matter, new(from, Table.Id, tariff, amount, true), "test", Now));

        public void Rate(Guid category, decimal rate)
        {
            _rates[category] = rate;
            Table.SetVersion(new(2026, 1, 1), [.. _rates.Select(r => new CategoryRate(r.Key, r.Value))], "test", Now);
        }

        public void Terms(Guid matter, HourlyTariff tariff = HourlyTariff.None, decimal? amount = null, bool inherit = true) =>
            _terms[matter] = MatterRateTerms.Create(matter, new(new(2026, 1, 1), Table.Id, tariff, amount, inherit), "test", Now);

        public RateRule Rule(RateScope scope, Guid scopeId, RateTarget target, Guid targetId, RateAdjustment adjustment, decimal? amount = null,
            decimal? percent = null, RateCombine? combine = null, Guid? invoiceCategory = null, string currency = "BRL")
        {
            var rule = RateRule.Create(new(scope, scopeId, target, targetId, adjustment, amount, percent, currency, combine, invoiceCategory, Nov, null, null), "test", Now);
            Rules.Add(rule);
            return rule;
        }

        public ValuationResult Value(Guid professional, Guid category, Guid matter, int minutes = 60, ValuationRounding rounding = ValuationRounding.TwoDecimals,
            bool billable = true, DateOnly? month = null)
        {
            var matters = Matters.ToDictionary(m => m.Key, m => new ValuationMatter(m.Key, m.Value.Client, m.Value.Parent));
            var context = new RateContext(matters, [.. _terms.Values, .. _history], new Dictionary<Guid, RateTable> { [Table.Id] = Table }, Rules);
            return ValuationEngine.Evaluate(new(professional, category, matter, month ?? Nov, minutes, billable), context, rounding);
        }
    }
}
