using System.Globalization;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// A Payor's share of each line (docs/specs/invoices.md §3.2 "Lines"): tests/conformance/payor-line-shares.json, and a property test that
/// the shares always add up to the Payor's gross for the Matter, whatever the lines and the gross.
/// </summary>
public sealed class PayorLineSharesConformanceTests
{
    private static readonly JsonNode File = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "conformance", "payor-line-shares.json")))!;

    public static TheoryData<string> Cases() => [.. File["cases"]!.AsArray().Select(c => (string)c!["name"]!)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void Case(string name)
    {
        var c = File["cases"]!.AsArray().Single(x => (string)x!["name"]! == name)!;
        var lines = c["lines"]!.AsArray().Select(l => new PayorLineShares.Line(
            Guid.Parse((string)l!["id"]!), DateOnly.Parse((string)l["day"]!, CultureInfo.InvariantCulture), Dec(l["value"]))).ToList();
        var shares = PayorLineShares.Spread(Dec(c["gross"]), lines);
        Assert.Equal(c["expected"]!.AsArray().Select(Dec), shares);
    }

    [Fact]
    public void The_shares_always_add_up_to_the_gross_and_only_the_remainder_line_absorbs_the_rounding()
    {
        var random = new Random(2027);
        for (var run = 0; run < 2_000; run++)
        {
            var count = random.Next(1, 40);
            var lines = Enumerable.Range(0, count).Select(i => new PayorLineShares.Line(
                Guid.NewGuid(), new DateOnly(2026, 10, 1).AddDays(random.Next(30)), random.Next(4) == 0 ? -random.Next(1, 5_000) / 100m : random.Next(0, 500_000) / 100m)).ToList();
            var gross = random.Next(-100_000, 10_000_000) / 100m;
            var shares = PayorLineShares.Spread(gross, lines);
            Assert.Equal(gross, shares.Sum());
            var total = lines.Sum(l => l.Value);
            var remainder = PayorLineShares.RemainderIndex(lines);
            for (var i = 0; i < count; i++)
            {
                if (i != remainder)
                {
                    Assert.Equal(total == 0m ? 0m : Money.Round(gross * lines[i].Value / total), shares[i]);
                }
            }
        }
    }

    [Fact]
    public void A_section_without_lines_has_no_remainder_line() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PayorLineShares.Spread(10m, []));

    private static decimal Dec(JsonNode? node) => decimal.Parse((string)node!, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
}
