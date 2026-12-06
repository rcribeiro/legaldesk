using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static LegalDesk.Host.Api.Tests.DraftInvoiceHarness;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Invoices from approved Draft Invoices, plan step 4d (docs/specs/invoices.md §3.4 "Issue from approved Draft Invoices", §3.4 step 6
/// level 2a): one Invoice per Draft with the Draft's amounts and frozen Payor data, numbered in the office's invoice series, the Drafts
/// <i>Faturada</i> and linked, the Drafts' Issuance reused (the unit's own holds no rows); <c>draft-not-approved</c> at the request and at
/// the commit; accepted unapproved when the Tenant does not require approval; one live Invoice per Pre-bill and Payor. Synthetic data only.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class InvoiceFromDraftsTests(DatabaseFixture database)
{
    [Fact(Timeout = 300_000)]
    [QueryBudget(IssueBudget)]
    public async Task Approved_drafts_become_invoices_with_their_amounts_and_the_drafts_are_invoiced()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, "ifd_issue");
        var diego = s.As("diego.billing");
        await InvoiceSeriesAsync(s);
        var prebill = await DraftsIssuedAsync(s, diego);
        var drafts = await DraftsAsync(s, prebill);
        Assert.Equal(2, drafts.Count);

        // Not every Draft approved: refused at once, nothing queued.
        await ApproveAsync(diego, drafts[0].Id);
        Assert.Equal(DraftInvoiceIssuer.DraftNotApproved, await ConflictAsync(diego, "/api/draft-invoices/issue-invoices", new { draftIds = new[] { drafts[0].Id } }));
        await ApproveAsync(diego, drafts[1].Id);

        // A Lawyer may not; the Faturista issues by a Draft's id (its Pre-bill's Drafts together).
        Assert.Equal(HttpStatusCode.Forbidden, (await s.As("bruno.lawyer").PostAsJsonAsync("/api/draft-invoices/issue-invoices", new { draftIds = new[] { drafts[0].Id } }, ct)).StatusCode);
        // A Draft the User can't see is never dropped silently: the whole request is not found.
        Assert.Equal(HttpStatusCode.NotFound,
            (await diego.PostAsJsonAsync("/api/draft-invoices/issue-invoices", new { draftIds = new[] { drafts[1].Id, Guid.NewGuid() } }, ct)).StatusCode);
        await PostAsync(diego, "/api/draft-invoices/issue-invoices", new { draftIds = new[] { drafts[1].Id } }, HttpStatusCode.Accepted, IssueBudget);
        await RunJobsAsync(s);

        var view = await IssueViewAsync(diego, prebill);
        Assert.Equal("Invoiced", (string)view["state"]!);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var invoices = await db.Invoices.AsNoTracking().Where(i => i.PrebillId == prebill).OrderBy(i => i.PayorPosition).ToListAsync(ct);
        Assert.Equal([1001L, 1002L], invoices.Select(i => i.Number));
        var after = await db.DraftInvoices.AsNoTracking().Where(d => d.PrebillId == prebill).OrderBy(d => d.PayorPosition).ToListAsync(ct);
        for (var p = 0; p < 2; p++)
        {
            var (draft, invoice) = (after[p], invoices[p]);
            Assert.Equal((DraftInvoiceState.Invoiced, (Guid?)invoice.Id), (draft.State, draft.InvoiceId));
            Assert.Equal((draft.Gross, draft.Discounts, draft.Net, draft.OfficeId, draft.PayorId, draft.IssuanceId), (invoice.Gross, invoice.Discounts, invoice.Net, invoice.OfficeId, invoice.PayorId, invoice.IssuanceId));
            Assert.Equal(JsonNode.Parse(draft.Addressee)!["person"]!.ToJsonString(), JsonNode.Parse(invoice.Addressee)!["person"]!.ToJsonString());
        }

        // The unit's own Issuance holds no rows: it reuses the Drafts'.
        var own = await db.Issuances.AsNoTracking().SingleAsync(i => i.PrebillId == prebill && i.Document == SeriesDocument.Invoice, ct);
        Assert.Equal((IssuanceState.Done, (Guid?)drafts[0].IssuanceId), (own.State, own.AmountsIssuanceId));
        Assert.False(await db.IssuanceAmounts.AnyAsync(a => a.IssuanceId == own.Id, ct));
        Assert.Equal(2, await db.InvoiceEvents.CountAsync(e => e.Kind == InvoiceEventKind.Invoiced, ct));

        // The Invoice page reads the Drafts' amounts (its matters), and the Draft page links its Invoice.
        var page = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoices/{invoices[0].Id}", ct))!;
        Assert.Equal(invoices[0].Net, (decimal)page["invoice"]!["net"]!);
        Assert.NotEmpty((await diego.GetFromJsonAsync<JsonObject>($"/api/invoices/{invoices[0].Id}/matters", ct))!["items"]!.AsArray());
        Assert.Equal(invoices[0].Id.ToString(), (string)(await diego.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{after[0].Id}", ct))!["invoiceId"]!);

        // Once Faturada, nothing more is issued from them.
        Assert.Equal("invalid-state", await ConflictAsync(diego, "/api/draft-invoices/issue-invoices", new { prebillIds = new[] { prebill } }));

        // The Pre-bill's Time Entries are marked billed after the commit, with the first Invoice by number (4c, §3.4.1).
        await DrainAsync(s, PrebillItemStatus.Kind);
        await DrainAsync(s, PrebillItemStatusDone.Kind);
        var entries = await EntryStatesAsync(s, prebill);
        Assert.NotEmpty(entries);
        Assert.All(entries, e => Assert.Equal((BillingStatus.Billed, (Guid?)invoices.MinBy(i => i.Number)!.Id), (e.BillingStatus, e.InvoiceRef)));
        var marked = await db.Prebills.AsNoTracking().Where(x => x.Id == prebill).Select(x => new { x.ItemStatusGeneration, x.ItemStatusDone }).SingleAsync(ct);
        Assert.Equal((1, 1), (marked.ItemStatusGeneration, marked.ItemStatusDone));
    }

    /// <summary>
    /// The level-2a race (§3.4 step 6, PR §3.8.8 "Approval against issue"): <i>Desfazer aprovação</i> sent while the commit holds the
    /// Drafts' locks and has taken its numbers waits for it and is then refused (or answers busy); the commit issues both Invoices with
    /// consecutive numbers and both Drafts end <i>Faturada</i> with their approval kept. Never a Faturada Draft whose approval was undone.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task Undoing_an_approval_while_the_commit_holds_the_drafts_waits_and_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, "ifd_race");
        var diego = s.As("diego.billing");
        await InvoiceSeriesAsync(s);
        var prebill = await DraftsIssuedAsync(s, diego);
        var drafts = await DraftsAsync(s, prebill);
        foreach (var d in drafts)
        {
            await ApproveAsync(diego, d.Id);
        }

        var version = (int)(await diego.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{drafts[1].Id}", ct))!["version"]!;
        Task<HttpResponseMessage>? undo = null;
        var waited = false;
        s.Checkpoints.At = async (point, id) =>
        {
            if (point == IssueCheckpoint.AfterTake && id == prebill && undo is null)
            {
                undo = diego.PostAsJsonAsync($"/api/draft-invoices/{drafts[1].Id}/undo-approval",
                    new { version, reason = "Cliente pediu revisão" }, ct);
                // The undo needs the Draft's row, which the commit holds: it is still waiting after 1.5 s.
                await Task.WhenAny(undo, Task.Delay(1_500, ct));
                waited = !undo.IsCompleted;
            }
        };
        try
        {
            await PostAsync(diego, "/api/draft-invoices/issue-invoices", new { prebillIds = new[] { prebill } }, HttpStatusCode.Accepted);
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        Assert.NotNull(undo);
        Assert.True(waited, "Desfazer aprovação did not wait for the commit's lock on the Draft.");
        var answer = await undo!;
        Assert.Equal(HttpStatusCode.Conflict, answer.StatusCode);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.Equal([1001L, 1002L], await db.Invoices.AsNoTracking().Where(i => i.PrebillId == prebill).OrderBy(i => i.Number).Select(i => i.Number).ToListAsync(ct));
        Assert.All(await DraftsAsync(s, prebill), d => Assert.True(d.State == DraftInvoiceState.Invoiced && d.ApprovedAt is not null, $"{d.State} {d.ApprovedAt}"));
        Assert.Equal(0, await db.InvoiceEvents.CountAsync(e => e.DocumentId == drafts[1].Id && e.Kind == InvoiceEventKind.ApprovalUndone, ct));
    }

    /// <summary>
    /// A live Invoice already there for a Payor (written behind the API, as only a defect or step 7 could): the commit's insert breaks
    /// the live index and the unit is refused <c>invoice-exists</c>, the series' next number unchanged and the Pre-bill back to
    /// <i>Minuta emitida</i>. Once that Invoice is <i>Cancelada</i>, the index lets the new <i>Emitida</i> in (both databases).
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task A_live_invoice_for_the_payor_refuses_the_unit_invoice_exists_and_a_canceled_one_does_not()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, "ifd_exists");
        var diego = s.As("diego.billing");
        await InvoiceSeriesAsync(s);
        var prebill = await DraftsIssuedAsync(s, diego);
        var drafts = await DraftsAsync(s, prebill);
        foreach (var d in drafts)
        {
            await ApproveAsync(diego, d.Id);
        }

        Guid existing;
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var source = await db.Issuances.AsNoTracking().SingleAsync(i => i.Id == drafts[0].IssuanceId, ct);
            var other = Issuance.Start(prebill, source.RequestId, SeriesDocument.Invoice, drafts[0].IssueDate, "test", DateTimeOffset.UtcNow);
            db.Issuances.Add(other);
            await db.SaveChangesAsync(ct);
            await db.Issuances.Where(i => i.Id == other.Id).ExecuteUpdateAsync(u => u.SetProperty(i => i.State, IssuanceState.Done), ct);
            var d = drafts[0];
            var series = await db.InvoiceSeries.AsNoTracking().SingleAsync(x => x.Document == SeriesDocument.Invoice, ct);
            var invoice = Invoice.Issue(new DraftInvoiceData(other.Id, prebill, d.PrebillNumber, d.ArrangementId, d.ClientId, d.OfficeId, d.PayorId, d.PayorPosition, d.PersonId,
                d.PayorName, d.BillingAttorneyId, d.IssueDate, d.DueDate, null, d.Currency, d.Gross, d.Discounts, d.PayorCurrency, d.PayorRate, d.Addressee),
                9_001, null, series.Id, series.Kind, "test", DateTimeOffset.UtcNow);
            db.Invoices.Add(invoice);
            await db.SaveChangesAsync(ct);
            existing = invoice.Id;
        }

        var job = (string)(await PostAsync(diego, "/api/draft-invoices/issue-invoices", new { prebillIds = new[] { prebill } }, HttpStatusCode.Accepted))["jobId"]!;
        await RunJobsAsync(s);
        Assert.Contains(DraftInvoiceIssuer.InvoiceExists, (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("DraftIssued", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            Assert.Equal(1001L, await db.InvoiceSeries.AsNoTracking().Where(x => x.Document == SeriesDocument.Invoice).Select(x => x.NextNumber).SingleAsync(ct));
            Assert.All(await DraftsAsync(s, prebill), d => Assert.Equal(DraftInvoiceState.Approved, d.State));

            // Cancelada (behind the API until step 7): no longer live, so the issue goes through.
            await db.Invoices.Where(i => i.Id == existing).ExecuteUpdateAsync(u => u.SetProperty(i => i.State, InvoiceState.Canceled), ct);
        }

        await PostAsync(diego, "/api/draft-invoices/issue-invoices", new { prebillIds = new[] { prebill } }, HttpStatusCode.Accepted);
        await RunJobsAsync(s);
        Assert.Equal("Invoiced", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            Assert.Equal([1001L, 1002L, 9_001L], await db.Invoices.AsNoTracking().Where(i => i.PrebillId == prebill).OrderBy(i => i.Number).Select(i => i.Number).ToListAsync(ct));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task An_approval_undone_before_the_job_starts_refuses_the_unit_and_the_prebill_stays_drafts_issued()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, "ifd_undo");
        var diego = s.As("diego.billing");
        await InvoiceSeriesAsync(s);
        var prebill = await DraftsIssuedAsync(s, diego);
        var drafts = await DraftsAsync(s, prebill);
        foreach (var d in drafts)
        {
            await ApproveAsync(diego, d.Id);
        }

        var job = (string)(await PostAsync(diego, "/api/draft-invoices/issue-invoices", new { prebillIds = new[] { prebill } }, HttpStatusCode.Accepted))["jobId"]!;
        var undo = (await diego.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{drafts[1].Id}", ct))!;
        await PostAsync(diego, $"/api/draft-invoices/{drafts[1].Id}/undo-approval", new { version = (int)undo["version"]!, reason = "Cliente pediu revisão" }, HttpStatusCode.OK);
        await RunJobsAsync(s);

        var request = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!;
        Assert.Contains(DraftInvoiceIssuer.DraftNotApproved, request.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("DraftIssued", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.False(await db.Invoices.AnyAsync(i => i.PrebillId == prebill, ct));
        Assert.Equal(1001L, await db.InvoiceSeries.AsNoTracking().Where(x => x.Document == SeriesDocument.Invoice).Select(x => x.NextNumber).SingleAsync(ct));
    }

    /// <summary>
    /// <i>Emitir mesmo assim</i> (§3.4.6, owner decision 2026-12-05 option B): with <c>invoices.issue-unapproved</c> (Administrador de
    /// faturamento) and a confirmation naming the Drafts still awaiting approval, they are invoiced; the Pre-bill and each such Draft
    /// record who skipped the approval. Without the Permission, or without naming every such Draft, the strict refusal stays.
    /// </summary>
    [Fact(Timeout = 300_000)]
    [QueryBudget(AnywayBudget)]
    public async Task Issuing_anyway_invoices_the_confirmed_unapproved_drafts_and_records_who_skipped_approval()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, "ifd_anyway");
        var diego = s.As("diego.billing");
        var elisa = s.As("elisa.billingadmin");
        await InvoiceSeriesAsync(s);
        var prebill = await DraftsIssuedAsync(s, diego);
        var drafts = await DraftsAsync(s, prebill);

        // Both await approval: a list naming only one is refused at the request (the other was never confirmed).
        var omitted = await PostAsync(elisa, "/api/draft-invoices/issue-invoices", new { draftIds = new[] { drafts[0].Id }, unapprovedConfirmed = new[] { drafts[1].Id } },
            HttpStatusCode.Conflict);
        Assert.Equal(DraftInvoiceIssuer.DraftNotApproved, (string)omitted["code"]!);
        Assert.Contains("confirm again", (string)omitted["message"]!, StringComparison.Ordinal);
        // More than 100 ids: 422 count.
        var count = await PostAsync(elisa, "/api/draft-invoices/issue-invoices",
            new { draftIds = new[] { drafts[0].Id }, unapprovedConfirmed = Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()).ToArray() }, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("count", (string)count["problems"]![0]!["code"]!);
        await ApproveAsync(diego, drafts[0].Id);

        // A User who can't issue anyway is not sent the other Payors' names.
        Assert.Null((await diego.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{drafts[0].Id}", ct))!["unapprovedDrafts"]);

        // The Draft page names the Drafts the confirmation will list (only those awaiting approval).
        var view = (await elisa.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{drafts[0].Id}", ct))!;
        Assert.Equal(DraftInvoiceIssuer.DraftNotApproved, (string)view["issueBlockedBy"]!);
        Assert.Equal([drafts[1].Id.ToString()], view["unapprovedDrafts"]!.AsArray().Select(d => (string)d!["id"]!));

        // The Faturista lacks the Permission: 403, whatever the body says; without naming the Draft, the strict refusal.
        var anyway = new { draftIds = new[] { drafts[0].Id }, unapprovedConfirmed = new[] { drafts[1].Id } };
        Assert.Equal(HttpStatusCode.Forbidden, (await diego.PostAsJsonAsync("/api/draft-invoices/issue-invoices", anyway, ct)).StatusCode);
        Assert.Equal(DraftInvoiceIssuer.DraftNotApproved, await ConflictAsync(elisa, "/api/draft-invoices/issue-invoices", new { draftIds = new[] { drafts[0].Id } }));
        // A Draft not of this Pre-bill, or more than one Pre-bill: 422.
        await PostAsync(elisa, "/api/draft-invoices/issue-invoices", new { draftIds = new[] { drafts[0].Id }, unapprovedConfirmed = new[] { drafts[1].Id, Guid.NewGuid() } },
            HttpStatusCode.UnprocessableEntity);
        await PostAsync(elisa, "/api/draft-invoices/issue-invoices", new { prebillIds = new[] { prebill, Guid.NewGuid() }, unapprovedConfirmed = new[] { drafts[1].Id } },
            HttpStatusCode.UnprocessableEntity);

        await PostAsync(elisa, "/api/draft-invoices/issue-invoices", anyway, HttpStatusCode.Accepted, AnywayBudget);
        await RunJobsAsync(s);

        Assert.Equal("Invoiced", (string)(await IssueViewAsync(elisa, prebill))["state"]!);
        Assert.All(await DraftsAsync(s, prebill), d => Assert.Equal(DraftInvoiceState.Invoiced, d.State));
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.Equal([1001L, 1002L], await db.Invoices.AsNoTracking().Where(i => i.PrebillId == prebill).OrderBy(i => i.Number).Select(i => i.Number).ToListAsync(ct));
        var skipped = await db.InvoiceEvents.AsNoTracking().Where(e => e.Kind == InvoiceEventKind.ApprovalSkipped).ToListAsync(ct);
        Assert.Equal([(drafts[1].Id, "elisa.billingadmin")], skipped.Select(e => (e.DocumentId, e.By)));
        var onPrebill = await db.PrebillEvents.AsNoTracking().SingleAsync(e => e.PrebillId == prebill && e.Kind == PrebillEventKind.ApprovalSkipped, ct);
        Assert.Equal("elisa.billingadmin", onPrebill.By);
        Assert.Equal((drafts[1].Prefix ?? "") + drafts[1].Number, (string)JsonNode.Parse(onPrebill.Detail!)!["drafts"]![0]!);
    }

    /// <summary>
    /// The issuer is checked again at the commit, before its first lock, with the request's Active Profile (§3.4.6): the Permission taken
    /// from the Profile, or the Profile taken from the User, refuses <c>permission-lost</c>; nothing issued, no number used.
    /// </summary>
    [Theory(Timeout = 300_000)]
    [InlineData("revoked")]
    [InlineData("profile-removed")]
    [InlineData("revoked-nothing-skipped")]
    public async Task Issuing_anyway_is_refused_at_the_commit_when_the_issuer_lost_the_permission(string how)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, how switch { "revoked" => "ifd_lost_perm", "profile-removed" => "ifd_lost_profile", _ => "ifd_lost_none" });
        var diego = s.As("diego.billing");
        var elisa = s.As("elisa.billingadmin");
        await InvoiceSeriesAsync(s);
        var prebill = await DraftsIssuedAsync(s, diego);
        var drafts = await DraftsAsync(s, prebill);
        await ApproveAsync(diego, drafts[0].Id);
        var fired = false;
        s.Checkpoints.At = async (point, id) =>
        {
            if (point == IssueCheckpoint.BeforeCommit && id == prebill && !fired)
            {
                fired = true;
                if (how != "profile-removed")
                {
                    // The Profile stays the User's (the snapshot is read) but loses the Permission.
                    await WorkGroupTeam.ChangeAsync(s.Admin, BuiltInProfiles.BillingAdmin, [], [Permissions.InvoicesIssueUnapproved], ct);
                }

                if (how == "revoked-nothing-skipped")
                {
                    // The named Draft is approved before the commit: nothing is skipped, so the Permission is no longer needed.
                    var v = (int)(await diego.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{drafts[1].Id}", ct))!["version"]!;
                    await PostAsync(diego, $"/api/draft-invoices/{drafts[1].Id}/approve", new { version = v, approverName = "Compras do cliente" }, HttpStatusCode.OK);
                }
                else if (how == "profile-removed")
                {
                    // The User keeps only Faturista: the request's Profile is no longer theirs.
                    await WorkGroupTeam.GiveAsync(s.Admin, BuiltInProfiles.BillingClerk, ["elisa.billingadmin"], ct);
                }
            }
        };
        string job;
        try
        {
            job = (string)(await PostAsync(elisa, "/api/draft-invoices/issue-invoices", new { prebillIds = new[] { prebill }, unapprovedConfirmed = new[] { drafts[1].Id } },
                HttpStatusCode.Accepted))["jobId"]!;
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        Assert.True(fired);
        if (how == "revoked-nothing-skipped")
        {
            Assert.Equal("Invoiced", (string)(await IssueViewAsync(diego, prebill))["state"]!);
            await using var done = s.Factory.Services.CreateTenantScope(s.Tenant);
            var issued = done.ServiceProvider.GetRequiredService<BillingDbContext>();
            Assert.Equal([1001L, 1002L], await issued.Invoices.AsNoTracking().Where(i => i.PrebillId == prebill).OrderBy(i => i.Number).Select(i => i.Number).ToListAsync(ct));
            Assert.False(await issued.InvoiceEvents.AnyAsync(e => e.Kind == InvoiceEventKind.ApprovalSkipped, ct));
            Assert.False(await issued.PrebillEvents.AnyAsync(e => e.PrebillId == prebill && e.Kind == PrebillEventKind.ApprovalSkipped, ct));
            return;
        }


        Assert.Contains(DraftInvoiceIssuer.PermissionLost, (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("DraftIssued", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.False(await db.Invoices.AnyAsync(i => i.PrebillId == prebill, ct));
        Assert.Equal(1001L, await db.InvoiceSeries.AsNoTracking().Where(x => x.Document == SeriesDocument.Invoice).Select(x => x.NextNumber).SingleAsync(ct));
        Assert.False(await db.InvoiceEvents.AnyAsync(e => e.Kind == InvoiceEventKind.ApprovalSkipped, ct));
    }

    /// <summary>
    /// The confirmed list against approvals (§3.4.6): a named Draft approved before the commit is invoiced as approved (no
    /// <c>ApprovalSkipped</c>); <i>Registrar aprovação</i> of a named Draft sent while the commit holds the Drafts waits and is refused, and
    /// the Draft is invoiced as confirmed unapproved; a unit that fails once at the commit and resumes keeps its list and issues.
    /// </summary>
    [Theory(Timeout = 300_000)]
    [InlineData("approved-before-commit")]
    [InlineData("approve-while-locked")]
    [InlineData("resumed")]
    public async Task Issuing_anyway_against_approvals_and_a_resumed_unit(string scenario)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, scenario switch { "approved-before-commit" => "ifd_any_appr", "approve-while-locked" => "ifd_any_lock", _ => "ifd_any_resume" });
        var diego = s.As("diego.billing");
        var elisa = s.As("elisa.billingadmin");
        await InvoiceSeriesAsync(s);
        var prebill = await DraftsIssuedAsync(s, diego);
        var drafts = await DraftsAsync(s, prebill);
        await ApproveAsync(diego, drafts[0].Id);
        var version = (int)(await diego.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{drafts[1].Id}", ct))!["version"]!;
        var approve = () => diego.PostAsJsonAsync($"/api/draft-invoices/{drafts[1].Id}/approve", new { version, approverName = "Compras do cliente" }, ct);
        Task<HttpResponseMessage>? late = null;
        var waited = false;
        var fired = false;
        s.Checkpoints.At = async (point, id) =>
        {
            if (id != prebill || fired)
            {
                return;
            }

            if (scenario == "approved-before-commit" && point == IssueCheckpoint.BeforeCommit)
            {
                fired = true;
                (await approve()).EnsureSuccessStatusCode();
            }
            else if (scenario == "approve-while-locked" && point == IssueCheckpoint.AfterTake)
            {
                fired = true;
                late = approve();
                await Task.WhenAny(late, Task.Delay(1_500, ct));
                waited = !late.IsCompleted;
            }
            else if (scenario == "resumed" && point == IssueCheckpoint.BeforeCommit)
            {
                fired = true;
                throw new InvalidOperationException("simulated: the commit fails once, the unit resumes");
            }
        };
        try
        {
            await PostAsync(elisa, "/api/draft-invoices/issue-invoices", new { prebillIds = new[] { prebill }, unapprovedConfirmed = new[] { drafts[1].Id } }, HttpStatusCode.Accepted);
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        Assert.True(fired);
        Assert.Equal("Invoiced", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.Equal([1001L, 1002L], await db.Invoices.AsNoTracking().Where(i => i.PrebillId == prebill).OrderBy(i => i.Number).Select(i => i.Number).ToListAsync(ct));
        var skipped = await db.InvoiceEvents.AsNoTracking().Where(e => e.Kind == InvoiceEventKind.ApprovalSkipped).Select(e => e.DocumentId).ToListAsync(ct);
        var onPrebill = await db.PrebillEvents.AsNoTracking().CountAsync(e => e.PrebillId == prebill && e.Kind == PrebillEventKind.ApprovalSkipped, ct);
        if (scenario == "approved-before-commit")
        {
            Assert.Empty(skipped);
            Assert.Equal(0, onPrebill);
            Assert.All(await DraftsAsync(s, prebill), d => Assert.NotNull(d.ApprovedAt));
        }
        else
        {
            Assert.Equal([drafts[1].Id], skipped);
            Assert.Equal(1, onPrebill);
        }

        if (scenario == "approve-while-locked")
        {
            Assert.True(waited, "Registrar aprovação did not wait for the commit's lock on the Draft.");
            Assert.Equal(HttpStatusCode.Conflict, (await late!).StatusCode);
        }

        if (scenario == "resumed")
        {
            // The Invoice unit (the Drafts' own unit ran once): started twice, its list kept by the resume.
            Assert.Equal(2, await db.IssueRequestUnits.AsNoTracking().Where(u => u.PrebillId == prebill && u.UnapprovedConfirmed != null).Select(u => u.Attempts).SingleAsync(ct));
        }
    }

    /// <summary>
    /// A caller holding both Permissions with no Active Profile is told to choose one (§3.4.6). Not reachable over HTTP: the access
    /// resolver always gives a User with any Permission an Active Profile (AccessResolver), so this guards non-HTTP callers of the service.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task Issuing_anyway_without_an_active_profile_asks_to_choose_one()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, "ifd_no_profile");
        var diego = s.As("diego.billing");
        await InvoiceSeriesAsync(s);
        var prebill = await DraftsIssuedAsync(s, diego);
        var drafts = await DraftsAsync(s, prebill);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var service = scope.ServiceProvider.GetRequiredService<DraftInvoiceService>();
        var actor = new LegalDesk.Modules.Billing.Application.Actor("ana.admin",
            new HashSet<string>([Permissions.InvoicesIssue, Permissions.InvoicesIssueUnapproved, Permissions.InvoicesView]), ProfileId: null);
        var outcome = await service.IssueFromDraftsAsync([prebill], null, null, null, actor, ct, [drafts[1].Id]);
        Assert.True(outcome.Forbidden);
        Assert.Equal(DraftInvoiceService.NoActiveProfile, Assert.Single(outcome.Problems).Code);
    }

    [Fact]
    public void The_prebill_event_names_the_skipped_drafts_that_fit_and_counts_the_rest()
    {
        var all = Enumerable.Range(0, 100).Select(i => "PREFIXO-10" + (900_000_000_000L + i)).ToList();
        var detail = JsonNode.Parse(DraftInvoiceIssuer.SkippedDetail(Guid.NewGuid(), all))!;
        var kept = detail["drafts"]!.AsArray().Count;
        Assert.True(detail.ToJsonString().Length <= 2000);
        Assert.Equal(100, kept + (int)detail["more"]!);
        Assert.True(kept > 0);
        Assert.Equal(0, (int)JsonNode.Parse(DraftInvoiceIssuer.SkippedDetail(Guid.NewGuid(), all[..3]))!["more"]!);
    }

    /// <summary>
    /// The commit's own check under the Drafts' locks (level 2a), reached by an approval undone after the unit's start and before the
    /// commit's first lock: refused <c>draft-not-approved</c>, the Issuance failed, the Pre-bill back to <i>Minuta emitida</i>, no number
    /// used. With <i>Emitir mesmo assim</i>, a Draft whose approval is undone after the confirmation was never named, so it refuses too.
    /// </summary>
    [Theory(Timeout = 300_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_approval_undone_just_before_the_commit_refuses_the_unit_at_the_commit(bool anyway)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, anyway ? "ifd_commit_any" : "ifd_commit");
        var diego = s.As("diego.billing");
        var issuer = anyway ? s.As("elisa.billingadmin") : diego;
        await InvoiceSeriesAsync(s);
        var prebill = await DraftsIssuedAsync(s, diego);
        var drafts = await DraftsAsync(s, prebill);
        await ApproveAsync(diego, drafts[0].Id);
        if (!anyway)
        {
            await ApproveAsync(diego, drafts[1].Id);
        }

        // Undone: the approved Draft the confirmation did not name (anyway), or the second one.
        var undone = anyway ? drafts[0] : drafts[1];
        var version = (int)(await diego.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{undone.Id}", ct))!["version"]!;
        var fired = false;
        s.Checkpoints.At = async (point, id) =>
        {
            if (point == IssueCheckpoint.BeforeCommit && id == prebill && !fired)
            {
                fired = true;
                await PostAsync(diego, $"/api/draft-invoices/{undone.Id}/undo-approval", new { version, reason = "Cliente pediu revisão" }, HttpStatusCode.OK);
            }
        };
        string job;
        try
        {
            job = (string)(await PostAsync(issuer, "/api/draft-invoices/issue-invoices",
                anyway ? new { prebillIds = new[] { prebill }, unapprovedConfirmed = new[] { drafts[1].Id } } : new { prebillIds = new[] { prebill }, unapprovedConfirmed = Array.Empty<Guid>() },
                HttpStatusCode.Accepted))["jobId"]!;
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        Assert.True(fired);
        Assert.Contains(DraftInvoiceIssuer.DraftNotApproved, (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("DraftIssued", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var own = await db.Issuances.AsNoTracking().SingleAsync(i => i.PrebillId == prebill && i.Document == SeriesDocument.Invoice, ct);
        Assert.Equal((IssuanceState.Failed, DraftInvoiceIssuer.DraftNotApproved), (own.State, own.FailureCode));
        Assert.False(await db.Invoices.AnyAsync(i => i.PrebillId == prebill, ct));
        Assert.Equal(1001L, await db.InvoiceSeries.AsNoTracking().Where(x => x.Document == SeriesDocument.Invoice).Select(x => x.NextNumber).SingleAsync(ct));
        Assert.False(await db.InvoiceEvents.AnyAsync(e => e.Kind == InvoiceEventKind.ApprovalSkipped, ct));
        Assert.All(await DraftsAsync(s, prebill), d => Assert.NotEqual(DraftInvoiceState.Invoiced, d.State));
    }

    /// <summary>
    /// The commit's structural guards (§3.4 "Issue from approved Draft Invoices"), reachable only by a defect, written here behind the API:
    /// a live Draft of another Issuance refuses <c>invalid-state</c>; a Payor with amount rows in the Drafts' Issuance but no live Draft
    /// refuses <c>amounts-mismatch</c>. Both before the take: no number used, the Pre-bill back to <i>Minuta emitida</i>.
    /// </summary>
    [Theory(Timeout = 300_000)]
    [InlineData("invalid-state")]
    [InlineData("amounts-mismatch")]
    public async Task A_draft_of_another_issuance_or_a_payor_without_a_live_draft_refuses_the_commit(string expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, expected == "invalid-state" ? "ifd_guard_issuance" : "ifd_guard_payor");
        var diego = s.As("diego.billing");
        await InvoiceSeriesAsync(s);
        var prebill = await DraftsIssuedAsync(s, diego);
        var drafts = await DraftsAsync(s, prebill);
        foreach (var d in drafts)
        {
            await ApproveAsync(diego, d.Id);
        }

        var job = (string)(await PostAsync(diego, "/api/draft-invoices/issue-invoices", new { prebillIds = new[] { prebill } }, HttpStatusCode.Accepted))["jobId"]!;
        if (expected == "amounts-mismatch")
        {
            // The second Payor's Draft no longer live before the unit starts: its amount rows stay in the Drafts' Issuance.
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().DraftInvoices.Where(d => d.Id == drafts[1].Id)
                .ExecuteUpdateAsync(u => u.SetProperty(d => d.State, DraftInvoiceState.Canceled), ct);
        }
        else
        {
            // After the unit's rows, before the commit: the second Draft now names the unit's own Issuance.
            s.Checkpoints.At = async (point, id) =>
            {
                if (point == IssueCheckpoint.BeforeCommit && id == prebill)
                {
                    await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
                    var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
                    var own = await db.Issuances.AsNoTracking().Where(i => i.PrebillId == prebill && i.Document == SeriesDocument.Invoice && i.State == IssuanceState.Preparing)
                        .Select(i => i.Id).SingleAsync(ct);
                    await db.DraftInvoices.Where(d => d.Id == drafts[1].Id).ExecuteUpdateAsync(u => u.SetProperty(d => d.IssuanceId, own), ct);
                }
            };
        }

        try
        {
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        Assert.Contains($"\"{expected}\"", (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("DraftIssued", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            Assert.False(await db.Invoices.AnyAsync(i => i.PrebillId == prebill, ct));
            Assert.Equal(1001L, await db.InvoiceSeries.AsNoTracking().Where(x => x.Document == SeriesDocument.Invoice).Select(x => x.NextNumber).SingleAsync(ct));
        }
    }

    [Fact(Timeout = 300_000)]
    [QueryBudget(IssueBudget)]
    public async Task Without_required_approval_drafts_awaiting_approval_are_invoiced()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, "ifd_noapproval");
        var diego = s.As("diego.billing");
        await InvoiceSeriesAsync(s);
        var current = (await s.Admin.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
        await s.Admin.PutAsJsonAsync("/api/configuration/settings",
            new { basedOn = (int)current["version"]!, values = new Dictionary<string, object?> { ["billing.draftApprovalRequired"] = false } }, ct).OkAsync(ct);
        var prebill = await DraftsIssuedAsync(s, diego);
        await PostAsync(diego, "/api/draft-invoices/issue-invoices", new { prebillIds = new[] { prebill } }, HttpStatusCode.Accepted, IssueBudget);
        await RunJobsAsync(s);
        Assert.Equal("Invoiced", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        Assert.All(await DraftsAsync(s, prebill), d => Assert.Equal(DraftInvoiceState.Invoiced, d.State));
    }

    [Fact(Timeout = 300_000)]
    public async Task A_second_issued_invoice_of_a_prebill_and_payor_is_refused_by_the_live_invoice_index()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, "ifd_live");
        var diego = s.As("diego.billing");
        await InvoiceSeriesAsync(s);
        var prebill = (await ForwardedAsync(s, diego, ["Única Fictícia"], "invoice"))[0];
        await IssueAsync(diego, prebill, "invoice");
        await RunJobsAsync(s);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var first = await db.Invoices.AsNoTracking().SingleAsync(i => i.PrebillId == prebill, ct);

        // A copy of the live Invoice under another Issuance and number, written behind the API: the index refuses it on both databases.
        var copy = await db.Issuances.AsNoTracking().SingleAsync(i => i.Id == first.IssuanceId, ct);
        var other = Issuance.Start(prebill, copy.RequestId, SeriesDocument.Invoice, first.IssueDate, "test", DateTimeOffset.UtcNow);
        db.Issuances.Add(other);
        await db.SaveChangesAsync(ct);
        var data = new DraftInvoiceData(other.Id, prebill, first.PrebillNumber, first.ArrangementId, first.ClientId, first.OfficeId, first.PayorId, first.PayorPosition,
            first.PersonId, first.PayorName, first.BillingAttorneyId, first.IssueDate, first.DueDate, null, first.Currency, first.Gross, first.Discounts, null, null, first.Addressee);
        db.Invoices.Add(Invoice.Issue(data, first.Number + 500, null, first.SeriesId, first.SeriesKind, "test", DateTimeOffset.UtcNow));
        var e = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(ct));
        Assert.Contains(Invoice.LiveIndex, LegalDesk.Platform.Tenancy.Contracts.DbErrors.UniqueIndexOf(e) ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void An_oracle_unique_violation_names_its_index_alone_or_inside_an_array_dml_error()
    {
        Assert.Equal("UX_INVOICE_LIVE_PAYOR", LegalDesk.Platform.Tenancy.Contracts.DbErrors.OracleUniqueName(
            "ORA-00001: unique constraint (TENANT_X.UX_INVOICE_LIVE_PAYOR) violated on table TENANT_X.INVOICE columns (A, B)"));
        Assert.Equal("UX_INVOICE_LIVE_PAYOR", LegalDesk.Platform.Tenancy.Contracts.DbErrors.OracleUniqueName(
            "ORA-24381: error(s) in array DML\nORA-00001: unique constraint (TENANT_X.UX_INVOICE_LIVE_PAYOR) violated on table TENANT_X.INVOICE columns (A, B)"));
    }

    private const string IssueBudget = "POST /api/draft-invoices/issue-invoices";

    /// <summary>The same request with <c>unapprovedConfirmed</c>: it also records the sign-in (§3.4.6).</summary>
    private const string AnywayBudget = "POST /api/draft-invoices/issue-invoices (issue anyway)";

    private static async Task DrainAsync(Setup s, string kind)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        await scope.ServiceProvider.GetRequiredService<IOutboxDrain>().DrainAsync(kind, s.Ct);
    }

    private static async Task<List<TimeEntry>> EntryStatesAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var ids = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillLines.AsNoTracking()
            .Where(l => l.PrebillId == prebill && l.Kind == PrebillLineKind.Time).Select(l => l.SourceId).ToListAsync(s.Ct);
        return await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking().Where(e => ids.Contains(e.Id)).ToListAsync(s.Ct);
    }

    private static async Task InvoiceSeriesAsync(Setup s) =>
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1001 }, s.Ct)
            .OkAsync(s.Ct, HttpStatusCode.Created);

    /// <summary>A two-Payor Pre-bill whose Draft Invoices were issued (<i>Minuta emitida</i>).</summary>
    private static async Task<Guid> DraftsIssuedAsync(Setup s, HttpClient diego)
    {
        var prebill = (await GenerateAsync(s, [await TwoPayorArrangementAsync(s)]))[0];
        await ConcludeAllAsync(s, prebill);
        await ForwardAndIssueAsync(s, diego, prebill);
        return prebill;
    }

    private static async Task<List<DraftInvoice>> DraftsAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().DraftInvoices.AsNoTracking()
            .Where(d => d.PrebillId == prebill).OrderBy(d => d.PayorPosition).ToListAsync(s.Ct);
    }

    private static async Task ApproveAsync(HttpClient who, Guid draft)
    {
        var view = (await who.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{draft}", TestContext.Current.CancellationToken))!;
        await PostAsync(who, $"/api/draft-invoices/{draft}/approve", new { version = (int)view["version"]!, approverName = "Compras do cliente" }, HttpStatusCode.OK);
    }
}
