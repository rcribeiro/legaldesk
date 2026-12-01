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
        var personalOnly = w.Value(w.Cf, Guid.CreateVersion7(), w.M1);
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
        public readonly Guid Client = Guid.CreateVersion7(), M1 = Guid.CreateVersion7(), M2 = Guid.CreateVersion7(), M3 = Guid.CreateVersion7();
        public readonly RateTable Table = RateTable.Create(new("PAD", "Padrão", true), "BRL", new(2026, 1, 1), "test", Now);
        public readonly List<RateRule> Rules = [];
        private readonly Dictionary<Guid, decimal> _rates = [];
        private readonly Dictionary<Guid, MatterRateTerms> _terms = [];

        public World()
        {
            foreach (var m in new[] { M1, M2, M3 })
            {
                Terms(m);
            }
        }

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
            var matters = new Dictionary<Guid, ValuationMatter>
            {
                [M1] = new(M1, Client, null),
                [M2] = new(M2, Client, null),
                [M3] = new(M3, Client, M1),
            };
            var context = new RateContext(matters, _terms.Values, new Dictionary<Guid, RateTable> { [Table.Id] = Table }, Rules);
            return ValuationEngine.Evaluate(new(professional, category, matter, month ?? Nov, minutes, billable), context, rounding);
        }
    }
}
