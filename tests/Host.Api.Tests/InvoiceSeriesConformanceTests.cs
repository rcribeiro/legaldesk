using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The numbering rules of docs/specs/invoices.md §3.3: tests/conformance/invoice-series.json (which series an Invoice takes, gapless
/// allocation with reserved ranges and the ceiling), and a property test that allocation never repeats or skips a free number.
/// </summary>
public sealed class InvoiceSeriesConformanceTests
{
    private static readonly JsonNode File = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "conformance", "invoice-series.json")))!;

    public static TheoryData<string> ChooseCases() => [.. File["choose"]!.AsArray().Select(c => (string)c!["name"]!)];

    public static TheoryData<string> AllocateCases() => [.. File["allocate"]!.AsArray().Select(c => (string)c!["name"]!)];

    [Theory]
    [MemberData(nameof(ChooseCases))]
    public void Choose(string name)
    {
        var c = File["choose"]!.AsArray().Single(x => (string)x!["name"]! == name)!;
        var i = c["input"]!;
        var input = new SeriesChoiceInput(
            Enum.Parse<SeriesDocument>((string)i["document"]!), (string)i["currency"]!, (string)i["functionalCurrency"]!, (bool)i["fees"]!, (bool)i["expenses"]!,
            [.. i["kinds"]!.AsArray().Select(k => Enum.Parse<SeriesKind>((string)k!))]);
        var expected = (string?)c["expected"];
        Assert.Equal(expected, InvoiceSeries.Choose(input)?.ToString());
    }

    [Theory]
    [MemberData(nameof(AllocateCases))]
    public void Allocate(string name)
    {
        var c = File["allocate"]!.AsArray().Single(x => (string)x!["name"]! == name)!;
        var i = c["input"]!;
        var reserved = i["reserved"]!.AsArray().Select(r => new NumberRange((long)r![0]!, (long)r[1]!)).ToList();
        var count = (int)i["count"]!;
        var result = InvoiceSeries.Allocate((long)i["next"]!, count, (long?)i["last"], reserved);
        var e = c["expected"]!;
        if ((bool?)e["exhausted"] == true)
        {
            Assert.True(result.Exhausted(count));
        }
        else
        {
            Assert.False(result.Exhausted(count));
            Assert.Equal(e["numbers"]!.AsArray().Select(n => (long)n!), result.Numbers);
        }

        Assert.Equal((long)e["next"]!, result.Numbers.Count == count ? result.Next : (long)i["next"]!);
    }

    /// <summary>Many allocations in a row with random ranges: the numbers taken are exactly the free numbers, in order, none twice.</summary>
    [Fact]
    public void Successive_allocations_take_every_free_number_once()
    {
        var random = new Random(20261203);
        for (var run = 0; run < 200; run++)
        {
            var ranges = new List<NumberRange>();
            for (var r = 0; r < random.Next(0, 6); r++)
            {
                var from = random.Next(1, 300);
                ranges.Add(new(from, from + random.Next(0, 20)));
            }

            var next = (long)random.Next(1, 50);
            var start = InvoiceSeries.Skip(next, [.. ranges.OrderBy(x => x.From)]);
            var taken = new List<long>();
            while (taken.Count < 200)
            {
                var result = InvoiceSeries.Allocate(next, random.Next(0, 7), null, ranges);
                taken.AddRange(result.Numbers);
                next = result.Next;
            }

            var free = Enumerable.Range((int)start, 2000).Select(n => (long)n).Where(n => !ranges.Any(x => x.Contains(n))).Take(taken.Count);
            Assert.Equal(free, taken);
        }
    }

    /// <summary>
    /// SISJURI's bands per office (§6.3; ATU:10562-10790): with foreign currency and expenses both apart the highest band stops below
    /// the foreign-currency expense band (NUMINIFATDESP + NUMINIFATINTER); a start of 0 (SISJURI's NVL default) is a band not used and
    /// gives no ceiling; a band that is on without a start above 1 is a Problem and only the standard series comes over.
    /// </summary>
    [Fact]
    public void Legacy_bands_stop_below_the_foreign_expense_band_and_a_start_of_0_is_a_band_not_used()
    {
        static List<(SeriesKind, long, long?)> Bands(params (string Name, string Value)[] preferences)
        {
            var map = preferences.ToDictionary(p => p.Name, p => ((string?)p.Value, new Dictionary<long, string>()), StringComparer.Ordinal);
            var report = new LegalDesk.Platform.Migration.Contracts.EntityReport();
            var bands = LegalDesk.Modules.Billing.Preload.InvoiceSeriesPreload.Bands(1, map, report);
            return [.. bands.Select(b => (b.Kind, b.First, b.Last)), .. report.Problems.Select(p => (SeriesKind.Standard, -1L, (long?)null))];
        }

        Assert.Equal<(SeriesKind, long, long?)>([(SeriesKind.Standard, 1, 499_999), (SeriesKind.ExpensesOnly, 500_000, 899_999), (SeriesKind.ForeignCurrency, 900_000, 1_399_999)],
            Bands(("DIFNUMFATINTER", "S"), ("NUMINIFATINTER", "900000"), ("DIFNUMFATDESP", "S"), ("NUMINIFATDESP", "500000")));
        // Expenses not apart, its start left at 0: the foreign-currency band is open-ended.
        Assert.Equal<(SeriesKind, long, long?)>([(SeriesKind.Standard, 1, 899_999), (SeriesKind.ForeignCurrency, 900_000, (long?)null)],
            Bands(("DIFNUMFATINTER", "S"), ("NUMINIFATINTER", "900000"), ("DIFNUMFATDESP", "N"), ("NUMINIFATDESP", "0")));
        Assert.Equal<(SeriesKind, long, long?)>([(SeriesKind.Standard, 1, 499_999), (SeriesKind.ExpensesOnly, 500_000, (long?)null)],
            Bands(("DIFNUMFATINTER", "N"), ("NUMINIFATINTER", "0"), ("DIFNUMFATDESP", "S"), ("NUMINIFATDESP", "500000")));
        // Both apart but one start is 0: SISJURI can't tell that band from the standard one; a Problem, the standard series only.
        Assert.Equal<(SeriesKind, long, long?)>([(SeriesKind.Standard, 1, (long?)null), (SeriesKind.Standard, -1, (long?)null)],
            Bands(("DIFNUMFATINTER", "S"), ("NUMINIFATINTER", "900000"), ("DIFNUMFATDESP", "S"), ("NUMINIFATDESP", "0")));
    }

    [Fact]
    public void Month_closing_dates_are_reported_only_when_the_firm_or_an_office_uses_them()
    {
        static bool Uses(string? general, params (long Office, string Value)[] offices) =>
            LegalDesk.Modules.Billing.Preload.InvoiceSeriesPreload.UsesMonthClosing((general, offices.ToDictionary(o => o.Office, o => o.Value)));

        Assert.False(LegalDesk.Modules.Billing.Preload.InvoiceSeriesPreload.UsesMonthClosing(null)); // the preference absent
        Assert.False(Uses(null));
        Assert.False(Uses("N"));
        Assert.False(Uses(" n "));
        Assert.False(Uses(""));
        Assert.True(Uses("S"));
        Assert.True(Uses(" s "));
        Assert.True(Uses("N", (2, "S"))); // one office's exception only
        Assert.False(Uses("N", (2, "N")));
    }
}
