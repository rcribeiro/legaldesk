using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Checks that a Pre-bill's totals are served live everywhere (docs/specs/prebill-review.md §3.1, fix of 2026-12-05).</summary>
internal static class PrebillSummaryChecks
{
    /// <summary>
    /// The Pre-bill's summary, its row on the list and its Pre-bills export agree with the sum of its sections and of its Payors, and with
    /// its totals row through the shared reader, after an edit (the header once kept the totals as generated). Returns the gross.
    /// </summary>
    public static async Task<decimal> AgreesAsync(HttpClient admin, Func<AsyncServiceScope> scopes, Guid prebill, CancellationToken ct)
    {
        var summary = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!;
        var totals = summary["totals"]!;
        var sections = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters?pageSize=100", ct))!["items"]!.AsArray();
        var payors = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/payors?pageSize=100", ct))!["items"]!.AsArray();
        decimal Sum(JsonArray rows, string field) => rows.Sum(r => (decimal)r![field]!);
        Assert.Equal((Sum(sections, "feesGross"), Sum(sections, "discounts"), Sum(sections, "feesNet")),
            ((decimal)totals["feesGross"]!, (decimal)totals["discounts"]!, (decimal)totals["feesNet"]!));
        Assert.Equal((Sum(payors, "gross"), Sum(payors, "discounts"), Sum(payors, "net")),
            ((decimal)totals["feesGross"]!, (decimal)totals["discounts"]!, (decimal)totals["feesNet"]!));
        Assert.Equal(((int)sections.Sum(r => (int)r!["lines"]!), (int)sections.Sum(r => (int)r!["minutes"]!)), ((int)summary["lines"]!, (int)summary["minutes"]!));

        var row = (await admin.GetFromJsonAsync<JsonObject>("/api/prebills?pageSize=100", ct))!["items"]!.AsArray().Single(r => (string)r!["id"]! == prebill.ToString())!;
        Assert.Equal(((decimal)totals["feesNet"]!, (decimal)totals["total"]!, (int)summary["lines"]!, (int)summary["minutes"]!),
            ((decimal)row["feesNet"]!, (decimal)row["total"]!, (int)row["lines"]!, (int)row["minutes"]!));
        var number = (long)summary["number"]!;
        var csv = (await admin.ExportStringAsync("prebills", "", ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r').Split(';')).ToList();
        int Column(string key) => Array.IndexOf(csv[0], ExportClient.H(key));
        var exported = csv.Skip(1).Single(c => c[Column("number")].Trim('"') == number.ToString(CultureInfo.InvariantCulture));
        decimal Cell(string key) => decimal.Parse(exported[Column(key)].Trim('"'), CultureInfo.InvariantCulture);
        Assert.Equal(((decimal)totals["feesGross"]!, (decimal)totals["feesNet"]!, (decimal)totals["total"]!), (Cell("fees_gross"), Cell("fees_net"), Cell("total")));

        await using var scope = scopes();
        var live = await scope.ServiceProvider.GetRequiredService<PrebillLiveTotals>().GetAsync(prebill, ct);
        Assert.Equal(PrebillLiveTotals.Amounts(live), new PrebillTotals((decimal)totals["feesGross"]!, (decimal)totals["discounts"]!, (decimal)totals["feesNet"]!,
            (decimal)totals["expenses"]!, (decimal)totals["total"]!));
        return (decimal)totals["feesGross"]!;
    }
}
