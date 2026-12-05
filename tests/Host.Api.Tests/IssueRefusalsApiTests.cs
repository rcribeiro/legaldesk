using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Infrastructure;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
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
        // Newest first is the only order by generation time (the list's keyset); ascending is refused, not ignored.
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.GetAsync("/api/prebills?sort=generatedAt", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Admin.GetAsync("/api/prebills?sort=-generatedAt", ct)).StatusCode);
    }

    /// <summary>
    /// The owner's issue of 2026-12-05 sat queued for an hour while the worker was down, the screen said <i>Emitindo</i>, and a second
    /// click queued two more requests. A queued issue now says since when and whether a worker visits the queue (its heartbeat), the
    /// list says <i>na fila</i> rather than issuing, and a second issue of the same Pre-bill is refused until the first ends.
    /// </summary>
    [Fact(Timeout = 240_000)]
    [QueryBudget("GET /api/prebills/{id}/issue")]
    [QueryBudget("GET /api/prebills/{id}/issue (issue pending)")]
    public async Task A_queued_issue_says_whether_a_worker_takes_it_and_a_second_click_queues_nothing()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_queued");
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var prebill = (await ForwardedAsync(s, diego, ["Dora Fictícia"]))[0];
        // No worker stamped a heartbeat (the test host runs none; earlier runs' rows are cleared: this test alone writes the table).
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenancyDbContext>().WorkerBeats.ExecuteDeleteAsync(ct);
        }

        var requestId = await IssueAsync(diego, prebill);

        // Queued and no worker ever stamped a heartbeat: the view says so, the request too (when asked: a screen asks once per tick).
        var view = await GetAsync(diego, $"/api/prebills/{prebill}/issue", "GET /api/prebills/{id}/issue (issue pending)");
        Assert.Equal(("Queued", "Pending"), ((string)view["lastIssue"]!["requestState"]!, (string)view["lastIssue"]!["outcome"]!));
        Assert.NotNull(view["lastIssue"]!["requestedAt"]);
        Assert.Equal((false, null), ((bool)view["worker"]!["responding"]!, (string?)view["worker"]!["seenAt"]));
        var request = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{requestId}?worker=true", ct))!;
        Assert.Equal(("Queued", false), ((string)request["state"]!, (bool)request["worker"]!["responding"]!));
        Assert.Null((await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{requestId}", ct))!["worker"]);

        // The list says it waits in the queue, not that it is being issued.
        var number = (long)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["number"]!;
        var row = (await diego.GetFromJsonAsync<JsonObject>($"/api/prebills?tab=forwarded&f=number:eq:{number}", ct))!["items"]![0]!;
        Assert.Equal(("ForwardedDraft", "Queued"), ((string)row["state"]!, (string)row["issue"]!["state"]!));

        // A second click is refused while the first waits: one request, never a second one queued.
        var version = (int)view["version"]!;
        Assert.Equal("already-issuing", await ConflictAsync(diego, $"/api/prebills/{prebill}/issue", new { version, document = "draft" }));

        // A worker's job loop stamps its row (twice: an update the second time): the heartbeat says one responds; it then issues, and
        // nothing waits any more.
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var heartbeat = scope.ServiceProvider.GetRequiredService<IWorkerHeartbeat>();
            await heartbeat.StampAsync("test-worker:1", ct);
            await heartbeat.StampAsync("test-worker:1", ct);
            await heartbeat.ForgetGoneAsync(ct);
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<TenancyDbContext>().WorkerBeats.CountAsync(ct));
        }

        Assert.True((bool)(await IssueViewAsync(diego, prebill))["worker"]!["responding"]!);
        await RunJobsAsync(s);
        view = await GetAsync(diego, $"/api/prebills/{prebill}/issue", "GET /api/prebills/{id}/issue");
        Assert.Equal(("DraftIssued", null), ((string)view["state"]!, view["worker"]));
        row = (await diego.GetFromJsonAsync<JsonObject>($"/api/prebills?state=DraftIssued&f=number:eq:{number}", ct))!["items"]![0]!;
        Assert.Null(row["issue"]);
    }

    /// <summary>
    /// The bulk issue and its check agree (review of #337): a Pre-bill another issue still has pending is announced refused
    /// <c>already-issuing</c> by the check, and the issue by filter then skips it the same way, a unit refused at once, while it issues
    /// the others; it is never a refusal of the whole filter.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task The_bulk_issue_skips_a_pre_bill_already_being_issued_as_its_check_announced()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_bulk_busy");
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var prebills = await ForwardedAsync(s, diego, ["Eva Fictícia", "Fábio Fictício"]);
        var busy = prebills[0];
        await IssueAsync(diego, busy); // queued, not run: still pending
        var busyNumber = (long)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{busy}", ct))!["number"]!;

        var check = await PostAsync(diego, "/api/prebills/issue/check", new { document = "draft", filter = new { } }, HttpStatusCode.OK);
        Assert.Equal((2, 1), ((int)check["total"]!, (int)check["willIssue"]!));
        var refusal = check["refusals"]!.AsArray().Single()!;
        Assert.Equal(("already-issuing", 1, busyNumber), ((string)refusal["code"]!, (int)refusal["count"]!, (long)refusal["prebills"]![0]!["number"]!));

        var queued = await PostAsync(diego, "/api/prebills/issue", new { document = "draft", filter = new { }, expectedCount = 2 }, HttpStatusCode.Accepted);
        var request = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{queued["jobIds"]![0]}", ct))!;
        var skipped = request["units"]!.AsArray().Single(u => (long)u!["prebillNumber"]! == busyNumber)!;
        Assert.Equal(("Refused", "already-issuing"), ((string)skipped["outcome"]!, (string)skipped["code"]!));

        // Both requests run: the first issues the busy Pre-bill, the bulk one issues the other; the skipped unit stays refused.
        await RunJobsAsync(s);
        request = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{queued["jobIds"]![0]}", ct))!;
        Assert.Equal(("Done", 1, 1), ((string)request["state"]!, (int)request["issued"]!, (int)request["refused"]!));
        foreach (var p in prebills)
        {
            Assert.Equal("DraftIssued", (string)(await IssueViewAsync(diego, p))["state"]!);
        }
    }

    /// <summary>
    /// The list and the bulk issue's check at the bulk limit (review of #337): 5,000 forwarded Pre-bills (one generated, the rest copied
    /// by SQL), one of them with a queued issue. The list's first page, a later page and the order by number, and the check over the
    /// 5,000, each run a fixed number of statements whatever the count (one read with semi-joins, no IN lists of ids).
    /// </summary>
    [Fact(Timeout = 300_000)]
    [QueryBudget("GET /api/prebills (Encaminhadas, first page)")]
    [QueryBudget("GET /api/prebills (Encaminhadas, a later page)")]
    [QueryBudget("GET /api/prebills (Encaminhadas, sort=number)")]
    [QueryBudget("POST /api/prebills/issue/check (5,000 Pre-bills)")]
    public async Task The_list_and_the_bulk_check_stay_within_budget_at_5000_forwarded_pre_bills()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_issue_scale");
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var original = (await ForwardedAsync(s, diego, ["Gil Fictício"]))[0];
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var type = db.Model.FindEntityType(typeof(Prebill))!;
            var table = StoreObjectIdentifier.Table(type.GetTableName()!, type.GetSchema());
            string Column(string property) => type.FindProperty(property)!.GetColumnName(table)!;
            var oracle = db.IsOracle();
            var columns = type.GetProperties().Select(p => p.GetColumnName(table)!).ToList();
            var values = columns.Select(c =>
                c == Column(nameof(Prebill.Id)) ? (oracle ? "SYS_GUID()" : "gen_random_uuid()")
                : c == Column(nameof(Prebill.Number)) ? $"p.\"{c}\" + 1000000 + g.n"
                : c == Column(nameof(Prebill.BatchUnitId)) ? "NULL"
                : $"p.\"{c}\"");
            var series = oracle ? "(SELECT LEVEL AS n FROM DUAL CONNECT BY LEVEL <= 4999) g" : "generate_series(1, 4999) AS g(n)";
            var tableName = oracle ? type.GetTableName()!.ToUpperInvariant() : type.GetTableName()!;
            // Column names from the model, no user input: the clone is test data only.
            var sql = $"INSERT INTO {tableName} ({string.Join(", ", columns.Select(c => $"\"{c}\""))}) SELECT {string.Join(", ", values)} FROM {tableName} p CROSS JOIN {series} WHERE p.\"{Column(nameof(Prebill.Id))}\" = {{0}}";
            var copied = await db.Database.ExecuteSqlRawAsync(sql, [original], ct);
            Assert.Equal(4999, copied);
        }

        await IssueAsync(diego, original); // queued: a row of the list shows it, and the check refuses it already-issuing

        var first = await GetAsync(diego, "/api/prebills?tab=forwarded&pageSize=100", "GET /api/prebills (Encaminhadas, first page)");
        Assert.Equal(100, first["items"]!.AsArray().Count);
        var later = await GetAsync(diego, $"/api/prebills?tab=forwarded&pageSize=100&after={Uri.EscapeDataString((string)first["next"]!)}", "GET /api/prebills (Encaminhadas, a later page)");
        Assert.Equal(100, later["items"]!.AsArray().Count);
        var byNumber = await GetAsync(diego, "/api/prebills?tab=forwarded&pageSize=100&sort=number", "GET /api/prebills (Encaminhadas, sort=number)");
        Assert.Equal(original.ToString(), (string)byNumber["items"]![0]!["id"]!);
        Assert.Equal("Queued", (string)byNumber["items"]![0]!["issue"]!["state"]!);

        var check = await PostAsync(diego, "/api/prebills/issue/check", new { document = "draft", filter = new { } }, HttpStatusCode.OK, "POST /api/prebills/issue/check (5,000 Pre-bills)");
        Assert.Equal((5000, 4999), ((int)check["total"]!, (int)check["willIssue"]!));
        Assert.Equal(("already-issuing", 1), ((string)check["refusals"]![0]!["code"]!, (int)check["refusals"]![0]!["count"]!));
    }
}
