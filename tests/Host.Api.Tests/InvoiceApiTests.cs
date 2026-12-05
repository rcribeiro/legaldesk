using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static LegalDesk.Host.Api.Tests.DraftInvoiceHarness;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Invoices from a Pre-bill, plan step 4b (docs/specs/invoices.md §3.1, §3.4, §3.4.4; Example 1, invoice half): <b>Encaminhar para
/// faturar</b>, <b>Recolher</b> from it, <i>Emitir fatura</i> through the <c>invoice-issue</c> job (one Invoice per Payor, consecutive
/// numbers of the billing office's invoice series, the Pre-bill <i>Faturada</i>), the commit's effects (Fixed-fee Instalments and
/// Minimum Periods <i>Billed</i>, the Cap Ledger <c>Consume</c> that leaves the remaining as it was), the <c>draft-required</c> guard,
/// the database-clock bound (<c>clock-ahead</c>) and the provisional month rule (an Invoice is re-dated within its month, refused
/// <c>issue-date-changed</c> across it). The clock is fixed at 2027-01-05 (Tuesday) in Brasília unless a test moves it. Synthetic data only.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class InvoiceApiTests(DatabaseFixture database)
{
    [Fact(Timeout = 240_000)]
    public async Task Example_1_two_Payors_get_consecutive_invoices_and_the_Pre_bill_is_invoiced()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_example1");
        var ct = TestContext.Current.CancellationToken;
        await InvoiceSeriesAsync(s, s.Office, 1001);
        var diego = s.As("diego.billing");
        var bruno = s.As("bruno.lawyer");
        var prebill = (await GenerateAsync(s, [await TwoPayorArrangementAsync(s)]))[0];
        await ConcludeAllAsync(s, prebill);

        // Forwarded para faturar; a bad document is refused; issuing Drafts from it is refused.
        await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill), document = "fatura" }, HttpStatusCode.UnprocessableEntity);
        var forwarded = await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill), document = "invoice" }, HttpStatusCode.OK);
        Assert.Equal(("ForwardedInvoice", "diego.billing"), ((string)forwarded["state"]!, (string)forwarded["forwardedBy"]!));
        Assert.Equal("invalid-state", await ConflictAsync(diego, $"/api/prebills/{prebill}/issue", new { version = await VersionAsync(s, prebill) }));

        // The dialog: Invoices, from the office's standard invoice series at 1001; 5.400,00 / 3.600,00.
        var preview = await PostAsync(diego, $"/api/prebills/{prebill}/issue/preview", new { }, HttpStatusCode.OK);
        Assert.True(preview["problems"]!.AsArray().Count == 0, preview.ToJsonString());
        Assert.Equal(("Invoice", 1001L, "Standard"), ((string)preview["document"]!, (long)preview["series"]!["firstNumber"]!, (string)preview["series"]!["kind"]!));
        Assert.Equal([5400m, 3600m], preview["payors"]!.AsArray().Select(p => (decimal)p!["net"]!));

        // A Lawyer may issue neither; the Faturista issues the Invoices.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await bruno.PostAsJsonAsync($"/api/prebills/{prebill}/issue", new { version = await VersionAsync(s, prebill), document = "invoice" }, ct)).StatusCode);
        await IssueAsync(diego, prebill, "invoice");
        await RunJobsAsync(s);
        var view = await IssueViewAsync(diego, prebill);
        Assert.Equal("Invoiced", (string)view["state"]!);
        Assert.Empty(view["drafts"]!.AsArray());
        Assert.Equal([(1001L, 1, 5400m, "Issued", "Standard", "2027-01-05"), (1002L, 2, 3600m, "Issued", "Standard", "2027-01-05")],
            view["invoices"]!.AsArray().Select(i => ((long)i!["number"]!, (int)i["payorPosition"]!, (decimal)i["net"]!, (string)i["state"]!, (string)i["seriesKind"]!,
                (string)i["issueDate"]!)));
        Assert.Equal(("Issued", 1001L, 1002L), ((string)view["lastIssue"]!["outcome"]!, (long)view["lastIssue"]!["firstNumber"]!, (long)view["lastIssue"]!["lastNumber"]!));

        // The draft series kept its number; the history says Invoices were issued.
        var series = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/invoice-series", ct))!;
        Assert.Equal(731L, (long)series.Single(r => (string)r!["document"]! == "Draft")!["nextNumber"]!);
        Assert.Equal(1003L, (long)series.Single(r => (string)r!["document"]! == "Invoice")!["nextNumber"]!);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.True(await db.PrebillEvents.AnyAsync(e => e.PrebillId == prebill && e.Kind == PrebillEventKind.InvoicesIssued, ct));
        Assert.Equal(2, await db.InvoiceEvents.CountAsync(e => e.Document == SeriesDocument.Invoice && e.Kind == InvoiceEventKind.Issued, ct));
    }

    [Fact(Timeout = 240_000)]
    public async Task A_Pre_bill_forwarded_to_invoice_is_recalled_and_one_whose_arrangement_requires_a_draft_is_never_invoiced_directly()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_recall");
        var ct = TestContext.Current.CancellationToken;
        await InvoiceSeriesAsync(s, s.Office, 1);
        var diego = s.As("diego.billing");
        var p = await GenerateAsync(s, [await OnePayorArrangementAsync(s, "Ana Fictícia"), await OnePayorArrangementAsync(s, "Beto Fictício")]);

        // Recolher from para faturar: Em ajuste with the instruction; back to review and forwarded again.
        await ConcludeAllAsync(s, p[0]);
        await PostAsync(diego, $"/api/prebills/{p[0]}/forward", new { version = await VersionAsync(s, p[0]), document = "invoice" }, HttpStatusCode.OK);
        var recalled = await PostAsync(s.Admin, $"/api/prebills/{p[0]}/recall", new { version = await VersionAsync(s, p[0]), instruction = "Rever a descrição" }, HttpStatusCode.OK);
        Assert.Equal(("Adjusting", "Rever a descrição"), ((string)recalled["state"]!, (string)recalled["adjustInstruction"]!));

        // An arrangement that asks for a Draft first (its snapshot says so): never forwarded para faturar, nor issued from there.
        await ConcludeAllAsync(s, p[1]);
        await RequireDraftAsync(s, p[1]);
        Assert.Equal(DraftInvoiceIssuer.DraftRequired,
            await ConflictAsync(diego, $"/api/prebills/{p[1]}/forward", new { version = await VersionAsync(s, p[1]), document = "invoice" }));
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            // Forwarded before the arrangement asked for it (the state written behind the API): the issue refuses the unit.
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Prebills.Where(x => x.Id == p[1])
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.State, PrebillState.ForwardedInvoice), ct);
        }

        var preview = await PostAsync(diego, $"/api/prebills/{p[1]}/issue/preview", new { }, HttpStatusCode.OK);
        Assert.Contains(DraftInvoiceIssuer.DraftRequired, preview["problems"]!.AsArray().Select(x => (string)x!));
        await IssueAsync(diego, p[1], "invoice");
        await RunJobsAsync(s);
        var view = await IssueViewAsync(diego, p[1]);
        Assert.Equal(("ForwardedInvoice", "Refused", DraftInvoiceIssuer.DraftRequired), ((string)view["state"]!, (string)view["lastIssue"]!["outcome"]!, (string)view["lastIssue"]!["code"]!));
        Assert.Empty(view["invoices"]!.AsArray());
    }

    /// <summary>
    /// §3.4 step 6 for an Invoice, three Pre-bills in one bulk request: a fixed fee's instalment and a minimum fee's period go
    /// <i>Billed</i>; an overall cap's reservation gets one <c>Consume</c> row and the arrangement's reserved amount (so its remaining)
    /// stays as it was, as the nightly check recomputes it.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task Invoicing_bills_the_instalments_and_periods_and_consumes_the_cap_reservation_without_changing_what_remains()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_effects");
        var ct = TestContext.Current.CancellationToken;
        await InvoiceSeriesAsync(s, s.Office, 1);
        var diego = s.As("diego.billing");
        var fixo = await MethodArrangementAsync(s, "Fixo Fictício", "FIXO", new
        {
            fixedFee = new { currency = "BRL", baseValue = 5000m, periodicityMonths = 1, referenceStart = "2026-09-01", referenceEnd = "2027-08-31", firstDueDate = "2026-10-05", correction = "None", description = "Parcela mensal" },
        });
        var instalments = await s.Admin.PostAsJsonAsync($"/api/billing-arrangements/{fixo}/instalments/generate", new { version = await ArrangementVersionAsync(s, fixo) }, ct).OkAsync(ct);
        var first = Guid.Parse((string)instalments["items"]!.AsArray().First()!["id"]!);
        var minimo = await MethodArrangementAsync(s, "Mínimo Fictício", "MINIMO", new
        {
            fixedFee = new { currency = "BRL", baseValue = 1000m, periodicityMonths = 1, referenceStart = "2026-10-01", correction = "None" },
        });
        var cap = await MethodArrangementAsync(s, "Teto Fictício", "HORA-LG", new { caps = new { overallAmount = 5000m, openingConsumed = 0m } });
        var p = await GenerateAsync(s, [fixo, minimo, cap]);
        foreach (var prebill in p)
        {
            await ConcludeAllAsync(s, prebill);
            await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill), document = "invoice" }, HttpStatusCode.OK);
        }

        var (reservedBefore, carriedBefore) = await CapStateAsync(s, Guid.Parse(cap));
        Assert.True(reservedBefore > 0m, "The cap arrangement's Pre-bill reserved nothing.");
        await PostAsync(diego, "/api/prebills/issue", new { prebillIds = p, document = "invoice" }, HttpStatusCode.Accepted);
        await RunJobsAsync(s);

        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.All(await db.Prebills.AsNoTracking().Where(x => p.Contains(x.Id)).Select(x => x.State).ToListAsync(ct), state => Assert.Equal(PrebillState.Invoiced, state));
        Assert.Equal([1L, 2L, 3L], await db.Invoices.AsNoTracking().Where(i => p.Contains(i.PrebillId)).OrderBy(i => i.Number).Select(i => i.Number).ToListAsync(ct));
        Assert.Equal(InstalmentStatus.Billed, (await db.Instalments.AsNoTracking().SingleAsync(i => i.Id == first, ct)).Status);
        Assert.Equal(InstalmentStatus.Pending, (await db.Instalments.AsNoTracking().Where(i => i.ArrangementId == Guid.Parse(fixo) && i.Id != first)
            .OrderBy(i => i.Number).FirstAsync(ct)).Status);
        Assert.Equal([BillingPeriodState.Billed],
            await db.BillingPeriods.AsNoTracking().Where(x => x.ArrangementId == Guid.Parse(minimo)).Select(x => x.State).ToListAsync(ct));
        var ledger = await db.CapLedger.AsNoTracking().Where(e => e.PrebillId == p[2]).ToListAsync(ct);
        var consume = Assert.Single(ledger, e => e.Kind == CapLedgerKind.Consume);
        Assert.Equal(ledger.Where(e => e.Kind is CapLedgerKind.Reserve or CapLedgerKind.Release).Sum(e => e.Amount), consume.Amount);
        Assert.Equal((reservedBefore, carriedBefore), await CapStateAsync(s, Guid.Parse(cap)));
        var check = await LegalDesk.Modules.Billing.BillingModule.RunCapLedgerCheckAsync(scope.ServiceProvider, ct);
        Assert.True(check.Mismatches == 0, $"The nightly check found {check.Mismatches} mismatch(es) after a Consume.");
    }

    /// <summary>
    /// The issue date's bounds for an Invoice (§3.4.4): a unit dated more than a day ahead of the database clock is refused
    /// <c>clock-ahead</c>; a series a day ahead re-dates the Invoice within its month; one whose day is in the next month refuses it
    /// <c>issue-date-changed</c> (provisional rule, §7), keeping no number.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task An_invoice_is_never_dated_ahead_of_the_database_clock_and_is_re_dated_only_within_its_month()
    {
        await using var s = await DraftInvoiceHarness.SetupAsync(database, "inv_dates");
        var ct = TestContext.Current.CancellationToken;
        var series = await InvoiceSeriesAsync(s, s.Office, 1);
        var diego = s.As("diego.billing");
        var p = await ForwardedAsync(s, diego, ["Ana Fictícia", "Beto Fictício", "Caio Fictício"], "invoice");

        // The database clock three days behind this worker: refused, no number, back to para faturar.
        s.DatabaseClock.Behind = TimeSpan.FromDays(3);
        await IssueAsync(diego, p[0], "invoice");
        await RunJobsAsync(s);
        var refused = await IssueViewAsync(diego, p[0]);
        Assert.Equal(("ForwardedInvoice", DraftInvoiceIssuer.ClockAhead), ((string)refused["state"]!, (string)refused["lastIssue"]!["code"]!));
        s.DatabaseClock.Behind = TimeSpan.Zero;

        // The series numbered tomorrow already (a worker a few hours ahead): dated tomorrow, the same month.
        await SeriesDayAsync(s, series, new DateOnly(2027, 1, 6));
        await IssueAsync(diego, p[0], "invoice");
        await RunJobsAsync(s);
        var redated = await IssueViewAsync(diego, p[0]);
        Assert.Equal(("Invoiced", 1L, "2027-01-06"), ((string)redated["state"]!, (long)redated["invoices"]![0]!["number"]!, (string)redated["invoices"]![0]!["issueDate"]!));

        // On the 31st, the series already on 1 February: the Invoice would move into another month, so it is refused, no number kept.
        s.Clock.Now = new DateTimeOffset(2027, 1, 31, 23, 0, 0, TimeSpan.FromHours(-3)).ToUniversalTime();
        await SeriesDayAsync(s, series, new DateOnly(2027, 2, 1));
        await IssueAsync(diego, p[1], "invoice");
        await RunJobsAsync(s);
        var month = await IssueViewAsync(diego, p[1]);
        Assert.Equal(("ForwardedInvoice", DraftInvoiceIssuer.IssueDateChanged), ((string)month["state"]!, (string)month["lastIssue"]!["code"]!));

        // A Draft has no fiscal effect: the same crossing re-dates it (the rule is the Invoice's only).
        Assert.True(IssueDateRule.MayRedate(SeriesDocument.Draft, new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 1)));
        Assert.False(IssueDateRule.MayRedate(SeriesDocument.Invoice, new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 1)));

        // The next day the Invoice issues with the next number: the refused unit kept none.
        s.Clock.Now = new DateTimeOffset(2027, 2, 1, 10, 0, 0, TimeSpan.FromHours(-3)).ToUniversalTime();
        await IssueAsync(diego, p[1], "invoice");
        await RunJobsAsync(s);
        var next = await IssueViewAsync(diego, p[1]);
        Assert.Equal(("Invoiced", 2L, "2027-02-01"), ((string)next["state"]!, (long)next["invoices"]![0]!["number"]!, (string)next["invoices"]![0]!["issueDate"]!));
    }

    private static async Task<Guid> InvoiceSeriesAsync(DraftInvoiceHarness.Setup s, string office, long firstNumber) =>
        Guid.Parse((string)(await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = office, document = "Invoice", kind = "Standard", firstNumber }, s.Ct)
            .OkAsync(s.Ct, HttpStatusCode.Created))["id"]!);

    /// <summary>Puts the series' last issue date where a worker ahead would have left it (behind the API: only the issue writes it).</summary>
    private static async Task SeriesDayAsync(DraftInvoiceHarness.Setup s, Guid series, DateOnly day)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        await scope.ServiceProvider.GetRequiredService<BillingDbContext>().InvoiceSeries.Where(x => x.Id == series)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.LastIssueDate, (DateOnly?)day), s.Ct);
    }

    /// <summary>Writes <c>draftRequired: true</c> into the Pre-bill's snapshot, as plan step 3c's arrangements will.</summary>
    private static async Task RequireDraftAsync(DraftInvoiceHarness.Setup s, Guid prebill)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var snapshot = JsonNode.Parse(await db.Prebills.AsNoTracking().Where(x => x.Id == prebill).Select(x => x.Snapshot).SingleAsync(s.Ct))!.AsObject();
        snapshot["draftRequired"] = true;
        await db.Prebills.Where(x => x.Id == prebill).ExecuteUpdateAsync(u => u.SetProperty(x => x.Snapshot, snapshot.ToJsonString()), s.Ct);
    }

    private static async Task<int> ArrangementVersionAsync(DraftInvoiceHarness.Setup s, string arrangement) =>
        (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement}", s.Ct))!["version"]!;

    /// <summary>A new Client's arrangement (one hour of October at 400,00) moved to the Fee Type <paramref name="feeType"/> with its terms.</summary>
    private static async Task<string> MethodArrangementAsync(DraftInvoiceHarness.Setup s, string name, string feeType, object terms)
    {
        var id = await OnePayorArrangementAsync(s, name);
        var arrangement = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{id}", s.Ct))!;
        var type = (string)(await s.Admin.GetFromJsonAsync<JsonArray>("/api/fee-types", s.Ct))!.Single(t => (string)t!["code"]! == feeType)!["id"]!;
        var body = new JsonObject
        {
            ["version"] = (int)arrangement["version"]!,
            ["name"] = (string)arrangement["name"]!,
            ["feeTypeId"] = type,
            ["currency"] = "BRL",
            ["invoiceLanguage"] = (string)arrangement["invoiceLanguage"]!,
            ["payors"] = new JsonArray([.. arrangement["payors"]!.AsArray().Select(p => (JsonNode)new JsonObject { ["personId"] = (string)p!["personId"]!, ["share"] = (decimal)p["share"]! })]),
        };
        foreach (var (key, value) in System.Text.Json.JsonSerializer.SerializeToNode(terms)!.AsObject())
        {
            body[key] = value?.DeepClone();
        }

        var saved = await s.Admin.PutAsJsonAsync($"/api/billing-arrangements/{id}", body, s.Ct).OkAsync(s.Ct);
        Assert.Equal("Ready", (string)saved["status"]!);
        return id;
    }

    private static async Task<(decimal Reserved, decimal Carried)> CapStateAsync(DraftInvoiceHarness.Setup s, Guid arrangement)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var a = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking().SingleAsync(x => x.Id == arrangement, s.Ct);
        return (a.CapReserved, a.CarriedBalance);
    }
}
