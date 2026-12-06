using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Draft Invoice tests' harness (<see cref="DraftInvoiceApiTests"/>, <see cref="DraftInvoiceIssueRunTests"/>): a Tenant with one office
/// and its draft series from 731, a partner rated 400,00, two Clients as Payors, the billing Users, and the HTTP steps from an
/// arrangement to a forwarded Pre-bill. The clock is fixed at <see cref="Now"/> (Tuesday 5 January 2027, 12:00 in Brasília) unless a
/// test moves it. Synthetic data only.
/// </summary>
internal static class DraftInvoiceHarness
{
    internal static readonly DateTimeOffset Now = new(2027, 1, 5, 15, 0, 0, TimeSpan.Zero);

    /// <summary>Runs one unit of the request directly, as a job run of <paramref name="attempt"/> would.</summary>
    internal static async Task<(Guid? Issuance, string? Refusal, IReadOnlyList<(long Number, Guid SeriesId)> Numbers)> UnitAsync(
        AsyncServiceScope scope, Guid requestId, int attempt)
    {
        var issuer = scope.ServiceProvider.GetServices<LegalDesk.Platform.Jobs.Contracts.IJobHandler>().OfType<DraftInvoiceIssuer>().Single();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var unit = await db.IssueRequestUnits.AsNoTracking().SingleAsync(u => u.RequestId == requestId, TestContext.Current.CancellationToken);
        var request = await db.IssueRequests.AsNoTracking().Where(r => r.Id == requestId).Select(r => new { r.Document, r.FromDrafts }).SingleAsync(TestContext.Current.CancellationToken);
        return await issuer.RunUnitAsync(requestId, "diego.billing", request.Document, unit, request.FromDrafts, attempt, TestContext.Current.CancellationToken);
    }

    /// <summary>A Client's Person with an address, to be a Payor.</summary>
    internal static async Task<string> PayorPersonAsync(Setup s, string name, int n)
    {
        var client = await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Individual", name, taxId = Cpf(n), addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, s.Ct).OkAsync(s.Ct, HttpStatusCode.Created);
        return (string)client["person"]!["id"]!;
    }

    internal static async Task<Guid> SecondOfficeAsync(Setup s, long firstNumber)
    {
        var office = (string)(await s.Admin.PostAsJsonAsync("/api/reference-lists/offices", new { code = "TST-OF2", name = "Unidade fictícia 2" }, s.Ct)
            .OkAsync(s.Ct, HttpStatusCode.Created))["id"]!;
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = office, document = "Draft", kind = "Standard", firstNumber }, s.Ct).OkAsync(s.Ct, HttpStatusCode.Created);
        return Guid.Parse(office);
    }

    /// <summary>The next numbers of the two offices' draft series.</summary>
    internal static async Task<(long, long)> DraftCountersAsync(Setup s, Guid first, Guid second)
    {
        var series = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/invoice-series", s.Ct))!.Where(r => (string)r!["document"]! == "Draft")
            .ToDictionary(r => Guid.Parse((string)r!["officeId"]!), r => (long)r!["nextNumber"]!);
        return (series[first], series[second]);
    }

    /// <summary>Sets one Payor's own billing office through the API (null: the arrangement's); every other Payor keeps none.</summary>
    internal static async Task<HttpResponseMessage> SetPayorOfficeAsync(Setup s, string arrangement, string person, Guid? office)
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
    internal static async Task<List<(int, long, Guid)>> DraftsAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return [.. (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().DraftInvoices.AsNoTracking().Where(d => d.PrebillId == prebill)
            .Select(d => new { d.PayorPosition, d.Number, d.OfficeId }).ToListAsync(s.Ct))
            .Select(d => (d.PayorPosition, d.Number, d.OfficeId)).Order()];
    }

    /// <summary>Moves the arrangement's billing office behind the API (its office is what changes, nothing else).</summary>
    internal static async Task SetArrangementOfficeAsync(Setup s, Guid arrangement, Guid office)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(a => a.Id == arrangement)
            .ExecuteUpdateAsync(u => u.SetProperty(a => a.BillingOfficeId, (Guid?)office), s.Ct);
    }

    /// <summary>One single-Payor arrangement per name, its Pre-bill generated, concluded and forwarded for <paramref name="document"/>.</summary>
    internal static async Task<List<Guid>> ForwardedAsync(Setup s, HttpClient who, string[] names, string document = "draft")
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
            await PostAsync(who, $"/api/prebills/{p}/forward", new { version = await VersionAsync(s, p), document }, HttpStatusCode.OK);
        }

        return prebills;
    }

    /// <summary>Posts the issue of one Pre-bill at its current version; returns the request's id (<c>/api/invoice-jobs/{id}</c>).</summary>
    internal static async Task<string> IssueAsync(HttpClient who, Guid prebill, string document = "draft")
    {
        var version = (int)(await IssueViewAsync(who, prebill))["version"]!;
        return (string)(await PostAsync(who, $"/api/prebills/{prebill}/issue", new { version, document }, HttpStatusCode.Accepted))["jobId"]!;
    }

    internal static async Task<JsonObject> IssueViewAsync(HttpClient who, Guid prebill) =>
        (await who.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/issue", TestContext.Current.CancellationToken))!;

    internal static async Task UntilAsync(Func<Task<bool>> condition)
    {
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < 300 && !await condition(); i++)
        {
            await Task.Delay(100, ct);
        }

        Assert.True(await condition(), "The condition was not met within 30 s.");
    }

    internal static async Task ForwardAndIssueAsync(Setup s, HttpClient who, Guid prebill)
    {
        await PostAsync(who, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.OK);
        await PostAsync(who, $"/api/prebills/{prebill}/issue", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.Accepted);
        await RunJobsAsync(s);
        var view = (await who.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/issue", s.Ct))!;
        Assert.True((string)view["state"]! == "DraftIssued", view.ToJsonString());
    }

    internal static async Task<List<long>> DraftNumbersAsync(HttpClient who, Guid prebill) =>
        (await who.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/issue", TestContext.Current.CancellationToken))!["drafts"]!.AsArray()
            .Select(d => (long)d!["number"]!).ToList();

    internal static async Task<int> VersionAsync(Setup s, Guid prebill) =>
        (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/issue", s.Ct))!["version"]!;

    internal static async Task ConcludeAllAsync(Setup s, Guid prebill)
    {
        var sections = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters", s.Ct))!["items"]!.AsArray().Count;
        await s.Admin.PostAsJsonAsync($"/api/prebills/{prebill}/sections/conclude", new { state = "open", expectedCount = sections }, s.Ct).OkAsync(s.Ct);
        Assert.Equal("Reviewed", (string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", s.Ct))!["state"]!);
    }

    internal static async Task<string> ConflictAsync(HttpClient client, string path, object body) =>
        (string)(await PostAsync(client, path, body, HttpStatusCode.Conflict))["code"]!;

    internal static async Task<JsonObject> PostAsync(HttpClient client, string path, object body, HttpStatusCode expected, string? budget = null)
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        var response = budget is null ? await client.SendAsync(request, ct) : await client.MeasuredAsync(budget, request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{path}: {(int)response.StatusCode} {text}");
        return string.IsNullOrEmpty(text) ? [] : JsonNode.Parse(text)!.AsObject();
    }

    internal static async Task<JsonObject> GetAsync(HttpClient client, string path, string budget)
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await client.MeasuredAsync(budget, new HttpRequestMessage(HttpMethod.Get, path), ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode} {text}");
        return JsonNode.Parse(text)!.AsObject();
    }

    internal static async Task RunJobsAsync(Setup s)
    {
        var runner = s.Factory.Services.GetRequiredService<JobRunner>();
        for (var pass = 0; pass < 5; pass++)
        {
            await runner.StartDueAsync([s.Tenant], s.Ct);
            await runner.DrainAsync();
        }
    }

    /// <summary>A Matter of the office on its own arrangement: Payors Empresa Fictícia 60% and Fictícia Holding 40%, 10% off; 25 hours at 400,00.</summary>
    internal static async Task<string> TwoPayorArrangementAsync(Setup s, string title = "Consultoria Fictícia")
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
    internal static async Task<string> ThirdPayorAsync(Setup s)
    {
        var client = await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Terceira Fictícia Ltda", taxId = "11.444.777/0001-61", addresses = new[] { new { street = "Praça Exemplo", municipalityCode = "3550308", main = true } } },
        }, s.Ct).OkAsync(s.Ct, HttpStatusCode.Created);
        return (string)client["person"]!["id"]!;
    }

    /// <summary>A Matter of the office on its own arrangement, with these Payors (in this order) and their own billing offices, and time to bill.</summary>
    internal static async Task<string> PayorsArrangementAsync(Setup s, string title, (string Person, decimal Share, Guid? Office)[] payors)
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
    internal static async Task<string> OnePayorArrangementAsync(Setup s, string name)
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Individual", name, taxId = NextCpf(), addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        await s.Admin.PutAsJsonAsync($"/api/clients/{client["id"]}/rate-default", new { version = 0, rateTableId = s.Table }, ct).OkAsync(ct);
        var matter = await Id(s.Admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Caso " + name, openedOn = "2026-01-05", officeId = s.Office }, ct), ct);
        await EntriesAsync(s, matter, 1, 60);
        return (string)(await s.Admin.OwnArrangementAsync(matter, ct))["id"]!;
    }

    internal static async Task EntriesAsync(Setup s, string matter, int count, int minutes)
    {
        for (var day = 0; day < count; day++)
        {
            await s.Admin.PostAsJsonAsync("/api/time-entries",
                new { professionalId = s.Worker, matterId = matter, activityTypeId = s.Activity, workedOn = $"2026-10-{s.FirstDay + day:D2}", minutes, narrative = "Pesquisa fictícia", billable = true }, s.Ct)
                .OkAsync(s.Ct, HttpStatusCode.Created);
        }
    }

    /// <summary>One batch over the arrangements, run to its end; the Pre-bills in the order of the arrangements.</summary>
    internal static async Task<List<Guid>> GenerateAsync(Setup s, string[] arrangements)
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

    internal static async Task<string> Id(Task<HttpResponseMessage> call, CancellationToken ct) => (string)(await call.OkAsync(ct, HttpStatusCode.Created))["id"]!;

    internal static async Task<Setup> SetupAsync(DatabaseFixture database, string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var checkpoints = new TestCheckpoints();
        var clock = new FixedClock(Now);
        var databaseClock = new TestDatabaseClock(clock);
        var baseFactory = new ApiFactory(database);
        var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services
            .AddSingleton(TestJob.Options).AddSingleton(new PrebillReviewOptions()).AddSingleton<TimeProvider>(clock)
            .AddSingleton<IIssueCheckpoints>(checkpoints).AddSingleton<IDatabaseClock>(databaseClock)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        await PrebillDefaultReviewer.SetAsync(api, ct); // required before a Pre-bill Batch (ADR-0060 §3)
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
        return new Setup(baseFactory, factory, api, tenant, office, table, (string)client["id"]!, (string)client["person"]!["id"]!, holding, worker, activity, checkpoints, clock)
        {
            DatabaseClock = databaseClock,
        };
    }

    private static int cpfSeed;

    /// <summary>A valid CPF not used before in this test process (a shared Tenant creates many Clients).</summary>
    internal static string NextCpf() => Cpf(300 + (Interlocked.Increment(ref cpfSeed) % 170));

    internal static string Cpf(int n)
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
    internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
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

    /// <summary>
    /// The database's clock as the issue job reads it (invoices.md §3.4.4): the test clock, since tests date the application in the future
    /// of the real database; <see cref="Behind"/> puts it earlier to try the bound.
    /// </summary>
    internal sealed class TestDatabaseClock(FixedClock clock) : IDatabaseClock
    {
        private long behind;

        public TimeSpan Behind
        {
            get => TimeSpan.FromTicks(Interlocked.Read(ref behind));
            set => Interlocked.Exchange(ref behind, value.Ticks);
        }

        public Task<DateTimeOffset> NowAsync(LegalDesk.Modules.Billing.Infrastructure.BillingDbContext db, CancellationToken ct) => Task.FromResult(clock.Now - Behind);
    }

    internal sealed record Setup(
        ApiFactory Base, WebApplicationFactory<Program> Factory, HttpClient Admin, string Tenant, string Office, string Table, string Client,
        string ClientPerson, string HoldingPerson, string Worker, string Activity, TestCheckpoints Checkpoints, FixedClock Clock) : IAsyncDisposable
    {
        /// <summary>The October day of a test's first time entry (Monday 5 by default); a shared Tenant gives each test its own days.</summary>
        public int FirstDay { get; init; } = 5;

        /// <summary>The database clock the issue job bounds dates with.</summary>
        public TestDatabaseClock DatabaseClock { get; init; } = null!;

        /// <summary>The running test's token: a Setup shared by a class outlives any one test.</summary>
        public CancellationToken Ct => TestContext.Current.CancellationToken;

        public HttpClient As(string login) => Factory.CreateClient().As(login, Tenant, "user");

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await Base.DisposeAsync();
        }
    }
}
