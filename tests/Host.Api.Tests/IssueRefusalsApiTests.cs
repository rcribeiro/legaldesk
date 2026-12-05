using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.TestSupport;
using static LegalDesk.Host.Api.Tests.DraftInvoiceHarness;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The eyeball test of 2026-12-05 (docs/specs/invoices.md §3.4.5 "Known refusals"): a Payor billed from an office with no active Invoice
/// series is named before the click — on the Pre-bill's issue panel (its offices and their series), in the issue dialog (the office
/// missing a series, each Payor's office) and in the bulk issue's check (count, office and the Pre-bills to open) — and the issue job
/// then refuses it <c>no-series</c>, never reporting it issued. The Pre-bills list filters and sorts by number. Synthetic data only.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class IssueRefusalsApiTests(DatabaseFixture database)
{
    [Fact(Timeout = 240_000)]
    public async Task A_payor_office_without_an_invoice_series_is_named_before_the_issue_and_refused_by_it()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_refusals");
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        // The office has a Draft and an Invoice series; the second office only a Draft series.
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1 }, ct).OkAsync(ct, HttpStatusCode.Created);
        var second = await SecondOfficeAsync(s, 1);
        var arrangement = await PayorsArrangementAsync(s, "Caso Dois Escritórios", [(s.ClientPerson, 60m, null), (s.HoldingPerson, 40m, second)]);
        var prebill = (await GenerateAsync(s, [arrangement]))[0];
        await ConcludeAllAsync(s, prebill);

        // Revisada: the panel lists both offices, the second with a Draft series and no Invoice series.
        var offices = (await IssueViewAsync(diego, prebill))["offices"]!.AsArray();
        Assert.Equal(2, offices.Count);
        var other = offices.Single(o => (string)o!["officeId"]! == second.ToString())!;
        Assert.Equal(("TST-OF2", true, false, 1), ((string)other["office"]!["code"]!, (bool)other["draftSeries"]!, (bool)other["invoiceSeries"]!, (int)other["payors"]!));
        Assert.True((bool)offices.Single(o => (string)o!["officeId"]! == s.Office)!["invoiceSeries"]!);

        await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill), document = "invoice" }, HttpStatusCode.OK);

        // The dialog names the office without a series and each Payor's office.
        var preview = await PostAsync(diego, $"/api/prebills/{prebill}/issue/preview", new { }, HttpStatusCode.OK);
        Assert.Contains("no-series", preview["problems"]!.AsArray().Select(p => (string)p!));
        Assert.Equal(["TST-OF2"], preview["missingSeries"]!.AsArray().Select(o => (string)o!["code"]!));
        Assert.Equal("TST-OF2", (string)preview["payors"]![1]!["office"]!["code"]!);

        // The bulk check counts it as refused, with the office and the Pre-bill to open.
        var number = (long)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["number"]!;
        var check = await PostAsync(diego, "/api/prebills/issue/check", new { document = "invoice", filter = new { } }, HttpStatusCode.OK);
        Assert.Equal((1, 0), ((int)check["total"]!, (int)check["willIssue"]!));
        var refusal = check["refusals"]!.AsArray().Single()!;
        Assert.Equal(("no-series", 1, "TST-OF2", number), ((string)refusal["code"]!, (int)refusal["count"]!, (string)refusal["office"]!["code"]!, (long)refusal["prebills"]![0]!["number"]!));

        // The issue by filter is queued, and its job refuses the Pre-bill no-series: nothing is reported issued.
        var queued = await PostAsync(diego, "/api/prebills/issue", new { document = "invoice", filter = new { }, expectedCount = 1 }, HttpStatusCode.Accepted);
        await RunJobsAsync(s);
        var job = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{queued["jobIds"]![0]}", ct))!;
        Assert.Equal(("Done", 0, 1), ((string)job["state"]!, (int)job["issued"]!, (int)job["refused"]!));
        Assert.Equal(("Refused", "no-series", number), ((string)job["units"]![0]!["outcome"]!, (string)job["units"]![0]!["code"]!, (long)job["units"]![0]!["prebillNumber"]!));
        Assert.Equal("ForwardedInvoice", (string)(await IssueViewAsync(diego, prebill))["state"]!);
    }

    [Fact(Timeout = 240_000)]
    public async Task The_pre_bills_list_filters_and_sorts_by_number()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_list_number");
        var ct = TestContext.Current.CancellationToken;
        var ids = await GenerateAsync(s, [await OnePayorArrangementAsync(s, "Ana Fictícia"), await OnePayorArrangementAsync(s, "Beto Fictício"),
            await OnePayorArrangementAsync(s, "Caio Fictício")]);
        var numbers = new List<long>();
        foreach (var id in ids)
        {
            numbers.Add((long)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}", ct))!["number"]!);
        }

        numbers.Sort();
        async Task<List<long>> ListAsync(string query) =>
            [.. (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills?state=InReview&{query}", ct))!["items"]!.AsArray().Select(r => (long)r!["number"]!)];

        Assert.Equal([numbers[1]], await ListAsync($"f=number:eq:{numbers[1]}"));
        Assert.Equal([numbers[1], numbers[2]], await ListAsync($"f=number:between:{numbers[1]},{numbers[2]}&sort=number"));
        Assert.Equal([numbers[2], numbers[1], numbers[0]], await ListAsync("sort=-number"));

        // An unknown operator or sort key is refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.GetAsync("/api/prebills?f=number:contains:9", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.GetAsync("/api/prebills?sort=client", ct)).StatusCode);
    }
}
