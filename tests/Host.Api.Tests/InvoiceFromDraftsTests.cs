using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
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
