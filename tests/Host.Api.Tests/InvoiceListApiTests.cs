using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static LegalDesk.Host.Api.Tests.DraftInvoiceHarness;
using P = LegalDesk.Platform.Identity.Contracts.Permissions;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Plan step 4b-2 (docs/specs/invoices.md §3.4.5): the Pre-bills list's <i>Encaminhadas</i> tab and its bulk issue by filter
/// (<c>counts-changed</c>, <c>nothing-to-issue</c>, one request per 500), the Faturas list (tabs and counts, totals per currency, sorts,
/// filters, visibility, export) and the Invoice page; and the series admin's overlap flag and its lock against two concurrent saves.
/// The clock is fixed at 2027-01-05 (Tuesday) in Brasília. Synthetic data only.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class InvoiceListApiTests(DatabaseFixture database)
{
    [Fact(Timeout = 300_000)]
    [QueryBudget("GET /api/invoices")]
    [QueryBudget("GET /api/invoices/{id}")]
    public async Task Pre_bills_forwarded_for_invoices_are_issued_by_filter_and_listed_with_tabs_totals_sorts_and_filters()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_list");
        var ct = TestContext.Current.CancellationToken;
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1001 }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        var diego = s.As("diego.billing");
        var bruno = s.As("bruno.lawyer");
        await ForwardedAsync(s, diego, ["Ana Fictícia", "Bia Fictícia", "Caio Fictício"], "invoice");

        // The Encaminhadas tab: both forwarded states, with each one's count.
        var forwarded = (await diego.GetFromJsonAsync<JsonObject>("/api/prebills?tab=forwarded", ct))!;
        Assert.Equal((3, 3, 0, 3), ((int)forwarded["counts"]!["forwarded"]!, (int)forwarded["counts"]!["forwardedInvoice"]!,
            (int)forwarded["counts"]!["forwardedDraft"]!, forwarded["items"]!.AsArray().Count));

        // By filter: the count the User saw must still hold; nothing forwarded for drafts; a Lawyer may not issue.
        Assert.Equal("counts-changed", await ConflictAsync(diego, "/api/prebills/issue", new { document = "invoice", filter = new { }, expectedCount = 2 }));
        Assert.Equal("nothing-to-issue", await ConflictAsync(diego, "/api/prebills/issue", new { document = "draft", filter = new { }, expectedCount = 0 }));
        Assert.Equal(HttpStatusCode.Forbidden,
            (await bruno.PostAsJsonAsync("/api/prebills/issue", new { document = "invoice", filter = new { }, expectedCount = 3 }, ct)).StatusCode);
        await PostAsync(diego, "/api/prebills/issue", new { document = "invoice", prebillIds = new[] { Guid.NewGuid() }, filter = new { }, expectedCount = 3 },
            HttpStatusCode.UnprocessableEntity);
        var bulk = await PostAsync(diego, "/api/prebills/issue", new { document = "invoice", filter = new { }, expectedCount = 3 }, HttpStatusCode.Accepted);
        Assert.Equal((1, 3), (bulk["jobIds"]!.AsArray().Count, (int)bulk["total"]!));
        await RunJobsAsync(s);
        var job = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{(string)bulk["jobIds"]![0]!}", ct))!;
        Assert.Equal(3, (int)job["issued"]!);
        var invoiced = (await diego.GetFromJsonAsync<JsonObject>("/api/prebills?tab=invoiced", ct))!;
        Assert.Equal((3, 0, 3), ((int)invoiced["counts"]!["invoiced"]!, (int)invoiced["counts"]!["forwarded"]!, invoiced["items"]!.AsArray().Count));

        // The Faturas list: counts, the totals of the tab per currency, newest first (one day: by id), then by number.
        var list = await GetAsync(diego, "/api/invoices", "GET /api/invoices");
        Assert.Equal((3, 0, 3), ((int)list["counts"]!["issued"]!, (int)list["counts"]!["canceled"]!, (int)list["counts"]!["all"]!));
        var total = list["totals"]!.AsArray().Single()!;
        var items = list["items"]!.AsArray();
        Assert.Equal(("BRL", 3, items.Sum(i => (decimal)i!["net"]!)), ((string)total["currency"]!, (int)total["count"]!, (decimal)total["net"]!));
        Assert.Null(list["next"]);
        Assert.False((bool)list["totalsCapped"]!);
        Assert.Equal([1001L, 1002L, 1003L], await NumbersAsync(diego, "/api/invoices?sort=number"));
        Assert.Equal([1003L, 1002L, 1001L], await NumbersAsync(diego, "/api/invoices?sort=-number"));
        Assert.Equal([1002L, 1003L], await NumbersAsync(diego, "/api/invoices?sort=number&f=number:gte:1002"));
        var first = items.Single(i => (long)i!["number"]! == 1001)!;
        Assert.Equal([1001L], await NumbersAsync(diego, $"/api/invoices?f=clientId:in:{(string)first["client"]!["id"]!}"));
        Assert.Equal(3, (await NumbersAsync(diego, "/api/invoices?f=issueDate:eq:2027-01-05&f=state:in:Issued&f=seriesKind:in:Standard&f=currency:eq:BRL")).Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await diego.GetAsync("/api/invoices?f=payorName:eq:Ana", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await diego.GetAsync("/api/invoices?sort=net", ct)).StatusCode);

        // A canceled Invoice (cancel comes with step 7) moves tabs; the totals follow the tab.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var id = Guid.Parse((string)first["id"]!);
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Invoices.Where(i => i.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(i => i.State, InvoiceState.Canceled), ct);
        }

        var issued = (await diego.GetFromJsonAsync<JsonObject>("/api/invoices?tab=issued", ct))!;
        Assert.Equal((2, 1, 2), ((int)issued["counts"]!["issued"]!, (int)issued["counts"]!["canceled"]!, (int)issued["totals"]![0]!["count"]!));
        Assert.Equal([1001L], await NumbersAsync(diego, "/api/invoices?tab=canceled"));

        // The Invoice page: header, the Payor's Matters, the history.
        var page = await GetAsync(diego, $"/api/invoices/{(string)first["id"]!}", "GET /api/invoices/{id}");
        Assert.Equal((1001L, "Canceled", 1), ((long)page["invoice"]!["number"]!, (string)page["invoice"]!["state"]!, (int)page["matters"]!));
        var matters = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoices/{(string)first["id"]!}/matters", ct))!;
        Assert.Single(matters["items"]!.AsArray());
        var history = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoices/{(string)first["id"]!}/history", ct))!;
        Assert.Contains(history["items"]!.AsArray(), e => (string)e!["kind"]! == "Issued");

        // A Lawyer who is neither the billing attorney nor a reviewer sees none.
        Assert.Equal(0, (int)(await bruno.GetFromJsonAsync<JsonObject>("/api/invoices", ct))!["counts"]!["all"]!);
        Assert.Equal(HttpStatusCode.NotFound, (await bruno.GetAsync($"/api/invoices/{(string)first["id"]!}", ct)).StatusCode);

        // The export: the screen's rows, filters and order.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var source = scope.ServiceProvider.GetServices<IListExportSource>().Single(x => x.Key == "invoices");
            var plan = await source.PrepareAsync("tab=issued&sort=-number", new ExportActor("diego.billing", new HashSet<string> { P.InvoicesView, P.BillingViewAmounts }), ct);
            Assert.Equal(2, plan.Export!.Rows);
            using var stream = new MemoryStream();
            await plan.Export.WriteAsync(stream, null, ListCsvLanguage.Machine, ct);
            var lines = System.Text.Encoding.UTF8.GetString(stream.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.StartsWith("number;", lines[0].TrimStart('﻿'), StringComparison.Ordinal);
            Assert.Equal(["1003", "1002"], lines.Skip(1).Select(l => l.Split(';')[0].Trim('"')));
            var refused = await source.PrepareAsync("f=net:gte:1", new ExportActor("diego.billing", new HashSet<string> { P.InvoicesView }), ct);
            Assert.Equal("field-not-permitted", refused.Problems.Single().Code);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task Overlapping_series_are_flagged_and_two_concurrent_saves_never_both_take_one_range()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_overlap_lock");
        var ct = TestContext.Current.CancellationToken;
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1, lastNumber = 899_999 }, ct)
            .OkAsync(ct, HttpStatusCode.Created);

        // Two open-ended series at once: they overlap each other; the office's rows are locked in the save, so one waits and is refused.
        var a = s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "ForeignCurrency", firstNumber = 900_000 }, ct);
        var b = s.Factory.CreateClient().As("ana.admin", s.Tenant, "tenant-admin", "user").PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "FeesOnly", firstNumber = 950_000 }, ct);
        var answers = await Task.WhenAll(a, b);
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], answers.Select(r => r.StatusCode).Order());
        var refused = answers.Single(r => r.StatusCode == HttpStatusCode.UnprocessableEntity);
        Assert.Equal("series-overlaps", (string)JsonNode.Parse(await refused.Content.ReadAsStringAsync(ct))!["problems"]![0]!["code"]!);

        // A series the Pre-load brought over the Standard range (no screen allows it): both are flagged, the others are not.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            db.InvoiceSeries.Add(InvoiceNumberingSeries.Create(Guid.Parse(s.Office), SeriesDocument.Invoice, SeriesKind.ExpensesOnly, 500_000, 599_999, null, "preload", s.Clock.Now, "sisjuri:test"));
            await db.SaveChangesAsync(ct);
        }

        var series = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/invoice-series", ct))!.Where(x => (string)x!["document"]! == "Invoice")
            .ToDictionary(x => (string)x!["kind"]!, x => (bool)x!["overlaps"]!);
        Assert.True(series["Standard"] && series["ExpensesOnly"]);
        Assert.DoesNotContain(series, x => x.Value && x.Key is not ("Standard" or "ExpensesOnly"));
    }

    [Fact]
    public void Overlapping_pairs_are_per_office_and_invoice_series_only()
    {
        var now = DateTimeOffset.UnixEpoch;
        Guid o1 = Guid.NewGuid(), o2 = Guid.NewGuid();
        InvoiceNumberingSeries Of(Guid office, SeriesDocument document, SeriesKind kind, long first, long? last) =>
            InvoiceNumberingSeries.Create(office, document, kind, first, last, null, "t", now);
        var standard = Of(o1, SeriesDocument.Invoice, SeriesKind.Standard, 1, null); // open-ended
        var foreign = Of(o1, SeriesDocument.Invoice, SeriesKind.ForeignCurrency, 900_000, null);
        var pairs = InvoiceNumberingSeries.Overlapping([
            standard, foreign,
            Of(o1, SeriesDocument.Draft, SeriesKind.Standard, 1, null), // drafts may share numbers
            Of(o2, SeriesDocument.Invoice, SeriesKind.Standard, 1, 10), Of(o2, SeriesDocument.Invoice, SeriesKind.FeesOnly, 11, null), // adjacent
        ]).ToList();
        Assert.Equal([(standard.Id, foreign.Id)], pairs.Select(p => (p.A.Id, p.B.Id)));
    }

    private static async Task<List<long>> NumbersAsync(HttpClient who, string path) =>
        (await who.GetFromJsonAsync<JsonObject>(path, TestContext.Current.CancellationToken))!["items"]!.AsArray().Select(i => (long)i!["number"]!).ToList();
}
