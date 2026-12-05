using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Billing.Infrastructure.Migrations;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Draft Invoices, plan step 3a (docs/specs/invoices.md §3.4, §3.4.2; Examples 1 (draft half), 8, 13 and 15): forward, issue through the
/// <c>invoice-issue</c> job (one Draft per Payor, consecutive numbers of the billing office's draft series, issue date today, due date by
/// the default days), approval and its undo, <i>Cancelar minuta e ajustar</i> and the next issue's new numbers. Two issuers meet at the
/// series lock: the second waits, or ends busy past 5 s, and the numbers stay gapless; a commit failing after its writes keeps no number; a
/// run dying after its commit reports the unit issued; a queued issue of a Pre-bill changed since is refused stale. The clock is fixed at
/// 2027-01-05 (Tuesday) in Brasília. Synthetic data only.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class DraftInvoiceApiTests(DatabaseFixture database)
{
    private static readonly DateTimeOffset Now = new(2027, 1, 5, 15, 0, 0, TimeSpan.Zero);

    [Fact(Timeout = 240_000)]
    [QueryBudget("GET /api/draft-invoices")]
    [QueryBudget("POST /api/draft-invoices/{id}/approve")]
    [QueryBudget("POST /api/prebills/{id}/forward")]
    [QueryBudget("POST /api/prebills/{id}/issue")]
    public async Task Example_1_two_Payors_get_consecutive_drafts_due_by_the_default_days_and_are_approved()
    {
        var s = await SetupAsync("di_example1");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var bruno = s.As("bruno.lawyer");
        var prebill = (await GenerateAsync(s, [await TwoPayorArrangementAsync(s)]))[0];

        // Still in review: forward refused; a Lawyer may not forward at all.
        Assert.Equal("invalid-state", await ConflictAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill) }));
        await ConcludeAllAsync(s, prebill);
        Assert.Equal(HttpStatusCode.Forbidden, (await bruno.PostAsJsonAsync($"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill) }, ct)).StatusCode);
        Assert.Equal("stale", await ConflictAsync(diego, $"/api/prebills/{prebill}/forward", new { version = 999 }));
        var forwarded = await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.OK, "POST /api/prebills/{id}/forward");
        Assert.Equal(("ForwardedDraft", "diego.billing"), ((string)forwarded["state"]!, (string)forwarded["forwardedBy"]!));

        // The dialog's numbers are the job's: 60/40 of 10.000,00 less 10% → 5.400,00 / 3.600,00; due 30 days later, 2027-02-04
        // (Thursday, a business day); series from 731.
        var preview = await PostAsync(diego, $"/api/prebills/{prebill}/issue/preview", new { }, HttpStatusCode.OK);
        Assert.True(preview["problems"]!.AsArray().Count == 0, preview.ToJsonString());
        Assert.Equal(("2027-01-05", 731L, 2), ((string)preview["issueDate"]!, (long)preview["series"]!["firstNumber"]!, (int)preview["documents"]!));
        Assert.Equal([(5400m, "2027-02-04", "Default"), (3600m, "2027-02-04", "Default")],
            preview["payors"]!.AsArray().Select(p => ((decimal)p!["net"]!, (string)p["dueDate"]!, (string)p["termsOrigin"]!)));

        var queued = await PostAsync(diego, $"/api/prebills/{prebill}/issue", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.Accepted, "POST /api/prebills/{id}/issue");
        var job = (string)queued["jobId"]!;
        await RunJobsAsync(s);
        var request = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!;
        Assert.Equal(("Done", 1, 0), ((string)request["state"]!, (int)request["issued"]!, (int)request["refused"]!));
        Assert.Equal((731L, 732L), ((long)request["units"]![0]!["firstNumber"]!, (long)request["units"]![0]!["lastNumber"]!));
        Assert.Equal(HttpStatusCode.NotFound, (await s.As("gabi.paralegal").GetAsync($"/api/invoice-jobs/{job}", ct)).StatusCode);

        var issue = (await diego.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/issue", ct))!;
        Assert.Equal("DraftIssued", (string)issue["state"]!);
        Assert.Equal([731L, 732L], issue["drafts"]!.AsArray().Select(d => (long)d!["number"]!));

        var list = await GetAsync(diego, "/api/draft-invoices?tab=awaiting", "GET /api/draft-invoices");
        Assert.Equal((2, 2), ((int)list["counts"]!["awaiting"]!, (int)list["counts"]!["all"]!));
        var first = list["items"]!.AsArray().Single(d => (long)d!["number"]! == 731)!;
        var draft = (await diego.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{first["id"]}", ct))!;
        Assert.Equal((6000m, 600m, 5400m), ((decimal)draft["gross"]!, (decimal)draft["discounts"]!, (decimal)draft["net"]!));
        Assert.Equal(("2027-01-05", "2027-02-04", "AwaitingApproval"), ((string)draft["issueDate"]!, (string)draft["dueDate"]!, (string)draft["state"]!));
        Assert.Null(draft["approvalDue"]); // plan step 3c
        Assert.Equal("Empresa Fictícia Ltda", (string)draft["addressee"]!["person"]!["name"]!);
        Assert.Equal("Default", (string)draft["addressee"]!["paymentTerms"]!["origin"]!);
        var matters = (await diego.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{first["id"]}/matters", ct))!;
        var line = Assert.Single(Assert.Single(matters["items"]!.AsArray())!["discountLines"]!.AsArray())!;
        Assert.Equal(600m, (decimal)line["amount"]!);

        // Amounts hidden without billing.view-amounts; a User who sees nothing of it gets 404.
        Assert.Equal(HttpStatusCode.NotFound, (await bruno.GetAsync($"/api/draft-invoices/{first["id"]}", ct)).StatusCode);

        // Approve (Diego, Faturista), undo with a reason, approve again; a second approval of an approved draft is refused.
        var id = (string)first["id"]!;
        var approved = await PostAsync(diego, $"/api/draft-invoices/{id}/approve", new { version = (int)draft["version"]!, approverName = "Compras do cliente" }, HttpStatusCode.OK,
            "POST /api/draft-invoices/{id}/approve");
        Assert.Equal(("Approved", "diego.billing", "Compras do cliente"), ((string)approved["state"]!, (string)approved["approvedBy"]!, (string)approved["approverName"]!));
        Assert.Equal("invalid-state", await ConflictAsync(diego, $"/api/draft-invoices/{id}/approve", new { version = (int)approved["version"]! }));
        Assert.Equal(422, (int)(await diego.PostAsJsonAsync($"/api/draft-invoices/{id}/undo-approval", new { version = (int)approved["version"]! }, ct)).StatusCode);
        var undone = await PostAsync(diego, $"/api/draft-invoices/{id}/undo-approval", new { version = (int)approved["version"]!, reason = "Registrada por engano" }, HttpStatusCode.OK);
        Assert.Equal("AwaitingApproval", (string)undone["state"]!);
        var history = (await diego.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{id}/history", ct))!;
        // The clock is fixed, so the three events share one instant: compare them as a set.
        Assert.Equal(["ApprovalUndone", "Approved", "Issued"], history["items"]!.AsArray().Select(e => (string)e!["kind"]!).Order(StringComparer.Ordinal));
        Assert.Equal(HttpStatusCode.Forbidden, (await bruno.PostAsJsonAsync($"/api/draft-invoices/{id}/approve", new { version = (int)undone["version"]! }, ct)).StatusCode);
    }

    [Fact(Timeout = 240_000)]
    [QueryBudget("POST /api/prebills/{id}/draft-invoices/cancel")]
    public async Task Example_13_cancel_the_drafts_to_adjust_and_the_next_issue_takes_new_numbers()
    {
        var s = await SetupAsync("di_example13");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var prebill = (await GenerateAsync(s, [await TwoPayorArrangementAsync(s)]))[0];
        await ConcludeAllAsync(s, prebill);
        await ForwardAndIssueAsync(s, diego, prebill);
        Assert.Equal([731L, 732L], (await DraftNumbersAsync(diego, prebill)));

        // An issued Pre-bill can't be canceled until its drafts are; cancel drafts needs an instruction.
        Assert.Equal(HttpStatusCode.Conflict, (await s.Admin.PostAsJsonAsync($"/api/prebills/{prebill}/cancel", new { version = await VersionAsync(s, prebill), reason = "x" }, ct)).StatusCode);
        Assert.Equal(422, (int)(await diego.PostAsJsonAsync($"/api/prebills/{prebill}/draft-invoices/cancel", new { version = await VersionAsync(s, prebill) }, ct)).StatusCode);
        var adjusting = await PostAsync(diego, $"/api/prebills/{prebill}/draft-invoices/cancel",
            new { version = await VersionAsync(s, prebill), instruction = "Retirar 3 horas do caso" }, HttpStatusCode.OK, "POST /api/prebills/{id}/draft-invoices/cancel");
        Assert.Equal(("Adjusting", "Retirar 3 horas do caso"), ((string)adjusting["state"]!, (string)adjusting["adjustInstruction"]!));
        Assert.All(adjusting["drafts"]!.AsArray(), d => Assert.Equal("Canceled", (string)d!["state"]!));
        var canceled = (await diego.GetFromJsonAsync<JsonObject>("/api/draft-invoices?tab=canceled", ct))!;
        Assert.Equal(2, (int)canceled["counts"]!["canceled"]!);

        // Back to review (its sections are still concluded: Revisada), forwarded and issued again: 733, 734 — 731 and 732 stay used.
        Assert.Equal("invalid-state", await ConflictAsync(diego, $"/api/prebills/{prebill}/issue", new { version = await VersionAsync(s, prebill) }));
        var back = await PostAsync(s.Admin, $"/api/prebills/{prebill}/return-to-review", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.OK);
        Assert.Equal("Reviewed", (string)back["state"]!);
        await ForwardAndIssueAsync(s, diego, prebill);
        Assert.Equal([731L, 732L, 733L, 734L], await DraftNumbersAsync(diego, prebill));

        // Recall: a forwarded Pre-bill goes to Em ajuste with an instruction, nothing issued.
        var other = (await GenerateAsync(s, [await TwoPayorArrangementAsync(s, "Outro contrato")]))[0];
        await ConcludeAllAsync(s, other);
        await PostAsync(diego, $"/api/prebills/{other}/forward", new { version = await VersionAsync(s, other) }, HttpStatusCode.OK);
        var recalled = await PostAsync(diego, $"/api/prebills/{other}/recall", new { version = await VersionAsync(s, other), instruction = "Conferir o desconto" }, HttpStatusCode.OK);
        Assert.Equal(("Adjusting", 0), ((string)recalled["state"]!, recalled["drafts"]!.AsArray().Count));
    }

    [Fact(Timeout = 240_000)]
    public async Task Two_issuers_meet_at_the_series_lock_wait_or_end_busy_and_take_gapless_numbers()
    {
        var s = await SetupAsync("di_numbers");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var elisa = s.As("elisa.billingadmin");
        var p = await ForwardedAsync(s, diego, ["Cliente A", "Cliente B", "Cliente C", "Cliente D"]);
        var hold = new TaskCompletionSource();
        var holding = new TaskCompletionSource();
        var waiting = new TaskCompletionSource();
        var passed = new List<Guid>();
        s.Checkpoints.At = async (point, id) =>
        {
            if (point == IssueCheckpoint.BeforeTake && id == p[1])
            {
                // The second issuer goes for the series only once the first holds it.
                waiting.TrySetResult();
                await holding.Task;
            }

            if (point != IssueCheckpoint.AfterTake)
            {
                return;
            }

            lock (passed)
            {
                passed.Add(id);
            }

            if (id == p[0] || id == p[2])
            {
                holding.TrySetResult();
                await hold.Task;
            }
        };
        try
        {
            // 1. The first issuer holds the office's draft series past 5 s: the second waits at its lock, then ends busy with no number.
            await IssueAsync(diego, p[0]);
            await IssueAsync(elisa, p[1]);
            var run = RunJobsAsync(s);
            await holding.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            await waiting.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            await UntilAsync(async () => (string?)(await IssueViewAsync(diego, p[1]))["lastIssue"]?["code"] == "busy");
            hold.SetResult();
            await run;
            var busy = await IssueViewAsync(diego, p[1]);
            Assert.Equal(("ForwardedDraft", "Refused", 0), ((string)busy["state"]!, (string)busy["lastIssue"]!["outcome"]!, busy["drafts"]!.AsArray().Count));
            Assert.Equal([731L], await DraftNumbersAsync(diego, p[0]));

            // 2. Held for a moment: the second waits at the series lock (it has not taken a number while the first holds it), then takes the next.
            (hold, holding, waiting) = (new(), new(), new());
            lock (passed)
            {
                passed.Clear();
            }

            await IssueAsync(diego, p[2]);
            await IssueAsync(elisa, p[1]);
            run = RunJobsAsync(s);
            await holding.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            await waiting.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            await Task.Delay(TimeSpan.FromSeconds(1), ct);
            lock (passed)
            {
                Assert.Equal([p[2]], passed);
            }

            hold.SetResult();
            await run;
            Assert.Equal([732L], await DraftNumbersAsync(diego, p[2]));
            Assert.Equal([733L], await DraftNumbersAsync(diego, p[1]));
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        // A bulk request takes the next one; the bulk API takes at most IssueRequest.MaxPrebills ids.
        await PostAsync(elisa, "/api/prebills/issue", new { prebillIds = new[] { p[3] } }, HttpStatusCode.Accepted);
        await RunJobsAsync(s);
        Assert.Equal([734L], await DraftNumbersAsync(diego, p[3]));
        Assert.Equal(422, (int)(await diego.PostAsJsonAsync("/api/prebills/issue", new { prebillIds = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()) }, ct)).StatusCode);
    }

    [Fact(Timeout = 240_000)]
    public async Task A_commit_failing_after_its_writes_keeps_no_number_and_a_run_dying_after_its_commit_reports_the_unit_issued()
    {
        var s = await SetupAsync("di_commit");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var p = await ForwardedAsync(s, diego, ["Cliente A", "Cliente B"]);

        // Example 8: the counter and the Drafts are written, then the commit fails: all rolls back, the unit is refused, 731 is free again.
        var failedOnce = 0;
        var diedOnce = 0;
        s.Checkpoints.At = (point, id) =>
            point == IssueCheckpoint.AfterSave && id == p[0] && Interlocked.Exchange(ref failedOnce, 1) == 0
                ? throw new PrebillBusyException(new TimeoutException("simulated"))
                : point == IssueCheckpoint.AfterCommit && id == p[1] && Interlocked.Exchange(ref diedOnce, 1) == 0
                    ? throw new InvalidOperationException("simulated: the worker died after the commit")
                    : Task.CompletedTask;
        try
        {
            await IssueAsync(diego, p[0]);
            await RunJobsAsync(s);
            var failed = await IssueViewAsync(diego, p[0]);
            Assert.Equal(("ForwardedDraft", "Refused", "busy"), ((string)failed["state"]!, (string)failed["lastIssue"]!["outcome"]!, (string)failed["lastIssue"]!["code"]!));
            Assert.Empty(failed["drafts"]!.AsArray());

            // The run dies right after its commit (a technical failure): the job runs again and finds the unit issued, nothing refused.
            var job = await IssueAsync(diego, p[1]);
            await RunJobsAsync(s);
            Assert.Equal(1, diedOnce);
            var request = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!;
            Assert.Equal((1, 0), ((int)request["issued"]!, (int)request["refused"]!));
            var unit = request["units"]![0]!;
            Assert.Equal(("Issued", 731L, 731L), ((string)unit["outcome"]!, (long)unit["firstNumber"]!, (long)unit["lastNumber"]!));
            Assert.Equal([731L], await DraftNumbersAsync(diego, p[1]));
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        await IssueAsync(diego, p[0]);
        await RunJobsAsync(s);
        Assert.Equal([732L], await DraftNumbersAsync(diego, p[0]));
    }

    [Fact(Timeout = 240_000)]
    public async Task A_queued_issue_is_refused_stale_when_the_Pre_bill_changed_while_it_waited()
    {
        var s = await SetupAsync("di_stale");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var p = (await ForwardedAsync(s, diego, ["Cliente A"]))[0];

        // Asked at one version, then recalled, returned to review and forwarded again before the job ran: nothing is issued.
        var job = await IssueAsync(diego, p);
        await PostAsync(s.Admin, $"/api/prebills/{p}/recall", new { version = await VersionAsync(s, p), instruction = "Conferir as horas" }, HttpStatusCode.OK);
        await PostAsync(s.Admin, $"/api/prebills/{p}/return-to-review", new { version = await VersionAsync(s, p) }, HttpStatusCode.OK);
        await PostAsync(s.Admin, $"/api/prebills/{p}/forward", new { version = await VersionAsync(s, p) }, HttpStatusCode.OK);
        await RunJobsAsync(s);
        var request = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!;
        Assert.Equal(("Refused", "stale"), ((string)request["units"]![0]!["outcome"]!, (string)request["units"]![0]!["code"]!));
        var view = await IssueViewAsync(diego, p);
        Assert.Equal(("ForwardedDraft", 0), ((string)view["state"]!, view["drafts"]!.AsArray().Count));

        // Issued again at the version it has now: the series' next number is still 731.
        await IssueAsync(diego, p);
        await RunJobsAsync(s);
        Assert.Equal([731L], await DraftNumbersAsync(diego, p));
    }

    /// <summary>
    /// Numbering follows the Pre-bill's frozen billing office (invoices.md §3.4.2), never the Matter's: two offices with a draft series
    /// each, the arrangement billing from the second while its Matter is in the first. The draft takes the second office's number and the
    /// first's counter doesn't move; with the arrangement moved to the first office after the issue, the drafts canceled to adjust and
    /// issued again, the new number is again the second office's.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task Drafts_are_numbered_in_the_Pre_bills_frozen_office_not_the_Matters_nor_the_arrangements_current_one()
    {
        var s = await SetupAsync("di_office_series");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var (o1, o2) = (Guid.Parse(s.Office), await SecondOfficeAsync(s, firstNumber: 5001));

        var arrangement = Guid.Parse(await OnePayorArrangementAsync(s, "Eva Filial")); // its Matter is in the first office
        await SetArrangementOfficeAsync(s, arrangement, o2);
        var prebill = (await GenerateAsync(s, [arrangement.ToString()]))[0];
        await ConcludeAllAsync(s, prebill);
        await ForwardAndIssueAsync(s, diego, prebill);
        Assert.Equal([5001L], await DraftNumbersAsync(diego, prebill));
        Assert.Equal((731L, 5002L), await DraftCountersAsync(s, o1, o2));

        // The arrangement moves to the first office; the Pre-bill keeps the second: canceled to adjust and issued again, 5002.
        await SetArrangementOfficeAsync(s, arrangement, o1);
        await PostAsync(diego, $"/api/prebills/{prebill}/draft-invoices/cancel", new { version = await VersionAsync(s, prebill), instruction = "Conferir" }, HttpStatusCode.OK);
        await PostAsync(s.Admin, $"/api/prebills/{prebill}/return-to-review", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.OK);
        await ForwardAndIssueAsync(s, diego, prebill);
        Assert.Equal([5001L, 5002L], await DraftNumbersAsync(diego, prebill));
        Assert.Equal((731L, 5003L), await DraftCountersAsync(s, o1, o2));
        Assert.Equal("DraftIssued", (string)(await diego.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/issue", ct))!["state"]!);
    }

    /// <summary>
    /// A Payor with its own billing office (invoices.md §3.3; SISJURI's <c>pd_multipayer</c> numbers such a Payor's document in its office's
    /// series): two offices with a draft series each; the arrangement and its first Payor bill from the first, the second Payor from the
    /// second. One issue numbers each Draft in its Payor's office series, every other counter unchanged; the office is frozen per Payor at
    /// generation, so with the Payor moved back to the arrangement's office, the drafts canceled to adjust and issued again stay in their
    /// series. A Payor whose office has no draft series refuses the whole issue and no counter moves (one transaction for every office).
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task Each_Payor_is_numbered_in_its_own_billing_office_series_and_keeps_it_through_cancel_and_adjust()
    {
        var s = await SetupAsync("di_payor_office");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var (o1, o2) = (Guid.Parse(s.Office), await SecondOfficeAsync(s, firstNumber: 5001));
        var arrangement = await TwoPayorArrangementAsync(s);

        // The office must exist; the view names the Payor's own office.
        var bad = await SetPayorOfficeAsync(s, arrangement, s.HoldingPerson, Guid.NewGuid());
        Assert.Equal(422, (int)bad.StatusCode);
        Assert.Contains("overrides.billingOfficeId", await bad.Content.ReadAsStringAsync(ct));
        (await SetPayorOfficeAsync(s, arrangement, s.HoldingPerson, o2)).EnsureSuccessStatusCode();
        var view = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement}", ct))!;
        var holding = view["payors"]!.AsArray().Single(p => (string)p!["personId"]! == s.HoldingPerson)!;
        Assert.Equal((o2.ToString(), o2.ToString()), ((string)holding["overrides"]!["billingOfficeId"]!, (string)holding["billingOffice"]!["id"]!));

        var prebill = (await GenerateAsync(s, [arrangement]))[0];
        await ConcludeAllAsync(s, prebill);
        await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.OK);
        var preview = await PostAsync(diego, $"/api/prebills/{prebill}/issue/preview", new { }, HttpStatusCode.OK);
        Assert.Empty(preview["problems"]!.AsArray());
        Assert.Equal(2, preview["allSeries"]!.AsArray().Count);
        Assert.Equal([(1, 731L, o1.ToString()), (2, 5001L, o2.ToString())],
            preview["payors"]!.AsArray().Select(p => ((int)p!["position"]!, (long)p["number"]!, (string)p["officeId"]!)).ToList());
        await PostAsync(diego, $"/api/prebills/{prebill}/issue", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.Accepted);
        await RunJobsAsync(s);
        Assert.Equal([(1, 731L, o1), (2, 5001L, o2)], await DraftsAsync(s, prebill));
        Assert.Equal((732L, 5002L), await DraftCountersAsync(s, o1, o2));

        // The Payor moves back to the arrangement's office; the Pre-bill keeps what it froze: canceled to adjust, issued again, 732 and 5002.
        (await SetPayorOfficeAsync(s, arrangement, s.HoldingPerson, null)).EnsureSuccessStatusCode();
        await PostAsync(diego, $"/api/prebills/{prebill}/draft-invoices/cancel", new { version = await VersionAsync(s, prebill), instruction = "Conferir" }, HttpStatusCode.OK);
        await PostAsync(s.Admin, $"/api/prebills/{prebill}/return-to-review", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.OK);
        await ForwardAndIssueAsync(s, diego, prebill);
        Assert.Equal([(1, 731L, o1), (1, 732L, o1), (2, 5001L, o2), (2, 5002L, o2)], await DraftsAsync(s, prebill));
        Assert.Equal((733L, 5003L), await DraftCountersAsync(s, o1, o2));

        // A third office without a draft series: the preview says so and the issue takes no number in any office. Office ids are UUID v7,
        // so this later office sorts after o1 in InvoiceNumbering.OfficeOrder: o1's series is taken first and then rolled back with the
        // refusal, which is what the unchanged counters below prove.
        var o3 = Guid.Parse((string)(await s.Admin.PostAsJsonAsync("/api/reference-lists/offices", new { code = "TST-OF3", name = "Unidade fictícia 3" }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!);
        var other = await TwoPayorArrangementAsync(s, "Outro contrato");
        (await SetPayorOfficeAsync(s, other, s.HoldingPerson, o3)).EnsureSuccessStatusCode();
        var refused = (await GenerateAsync(s, [other]))[0];
        await ConcludeAllAsync(s, refused);
        await PostAsync(diego, $"/api/prebills/{refused}/forward", new { version = await VersionAsync(s, refused) }, HttpStatusCode.OK);
        Assert.Contains("no-series", (await PostAsync(diego, $"/api/prebills/{refused}/issue/preview", new { }, HttpStatusCode.OK))["problems"]!.AsArray().Select(p => (string)p!));
        var job = await IssueAsync(diego, refused);
        await RunJobsAsync(s);
        Assert.Equal("no-series", (string)(await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!["units"]![0]!["code"]!);
        Assert.Equal((733L, 5003L), await DraftCountersAsync(s, o1, o2));
        Assert.Empty(await DraftsAsync(s, refused));
    }

    /// <summary>
    /// Three Payors whose offices are not adjacent (invoices.md §3.3): the first bills from the arrangement's office, the second from
    /// another, the third has the arrangement's office as an explicit override. Each office's Drafts take consecutive numbers in Payor
    /// order, and an override equal to the arrangement's office lands in the same series as no override: 731, 5001, 732.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task Payors_of_one_office_take_consecutive_numbers_in_Payor_order_even_when_another_office_is_between_them()
    {
        var s = await SetupAsync("di_payor_office_order");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var (o1, o2) = (Guid.Parse(s.Office), await SecondOfficeAsync(s, firstNumber: 5001));
        var third = await ThirdPayorAsync(s);
        var arrangement = await PayorsArrangementAsync(s, "Contrato com três pagadores", [(s.ClientPerson, 40m, null), (s.HoldingPerson, 35m, o2), (third, 25m, o1)]);

        var prebill = (await GenerateAsync(s, [arrangement]))[0];
        await ConcludeAllAsync(s, prebill);
        ct.ThrowIfCancellationRequested();
        await ForwardAndIssueAsync(s, diego, prebill);
        Assert.Equal([(1, 731L, o1), (2, 5001L, o2), (3, 732L, o1)], await DraftsAsync(s, prebill));
        Assert.Equal((733L, 5002L), await DraftCountersAsync(s, o1, o2));
    }

    /// <summary>
    /// Two Pre-bills whose Payors bill from the same two offices in opposite Payor order, issued by two workers at the same moment: the
    /// series rows are always locked in <c>InvoiceNumbering.OfficeOrder</c>, never in Payor order, so one waits for the other instead of
    /// deadlocking (a deadlock would end one unit <c>busy</c>), and each office's numbers stay gapless.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task Two_Pre_bills_with_Payor_offices_in_opposite_order_issued_together_both_issue_gapless()
    {
        var s = await SetupAsync("di_payor_office_cross");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var elisa = s.As("elisa.billingadmin");
        var (o1, o2) = (Guid.Parse(s.Office), await SecondOfficeAsync(s, firstNumber: 5001));
        var forward = await PayorsArrangementAsync(s, "Contrato em ordem", [(s.ClientPerson, 60m, o1), (s.HoldingPerson, 40m, o2)]);
        var backward = await PayorsArrangementAsync(s, "Contrato invertido", [(s.ClientPerson, 60m, o2), (s.HoldingPerson, 40m, o1)]);
        var p = await GenerateAsync(s, [forward, backward]);
        foreach (var prebill in p)
        {
            await ConcludeAllAsync(s, prebill);
            await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.OK);
        }

        // Both units reach the take before either starts it.
        var arrived = p.ToDictionary(id => id, _ => new TaskCompletionSource());
        s.Checkpoints.At = async (point, id) =>
        {
            if (point == IssueCheckpoint.BeforeTake && arrived.TryGetValue(id, out var mine))
            {
                mine.TrySetResult();
                await Task.WhenAll(arrived.Values.Select(a => a.Task)).WaitAsync(TimeSpan.FromSeconds(60), ct);
            }
        };
        try
        {
            await IssueAsync(diego, p[0]);
            await IssueAsync(elisa, p[1]);
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        var (first, second) = (await DraftsAsync(s, p[0]), await DraftsAsync(s, p[1]));
        var drafts = first.Concat(second).ToList();
        Assert.Equal(4, drafts.Count);
        Assert.Equal([731L, 732L], drafts.Where(d => d.Item3 == o1).Select(d => d.Item2).Order());
        Assert.Equal([5001L, 5002L], drafts.Where(d => d.Item3 == o2).Select(d => d.Item2).Order());
        Assert.Equal([(1, o1), (2, o2)], first.Select(d => (d.Item1, d.Item3)));
        Assert.Equal([(1, o2), (2, o1)], second.Select(d => (d.Item1, d.Item3)));
        Assert.Equal((733L, 5003L), await DraftCountersAsync(s, o1, o2));
    }

    /// <summary>
    /// invoices.md §3.4.3 item i: a run that outlived its lease (attempt 1, held inside its chunk of Issuance rows: written under its
    /// fence, not committed) meets the newer run (attempt 2), whose stamp waits for that chunk, deletes its rows and issues: the older run
    /// stops at its next write (its commit), and the
    /// Draft is numbered once with rows that add up to it.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task An_older_run_that_outlived_its_lease_stops_at_its_next_write_and_the_newer_run_issues_once()
    {
        var s = await SetupAsync("di_fence");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var p = await ForwardedAsync(s, diego, ["Cliente A"]);
        var requestId = Guid.Parse(await IssueAsync(diego, p[0])); // queued, never run by the job runner here
        var held = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var holds = 0;
        s.Checkpoints.At = async (point, id) =>
        {
            if (point == IssueCheckpoint.InRows && id == p[0] && Interlocked.Increment(ref holds) == 1)
            {
                held.SetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            }
        };
        try
        {
            await using var older = s.Factory.Services.CreateTenantScope(s.Tenant);
            var olderRun = Task.Run(async () => await UnitAsync(older, requestId, attempt: 1), ct);
            await held.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);

            await using var newer = s.Factory.Services.CreateTenantScope(s.Tenant);
            var newerRun = Task.Run(async () => await UnitAsync(newer, requestId, attempt: 2), ct);
            await Task.Delay(TimeSpan.FromSeconds(1), ct); // the newer run's stamp is waiting for the older chunk's row lock
            Assert.False(newerRun.IsCompleted);
            release.SetResult();
            var (issuance, refusal, numbers) = await newerRun;
            Assert.Null(refusal);
            Assert.Equal([731L], numbers.Select(n => n.Number));
            Assert.NotNull(issuance);
            await Assert.ThrowsAsync<IssueFencedException>(() => olderRun);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        Assert.Equal([731L], await DraftNumbersAsync(diego, p[0]));
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var issued = await db.Issuances.AsNoTracking().SingleAsync(i => i.PrebillId == p[0], ct);
        Assert.Equal((IssuanceState.Done, 2), (issued.State, issued.RunAttempt));
        var draft = await db.DraftInvoices.AsNoTracking().SingleAsync(d => d.PrebillId == p[0], ct);
        Assert.Equal(draft.Gross, await db.IssuanceAmounts.Where(a => a.IssuanceId == issued.Id).SumAsync(a => a.Gross, ct));
        Assert.Equal(1, await db.IssuanceAmounts.CountAsync(a => a.IssuanceId == issued.Id, ct));
    }

    /// <summary>
    /// invoices.md §3.4.3 items i and vi, Fable F3 and F4: the job ends (timed out) while a run is still writing a chunk of Issuance rows.
    /// Failing the unit waits for the Issuance's row, so the chunk commits first and its rows are deleted with the others: the Issuance
    /// ends failed with no row, the Pre-bill back to Encaminhada para minuta, the unit refused not-run and the request ended with its count.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_job_ending_while_a_chunk_is_written_fails_the_Issuance_without_rows_and_ends_the_request()
    {
        var s = await SetupAsync("di_end_chunk");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var p = await ForwardedAsync(s, diego, ["Cliente A"]);
        var job = await IssueAsync(diego, p[0]);
        var requestId = Guid.Parse(job);
        var held = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var holds = 0;
        s.Checkpoints.At = async (point, id) =>
        {
            if (point == IssueCheckpoint.InRows && id == p[0] && Interlocked.Increment(ref holds) == 1)
            {
                held.SetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            }
        };
        try
        {
            await using var running = s.Factory.Services.CreateTenantScope(s.Tenant);
            var run = Task.Run(async () => await UnitAsync(running, requestId, attempt: 1), ct);
            await held.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);

            await using var ending = s.Factory.Services.CreateTenantScope(s.Tenant);
            var issuer = ending.ServiceProvider.GetServices<LegalDesk.Platform.Jobs.Contracts.IJobHandler>().OfType<DraftInvoiceIssuer>().Single();
            var end = Task.Run(() => issuer.EndedAsync(new LegalDesk.Platform.Jobs.Contracts.JobEnd(Guid.NewGuid(), requestId, LegalDesk.Platform.Jobs.Contracts.JobOutcome.TimedOut, "timeout"), ct), ct);
            await Task.Delay(TimeSpan.FromSeconds(1), ct); // waiting for the Issuance's row, which the chunk holds
            Assert.False(end.IsCompleted);
            release.SetResult();
            await end;
            var (_, refusal, numbers) = await run;
            Assert.Empty(numbers);
            Assert.NotNull(refusal);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var failed = await db.Issuances.AsNoTracking().SingleAsync(i => i.PrebillId == p[0], ct);
        Assert.Equal((IssuanceState.Failed, "not-finished"), (failed.State, failed.FailureCode));
        Assert.Equal(0, await db.IssuanceAmounts.CountAsync(a => a.IssuanceId == failed.Id, ct));
        var request = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!;
        Assert.Equal(("Ended", 0, 1), ((string)request["state"]!, (int)request["issued"]!, (int)request["refused"]!));
        Assert.Equal(("Refused", "not-run"), ((string)request["units"]![0]!["outcome"]!, (string)request["units"]![0]!["code"]!));
        var view = await IssueViewAsync(diego, p[0]);
        Assert.Equal(("ForwardedDraft", 0), ((string)view["state"]!, view["drafts"]!.AsArray().Count));
    }

    /// <summary>
    /// invoices.md §3.4.3 item ii, whatever the workers' clocks say (Fable F1): after a Draft numbered on Wednesday 6 January, a worker
    /// whose clock still reads Tuesday 23:59 dates its unit Tuesday at the start, and the commit re-dates it to Wednesday (the series'
    /// last date), never leaving a higher number dated earlier; a unit dated Wednesday and resumed by a worker still on Tuesday keeps
    /// Wednesday, never dated back.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_worker_whose_clock_is_behind_never_dates_a_higher_number_earlier_nor_dates_a_unit_back()
    {
        var s = await SetupAsync("di_skew");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var p = await ForwardedAsync(s, diego, ["Cliente A", "Cliente B", "Cliente C"]);
        var wednesday = new DateTimeOffset(2027, 1, 6, 0, 0, 30, TimeSpan.FromHours(-3)).ToUniversalTime();
        var tuesdayLate = new DateTimeOffset(2027, 1, 5, 23, 59, 50, TimeSpan.FromHours(-3)).ToUniversalTime();

        s.Clock.Now = wednesday;
        await IssueAsync(diego, p[0]);
        await RunJobsAsync(s);

        s.Clock.Now = tuesdayLate; // a worker behind: its start dates Tuesday
        await IssueAsync(diego, p[1]);
        await RunJobsAsync(s);

        s.Clock.Now = wednesday;
        var failedOnce = 0;
        s.Checkpoints.At = (point, id) =>
        {
            if (point == IssueCheckpoint.AfterSave && id == p[2] && Interlocked.Exchange(ref failedOnce, 1) == 0)
            {
                s.Clock.Now = tuesdayLate; // the unit dated Wednesday is resumed by a worker still on Tuesday
                throw new InvalidOperationException("simulated: the commit fails once, the unit resumes");
            }

            return Task.CompletedTask;
        };
        try
        {
            await IssueAsync(diego, p[2]);
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        var drafts = new List<(long Number, string Date)>();
        foreach (var prebill in p)
        {
            var draft = (await IssueViewAsync(diego, prebill))["drafts"]![0]!;
            drafts.Add(((long)draft["number"]!, (string)draft["issueDate"]!));
        }

        Assert.Equal([(731L, "2027-01-06"), (732L, "2027-01-06"), (733L, "2027-01-06")], drafts);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var issuances = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Issuances.AsNoTracking()
            .Where(i => i.State == IssuanceState.Done).ToDictionaryAsync(i => i.PrebillId, ct);
        Assert.Null(issuances[p[0]].RedatedAt);
        Assert.NotNull(issuances[p[1]].RedatedAt); // Tuesday → Wednesday at its commit
        Assert.Null(issuances[p[2]].RedatedAt);    // kept Wednesday when resumed on Tuesday
        var series = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().InvoiceSeries.AsNoTracking().SingleAsync(ct);
        Assert.Equal(new DateOnly(2027, 1, 6), series.LastIssueDate);
    }

    /// <summary>
    /// invoices.md §3.4.3 item ii: a unit started at 23:59 that reaches its commit after midnight is re-dated to the new day before it
    /// keeps a number (the first take rolls back), and its due date follows the new issue date.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_unit_committing_after_midnight_is_dated_the_day_its_number_is_taken()
    {
        var s = await SetupAsync("di_midnight");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var p = await ForwardedAsync(s, diego, ["Cliente A"]);
        var evening = new DateTimeOffset(2027, 1, 5, 23, 59, 0, TimeSpan.FromHours(-3)).ToUniversalTime();
        s.Clock.Now = evening;
        var takes = 0;
        s.Checkpoints.At = (point, id) =>
        {
            if (point == IssueCheckpoint.AfterTake && id == p[0] && Interlocked.Increment(ref takes) == 1)
            {
                s.Clock.Now = evening.AddMinutes(2); // 00:01 on Wednesday 6 January, while the series is held
            }

            return Task.CompletedTask;
        };
        try
        {
            await IssueAsync(diego, p[0]);
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        Assert.Equal(2, takes);
        var view = await IssueViewAsync(diego, p[0]);
        var draft = view["drafts"]![0]!;
        Assert.Equal(("DraftIssued", 731L, "2027-01-06"), ((string)view["state"]!, (long)draft["number"]!, (string)draft["issueDate"]!));
        Assert.Equal(DateOnly.Parse((string)draft["issueDate"]!, System.Globalization.CultureInfo.InvariantCulture).AddDays(30),
            DateOnly.Parse((string)draft["dueDate"]!, System.Globalization.CultureInfo.InvariantCulture));
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var issuance = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Issuances.AsNoTracking().SingleAsync(i => i.PrebillId == p[0], ct);
        Assert.Equal((new DateOnly(2027, 1, 6), evening.AddMinutes(2)), (issuance.IssueDate, issuance.RedatedAt!.Value));
    }

    /// <summary>
    /// invoices.md §3.4.3 item vi: a unit whose commit fails technically on every start is refused <c>failed</c> after its third start,
    /// keeping no number, and the next Pre-bill of the same request is issued with the first number.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_unit_failing_on_every_start_is_refused_failed_and_the_requests_other_units_are_issued()
    {
        var s = await SetupAsync("di_poison");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var elisa = s.As("elisa.billingadmin");
        var p = await ForwardedAsync(s, elisa, ["Cliente A", "Cliente B"]);
        var failures = 0;
        s.Checkpoints.At = (point, id) =>
        {
            if (point == IssueCheckpoint.AfterSave && id == p[0])
            {
                Interlocked.Increment(ref failures);
                throw new InvalidOperationException("simulated: a defect that fails this Pre-bill's commit every time");
            }

            return Task.CompletedTask;
        };
        string job;
        try
        {
            job = (string)(await PostAsync(elisa, "/api/prebills/issue", new { prebillIds = new[] { p[0], p[1] } }, HttpStatusCode.Accepted))["jobId"]!;
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        Assert.Equal(IssueRequestUnit.MaxAttempts, failures);
        var request = (await elisa.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!;
        Assert.Equal((1, 1), ((int)request["issued"]!, (int)request["refused"]!));
        Assert.Equal(("Refused", "failed"), ((string)request["units"]![0]!["outcome"]!, (string)request["units"]![0]!["code"]!));
        Assert.Equal(("Issued", 731L), ((string)request["units"]![1]!["outcome"]!, (long)request["units"]![1]!["firstNumber"]!));
        var failed = await IssueViewAsync(elisa, p[0]);
        Assert.Equal(("ForwardedDraft", 0), ((string)failed["state"]!, failed["drafts"]!.AsArray().Count));

        // Fixed, it issues with the next number: the failed unit kept none.
        await IssueAsync(elisa, p[0]);
        await RunJobsAsync(s);
        Assert.Equal([732L], await DraftNumbersAsync(elisa, p[0]));
    }

    /// <summary>
    /// invoices.md §4 "How it is tested", §3.4.3 item iii: two issue jobs run at once over 20 Pre-bills of ten Payors each (200 Drafts in
    /// one office's series) while the day turns at midnight half way: the numbers are one contiguous range with no repeat, each
    /// Pre-bill's Drafts are consecutive in Payor order, and along the series a higher number never has an earlier issue date.
    /// </summary>
    [Fact(Timeout = 600_000)]
    public async Task Two_concurrent_issue_jobs_across_midnight_number_200_drafts_gapless_and_chronological()
    {
        var s = await SetupAsync("di_scale");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var (diego, elisa) = (s.As("diego.billing"), s.As("elisa.billingadmin"));
        var payors = new List<string> { s.ClientPerson, s.HoldingPerson };
        for (var i = 0; i < 8; i++)
        {
            payors.Add(await PayorPersonAsync(s, $"Pagador Fictício {i:D2}", 200 + i));
        }

        var arrangements = new List<string>();
        for (var a = 0; a < 20; a++)
        {
            arrangements.Add(await PayorsArrangementAsync(s, $"Contrato {a:D2}", [.. payors.Select(person => (person, 10m, (Guid?)null))]));
        }

        var p = await GenerateAsync(s, [.. arrangements]);
        foreach (var prebill in p)
        {
            await ConcludeAllAsync(s, prebill);
            await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.OK);
        }

        var evening = new DateTimeOffset(2027, 1, 5, 23, 59, 0, TimeSpan.FromHours(-3)).ToUniversalTime();
        s.Clock.Now = evening;
        var commits = 0;
        var inFlight = new HashSet<Guid>();
        var overlap = 0;
        s.Checkpoints.At = (point, id) =>
        {
            lock (inFlight)
            {
                if (point == IssueCheckpoint.BeforeRows)
                {
                    inFlight.Add(id);
                    overlap = Math.Max(overlap, inFlight.Count);
                }
                else if (point == IssueCheckpoint.AfterCommit)
                {
                    inFlight.Remove(id);
                }
            }

            if (point == IssueCheckpoint.AfterCommit && Interlocked.Increment(ref commits) == 10)
            {
                s.Clock.Now = evening.AddMinutes(2);
            }

            return Task.CompletedTask;
        };
        try
        {
            await PostAsync(diego, "/api/prebills/issue", new { prebillIds = p.Where((_, i) => i % 2 == 0) }, HttpStatusCode.Accepted);
            await PostAsync(elisa, "/api/prebills/issue", new { prebillIds = p.Where((_, i) => i % 2 == 1) }, HttpStatusCode.Accepted);
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var drafts = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().DraftInvoices.AsNoTracking()
            .Select(d => new { d.PrebillId, d.PayorPosition, d.Number, d.IssueDate }).ToListAsync(ct);
        Assert.Equal(200, drafts.Count);
        var byNumber = drafts.OrderBy(d => d.Number).ToList();
        Assert.Equal(Enumerable.Range(731, 200).Select(n => (long)n), byNumber.Select(d => d.Number));
        for (var i = 1; i < byNumber.Count; i++)
        {
            Assert.True(byNumber[i - 1].IssueDate <= byNumber[i].IssueDate, $"{byNumber[i].Number} is dated before {byNumber[i - 1].Number}");
        }

        foreach (var group in drafts.GroupBy(d => d.PrebillId))
        {
            var ordered = group.OrderBy(d => d.PayorPosition).Select(d => d.Number).ToList();
            Assert.Equal(Enumerable.Range((int)ordered[0], 10).Select(n => (long)n), ordered);
        }

        Assert.Equal([new DateOnly(2027, 1, 5), new DateOnly(2027, 1, 6)], drafts.Select(d => d.IssueDate).Distinct().Order());
        Assert.True(overlap >= 2, "The two jobs never had units in flight at the same time.");
        Assert.True(await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Issuances.AnyAsync(i => i.RedatedAt != null, ct),
            "No unit was in flight when the day turned: the re-date was not exercised.");
    }

    /// <summary>Runs one unit of the request directly, as a job run of <paramref name="attempt"/> would.</summary>
    private static async Task<(Guid? Issuance, string? Refusal, IReadOnlyList<(long Number, Guid SeriesId)> Numbers)> UnitAsync(
        AsyncServiceScope scope, Guid requestId, int attempt)
    {
        var issuer = scope.ServiceProvider.GetServices<LegalDesk.Platform.Jobs.Contracts.IJobHandler>().OfType<DraftInvoiceIssuer>().Single();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var unit = await db.IssueRequestUnits.AsNoTracking().SingleAsync(u => u.RequestId == requestId, TestContext.Current.CancellationToken);
        return await issuer.RunUnitAsync(requestId, "diego.billing", unit, attempt, TestContext.Current.CancellationToken);
    }

    /// <summary>A Client's Person with an address, to be a Payor.</summary>
    private static async Task<string> PayorPersonAsync(Setup s, string name, int n)
    {
        var client = await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Individual", name, taxId = Cpf(n), addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, s.Ct).OkAsync(s.Ct, HttpStatusCode.Created);
        return (string)client["person"]!["id"]!;
    }

    /// <summary>
    /// A Pre-bill without a billing office (one generated before the office was required, left without one) can't be issued: the preview
    /// shows <c>no-billing-office</c>, the job refuses it with that code before any number is taken, no series moves, and the Pre-bill
    /// goes back to <i>Encaminhada para minuta</i>.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_Pre_bill_without_a_billing_office_is_refused_and_takes_no_number()
    {
        var s = await SetupAsync("di_no_office");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var (o1, o2) = (Guid.Parse(s.Office), await SecondOfficeAsync(s, firstNumber: 5001));
        var prebill = (await ForwardedAsync(s, diego, ["Fábio Sem Unidade"]))[0];
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await db.Prebills.Where(p => p.Id == prebill).ExecuteUpdateAsync(u => u.SetProperty(p => p.BillingOfficeId, (Guid?)null), ct);
            // Its Payor rows from before 2026-12-04 froze no office of their own either (they mean the Pre-bill's).
            await db.PrebillPayorTotals.Where(t => t.PrebillId == prebill).ExecuteUpdateAsync(u => u.SetProperty(t => t.BillingOfficeId, (Guid?)null), ct);
        }

        var preview = await PostAsync(diego, $"/api/prebills/{prebill}/issue/preview", new { }, HttpStatusCode.OK);
        Assert.Contains("no-billing-office", preview["problems"]!.AsArray().Select(p => (string)p!));

        var job = await IssueAsync(diego, prebill);
        await RunJobsAsync(s);
        var request = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!;
        Assert.Equal(("Refused", "no-billing-office"), ((string)request["units"]![0]!["outcome"]!, (string)request["units"]![0]!["code"]!));
        var view = await IssueViewAsync(diego, prebill);
        Assert.Equal(("ForwardedDraft", 0), ((string)view["state"]!, view["drafts"]!.AsArray().Count));
        Assert.Equal((731L, 5001L), await DraftCountersAsync(s, o1, o2));
    }

    /// <summary>
    /// The <c>ArrangementBillingOffice</c> backfill (<see cref="BillingOfficeSql.Backfill"/>, the migration's own frozen SQL) on the
    /// database the run uses, PostgreSQL or Oracle, over rows reshaped by SQL into one case each: an arrangement presented as a Matter
    /// (its office, not that of an older row of another Matter), one whose older fees row is closed (the Matter in force), one left with
    /// services and expenses rows only, one whose only Matter has no Office (none, and <i>Incomplete</i> at once), one with no rows, one the
    /// Pre-load brought (none: the Pre-load sets it); and
    /// Pre-bills issued and <i>Em ajuste</i> (the office of their latest Draft Invoice, not their arrangement's), open on an arrangement
    /// without an office (their first section's Matter), open on an arrangement the Pre-load brought (none) and canceled (none). Run again, it changes nothing.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task The_billing_office_backfill_takes_each_arrangements_and_Pre_bills_office()
    {
        var s = await SetupAsync("di_office_backfill");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var o1 = Guid.Parse(s.Office);
        var o2 = Guid.Parse((string)(await s.Admin.PostAsJsonAsync("/api/reference-lists/offices", new { code = "TST-OF2", name = "Unidade fictícia 2" }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!);

        // Pre-bills: issued, issued then its drafts canceled (Em ajuste), open, and one to be canceled.
        var withPrebills = new List<string>();
        foreach (var name in new[] { "Ana Emitida", "Bia Ajuste", "Caio Aberto", "Duda Cancelado", "Gabi Migrada" })
        {
            withPrebills.Add(await OnePayorArrangementAsync(s, name));
        }

        var prebills = await GenerateAsync(s, [.. withPrebills]);
        var (issued, adjusting, open, canceled, migratedOpen) = (prebills[0], prebills[1], prebills[2], prebills[3], prebills[4]);
        foreach (var p in new[] { issued, adjusting })
        {
            await ConcludeAllAsync(s, p);
            await ForwardAndIssueAsync(s, diego, p);
        }

        await PostAsync(diego, $"/api/prebills/{adjusting}/draft-invoices/cancel", new { version = await VersionAsync(s, adjusting), instruction = "Conferir" }, HttpStatusCode.OK);

        // Arrangements only: a Matter of each case, on its own arrangement.
        async Task<(Guid Matter, Guid Arrangement)> OwnAsync(string title, Guid office, string openedOn = "2026-01-05")
        {
            var matter = await Id(s.Admin.PostAsJsonAsync("/api/matters", new { clientId = s.Client, title, openedOn, officeId = office }, ct), ct);
            return (Guid.Parse(matter), Guid.Parse((string)(await s.Admin.OwnArrangementAsync(matter, ct))["id"]!));
        }

        var (presented, presentedArrangement) = await OwnAsync("Caso apresentado", o1);
        var (older, olderArrangement) = await OwnAsync("Caso mais antigo", o2);
        var (current, currentArrangement) = await OwnAsync("Caso vigente", o1);
        var (closed, closedArrangement) = await OwnAsync("Caso encerrado", o2);
        var (officeless, officelessArrangement) = await OwnAsync("Caso sem unidade", o1, openedOn: "2026-02-02");
        var (_, migratedArrangement) = await OwnAsync("Caso migrado", o1);

        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var oracle = db.IsOracle();
        string L(Guid id) => oracle ? $"HEXTORAW('{Convert.ToHexString(id.ToByteArray())}')" : $"'{id}'";
        string Arrangement(string id) => L(Guid.Parse(id));
        foreach (var sql in new[]
        {
            // As before the migration: no office anywhere, every arrangement Ready.
            "UPDATE billing_arrangement SET billing_office_id = NULL, status = 'Ready'",
            "UPDATE prebill SET billing_office_id = NULL",

            // Presented as its Matter; another Matter's rows, created earlier, join it.
            $"UPDATE billing_arrangement SET presented_as_matter_id = {L(presented)} WHERE id = {L(presentedArrangement)}",
            $"UPDATE billing_coverage SET arrangement_id = {L(presentedArrangement)}, created_at = created_at - INTERVAL '1' DAY WHERE matter_id = {L(older)}",

            // Not presented as one; an older fees row of another Matter, closed since.
            $"UPDATE billing_arrangement SET presented_as_matter_id = NULL WHERE id = {L(currentArrangement)}",
            $"UPDATE billing_coverage SET arrangement_id = {L(currentArrangement)}, to_month = from_month, created_at = created_at - INTERVAL '1' DAY " +
            $"WHERE matter_id = {L(closed)} AND item_kind = 'Fees'",

            // Its only Matter has no Office.
            $"UPDATE matter SET office_id = NULL WHERE id = {L(officeless)}",

            // Issued and Em ajuste: their arrangement's Matter moved to another Office since.
            $"UPDATE matter SET office_id = {L(o2)} WHERE id IN (SELECT matter_id FROM billing_coverage WHERE arrangement_id IN ({Arrangement(withPrebills[0])}, {Arrangement(withPrebills[1])}))",

            // Open: its arrangement now bills only the Matter without an Office; its section's Matter is in the second Office.
            $"UPDATE matter SET office_id = {L(o2)} WHERE id IN (SELECT matter_id FROM prebill_matter WHERE prebill_id = {L(open)})",
            $"UPDATE billing_coverage SET matter_id = {L(officeless)} WHERE arrangement_id = {Arrangement(withPrebills[2])}",

            $"UPDATE prebill SET state = 'Canceled' WHERE id = {L(canceled)}",

            // Brought by the Pre-load: its Matter's Office is the legacy Caso's own, so the next Pre-load run sets its office.
            $"UPDATE billing_arrangement SET legacy_source = 'ldesk.cad_caso', legacy_id = 'm-sintetico' WHERE id = {L(migratedArrangement)}",

            // An open Pre-bill of an arrangement the Pre-load brought: never its section's Matter's Office (the legacy Caso's own).
            $"UPDATE billing_arrangement SET legacy_source = 'ldesk.cad_caso', legacy_id = 'm-sintetico-2' WHERE id = {Arrangement(withPrebills[4])}",
        })
        {
            await db.Database.ExecuteSqlRawAsync(sql, ct);
        }

        var arrangements = new Dictionary<Guid, (Guid? Office, string Status)>();
        var offices = new Dictionary<Guid, Guid?>();
        for (var run = 0; run < 2; run++)
        {
            foreach (var statement in BillingOfficeSql.Backfill(oracle))
            {
                await db.Database.ExecuteSqlRawAsync(statement, ct); // the migration's own frozen SQL
            }

            db.ChangeTracker.Clear();
            var nowArrangements = await db.Arrangements.AsNoTracking().ToDictionaryAsync(a => a.Id, a => (a.BillingOfficeId, a.Status.ToString()), ct);
            var nowPrebills = await db.Prebills.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.BillingOfficeId, ct);
            if (run == 1)
            {
                Assert.Equal(arrangements, nowArrangements); // run again, it changes nothing
                Assert.Equal(offices, nowPrebills);
            }

            (arrangements, offices) = (nowArrangements, nowPrebills);
        }

        Assert.Equal((o1, "Ready"), (arrangements[presentedArrangement].Office, arrangements[presentedArrangement].Status));
        Assert.Equal((null, "Incomplete"), (arrangements[olderArrangement].Office, arrangements[olderArrangement].Status)); // no rows left
        Assert.Equal(o1, arrangements[currentArrangement].Office);
        Assert.Equal(o2, arrangements[closedArrangement].Office); // services and expenses rows only
        Assert.Equal((null, "Incomplete"), (arrangements[officelessArrangement].Office, arrangements[officelessArrangement].Status));
        Assert.Equal((null, "Incomplete"), (arrangements[migratedArrangement].Office, arrangements[migratedArrangement].Status));
        Assert.Equal((null, "Incomplete"), (arrangements[Guid.Parse(withPrebills[2])].Office, arrangements[Guid.Parse(withPrebills[2])].Status));
        Assert.Equal((o2, o2), (arrangements[Guid.Parse(withPrebills[0])].Office, arrangements[Guid.Parse(withPrebills[1])].Office));

        Assert.Equal(o1, offices[issued]); // its Draft Invoices' office, not its arrangement's
        Assert.Equal(o1, offices[adjusting]);
        Assert.Equal(o2, offices[open]); // its first section's Matter
        Assert.Null(offices[canceled]);
        Assert.Null(offices[migratedOpen]); // refused no-billing-office until generated again after the next Pre-load
        Assert.Equal((null, "Incomplete"), (arrangements[Guid.Parse(withPrebills[4])].Office, arrangements[Guid.Parse(withPrebills[4])].Status));
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------------------------

    /// <summary>A second office with its own draft series from <paramref name="firstNumber"/>.</summary>
    private static async Task<Guid> SecondOfficeAsync(Setup s, long firstNumber)
    {
        var office = (string)(await s.Admin.PostAsJsonAsync("/api/reference-lists/offices", new { code = "TST-OF2", name = "Unidade fictícia 2" }, s.Ct)
            .OkAsync(s.Ct, HttpStatusCode.Created))["id"]!;
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = office, document = "Draft", kind = "Standard", firstNumber }, s.Ct).OkAsync(s.Ct, HttpStatusCode.Created);
        return Guid.Parse(office);
    }

    /// <summary>The next numbers of the two offices' draft series.</summary>
    private static async Task<(long, long)> DraftCountersAsync(Setup s, Guid first, Guid second)
    {
        var series = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/invoice-series", s.Ct))!.Where(r => (string)r!["document"]! == "Draft")
            .ToDictionary(r => Guid.Parse((string)r!["officeId"]!), r => (long)r!["nextNumber"]!);
        return (series[first], series[second]);
    }

    /// <summary>Sets one Payor's own billing office through the API (null: the arrangement's); every other Payor keeps none.</summary>
    private static async Task<HttpResponseMessage> SetPayorOfficeAsync(Setup s, string arrangement, string person, Guid? office)
    {
        var a = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement}", s.Ct))!;
        return await s.Admin.PutAsJsonAsync($"/api/billing-arrangements/{arrangement}", new
        {
            version = (int)a["version"]!,
            name = (string)a["name"]!,
            feeTypeId = (string?)a["feeType"]?["id"],
            currency = (string)a["currency"]!,
            invoiceLanguage = (string)a["invoiceLanguage"]!,
            payors = a["payors"]!.AsArray().Select(p => new
            {
                personId = (string)p!["personId"]!,
                addressId = (string?)p["addressId"],
                share = (decimal)p["share"]!,
                overrides = new { billingOfficeId = (string)p["personId"]! == person ? office : null },
            }).ToArray(),
        }, s.Ct);
    }

    /// <summary>A Pre-bill's Draft Invoices as (Payor position, number, office), in that order.</summary>
    private static async Task<List<(int, long, Guid)>> DraftsAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return [.. (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().DraftInvoices.AsNoTracking().Where(d => d.PrebillId == prebill)
            .Select(d => new { d.PayorPosition, d.Number, d.OfficeId }).ToListAsync(s.Ct))
            .Select(d => (d.PayorPosition, d.Number, d.OfficeId)).Order()];
    }

    /// <summary>Moves the arrangement's billing office behind the API (its office is what changes, nothing else).</summary>
    private static async Task SetArrangementOfficeAsync(Setup s, Guid arrangement, Guid office)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(a => a.Id == arrangement)
            .ExecuteUpdateAsync(u => u.SetProperty(a => a.BillingOfficeId, (Guid?)office), s.Ct);
    }

    /// <summary>One single-Payor arrangement per name, its Pre-bill generated, concluded and forwarded for draft invoice.</summary>
    private async Task<List<Guid>> ForwardedAsync(Setup s, HttpClient who, string[] names)
    {
        var arrangements = new List<string>();
        foreach (var name in names)
        {
            arrangements.Add(await OnePayorArrangementAsync(s, name));
        }

        var prebills = await GenerateAsync(s, [.. arrangements]);
        foreach (var p in prebills)
        {
            await ConcludeAllAsync(s, p);
            await PostAsync(who, $"/api/prebills/{p}/forward", new { version = await VersionAsync(s, p) }, HttpStatusCode.OK);
        }

        return prebills;
    }

    /// <summary>Posts the issue of one Pre-bill at its current version; returns the request's id (<c>/api/invoice-jobs/{id}</c>).</summary>
    private static async Task<string> IssueAsync(HttpClient who, Guid prebill)
    {
        var version = (int)(await IssueViewAsync(who, prebill))["version"]!;
        return (string)(await PostAsync(who, $"/api/prebills/{prebill}/issue", new { version }, HttpStatusCode.Accepted))["jobId"]!;
    }

    private static async Task<JsonObject> IssueViewAsync(HttpClient who, Guid prebill) =>
        (await who.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/issue", TestContext.Current.CancellationToken))!;

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < 300 && !await condition(); i++)
        {
            await Task.Delay(100, ct);
        }

        Assert.True(await condition(), "The condition was not met within 30 s.");
    }

    private static async Task ForwardAndIssueAsync(Setup s, HttpClient who, Guid prebill)
    {
        await PostAsync(who, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.OK);
        await PostAsync(who, $"/api/prebills/{prebill}/issue", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.Accepted);
        await RunJobsAsync(s);
        var view = (await who.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/issue", s.Ct))!;
        Assert.True((string)view["state"]! == "DraftIssued", view.ToJsonString());
    }

    private static async Task<List<long>> DraftNumbersAsync(HttpClient who, Guid prebill) =>
        (await who.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/issue", TestContext.Current.CancellationToken))!["drafts"]!.AsArray()
            .Select(d => (long)d!["number"]!).ToList();

    private static async Task<int> VersionAsync(Setup s, Guid prebill) =>
        (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/issue", s.Ct))!["version"]!;

    private static async Task ConcludeAllAsync(Setup s, Guid prebill)
    {
        var sections = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters", s.Ct))!["items"]!.AsArray().Count;
        await s.Admin.PostAsJsonAsync($"/api/prebills/{prebill}/sections/conclude", new { state = "open", expectedCount = sections }, s.Ct).OkAsync(s.Ct);
        Assert.Equal("Reviewed", (string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", s.Ct))!["state"]!);
    }

    private static async Task<string> ConflictAsync(HttpClient client, string path, object body) =>
        (string)(await PostAsync(client, path, body, HttpStatusCode.Conflict))["code"]!;

    private static async Task<JsonObject> PostAsync(HttpClient client, string path, object body, HttpStatusCode expected, string? budget = null)
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        var response = budget is null ? await client.SendAsync(request, ct) : await client.MeasuredAsync(budget, request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{path}: {(int)response.StatusCode} {text}");
        return string.IsNullOrEmpty(text) ? [] : JsonNode.Parse(text)!.AsObject();
    }

    private static async Task<JsonObject> GetAsync(HttpClient client, string path, string budget)
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await client.MeasuredAsync(budget, new HttpRequestMessage(HttpMethod.Get, path), ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode} {text}");
        return JsonNode.Parse(text)!.AsObject();
    }

    private static async Task RunJobsAsync(Setup s)
    {
        var runner = s.Factory.Services.GetRequiredService<JobRunner>();
        for (var pass = 0; pass < 5; pass++)
        {
            await runner.StartDueAsync([s.Tenant], s.Ct);
            await runner.DrainAsync();
        }
    }

    /// <summary>A Matter of the office on its own arrangement: Payors Empresa Fictícia 60% and Fictícia Holding 40%, 10% off; 25 hours at 400,00.</summary>
    private static async Task<string> TwoPayorArrangementAsync(Setup s, string title = "Consultoria Fictícia")
    {
        var ct = TestContext.Current.CancellationToken;
        var matter = await Id(s.Admin.PostAsJsonAsync("/api/matters", new { clientId = s.Client, title, openedOn = "2026-01-05", officeId = s.Office }, ct), ct);
        var arrangement = await s.Admin.OwnArrangementAsync(matter, ct);
        await s.Admin.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = (string?)arrangement["feeType"]?["id"],
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = new object[] { new { personId = s.ClientPerson, share = 60m }, new { personId = s.HoldingPerson, share = 40m } },
            discounts = new object[] { new { label = "Desconto contratual", kind = "Percentage", value = 10m } },
        }, ct).OkAsync(ct);
        await EntriesAsync(s, matter, 5, 300);
        return (string)arrangement["id"]!;
    }

    /// <summary>A third Client's Person, with an address, to be a Payor.</summary>
    private static async Task<string> ThirdPayorAsync(Setup s)
    {
        var client = await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Terceira Fictícia Ltda", taxId = "11.444.777/0001-61", addresses = new[] { new { street = "Praça Exemplo", municipalityCode = "3550308", main = true } } },
        }, s.Ct).OkAsync(s.Ct, HttpStatusCode.Created);
        return (string)client["person"]!["id"]!;
    }

    /// <summary>A Matter of the office on its own arrangement, with these Payors (in this order) and their own billing offices, and time to bill.</summary>
    private static async Task<string> PayorsArrangementAsync(Setup s, string title, (string Person, decimal Share, Guid? Office)[] payors)
    {
        var matter = await Id(s.Admin.PostAsJsonAsync("/api/matters", new { clientId = s.Client, title, openedOn = "2026-01-05", officeId = s.Office }, s.Ct), s.Ct);
        var arrangement = await s.Admin.OwnArrangementAsync(matter, s.Ct);
        await s.Admin.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = (string?)arrangement["feeType"]?["id"],
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = payors.Select(p => new { personId = p.Person, share = p.Share, overrides = new { billingOfficeId = p.Office } }).ToArray(),
        }, s.Ct).OkAsync(s.Ct);
        await EntriesAsync(s, matter, 2, 60);
        return (string)arrangement["id"]!;
    }

    /// <summary>A new Client's Matter of the office on its own arrangement (the Client its only Payor), one hour at 400,00.</summary>
    private static async Task<string> OnePayorArrangementAsync(Setup s, string name)
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Individual", name, taxId = Cpf(name.Length + name[^1]), addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        await s.Admin.PutAsJsonAsync($"/api/clients/{client["id"]}/rate-default", new { version = 0, rateTableId = s.Table }, ct).OkAsync(ct);
        var matter = await Id(s.Admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Caso " + name, openedOn = "2026-01-05", officeId = s.Office }, ct), ct);
        await EntriesAsync(s, matter, 1, 60);
        return (string)(await s.Admin.OwnArrangementAsync(matter, ct))["id"]!;
    }

    private static async Task EntriesAsync(Setup s, string matter, int count, int minutes)
    {
        for (var day = 0; day < count; day++)
        {
            await s.Admin.PostAsJsonAsync("/api/time-entries",
                new { professionalId = s.Worker, matterId = matter, activityTypeId = s.Activity, workedOn = $"2026-10-{5 + day:D2}", minutes, narrative = "Pesquisa fictícia", billable = true }, s.Ct)
                .OkAsync(s.Ct, HttpStatusCode.Created);
        }
    }

    /// <summary>One batch over the arrangements, run to its end; the Pre-bills in the order of the arrangements.</summary>
    private static async Task<List<Guid>> GenerateAsync(Setup s, string[] arrangements)
    {
        var ct = TestContext.Current.CancellationToken;
        var batch = (string)(await s.Admin.PostAsJsonAsync("/api/prebill-batches", new { arrangementIds = arrangements, feesTo = "2026-10-31" }, ct).OkAsync(ct, HttpStatusCode.Accepted))["id"]!;
        var runner = s.Factory.Services.GetRequiredService<JobRunner>();
        for (var pass = 0; pass < 50; pass++)
        {
            await runner.StartDueAsync([s.Tenant], ct);
            await runner.DrainAsync();
            if ((string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", ct))!["state"]! == "Finished")
            {
                var ids = new List<Guid>();
                foreach (var arrangement in arrangements)
                {
                    ids.Add(Guid.Parse((string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement}&state=InReview", ct))!["items"]![0]!["id"]!));
                }

                return ids;
            }

            await Task.Delay(100, ct);
        }

        Assert.Fail($"Batch {batch} did not finish.");
        return [];
    }

    private static async Task<string> Id(Task<HttpResponseMessage> call, CancellationToken ct) => (string)(await call.OkAsync(ct, HttpStatusCode.Created))["id"]!;

    private async Task<Setup> SetupAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var checkpoints = new TestCheckpoints();
        var clock = new FixedClock(Now);
        var baseFactory = new ApiFactory(database);
        var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services
            .AddSingleton(TestJob.Options).AddSingleton(new PrebillReviewOptions()).AddSingleton<TimeProvider>(clock)
            .AddSingleton<IIssueCheckpoints>(checkpoints)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/me/access", ct)).StatusCode);
        var sr = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "SR", name = "Sócio" }, ct), ct);
        var table = await Id(api.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "Padrão", currency = "BRL", effectiveFrom = "2026-01-01" }, ct), ct);
        var created = (await api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{table}", ct))!;
        await api.PutAsJsonAsync($"/api/rate-tables/{table}/versions/2026-01", new { version = (int)created["version"]!, rates = new[] { new { categoryId = sr, rate = 400m } } }, ct).OkAsync(ct);
        var office = await StaffReferences.OfficeAsync(api);
        var group = await StaffReferences.PracticeGroupAsync(api);
        var person = await Id(api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Carlos Fictício", taxId = "52998224725" }, ct), ct);
        var worker = await Id(api.PostAsJsonAsync("/api/professionals", new
        {
            personId = person,
            initials = "CF",
            startedOn = "2024-01-02",
            period = new { officeId = office, practiceGroupId = group, categoryId = sr, partner = true, dailyHours = 8m },
        }, ct), ct);
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.BillingClerk, ["diego.billing"], ct);
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.BillingAdmin, ["elisa.billingadmin"], ct);
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.Lawyer, ["bruno.lawyer", "gabi.paralegal"], ct);
        var client = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        await api.PutAsJsonAsync($"/api/clients/{client["id"]}/rate-default", new { version = 0, rateTableId = table }, ct).OkAsync(ct);
        var holdingClient = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Fictícia Holding S.A.", taxId = "12.ABC.345/01DE-35", addresses = new[] { new { street = "Avenida Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var holding = (string)holdingClient["person"]!["id"]!;
        await api.PostAsJsonAsync("/api/invoice-series", new { officeId = office, document = "Draft", kind = "Standard", firstNumber = 731 }, ct).OkAsync(ct, HttpStatusCode.Created);
        var activity = await Id(api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct);
        return new Setup(baseFactory, factory, api, ct, tenant, office, table, (string)client["id"]!, (string)client["person"]!["id"]!, holding, worker, activity, checkpoints, clock);
    }

    private static string Cpf(int n)
    {
        var digits = $"{n + 300:D3}{n + 410:D3}{n + 520:D3}".Select(c => c - '0').ToList();
        for (var round = 0; round < 2; round++)
        {
            var sum = digits.Select((d, i) => d * (digits.Count + 1 - i)).Sum();
            var check = sum * 10 % 11;
            digits.Add(check == 10 ? 0 : check);
        }

        return string.Concat(digits);
    }

    /// <summary>Fixed at <see cref="Now"/> unless a test moves it (the midnight cases).</summary>
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        private long ticks = now.UtcTicks;

        /// <summary>Read and written atomically (checkpoint threads move it while both jobs read it), always in UTC.</summary>
        public DateTimeOffset Now
        {
            get => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
            set => Interlocked.Exchange(ref ticks, value.UtcTicks);
        }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record Setup(
        ApiFactory Base, WebApplicationFactory<Program> Factory, HttpClient Admin, CancellationToken Ct, string Tenant, string Office, string Table, string Client,
        string ClientPerson, string HoldingPerson, string Worker, string Activity, TestCheckpoints Checkpoints, FixedClock Clock) : IAsyncDisposable
    {
        public HttpClient As(string login) => Factory.CreateClient().As(login, Tenant, "user");

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await Base.DisposeAsync();
        }
    }
}
