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
}
