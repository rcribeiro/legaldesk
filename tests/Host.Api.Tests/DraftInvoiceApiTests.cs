using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Draft Invoices, plan step 3a (docs/specs/invoices.md §3.4, §3.4.2; Examples 1 (draft half), 13 and 15): forward, issue through the
/// <c>invoice-issue</c> job (one Draft per Payor, consecutive numbers of the billing office's draft series, issue date today, due date by
/// the default days), approval and its undo, <i>Cancelar minuta e ajustar</i> and the next issue's new numbers; two issuers at once take
/// gapless numbers; a commit that fails keeps no number. The clock is fixed at 2027-01-05 (Tuesday) in Brasília. Synthetic data only.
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
    public async Task Two_issuers_at_once_take_gapless_numbers_and_a_failed_commit_keeps_none()
    {
        var s = await SetupAsync("di_numbers");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var prebills = await GenerateAsync(s, [await OnePayorArrangementAsync(s, "Cliente A"), await OnePayorArrangementAsync(s, "Cliente B"), await OnePayorArrangementAsync(s, "Cliente C")]);
        foreach (var p in prebills)
        {
            await ConcludeAllAsync(s, p);
            await PostAsync(diego, $"/api/prebills/{p}/forward", new { version = await VersionAsync(s, p) }, HttpStatusCode.OK);
        }

        // Example 8: the first commit fails after taking its number; it rolls back, the unit is refused and the number is free again.
        var failing = prebills[0];
        DraftInvoiceIssuer.BeforeCommitForTests = id => id == failing ? throw new PrebillBusyException(new TimeoutException("simulated")) : Task.CompletedTask;
        try
        {
            await PostAsync(diego, $"/api/prebills/{failing}/issue", new { version = await VersionAsync(s, failing) }, HttpStatusCode.Accepted);
            await RunJobsAsync(s);
        }
        finally
        {
            DraftInvoiceIssuer.BeforeCommitForTests = null;
        }

        var failed = (await diego.GetFromJsonAsync<JsonObject>($"/api/prebills/{failing}/issue", ct))!;
        Assert.Equal(("ForwardedDraft", "Refused", "busy"), ((string)failed["state"]!, (string)failed["lastIssue"]!["outcome"]!, (string)failed["lastIssue"]!["code"]!));
        Assert.Empty(failed["drafts"]!.AsArray());

        // Two issuers at once (two requests, two jobs running together) and a bulk one: 731, 732, 733 with no gap and no repeat.
        var a = diego.PostAsJsonAsync($"/api/prebills/{prebills[1]}/issue", new { version = await VersionAsync(s, prebills[1]) }, ct);
        var b = s.As("elisa.billingadmin").PostAsJsonAsync("/api/prebills/issue", new { prebillIds = new[] { prebills[2], prebills[0] } }, ct);
        Assert.All(await Task.WhenAll(a, b), r => Assert.Equal(HttpStatusCode.Accepted, r.StatusCode));
        await RunJobsAsync(s);
        var numbers = new List<long>();
        foreach (var p in prebills)
        {
            numbers.AddRange(await DraftNumbersAsync(diego, p));
        }

        Assert.Equal([731L, 732L, 733L], numbers.Order());
        // The bulk API takes at most IssueRequest.MaxPrebills ids.
        Assert.Equal(422, (int)(await diego.PostAsJsonAsync("/api/prebills/issue", new { prebillIds = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()) }, ct)).StatusCode);
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------------------------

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
        var baseFactory = new ApiFactory(database);
        var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services
            .AddSingleton(TestJob.Options).AddSingleton(new PrebillReviewOptions()).AddSingleton<TimeProvider>(new FixedClock(Now))));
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
        return new Setup(baseFactory, factory, api, ct, tenant, office, table, (string)client["id"]!, (string)client["person"]!["id"]!, holding, worker, activity);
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

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed record Setup(
        ApiFactory Base, WebApplicationFactory<Program> Factory, HttpClient Admin, CancellationToken Ct, string Tenant, string Office, string Table, string Client,
        string ClientPerson, string HoldingPerson, string Worker, string Activity) : IAsyncDisposable
    {
        public HttpClient As(string login) => Factory.CreateClient().As(login, Tenant, "user");

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await Base.DisposeAsync();
        }
    }
}
