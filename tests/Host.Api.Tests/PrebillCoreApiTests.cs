using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Pre-bill core and the minimal Pre-bill Batch (docs/specs/prebill-emission.md §3.1-3.4, §3.7, §3.10-3.12; plan step 5) with a
/// test generator in place of emission (plan step 7): a unit per arrangement on the worker queue, items linked and locked, never
/// twice, cancel releasing them, a concurrent edit retried, a technical failure isolated, Billing Issues raised and resolved by a
/// re-process, overlapping batches, Permissions and the amount gate. Synthetic data only: Ana (ana.admin, Administrador), Fábio
/// (fabio.billing, Faturista), Carla (carla.partner, Sócio revisor), Bruno (bruno.lawyer, Advogado).
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class PrebillCoreApiTests(DatabaseFixture database)
{
    [Fact]
    public void Routing_intersects_each_coverage_row_with_the_period()
    {
        var m1 = Guid.NewGuid();
        var m2 = Guid.NewGuid();
        var arrangement = Guid.NewGuid();
        var now = DateTimeOffset.UnixEpoch;
        var rows = new[]
        {
            BillingCoverage.Create(arrangement, m1, ItemKind.Fees, new(2026, 1, 1), new DateOnly(2026, 10, 1), "t", now),
            BillingCoverage.Create(arrangement, m2, ItemKind.Fees, new(2026, 11, 1), null, "t", now),
            BillingCoverage.Create(arrangement, m2, ItemKind.Expenses, new(2026, 1, 1), null, "t", now),
        };
        var ranges = PrebillRouting.Ranges(rows, ItemKind.Fees, null, new DateOnly(2026, 11, 30));
        Assert.Equal(2, ranges.Count);
        Assert.Contains(new MatterDays(m1, new DateOnly(2026, 1, 1), new DateOnly(2026, 10, 31)), ranges);
        Assert.Contains(new MatterDays(m2, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), ranges);
        Assert.Equal([new MatterDays(m2, new DateOnly(2026, 11, 15), new DateOnly(2026, 11, 30))],
            PrebillRouting.Ranges(rows, ItemKind.Fees, new DateOnly(2026, 11, 15), new DateOnly(2026, 11, 30)));
    }

    [Fact]
    public async Task A_batch_generates_one_prebill_per_arrangement_locks_its_entries_never_twice_and_cancel_releases_them()
    {
        var s = await StartAsync("pb_core");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var m1 = await MatterAsync(s, "11.222.333/0001-81", "Consultoria Fictícia", ct);
        var m2 = await MatterAsync(s, "45.997.418/0001-53", "Contencioso Fictício", ct);
        var first = new List<string>();
        foreach (var day in new[] { "2026-10-03", "2026-10-04", "2026-10-05" })
        {
            first.Add(await EntryAsync(s, m1.MatterId, day, 60, ct));
        }

        await EntryAsync(s, m2.MatterId, "2026-10-10", 90, ct);
        var nextMonth = await EntryAsync(s, m1.MatterId, "2026-11-02", 30, ct);

        // Permissions (spec §3.12): Bruno lists only the Pre-bills he reviews (none: prebill-review §3.2) and starts no batches.
        Assert.Empty((await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/prebills", ct))!["items"]!.AsArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.PostAsJsonAsync("/api/prebill-batches", new { all = true, feesTo = "2026-10-31" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await s.Fabio.PostAsJsonAsync("/api/prebill-batches", new { feesTo = "2026-10-31" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await s.Fabio.PostAsJsonAsync("/api/prebill-batches", new { all = true, feesTo = "2026-10-31", itemKinds = new[] { "Expenses" } }, ct)).StatusCode);

        // One batch for everything up to 31/10: one unit and one Pre-bill per arrangement; November's entry stays out.
        var batch = await StartBatchAsync(s.Fabio, new { all = true, feesTo = "2026-10-31" }, ct, key: "nov-1");
        Assert.Equal((string)batch["id"]!, (string)(await StartBatchAsync(s.Fabio, new { all = true, feesTo = "2026-10-31" }, ct, key: "nov-1"))["id"]!); // same Idempotency-Key
        await s.RunJobsAsync();
        var done = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch["id"]}", ct))!;
        Assert.Equal("Finished", (string)done["state"]!);
        Assert.Equal(2, (int)done["outcomes"]!["Generated"]!);
        Assert.Equal(4, (int)done["weightDone"]!);

        var list = (await s.Admin.GetFromJsonAsync<JsonObject>("/api/prebills", ct))!; // the Administrator sees amounts
        Assert.Equal((2, 0, 2), ((int)list["counts"]!["inReview"]!, (int)list["counts"]!["canceled"]!, (int)list["counts"]!["all"]!));
        var p1 = list["items"]!.AsArray().Single(p => (string)p!["client"]!["id"]! == m1.ClientId)!;
        Assert.Equal((1, 3, 180), ((int)p1["matters"]!, (int)p1["lines"]!, (int)p1["minutes"]!));
        Assert.Equal(300.00m, (decimal)p1["total"]!);
        var p1Id = (string)p1["id"]!;
        var page = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{p1Id}", ct))!;
        Assert.Equal("InReview", (string)page["state"]!);
        var sections = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{p1Id}/matters", ct))!["items"]!.AsArray();
        Assert.Equal(300.00m, (decimal)sections[0]!["feesGross"]!);
        Assert.Equal(m1.MatterId, (string)sections[0]!["matterId"]!);

        // Lines by keyset, two per page: three lines, then no next page.
        var lines = await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebills/{p1Id}/lines?pageSize=2", ct);
        Assert.Equal(2, lines!["items"]!.AsArray().Count);
        var rest = await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebills/{p1Id}/lines?pageSize=2&after={lines["next"]}", ct);
        Assert.Single(rest!["items"]!.AsArray());
        Assert.Null(rest["next"]);
        Assert.Equal(first.Order(), lines["items"]!.AsArray().Concat(rest["items"]!.AsArray()).Select(l => (string)l!["sourceId"]!).Order());

        // The entries are on the Pre-bill and locked; November's is not.
        var locked = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/time-entries/{first[0]}", ct))!;
        Assert.True((bool)locked["locked"]!);
        Assert.False((bool)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/time-entries/{nextMonth}", ct))!["locked"]!);
        var edit = await s.Admin.PutAsJsonAsync($"/api/time-entries/{first[0]}", EntryBody(s, m1.MatterId, "2026-10-03", 45, (int)locked["version"]!), ct);
        Assert.Contains("entry-locked", await edit.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // The unit's job running again (a worker that died after the commit) changes nothing (ADR-0047 §4).
        var unit = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch["id"]}/units", ct))!["items"]!.AsArray().First()!;
        await s.RunUnitAgainAsync(Guid.Parse((string)unit["id"]!));
        Assert.Equal(2, (int)(await s.Fabio.GetFromJsonAsync<JsonObject>("/api/prebills", ct))!["counts"]!["all"]!);

        // Example 13: two more October entries on M1; a batch for M1's arrangement bills only them, P1 unchanged.
        var later = new[] { await EntryAsync(s, m1.MatterId, "2026-10-20", 60, ct), await EntryAsync(s, m1.MatterId, "2026-10-21", 60, ct) };
        await StartBatchAsync(s.Fabio, new { arrangementIds = new[] { m1.ArrangementId }, feesTo = "2026-10-31" }, ct);
        await s.RunJobsAsync();
        var mine = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={m1.ArrangementId}", ct))!["items"]!.AsArray();
        Assert.Equal(2, mine.Count);
        var p2 = mine.Single(p => (string)p!["id"]! != p1Id)!;
        Assert.Equal(2, (int)p2["lines"]!);
        Assert.Equal(3, (int)(await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebills/{p1Id}", ct))!["lines"]!);

        // Example 14 and the Permissions of cancel: Carla sees but can't cancel; a reason is required; a stale version is refused.
        var p2Id = (string)p2["id"]!;
        Assert.Equal(HttpStatusCode.OK, (await s.Carla.GetAsync($"/api/prebills/{p2Id}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Carla.PostAsJsonAsync($"/api/prebills/{p2Id}/cancel", new { version = 1, reason = "Não" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await s.Fabio.PostAsJsonAsync($"/api/prebills/{p2Id}/cancel", new { version = 1, reason = " " }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Fabio.PostAsJsonAsync($"/api/prebills/{p2Id}/cancel", new { version = 7, reason = "Gerada com período errado" }, ct)).StatusCode);
        var canceled = await s.Fabio.PostAsJsonAsync($"/api/prebills/{p2Id}/cancel", new { version = 1, reason = "Gerada com período errado" }, ct).OkAsync(ct);
        Assert.Equal(("Canceled", "fabio.billing", 2), ((string)canceled["state"]!, (string)canceled["canceledBy"]!, (int)canceled["version"]!));
        Assert.Equal(HttpStatusCode.Conflict, (await s.Fabio.PostAsJsonAsync($"/api/prebills/{p2Id}/cancel", new { version = 2, reason = "De novo" }, ct)).StatusCode);
        foreach (var id in later)
        {
            Assert.False((bool)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/time-entries/{id}", ct))!["locked"]!);
        }

        var history = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebills/{p2Id}/history", ct))!["items"]!.AsArray(); // newest first
        Assert.Equal(["Canceled", "Generated"], history.Select(e => (string)e!["kind"]!));
        Assert.Equal("Gerada com período errado", (string)history[0]!["reason"]!);
        var newest = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebills/{p2Id}/history?pageSize=1", ct))!;
        Assert.Equal("Canceled", (string)newest["items"]![0]!["kind"]!);
        var second = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebills/{p2Id}/history?pageSize=1&after={newest["next"]}", ct))!;
        Assert.Equal(("Generated", null), ((string)second["items"]![0]!["kind"]!, (string?)second["next"]));

        // The next batch puts the released entries on a new Pre-bill.
        await StartBatchAsync(s.Fabio, new { clientIds = new[] { m1.ClientId }, feesTo = "2026-10-31" }, ct);
        await s.RunJobsAsync();
        var inReview = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={m1.ArrangementId}&state=InReview", ct))!["items"]!.AsArray();
        Assert.Equal(2, inReview.Count);
        Assert.Contains(inReview, p => (int)p!["lines"]! == 2 && (string)p["id"]! != p2Id);
    }

    [Fact]
    public async Task Amounts_need_billing_view_amounts()
    {
        var s = await StartAsync("pb_amounts");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var m1 = await MatterAsync(s, "11.222.333/0001-81", "Consultoria Fictícia", ct);
        await EntryAsync(s, m1.MatterId, "2026-10-03", 60, ct);
        await StartBatchAsync(s.Fabio, new { all = true, feesTo = "2026-10-31" }, ct);
        await s.RunJobsAsync();

        // Example 17: a Profile with prebills.view and without billing.view-amounts (Bruno's, given prebills.view here) sees minutes
        // and Matters, no money (spec §3.11).
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var identity = scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Identity.Infrastructure.IdentityDbContext>();
            var profile = Guid.Parse((string)(await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/me/access", ct))!["activeProfile"]!["id"]!);
            var sql = identity.Database.ProviderName?.Contains("Oracle", StringComparison.Ordinal) == true
                ? "INSERT INTO PROFILE_PERMISSION (PROFILE_ID, PERMISSION) VALUES ({0}, 'prebills.view')"
                : "INSERT INTO profile_permission (profile_id, permission) VALUES ({0}, 'prebills.view')";
            await identity.Database.ExecuteSqlRawAsync(sql, [profile], ct);
            // A Tenant Admin's change moves the access generation on (ADR-0036 §3, as built): the cached access is read again.
            await identity.Database.ExecuteSqlRawAsync("UPDATE access_generation SET generation = generation + 1", ct);
        }

        var row = (await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/prebills", ct))!["items"]![0]!;
        Assert.Equal(60, (int)row["minutes"]!);
        Assert.Null(row["total"]);
        Assert.Equal(100.00m, (decimal)(await s.Admin.GetFromJsonAsync<JsonObject>("/api/prebills", ct))!["items"]![0]!["total"]!);
        var page = (await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}", ct))!;
        // The snapshot by allow-list: shares are terms, the fixed fee is an amount (not listed, so never shown). The summary leaves
        // the Payors to their own pages (prebill-review §3.14).
        Assert.Null(page["snapshot"]!["payors"]);
        Assert.Equal(1, (int)page["payors"]!);
        Assert.Equal(100m, (decimal)page["topPayors"]![0]!["share"]!);
        Assert.Null(page["topPayors"]![0]!["net"]);
        var payors = (await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/payors", ct))!["items"]!.AsArray();
        Assert.Equal((100m, (string?)null), ((decimal)payors[0]!["share"]!, (string?)payors[0]!["gross"]));
        Assert.Equal(100m, (decimal)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/payors/1", ct))!["terms"]!["share"]!);
        // Sorting by amount would tell amounts: refused without them.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await s.Lawyer.GetAsync($"/api/prebills/{row["id"]}/payors?sort=net", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await s.Lawyer.GetAsync($"/api/prebills/{row["id"]}/matters?sort=net", ct)).StatusCode);
        Assert.Null(page["snapshot"]!["fixedFee"]);
        Assert.Equal(5000, (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}", ct))!["snapshot"]!["fixedFee"]!["amount"]!);
        Assert.Null(page["totals"]);
        var matterId = (string)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/matters", ct))!["items"]![0]!["matterId"]!;
        Assert.Null((await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/matters", ct))!["items"]![0]!["feesGross"]);
        var section = (await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/matters/{matterId}", ct))!;
        Assert.Null(section["section"]!["feesNet"]);
        Assert.Null(section["payors"]!["items"]![0]!["gross"]);
        var professionalRow = (await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/professionals", ct))!["items"]![0]!;
        Assert.Equal((60, (string?)null, (string?)null), ((int)professionalRow["minutes"]!, (string?)professionalRow["value"], (string?)professionalRow["rate"]));
        var line = (await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/lines", ct))!["items"]![0]!;
        Assert.Equal(60, (int)line["minutes"]!);
        Assert.Null(line["value"]);
        // The history too goes through the amount gate (counts stay).
        var history = (await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/history", ct))!["items"]!.AsArray();
        Assert.Equal(60, (int)JsonNode.Parse((string)history[^1]!["detail"]!)!["minutes"]!);

        // Exports keep the gate: every money column empty without billing.view-amounts, filled with it; a batch's lines by batchId.
        static string[] Cells(string csv, int row) => csv.Split('\n', StringSplitOptions.RemoveEmptyEntries)[row].TrimEnd('\r').Split(';');
        static int Column(string csv, string name) => Array.IndexOf(Cells(csv, 0), ExportClient.H(name));
        var hidden = await s.Lawyer.ExportStringAsync("prebills", "", ct);
        var shown = await s.Admin.ExportStringAsync("prebills", "", ct);
        foreach (var money in new[] { "fees_gross", "discounts", "fees_net", "total" })
        {
            Assert.Equal("", Cells(hidden, 1)[Column(hidden, money)]);
            Assert.NotEqual("", Cells(shown, 1)[Column(shown, money)]);
        }

        var batchLines = await s.Lawyer.ExportStringAsync("prebill-lines", $"batchId={row["batchId"]}", ct);
        Assert.Equal(2, batchLines.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length); // header + the one line
        foreach (var money in new[] { "rate", "value" })
        {
            Assert.Equal("", Cells(batchLines, 1)[Column(batchLines, money)]);
        }

        var adminLines = await s.Admin.ExportStringAsync("prebill-lines", $"prebillId={row["id"]}", ct);
        Assert.NotEqual("", Cells(adminLines, 1)[Column(adminLines, "value")]);

        // The Professionals summary's export: the tab's rows; hours for everyone, rate and values only with the Permission.
        var hiddenProfessionals = await s.Lawyer.ExportStringAsync("prebill-professionals", $"prebillId={row["id"]}", ct);
        var shownProfessionals = await s.Admin.ExportStringAsync("prebill-professionals", $"prebillId={row["id"]}", ct);
        Assert.Equal("\"1.00\"", Cells(hiddenProfessionals, 1)[Column(hiddenProfessionals, "billable_hours")]);
        foreach (var money in new[] { "rate", "value", "worked_value" })
        {
            Assert.Equal("", Cells(hiddenProfessionals, 1)[Column(hiddenProfessionals, money)]);
            Assert.NotEqual("", Cells(shownProfessionals, 1)[Column(shownProfessionals, money)]);
        }
    }

    [Fact]
    public async Task An_entry_edited_after_the_unit_read_it_makes_the_unit_retry_and_bill_the_edited_entry()
    {
        var s = await StartAsync("pb_concurrent");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var m1 = await MatterAsync(s, "11.222.333/0001-81", "Consultoria Fictícia", ct);
        var entry = Guid.Parse(await EntryAsync(s, m1.MatterId, "2026-10-03", 60, ct));

        // Example 16 (PB example 5): the first time the unit has read the entries, its Narrative is edited on another connection.
        var edited = 0;
        s.Script.AfterRead = async (_, items) =>
        {
            if (Interlocked.Exchange(ref edited, 1) == 0)
            {
                await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
                await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.Id == items[0].Id)
                    .ExecuteUpdateAsync(u => u.SetProperty(e => e.Narrative, "Pesquisa fictícia revista").SetProperty(e => e.Version, e => e.Version + 1), ct);
            }
        };
        var batch = await StartBatchAsync(s.Fabio, new { arrangementIds = new[] { m1.ArrangementId }, feesTo = "2026-10-31" }, ct);
        await s.RunJobsAsync();

        var unit = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch["id"]}/units", ct))!["items"]![0]!;
        Assert.Equal(("Generated", 2), ((string)unit["outcome"]!, (int)unit["attempts"]!));
        var stored = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/time-entries/{entry}", ct))!;
        Assert.Equal("Pesquisa fictícia revista", (string)stored["narrative"]!);
        Assert.True((bool)stored["locked"]!);
    }

    [Fact]
    public async Task A_failing_unit_and_one_with_Billing_Issues_never_stop_the_others_and_are_re_run()
    {
        var s = await StartAsync("pb_failures");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var ok = await MatterAsync(s, "11.222.333/0001-81", "Consultoria Fictícia", ct);
        var broken = await MatterAsync(s, "45.997.418/0001-53", "Contencioso Fictício", ct);
        var issue = await MatterAsync(s, "06.990.590/0001-23", "Tributário Fictício", ct);
        foreach (var m in new[] { ok, broken, issue })
        {
            await EntryAsync(s, m.MatterId, "2026-10-03", 60, ct);
        }

        s.Script.Fail.TryAdd(Guid.Parse(broken.ArrangementId), 0);
        s.Script.Issue.TryAdd(Guid.Parse(issue.ArrangementId), 0);
        var batch = await StartBatchAsync(s.Fabio, new { all = true, feesTo = "2026-10-31" }, ct);
        await s.RunJobsAsync();

        // PB examples 1 and 7: the others are generated; the broken unit failed after its 3 runs; the other has a Billing Issue.
        var view = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch["id"]}", ct))!;
        Assert.Equal("Finished", (string)view["state"]!);
        Assert.Equal((1, 1, 1), ((int)view["outcomes"]!["Generated"]!, (int)view["outcomes"]!["Failed"]!, (int)view["outcomes"]!["BillingIssues"]!));
        var failed = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch["id"]}/units?outcome=Failed", ct))!["items"]![0]!;
        Assert.Equal(3, (int)failed["attempts"]!);
        var issues = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/billing-issues?state=Open&batchId={batch["id"]}", ct))!["items"]!.AsArray();
        var raised = Assert.Single(issues)!;
        Assert.Equal(("missing-rate", issue.ArrangementId), ((string)raised["code"]!, (string)raised["arrangement"]!["id"]!));

        // The arrangements were released: a single-arrangement batch is accepted (no 409).
        Assert.Equal(HttpStatusCode.Accepted, (await s.Fabio.PostAsJsonAsync("/api/prebill-batches", new { arrangementIds = new[] { ok.ArrangementId }, feesTo = "2026-10-31" }, ct)).StatusCode);
        await s.RunJobsAsync();

        // The causes are fixed; "Reprocessar" generates the Issue's arrangement and resolves the Issue; "Reprocessar falhas" the broken one.
        s.Script.Fail.Clear();
        s.Script.Issue.Clear();
        var reprocess = await s.Fabio.PostAsJsonAsync("/api/billing-issues/reprocess", new { ids = new[] { (string)raised["id"]! } }, ct);
        Assert.Equal(HttpStatusCode.Accepted, reprocess.StatusCode);
        var reprocessed = JsonNode.Parse(await reprocess.Content.ReadAsStringAsync(ct))!.AsArray();
        Assert.Equal((string)batch["id"]!, (string)reprocessed[0]!["parentId"]!);
        var rerun = await s.Fabio.PostAsJsonAsync($"/api/prebill-batches/{batch["id"]}/rerun", new { arrangementIds = new[] { broken.ArrangementId } }, ct).OkAsync(ct, HttpStatusCode.Accepted);
        Assert.Equal([broken.ArrangementId], rerun["selection"]!.AsArray().Select(i => (string)i!));
        await s.RunJobsAsync();
        Assert.Equal("Resolved", (string)(await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={batch["id"]}", ct))!["items"]![0]!["state"]!);
        Assert.Equal(3, (int)(await s.Fabio.GetFromJsonAsync<JsonObject>("/api/prebills?state=InReview", ct))!["counts"]!["inReview"]!);
    }

    [Fact]
    [QueryBudget("GET /api/prebill-batches")]
    public async Task Two_batches_over_the_same_arrangements_never_bill_an_entry_twice()
    {
        var s = await StartAsync("pb_overlap");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var matters = new List<(string ClientId, string MatterId, string ArrangementId)>();
        foreach (var (cnpj, title) in new[] { ("11.222.333/0001-81", "Consultoria Fictícia"), ("45.997.418/0001-53", "Contencioso Fictício"), ("06.990.590/0001-23", "Tributário Fictício") })
        {
            var m = await MatterAsync(s, cnpj, title, ct);
            matters.Add(m);
            await EntryAsync(s, m.MatterId, "2026-10-03", 60, ct);
        }

        // PB example 16: two batches started together with the same filter, both expanded (in parallel) before any unit runs,
        // so their claims are held.
        var a = await StartBatchAsync(s.Fabio, new { all = true, feesTo = "2026-10-31" }, ct);
        var b = await StartBatchAsync(s.Admin, new { all = true, feesTo = "2026-10-31" }, ct);
        await Task.WhenAll(s.RunHandlerAsync("prebill-batch", Guid.Parse((string)a["id"]!)), s.RunHandlerAsync("prebill-batch", Guid.Parse((string)b["id"]!)));

        // PB example 4: "Gerar pré-fatura" on an arrangement held by a running batch is refused with the batch's link.
        var refused = await s.Fabio.PostAsJsonAsync("/api/prebill-batches", new { arrangementIds = new[] { matters[0].ArrangementId }, feesTo = "2026-10-31" }, ct);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("arrangement-in-batch", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        await s.RunJobsAsync();
        var units = new List<JsonNode>();
        foreach (var batch in new[] { a, b })
        {
            units.AddRange((await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch["id"]}/units", ct))!["items"]!.AsArray().OfType<JsonNode>());
        }

        foreach (var m in matters)
        {
            var mine = units.Where(u => (string)u["arrangement"]!["id"]! == m.ArrangementId).ToList();
            Assert.Single(mine, u => (string)u["outcome"]! != "SkippedInOtherBatch");
        }

        var all = (await s.Fabio.GetFromJsonAsync<JsonObject>("/api/prebills", ct))!;
        Assert.Equal(3, (int)all["counts"]!["all"]!);
        Assert.Equal(3, all["items"]!.AsArray().Sum(p => (int)p!["lines"]!));

        // The batch list (ADR-0047 §14): one's own by default, everyone's with view-all; counts per tab with the first page;
        // each row's outcome counts and weights from its units; a lawyer has no batches to list.
        // One page is a fixed number of statements whatever its size: the counts, the page, its units' outcomes (tests/budgets.json).
        var listed = await s.Fabio.MeasuredGetAsync("GET /api/prebill-batches", "/api/prebill-batches", ct);
        var own = JsonNode.Parse(await listed.Content.ReadAsStringAsync(ct))!.AsObject();
        Assert.Equal([(string)a["id"]!], own["items"]!.AsArray().Select(r => (string)r!["id"]!));
        Assert.Equal(1, (int)own["counts"]!["finished"]!);
        var row = own["items"]![0]!;
        Assert.Equal(3, (int)row["units"]!);
        Assert.Equal((int)row["weight"]!, (int)row["weightDone"]!);
        var everyone = (await s.Fabio.GetFromJsonAsync<JsonObject>("/api/prebill-batches?everyone=true&tab=finished", ct))!;
        Assert.Equal([(long)b["number"]!, (long)a["number"]!], everyone["items"]!.AsArray().Select(r => (long)r!["number"]!));
        Assert.Equal(0, (int)everyone["counts"]!["running"]!);
        Assert.Empty((await s.Fabio.GetFromJsonAsync<JsonObject>("/api/prebill-batches?tab=canceled", ct))!["items"]!.AsArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.GetAsync("/api/prebill-batches", ct)).StatusCode);
    }

    [Fact]
    public async Task A_unit_of_fifty_thousand_lines_stays_within_the_memory_cap()
    {
        var s = await StartAsync("pb_volume");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var m1 = await MatterAsync(s, "11.222.333/0001-81", "Consultoria Fictícia", ct);
        s.Script.PageSize = 2000; // as emission reads (spec §3.4 step 3)

        // 50,000 billable October entries, written directly in batches (the API would take an hour); 10,000 on Oracle, whose CI shard
        // has less time (the memory cap is the same; the 50,000 case runs on PostgreSQL).
        var lineCount = database.Provider == LegalDesk.Platform.Tenancy.Contracts.DatabaseProvider.Oracle ? 10_000 : 50_000;
        var now = DateTimeOffset.UtcNow;
        for (var start = 0; start < lineCount; start += 5000)
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            var te = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            for (var i = start; i < start + 5000; i++)
            {
                te.TimeEntries.Add(LegalDesk.Modules.TimeExpense.Domain.TimeEntry.Create(new LegalDesk.Modules.TimeExpense.Domain.TimeEntryData(
                    Guid.Parse(s.ProfessionalId), Guid.Parse(m1.MatterId), Guid.Parse(s.ActivityTypeId), new DateOnly(2026, 10, 1 + (i % 30)), 6 + (i % 7), "Lançamento sintético", null, true), "test", now));
            }

            await te.SaveChangesAsync(ct);
        }

        var batch = await StartBatchAsync(s.Fabio, new { arrangementIds = new[] { m1.ArrangementId }, feesTo = "2026-10-31" }, ct);
        await s.RunHandlerAsync("prebill-batch", Guid.Parse((string)batch["id"]!));
        var unit = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch["id"]}/units", ct))!["items"]![0]!;
        Assert.Equal(lineCount, (int)unit["weight"]!);

        // The unit alone (this class runs on its own, ADR-0047 §8, spec §4): the live managed heap is sampled after a full collection
        // every 100 ms while it runs; its peak above the baseline is the unit's working set, at most 64 MB (the hard cap).
        GC.Collect();
        var baseline = GC.GetTotalMemory(forceFullCollection: true);
        var peak = baseline;
        using var sampling = new CancellationTokenSource();
        var sampler = Task.Run(async () =>
        {
            while (!sampling.IsCancellationRequested)
            {
                peak = Math.Max(peak, GC.GetTotalMemory(forceFullCollection: true));
                await Task.Delay(100, CancellationToken.None);
            }
        }, CancellationToken.None);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await s.RunUnitAgainAsync(Guid.Parse((string)unit["id"]!));
        clock.Stop();
        await sampling.CancelAsync();
        await sampler;
        var megabytes = (peak - baseline) / 1024.0 / 1024.0;
        TestContext.Current.TestOutputHelper?.WriteLine($"{lineCount:N0}-line unit: {clock.ElapsedMilliseconds} ms, peak live heap +{megabytes:F1} MB");
        Assert.True(megabytes < 64, $"peak live heap +{megabytes:F1} MB");
        var prebill = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills?batchId={batch["id"]}", ct))!["items"]![0]!;
        Assert.Equal(lineCount, (int)prebill["lines"]!);
    }

    [Fact]
    public async Task Canceling_a_batch_cancels_its_queued_units_and_a_worker_that_read_one_before_cannot_run_it()
    {
        var s = await StartAsync("pb_cancel");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var m1 = await MatterAsync(s, "11.222.333/0001-81", "Consultoria Fictícia", ct);
        await EntryAsync(s, m1.MatterId, "2026-10-03", 60, ct);
        var batch = await StartBatchAsync(s.Fabio, new { arrangementIds = new[] { m1.ArrangementId }, feesTo = "2026-10-31" }, ct);
        await s.RunHandlerAsync("prebill-batch", Guid.Parse((string)batch["id"]!));

        // A worker reads the queued unit...
        await using var worker = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = worker.ServiceProvider.GetRequiredService<BillingDbContext>();
        var stale = await db.PrebillBatchUnits.SingleAsync(u => u.BatchId == Guid.Parse((string)batch["id"]!), ct);

        // ...the owner cancels the batch (one transaction: batch, queued units, their claims); only the owner may.
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.PostAsync($"/api/prebill-batches/{batch["id"]}/cancel", null, ct)).StatusCode);
        var canceled = await s.Fabio.PostAsync($"/api/prebill-batches/{batch["id"]}/cancel", null, ct).OkAsync(ct);
        Assert.Equal(("Canceled", 1), ((string)canceled["state"]!, (int)canceled["outcomes"]!["Canceled"]!));

        // ...and the worker's start fails on the unit's version: the cancel wins, nothing runs.
        stale.Start(DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync(ct));
        await s.RunJobsAsync();
        Assert.Equal(0, (int)(await s.Fabio.GetFromJsonAsync<JsonObject>("/api/prebills", ct))!["counts"]!["all"]!);

        // The arrangement is free again; a re-run of a canceled batch needs failures or Issues to re-run.
        Assert.Equal(HttpStatusCode.Accepted, (await s.Fabio.PostAsJsonAsync("/api/prebill-batches", new { arrangementIds = new[] { m1.ArrangementId }, feesTo = "2026-10-31" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await s.Fabio.PostAsJsonAsync($"/api/prebill-batches/{batch["id"]}/rerun", new { }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Carla.PostAsJsonAsync($"/api/prebill-batches/{batch["id"]}/rerun", new { }, ct)).StatusCode);
    }

    [Fact]
    public async Task A_draft_that_does_not_reconcile_writes_nothing_and_raises_prebill_not_reconciled()
    {
        var s = await StartAsync("pb_reconcile");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var m1 = await MatterAsync(s, "11.222.333/0001-81", "Consultoria Fictícia", ct);
        var entry = await EntryAsync(s, m1.MatterId, "2026-10-03", 60, ct);
        s.Script.Unreconciled.TryAdd(Guid.Parse(m1.ArrangementId), 0);
        var batch = await StartBatchAsync(s.Fabio, new { arrangementIds = new[] { m1.ArrangementId }, feesTo = "2026-10-31" }, ct);
        await s.RunJobsAsync();

        var unit = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch["id"]}/units", ct))!["items"]![0]!;
        Assert.Equal(("BillingIssues", "prebill-not-reconciled"), ((string)unit["outcome"]!, (string)unit["note"]!));
        var issue = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={batch["id"]}", ct))!["items"]![0]!;
        Assert.Equal(("prebill-not-reconciled", m1.MatterId), ((string)issue["code"]!, (string)issue["matter"]!["id"]!));
        Assert.Equal(0, (int)(await s.Fabio.GetFromJsonAsync<JsonObject>("/api/prebills", ct))!["counts"]!["all"]!);
        Assert.False((bool)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/time-entries/{entry}", ct))!["locked"]!); // nothing linked
    }

    [Fact]
    public async Task An_instalment_billed_on_a_prebill_is_on_it_and_back_to_pending_when_the_prebill_is_canceled()
    {
        var s = await StartAsync("pb_instalment");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var m1 = await MatterAsync(s, "11.222.333/0001-81", "Consultoria Fictícia", ct);
        var arrangementId = Guid.Parse(m1.ArrangementId);
        Guid instalmentId;
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var instalment = FixedFeeInstalment.Create(arrangementId, 1,
                new InstalmentData(Guid.Parse(m1.MatterId), new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), new DateOnly(2026, 10, 5), 5000m), "BRL", "test", DateTimeOffset.UtcNow);
            db.Instalments.Add(instalment);
            await db.SaveChangesAsync(ct);
            instalmentId = instalment.Id;
        }

        s.Script.Instalments[arrangementId] = [(instalmentId, Guid.Parse(m1.MatterId), new DateOnly(2026, 10, 5), 5000m)];
        await StartBatchAsync(s.Fabio, new { arrangementIds = new[] { m1.ArrangementId }, feesTo = "2026-10-31" }, ct);
        await s.RunJobsAsync();
        async Task<InstalmentStatus> StatusAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            return (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Instalments.AsNoTracking().SingleAsync(i => i.Id == instalmentId, ct)).Status;
        }

        var prebill = (await s.Admin.GetFromJsonAsync<JsonObject>("/api/prebills", ct))!["items"]![0]!;
        Assert.Equal((1, 5000m), ((int)prebill["lines"]!, (decimal)prebill["total"]!));
        Assert.Equal(InstalmentStatus.OnPrebill, await StatusAsync());
        await s.Fabio.PostAsJsonAsync($"/api/prebills/{prebill["id"]}/cancel", new { version = 1, reason = "Parcela errada" }, ct).OkAsync(ct);
        Assert.Equal(InstalmentStatus.Pending, await StatusAsync());
    }

    [Fact]
    public void Reconciliation_refuses_a_draft_whose_amounts_do_not_add_up()
    {
        var m1 = Guid.NewGuid();
        var payor = Guid.NewGuid();
        PrebillDraft Draft(decimal gross, decimal discounts, decimal payorGross) => new(
            "BRL", "{}", "test", [new PrebillDraftSection(m1, 1, gross, discounts)],
            [new PrebillDraftLine(PrebillLineKind.Time, Guid.NewGuid(), m1, new DateOnly(2026, 10, 1), 141.665m), new PrebillDraftLine(PrebillLineKind.Time, Guid.NewGuid(), m1, new DateOnly(2026, 10, 2), 141.665m)],
            [], [new PrebillDraftPayorAmount(payor, 1, m1, "Fees", payorGross, discounts)], []);

        Assert.Null(Reconciliation.Check(Draft(283.34m, 0m, 283.34m))); // two rounding groups of 141,665 → 283,34 (spec example 2)
        Assert.Contains("lines-differ-from-gross", Reconciliation.Check(Draft(290m, 0m, 290m)), StringComparison.Ordinal);
        Assert.Contains("payors-differ-from-gross", Reconciliation.Check(Draft(283.34m, 0m, 283.33m)), StringComparison.Ordinal);
        Assert.Contains("discounts-exceed-gross", Reconciliation.Check(Draft(283.34m, 300m, 283.34m)), StringComparison.Ordinal);
    }

    private static async Task<JsonObject> StartBatchAsync(HttpClient client, object body, CancellationToken ct, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/prebill-batches") { Content = JsonContent.Create(body) };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request, ct).OkAsync(ct, HttpStatusCode.Accepted);
    }

    /// <summary>A Client and a Matter opened in 2026-01, whose own arrangement covers its fees from then.</summary>
    private static async Task<(string ClientId, string MatterId, string ArrangementId)> MatterAsync(Setup s, string cnpj, string title, CancellationToken ct)
    {
        var client = await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa " + title, taxId = cnpj, addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await s.Admin.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(s.Admin), clientId = (string)client["id"]!, title, openedOn = "2026-01-05" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var own = await s.Admin.OwnArrangementAsync((string)matter["id"]!, ct);
        return ((string)client["id"]!, (string)matter["id"]!, (string)own["id"]!);
    }

    private static async Task<string> EntryAsync(Setup s, string matterId, string day, int minutes, CancellationToken ct) =>
        (string)(await s.Admin.PostAsJsonAsync("/api/time-entries", EntryBody(s, matterId, day, minutes, null), ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;

    private static object EntryBody(Setup s, string matterId, string day, int minutes, int? version) =>
        new { version, professionalId = s.ProfessionalId, matterId, activityTypeId = s.ActivityTypeId, workedOn = day, minutes, narrative = "Pesquisa fictícia", billable = true };

    private async Task<Setup> StartAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var script = new GeneratorScript();
        var baseFactory = new ApiFactory(database);
        var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddSingleton(TestJob.Options);
            services.AddSingleton(script);
            services.AddScoped<IPrebillGenerator, TestGenerator>();
        }));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        await PrebillDefaultReviewer.SetAsync(admin, ct); // required before a Pre-bill Batch (ADR-0060 §3)
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        string Profile(string key) => (string)profiles.Single(p => (string?)p!["builtInKey"] == key)!["id"]!;
        await admin.PutAsJsonAsync("/api/access/users/fabio.billing/profiles", new { profileIds = new[] { Profile(BuiltInProfiles.BillingClerk) } }, ct).OkAsync(ct);
        await admin.PutAsJsonAsync("/api/access/users/carla.partner/profiles", new { profileIds = new[] { Profile(BuiltInProfiles.Partner) } }, ct).OkAsync(ct);

        var category = (string)(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var person = (string)(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Ana Fictícia", taxId = "11144477735" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var professional = (string)(await admin.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials = "AF", startedOn = "2024-01-02", login = "ana.admin", period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var type = (string)(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var fabio = factory.CreateClient().As("fabio.billing", tenant, "user");
        var carla = factory.CreateClient().As("carla.partner", tenant, "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        foreach (var user in new[] { admin, fabio, carla, lawyer })
        {
            Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/me/access", ct)).StatusCode); // the worker runs only for known Users
        }

        return new Setup(baseFactory, factory, tenant, admin, fabio, carla, lawyer, professional, type, script);
    }

    private sealed record Setup(
        ApiFactory Base, WebApplicationFactory<Program> Factory, string Tenant, HttpClient Admin, HttpClient Fabio, HttpClient Carla, HttpClient Lawyer,
        string ProfessionalId, string ActivityTypeId, GeneratorScript Script) : IAsyncDisposable
    {
        /// <summary>One pass of the worker: starts what is due now and waits for it.</summary>
        public async Task<int> PassAsync()
        {
            var runner = Factory.Services.GetRequiredService<JobRunner>();
            var started = await runner.StartDueAsync([Tenant], TestContext.Current.CancellationToken);
            await runner.DrainAsync();
            return started;
        }

        /// <summary>Passes until the queue is empty (expansion, then the units, then their retries).</summary>
        public async Task RunJobsAsync()
        {
            for (var i = 0; i < 20 && await PassAsync() > 0; i++)
            {
            }
        }

        public Task RunUnitAgainAsync(Guid unitId) => RunHandlerAsync("prebill-unit", unitId);

        /// <summary>Runs a job's handler directly, outside the queue (the queue's job, if any, finds the work done).</summary>
        public async Task RunHandlerAsync(string kind, Guid subjectId)
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            var handler = scope.ServiceProvider.GetServices<IJobHandler>().Single(h => h.Kind == kind);
            await handler.RunAsync(new JobRun(Guid.NewGuid(), subjectId, 1, "fabio.billing"), TestContext.Current.CancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await Base.DisposeAsync();
        }
    }

    /// <summary>What the test generator does per arrangement.</summary>
    internal sealed class GeneratorScript
    {
        public ConcurrentDictionary<Guid, byte> Fail { get; } = new();
        public ConcurrentDictionary<Guid, byte> Issue { get; } = new();

        /// <summary>Fixed-fee Instalments the generator bills per arrangement (id, Matter, due date, value).</summary>
        public ConcurrentDictionary<Guid, List<(Guid Id, Guid MatterId, DateOnly Due, decimal Value)>> Instalments { get; } = new();

        /// <summary>Arrangements whose draft says one more real than its lines (a defect the unit must catch).</summary>
        public ConcurrentDictionary<Guid, byte> Unreconciled { get; } = new();
        public Func<PrebillUnitInput, IReadOnlyList<PrebillTimeItem>, Task>? AfterRead { get; set; }

        /// <summary>Small pages by default, so the keyset is exercised; the volume test reads as emission does.</summary>
        public int PageSize { get; set; } = 2;
    }

    /// <summary>
    /// Stands in for emission (plan step 7): every selectable entry of the arrangement's ranges at 100,00 an hour, one section per
    /// Matter, the whole amount to the first Payor. Fails or answers a Billing Issue for the arrangements the script names.
    /// </summary>
    private sealed class TestGenerator(IPrebillItems items, GeneratorScript script) : IPrebillGenerator
    {
        public async Task<PrebillUnitResult> GenerateAsync(PrebillUnitInput input, CancellationToken ct)
        {
            var read = new List<PrebillTimeItem>();
            PrebillTimeCursor? after = null;
            while (true)
            {
                var page = await items.PageTimeAsync(input.FeesRanges, after, script.PageSize, input.Transaction, ct);
                read.AddRange(page);
                if (page.Count < script.PageSize)
                {
                    break;
                }

                after = page[^1].Cursor;
            }

            if (script.AfterRead is { } hook && read.Count > 0)
            {
                await hook(input, read);
            }

            if (script.Fail.ContainsKey(input.Arrangement.Id))
            {
                throw new TimeoutException("Synthetic technical failure.");
            }

            if (script.Issue.ContainsKey(input.Arrangement.Id))
            {
                var matter = input.FeesRanges[0].MatterId;
                return new PrebillIssuesFound([new EmissionIssue("missing-rate", matter, input.Batch.FeesTo, read.Count, """{"table":"PAD","category":"SR"}""")]);
            }

            var instalments = script.Instalments.TryGetValue(input.Arrangement.Id, out var due) ? due : [];
            if (read.Count == 0 && instalments.Count == 0)
            {
                return new PrebillNothingToBill();
            }

            var payor = input.Arrangement.Payors.First();
            var extra = script.Unreconciled.ContainsKey(input.Arrangement.Id) ? 1m : 0m;
            var lines = read.Select(i => new PrebillDraftLine(
                PrebillLineKind.Time, i.Id, i.MatterId, i.WorkedOn, Value(i.BillableMinutes), Minutes: i.BillableMinutes, Rate: 100m, RateCurrency: "BRL",
                BilledAsId: i.BilledAsProfessionalId, ReviewState: i.ApprovalStatus))
                .Concat(instalments.Select(x => new PrebillDraftLine(PrebillLineKind.Instalment, x.Id, x.MatterId, x.Due, x.Value, Instalment: "1/12")))
                .ToList();
            var sections = lines.GroupBy(l => l.MatterId).OrderBy(g => g.Key).Select((g, n) =>
                new PrebillDraftSection(g.Key, n + 1, g.Sum(l => l.Value) + extra, 0m)).ToList();
            var payors = sections.Select(sec => new PrebillDraftPayorAmount(payor.Id, 1, sec.MatterId, "Fees", sec.FeesGross, 0m)).ToList();
            return new PrebillGenerated(new PrebillDraft(
                input.Arrangement.Currency, $$$"""{"payors":[{"payorId":"{{{payor.Id}}}","personId":"{{{payor.PersonId}}}","position":1,"share":100}],"discounts":[],"fixedFee":{"amount":5000}}""",
                "test-1", sections, lines, [], payors,
                read.Select(i => new PrebillItemVersion(i.Id, i.Version)).ToList()));
        }

        private static decimal Value(int minutes) => Math.Round(minutes * 100m / 60m, 2, MidpointRounding.AwayFromZero);
    }
}

/// <summary>The Pre-bill tests run on their own: the volume test measures the live heap of one unit (spec §4).</summary>
[CollectionDefinition(nameof(PrebillCoreApiTests), DisableParallelization = true)]
public sealed class PrebillCoreCollection;
