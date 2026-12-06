using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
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

    [Fact(Timeout = 300_000)]
    public async Task Bulk_issue_by_filter_refuses_above_its_limit_splits_into_requests_with_their_jobs_and_skips_what_a_second_issue_meanwhile_finds_pending()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_bulk_chunks");
        var ct = TestContext.Current.CancellationToken;
        // The bounds lowered for the test (5,000 and 500 in production): four Pre-bills reach both.
        var limits = s.Factory.Services.GetRequiredService<InvoiceLimits>();
        (limits.BulkIssueMax, limits.BulkIssueChunk) = (3, 2);
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1001 }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        var diego = s.As("diego.billing");
        var prebills = await ForwardedAsync(s, diego, ["Ana Fictícia", "Bia Fictícia", "Caio Fictício", "Davi Fictício"], "invoice");
        var body = new { document = "invoice", filter = new { }, expectedCount = 4 };

        // Above the limit: refused, nothing written.
        var tooMany = await PostAsync(diego, "/api/prebills/issue", body, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("too-many", (string)tooMany["problems"]![0]!["code"]!);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<BillingDbContext>().IssueRequests.CountAsync(ct));
        }

        // Within it: requests of two, each Pre-bill in exactly one, numbered from 1 within its request, each request with its job.
        limits.BulkIssueMax = 4;
        var bulk = await PostAsync(diego, "/api/prebills/issue", body, HttpStatusCode.Accepted);
        var requests = bulk["jobIds"]!.AsArray().Select(j => Guid.Parse((string)j!)).ToList();
        Assert.Equal((2, 4), (requests.Count, (int)bulk["total"]!));
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var units = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().IssueRequestUnits.AsNoTracking()
                .Where(u => requests.Contains(u.RequestId)).ToListAsync(ct);
            Assert.Equal(prebills.Order(), units.Select(u => u.PrebillId).Order());
            Assert.All(units.GroupBy(u => u.RequestId), g => Assert.Equal([1, 2], g.Select(u => u.Seq).Order()));
            var queue = scope.ServiceProvider.GetRequiredService<IJobQueue>();
            foreach (var request in requests)
            {
                Assert.True(await queue.ActiveForSubjectAsync(DraftInvoiceIssuer.Kind, request, ct));
            }
        }

        // The same filter again while they wait: every Pre-bill is pending elsewhere, so each unit is refused already-issuing at once (as
        // the check announces) and nothing is issued twice.
        var again = (await PostAsync(diego, "/api/prebills/issue", body, HttpStatusCode.Accepted))["jobIds"]!.AsArray().Select(j => Guid.Parse((string)j!)).ToList();
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var units = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().IssueRequestUnits.AsNoTracking()
                .Where(u => again.Contains(u.RequestId)).Select(u => new { u.Outcome, u.Code }).ToListAsync(ct);
            Assert.Equal(4, units.Count);
            Assert.All(units, u => Assert.Equal((IssueUnitOutcome.Refused, "already-issuing"), (u.Outcome, u.Code)));
        }

        await RunJobsAsync(s);
        var issued = 0;
        foreach (var request in requests)
        {
            issued += (int)(await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{request}", ct))!["issued"]!;
        }

        Assert.Equal(4, issued);
        Assert.Equal([1001L, 1002L, 1003L, 1004L], await NumbersAsync(diego, "/api/invoices?sort=number"));
        Assert.Equal("nothing-to-issue", await ConflictAsync(diego, "/api/prebills/issue", body));
    }

    [Fact(Timeout = 300_000)]
    [QueryBudget("GET /api/invoices")]
    [QueryBudget("GET /api/invoices/{id}")]
    public async Task Invoices_page_by_keyset_on_every_sort_are_seen_by_their_billing_attorney_and_reviewer_and_cap_their_counts()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_keyset");
        var ct = TestContext.Current.CancellationToken;
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1001 }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        var diego = s.As("diego.billing");
        var bruno = s.As("bruno.lawyer");
        await ForwardedAsync(s, diego, ["Ana Fictícia", "Bia Fictícia", "Caio Fictício"], "invoice");
        await PostAsync(diego, "/api/prebills/issue", new { document = "invoice", filter = new { }, expectedCount = 3 }, HttpStatusCode.Accepted);
        await RunJobsAsync(s);
        var three = (await diego.GetFromJsonAsync<JsonObject>("/api/invoices?sort=number", ct))!["items"]!.AsArray();
        Guid IdOf(int i) => Guid.Parse((string)three[i]!["id"]!);

        // Bruno: a Professional, holding the Lawyer Profile (no review) and the Sócio revisor one (reviews his matters); Lawyer active.
        var category = await Id(s.Admin.PostAsJsonAsync("/api/professional-categories", new { code = "AD", name = "Advogado" }, ct), ct);
        var person = await Id(s.Admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Bruno Fictício", taxId = NextCpf() }, ct), ct);
        var brunoPro = Guid.Parse(await Id(s.Admin.PostAsJsonAsync("/api/professionals", new
        {
            personId = person,
            initials = "BF",
            startedOn = "2024-01-02",
            login = "bruno.lawyer",
            period = new { officeId = s.Office, practiceGroupId = await StaffReferences.PracticeGroupAsync(s.Admin), categoryId = category, partner = false, dailyHours = 8m },
        }, ct), ct));
        var profiles = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        string ProfileId(string key) => (string)profiles.Single(p => (string?)p!["builtInKey"] == key)!["id"]!;
        await WorkGroupTeam.GiveAsync(s.Admin, [BuiltInProfiles.Lawyer, BuiltInProfiles.Partner], ["bruno.lawyer"], ct);
        await bruno.PutAsJsonAsync("/api/me/active-profile", new { profileId = ProfileId(BuiltInProfiles.Lawyer) }, ct).OkAsync(ct);

        // He is the billing attorney of the first Invoice and a Section Reviewer of the second's Pre-bill; 57 more Invoices like the
        // first (his too), all issued the same day (the id breaks every tie), due on three days, numbered 2001-2057.
        var (id0, id1) = (IdOf(0), IdOf(1));
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await db.Invoices.Where(i => i.Id == id0).ExecuteUpdateAsync(u => u.SetProperty(i => i.BillingAttorneyId, (Guid?)brunoPro), ct);
            var second = await db.Invoices.AsNoTracking().Where(i => i.Id == id1).Select(i => i.PrebillId).SingleAsync(ct);
            db.PrebillReviewers.Add(PrebillReviewer.Of(second, 1, brunoPro));
            for (var n = 1; n <= 57; n++)
            {
                var copy = await db.Invoices.AsNoTracking().SingleAsync(i => i.Id == id0, ct);
                var entry = db.Invoices.Add(copy);
                entry.Property(i => i.Id).CurrentValue = Guid.NewGuid();
                entry.Property(i => i.Number).CurrentValue = 2000L + n;
                entry.Property(i => i.PayorPosition).CurrentValue = 100 + n;
                entry.Property(i => i.DueDate).CurrentValue = copy.DueDate.AddDays(n % 3);
            }

            await db.SaveChangesAsync(ct);
        }

        // Pages of 25 on every sort: each Invoice once, none missing, in the sort's order.
        foreach (var (sort, key) in new (string, string)[]
        {
            ("-issueDate", "issueDate"), ("issueDate", "issueDate"), ("number", "number"), ("-number", "number"), ("dueDate", "dueDate"), ("-dueDate", "dueDate"),
        })
        {
            var rows = await WalkAsync(diego, $"/api/invoices?sort={sort}&pageSize=25");
            Assert.Equal(60, rows.Count);
            Assert.Equal(60, rows.Select(r => (string)r["id"]!).Distinct().Count());
            var keys = rows.Select(r => r[key]!.ToString()).ToList();
            var ordered = key == "number" ? keys.OrderBy(long.Parse).ToList() : keys.Order(StringComparer.Ordinal).ToList();
            Assert.Equal(sort.StartsWith('-') ? Enumerable.Reverse(ordered) : ordered, keys);
        }

        // Measured with billing attorneys on the page and a User who sees only his own (the budgets' worst case).
        var his = await GetAsync(bruno, "/api/invoices", "GET /api/invoices");
        Assert.Equal(58, (int)his["counts"]!["all"]!);
        await GetAsync(bruno, $"/api/invoices/{IdOf(0)}", "GET /api/invoices/{id}");
        Assert.Equal(58, (await WalkAsync(bruno, "/api/invoices?pageSize=25")).Count);
        foreach (var path in new[] { "", "/matters", "/history" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await bruno.GetAsync($"/api/invoices/{IdOf(1)}{path}", ct)).StatusCode);
        }

        // As Sócio revisor he also sees the Invoices of the Pre-bills he reviews; never the third.
        await bruno.PutAsJsonAsync("/api/me/active-profile", new { profileId = ProfileId(BuiltInProfiles.Partner) }, ct).OkAsync(ct);
        Assert.Equal(59, (int)(await bruno.GetFromJsonAsync<JsonObject>("/api/invoices", ct))!["counts"]!["all"]!);
        foreach (var path in new[] { "", "/matters", "/history" })
        {
            Assert.Equal(HttpStatusCode.OK, (await bruno.GetAsync($"/api/invoices/{IdOf(1)}{path}", ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await bruno.GetAsync($"/api/invoices/{IdOf(2)}{path}", ct)).StatusCode);
        }

        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var source = scope.ServiceProvider.GetServices<IListExportSource>().Single(x => x.Key == "invoices");
            Assert.Equal(59, (await source.PrepareAsync("", new ExportActor("bruno.lawyer", new HashSet<string> { P.PrebillsReviewOwn }), ct)).Export!.Rows);
            Assert.Equal(58, (await source.PrepareAsync("", new ExportActor("bruno.lawyer", new HashSet<string>()), ct)).Export!.Rows);
        }

        // Counts read at most CountMaxRows + 1 Invoices: above it they are "at least" and the totals wait for a filter.
        s.Factory.Services.GetRequiredService<InvoiceLimits>().CountMaxRows = 50;
        var capped = (await diego.GetFromJsonAsync<JsonObject>("/api/invoices", ct))!;
        Assert.Equal((true, 50, true), ((bool)capped["counts"]!["atLeast"]!, (int)capped["counts"]!["all"]!, (bool)capped["totalsCapped"]!));
        Assert.Null(capped["totals"]);
        var narrowed = (await diego.GetFromJsonAsync<JsonObject>("/api/invoices?f=number:lte:1003", ct))!;
        Assert.Equal((false, 3, false), ((bool)narrowed["counts"]!["atLeast"]!, (int)narrowed["counts"]!["all"]!, (bool)narrowed["totalsCapped"]!));
        var total = narrowed["totals"]!.AsArray().Single()!;
        Assert.Equal((decimal)total["gross"]! - (decimal)total["discounts"]!, (decimal)total["net"]!);

        // A User who may issue Invoices but not see Pre-bills: every Invoice; no forwarded Pre-bill, so nothing to issue by filter.
        await ForwardedAsync(s, diego, ["Duda Fictícia"], "invoice");
        var custom = await s.Admin.PostAsJsonAsync("/api/access/profiles", new { name = "Só emitir faturas", permissions = new[] { "invoices.issue" } }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        await s.Admin.PutAsJsonAsync("/api/access/users/gabi.paralegal/profiles",
            new { version = await WorkGroupTeam.VersionAsync(s.Admin, "gabi.paralegal", ct), profileIds = new[] { (string)custom["id"]! } }, ct).OkAsync(ct);
        var gabi = s.As("gabi.paralegal");
        Assert.Equal(1, (int)(await diego.GetFromJsonAsync<JsonObject>("/api/prebills?tab=forwarded", ct))!["counts"]!["forwardedInvoice"]!);
        var hers = (await gabi.GetFromJsonAsync<JsonObject>("/api/prebills?tab=forwarded", ct))!;
        Assert.Equal((0, 0), ((int)hers["counts"]!["forwardedInvoice"]!, hers["items"]!.AsArray().Count));
        Assert.Equal("nothing-to-issue", await ConflictAsync(gabi, "/api/prebills/issue", new { document = "invoice", filter = new { }, expectedCount = 1 }));
        s.Factory.Services.GetRequiredService<InvoiceLimits>().CountMaxRows = 50_000;
        Assert.Equal(60, (int)(await gabi.GetFromJsonAsync<JsonObject>("/api/invoices", ct))!["counts"]!["all"]!);
    }

    /// <summary>Every row of a list, page after page by its keyset cursor.</summary>
    private static async Task<List<JsonObject>> WalkAsync(HttpClient who, string path)
    {
        var rows = new List<JsonObject>();
        string? after = null;
        for (var pages = 0; pages < 20; pages++)
        {
            var page = (await who.GetFromJsonAsync<JsonObject>(after is null ? path : $"{path}&after={Uri.EscapeDataString(after)}", TestContext.Current.CancellationToken))!;
            rows.AddRange(page["items"]!.AsArray().Select(i => i!.AsObject()));
            after = (string?)page["next"];
            if (after is null)
            {
                return rows;
            }
        }

        Assert.Fail($"{path}: more than 20 pages.");
        return rows;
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
