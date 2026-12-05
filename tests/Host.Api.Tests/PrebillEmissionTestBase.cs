using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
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

/// <summary>Setup and helpers shared by the Pre-bill emission test classes (<see cref="PrebillEmissionApiTests"/>, <see cref="PrebillEmissionVolumeTests"/>).</summary>
public abstract class PrebillEmissionTestBase(DatabaseFixture database)
{
    /// <summary>M1's own arrangement on a capped Fee Type with these caps (and M2's fees from September when asked); its id.</summary>
    protected static async Task<string> CapArrangementAsync(Setup s, string feeType, object caps, CancellationToken ct, decimal? discount = null, bool alsoM2 = false)
    {
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var type = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == feeType)!["id"]!;
        var id = (string)arrangement["id"]!;
        if (alsoM2)
        {
            var other = await s.Api.OwnArrangementAsync(s.M2, ct);
            await s.Api.PostAsJsonAsync($"/api/matters/{s.M2}/billing-coverage/move", new { itemKind = "Fees", arrangementId = id, fromMonth = "2026-09-01", reason = "Mesmo contrato" }, ct)
                .OkAsync(ct);
            Assert.NotEqual(id, (string)other["id"]!);
            arrangement = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{id}", ct))!;
        }

        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{id}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = type,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            caps,
            discounts = discount is { } d ? new[] { new { label = "Desconto contratual", kind = "Percentage", value = d } } : [],
        }, ct).OkAsync(ct);
        Assert.Equal("Ready", (string)arrangement["status"]!);
        return id;
    }

    protected static async Task<JsonObject> LatestAsync(Setup s, string arrangementId, CancellationToken ct) =>
        (JsonObject)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangementId}", ct))!["items"]!.AsArray()
            .Where(p => (string)p!["state"]! == "InReview").OrderByDescending(p => (long)p!["number"]!).First()!;

    protected static async Task<string[]> LineKindsAsync(Setup s, JsonObject prebill, CancellationToken ct) =>
        [.. (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill["id"]}/lines", ct))!["items"]!.AsArray()
            .Select(l => $"{(string)l!["kind"]!}:{(decimal)l["value"]!:0.00}").Order(StringComparer.Ordinal)];

    /// <summary>The arrangement's running cap amounts: (reserved, carried).</summary>
    protected static async Task<(decimal, decimal)> CapStateAsync(Setup s, string arrangementId, CancellationToken ct)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var a = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking().SingleAsync(x => x.Id == Guid.Parse(arrangementId), ct);
        return (a.CapReserved, a.CarriedBalance);
    }

    protected static async Task<JsonObject> SectionAsync(HttpClient api, string prebillId, CancellationToken ct)
    {
        var matterId = (string)(await api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebillId}/matters", ct))!["items"]![0]!["matterId"]!;
        return (await api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebillId}/matters/{matterId}", ct))!;
    }

    /// <summary>
    /// Emission stores no Payor × Matter rows (prebill-review §3.8.9); every section's split computed on read, summed per Payor, equals
    /// the stored Payor totals to the cent (correctness rule).
    /// </summary>
    protected static async Task AssertSplitOnReadAsync(Setup s, string prebillId, CancellationToken ct)
    {
        var id = Guid.Parse(prebillId);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.False(await db.PrebillPayorAmounts.AnyAsync(a => a.PrebillId == id, ct));
        var totals = await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == id).OrderBy(t => t.PayorPosition).ToListAsync(ct);
        var sum = new (decimal Gross, decimal Discounts)[totals.Count];
        foreach (var section in await db.PrebillMatters.AsNoTracking().Where(m => m.PrebillId == id).ToListAsync(ct))
        {
            var lines = await db.PrebillDiscounts.AsNoTracking().Where(d => d.PrebillId == id && d.MatterId == section.MatterId).ToListAsync(ct);
            var split = PrebillPayorSplit.Of(section.FeesGross, lines, totals);
            for (var p = 0; p < split.Length; p++)
            {
                sum[p] = (sum[p].Gross + split[p].Gross, sum[p].Discounts + split[p].Discounts);
            }
        }

        Assert.Equal(totals.Select(t => (t.Gross, t.Discounts)), sum);
    }

    protected static Task<HttpResponseMessage> PutAsync(HttpClient api, JsonObject arrangement, object[] discounts, object[] payors, CancellationToken ct) =>
        api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = (string?)arrangement["feeType"]?["id"],
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors,
            discounts,
        }, ct);

    protected static async Task<string> Id(Task<HttpResponseMessage> call, CancellationToken ct) => (string)(await call.OkAsync(ct, HttpStatusCode.Created))["id"]!;

    /// <param name="routed">M1 gets a Responsible Partner with a User who may review, so generation reads who may review (prebill-review §3.2).</param>
    protected async Task<Setup> SetupAsync(string tenant, bool routed = false)
    {
        var ct = TestContext.Current.CancellationToken;
        var baseFactory = new ApiFactory(database);
        var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton(TestJob.Options)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        await PrebillDefaultReviewer.SetAsync(api, ct); // required before a Pre-bill Batch (ADR-0060 §3)
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/me/access", ct)).StatusCode);
        var sr = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "SR", name = "Sócio" }, ct), ct);
        var est = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "EST", name = "Estagiário" }, ct), ct);
        var table = await Id(api.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "Padrão", currency = "BRL", effectiveFrom = "2026-01-01" }, ct), ct);
        var created = (await api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{table}", ct))!;
        await api.PutAsJsonAsync($"/api/rate-tables/{table}/versions/2026-01", new { version = (int)created["version"]!, rates = new[] { new { categoryId = sr, rate = 400m } } }, ct).OkAsync(ct);
        async Task<string> ProfessionalAsync(string name, string taxId, string initials, string category, string? login = null, bool partner = false) => await Id(api.PostAsJsonAsync("/api/professionals", new
        {
            personId = await Id(api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId }, ct), ct),
            initials,
            login,
            startedOn = "2024-01-02",
            period = new { officeId = await StaffReferences.OfficeAsync(api), practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = category, partner, dailyHours = 8m },
        }, ct), ct);
        var cf = await ProfessionalAsync("Carlos Fictício", "11144477735", "CF", sr);
        var es = await ProfessionalAsync("Estela Fictícia", "52998224725", "ES", est);
        var client = await Id(api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct);
        await api.PutAsJsonAsync($"/api/clients/{client}/rate-default", new { version = 0, rateTableId = table }, ct).OkAsync(ct);
        string? partnerId = null;
        if (routed)
        {
            partnerId = await ProfessionalAsync("Carla Fictícia", "39053344705", "CA", sr, "carla.partner", partner: true);
            await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.Partner, ["carla.partner"], ct);
        }

        var m1 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Consultoria Fictícia", openedOn = "2026-01-05", responsiblePartnerId = partnerId }, ct), ct);
        var m2 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Contencioso Fictício", openedOn = "2026-01-05" }, ct), ct);
        var m3 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Tributário Fictício", openedOn = "2026-01-05" }, ct), ct);
        var activity = await Id(api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct);
        return new Setup(baseFactory, factory, api, ct, tenant, table, client, m1, m2, m3, sr, est, cf, es, activity);
    }

    protected sealed record Setup(
        ApiFactory Base, WebApplicationFactory<Program> Factory, HttpClient Api, CancellationToken Ct, string Tenant, string Table, string Client, string M1, string M2,
        string M3, string Sr, string Est, string Cf, string Es, string Activity) : IAsyncDisposable
    {
        public async Task<string> EntryAsync(string matter, string professional, string day, int minutes) =>
            (string)(await Api.PostAsJsonAsync("/api/time-entries",
                new { professionalId = professional, matterId = matter, activityTypeId = Activity, workedOn = day, minutes, narrative = "Pesquisa fictícia", billable = true }, Ct)
                .OkAsync(Ct, HttpStatusCode.Created))["id"]!;

        /// <summary>Starts a batch and runs the worker until it is done; its id.</summary>
        public async Task<string> BatchAsync(object body)
        {
            var batch = (string)(await Api.PostAsJsonAsync("/api/prebill-batches", body, Ct).OkAsync(Ct, HttpStatusCode.Accepted))["id"]!;
            var runner = Factory.Services.GetRequiredService<JobRunner>();
            for (var pass = 0; pass < 50; pass++) // bounded: a unit job may become due a moment after its batch's pass
            {
                await runner.StartDueAsync([Tenant], Ct);
                await runner.DrainAsync();
                if ((string)(await Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", Ct))!["state"]! == "Finished")
                {
                    return batch;
                }

                await Task.Delay(100, Ct);
            }

            Assert.Fail($"Batch {batch} did not finish.");
            return batch;
        }

        /// <summary>Runs a job's handler directly, outside the queue (the queue's job, if any, finds the work done).</summary>
        public async Task RunHandlerAsync(string kind, Guid subjectId)
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            var handler = scope.ServiceProvider.GetServices<IJobHandler>().Single(h => h.Kind == kind);
            await handler.RunAsync(new JobRun(Guid.NewGuid(), subjectId, 1, "ana.admin"), Ct);
        }

        public async Task DrainValuationsAsync()
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Messaging.Contracts.IOutboxDrain>().DrainAsync("valuation", Ct);
        }

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await Base.DisposeAsync();
        }
    }
}
