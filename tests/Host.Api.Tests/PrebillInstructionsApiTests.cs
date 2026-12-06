using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Infrastructure;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Instructions and invoice texts on a Pre-bill (docs/specs/prebill-review.md §3.7, §3.13, §3.14; plan step 13, first half): the five
/// levels, the three kinds with one printed text per target, line instructions in bulk with an Idempotency-Key, compose from the
/// Narratives and from the arrangement, replicate to sections, edit and delete with versions, events, paging, the state guard and
/// <c>prebills.review-edit</c> with its grants migration. Synthetic data only: Fábio (fabio.billing, Faturista), Carla
/// (carla.partner, Sócio revisor), Bruno (bruno.lawyer, Advogado); Client Empresa Fictícia, Matters M1 and M2, October 2026.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class PrebillInstructionsApiTests(DatabaseFixture database)
{
    [Fact(Timeout = 180_000)]
    [QueryBudget("GET /api/prebills/{id}/instructions")]
    public async Task Instructions_and_texts_at_every_level_with_their_rules_events_and_paging()
    {
        var s = await SetupAsync("pb_instr");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        await s.EntryAsync(s.M1, "2026-10-07", "Reunião com o cliente.");
        await s.EntryAsync(s.M1, "2026-10-05", "Pesquisa de jurisprudência");
        await s.EntryAsync(s.M1, "2026-10-06", "  Minuta do parecer. ");
        await s.EntryAsync(s.M2, "2026-10-08", "Audiência fictícia");
        await s.BatchAsync(new { all = true, feesTo = "2026-10-31" });
        var prebill = (await s.Fabio.GetFromJsonAsync<JsonObject>("/api/prebills", ct))!["items"]![0]!;
        var id = (string)prebill["id"]!;
        var url = $"/api/prebills/{id}/instructions";
        var lines = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines?matterId={s.M1}", ct))!["items"]!.AsArray();
        var lineIds = lines.Select(l => (string)l!["id"]!).ToArray();

        // Who writes (§3.7, §3.13): review-edit for the Pre-bill level; until Section Reviewers arrive, for sections too. Bruno sees nothing.
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.GetAsync(url, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Carla.PostAsJsonAsync(url, new { level = "Prebill", text = "Faturar em dezembro" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Carla.PostAsJsonAsync(url, new { level = "Matter", matterId = s.M1, text = "Ver honorários" }, ct)).StatusCode);

        var general = (await Created(s.Fabio.PostAsJsonAsync(url, new { level = "Prebill", text = "  Faturar em dezembro  " }, ct), ct))[0]!;
        Assert.Equal(("Prebill", "Instruction", "Faturar em dezembro", "fabio.billing", 1),
            ((string)general["level"]!, (string)general["kind"]!, (string)general["text"]!, (string)general["createdBy"]!, (int)general["version"]!));

        // Printed texts: Pre-bill or Matter level only, one per target.
        var m1Text = (await Created(s.Fabio.PostAsJsonAsync(url, new { level = "Matter", kind = "InvoiceText", matterId = s.M1, text = "Serviços de consultoria" }, ct), ct))[0]!;
        Assert.False(string.IsNullOrEmpty((string?)m1Text["matterCode"]));
        var again = await s.Fabio.PostAsJsonAsync(url, new { level = "Matter", kind = "InvoiceText", matterId = s.M1, text = "Outro" }, ct);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        var conflict = (await again.Content.ReadFromJsonAsync<JsonObject>(ct))!;
        Assert.Equal(("text-exists", (string)m1Text["id"]!), ((string)conflict["code"]!, (string)conflict["id"]!));
        await Problem(s.Fabio.PostAsJsonAsync(url, new { level = "Line", kind = "InvoiceText", lineIds = new[] { lineIds[0] }, text = "x" }, ct), "level-not-allowed");
        await Problem(s.Fabio.PostAsJsonAsync(url, new { level = "Prebill", text = " " }, ct), "required");
        await Problem(s.Fabio.PostAsJsonAsync(url, new { level = "Prebill", text = new string('a', 4001) }, ct), "too-long");
        await Problem(s.Fabio.PostAsJsonAsync(url, new { level = "Matter", matterId = Guid.NewGuid(), text = "x" }, ct), "matter-not-on-prebill");
        await Problem(s.Fabio.PostAsJsonAsync(url, new { level = "Instalment", lineIds = new[] { lineIds[0] }, text = "x" }, ct), "line-level");
        await Problem(s.Fabio.PostAsJsonAsync(url, new { level = "Line", lineIds = new[] { Guid.NewGuid() }, text = "x" }, ct), "line-not-on-prebill");
        await Problem(s.Fabio.PostAsJsonAsync(url, new { level = "Payor", payorPosition = 9, text = "x" }, ct), "payor-not-on-prebill");
        var payor = (await Created(s.Fabio.PostAsJsonAsync(url, new { level = "Payor", payorPosition = 1, text = "Enviar aos cuidados do jurídico" }, ct), ct))[0]!;
        Assert.Equal(1, (int)payor["payorPosition"]!);

        // Line instructions in bulk, one per line; the same Idempotency-Key answers the same rows.
        async Task<JsonArray> BulkAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(new { level = "Line", lineIds = lineIds[..2], text = "Conferir horas" }) };
            request.Headers.Add("Idempotency-Key", "bulk-1");
            return await Created(s.Fabio.SendAsync(request, ct), ct);
        }

        var bulk = await BulkAsync();
        Assert.Equal(lineIds[..2], bulk.Select(i => (string)i!["lineId"]!));
        Assert.Equal(bulk.Select(i => (string)i!["id"]!), (await BulkAsync()).Select(i => (string)i!["id"]!));
        Assert.All(bulk, i => Assert.Equal((string)lines.Single(l => (string)l!["id"]! == (string)i!["lineId"]!)!["sourceId"]!, (string)i!["sourceId"]!));

        // Paging by creation (keyset 50; here 2), a section's and a line's.
        var first = (await s.Fabio.MeasuredGetAsync("GET /api/prebills/{id}/instructions", $"{url}?pageSize=2", ct).OkAsync(ct))!;
        Assert.Equal([(string)general["id"]!, (string)m1Text["id"]!], first["items"]!.AsArray().Select(i => (string)i!["id"]!));
        var rest = (await s.Fabio.GetFromJsonAsync<JsonObject>($"{url}?after={first["next"]}", ct))!;
        Assert.Equal(3, rest["items"]!.AsArray().Count);
        Assert.Null(rest["next"]);
        Assert.Equal(3, (await s.Fabio.GetFromJsonAsync<JsonObject>($"{url}?matterId={s.M1}", ct))!["items"]!.AsArray().Count);
        Assert.Single((await s.Fabio.GetFromJsonAsync<JsonObject>($"{url}?lineId={lineIds[0]}", ct))!["items"]!.AsArray());
        Assert.Single((await s.Fabio.GetFromJsonAsync<JsonObject>($"{url}?kind=InvoiceText", ct))!["items"]!.AsArray());
        Assert.Empty((await s.Carla.GetFromJsonAsync<JsonObject>($"{url}?matterId={Guid.NewGuid()}", ct))!["items"]!.AsArray()); // prebills.view reads

        // The Instruções tab's sort and filter (ux-v2 §6, step 8c): in the list grammar, keyset in any order, within the same budget.
        var byKind = (await s.Fabio.MeasuredGetAsync("GET /api/prebills/{id}/instructions", $"{url}?sort=-kind,at&pageSize=2", ct).OkAsync(ct))!;
        var byKindRest = (await s.Fabio.MeasuredGetAsync("GET /api/prebills/{id}/instructions", $"{url}?sort=-kind,at&after={byKind["next"]}", ct).OkAsync(ct))!;
        var kinds = byKind["items"]!.AsArray().Concat(byKindRest["items"]!.AsArray()).Select(i => (string)i!["kind"]!).ToList();
        Assert.Equal(5, kinds.Count);
        Assert.Equal(kinds.OrderByDescending(k => k, StringComparer.Ordinal), kinds); // declaration order, which is also the names' order here
        var invoiceTexts = (await s.Fabio.MeasuredGetAsync("GET /api/prebills/{id}/instructions", $"{url}?f=kind:in:InvoiceText", ct).OkAsync(ct))!;
        Assert.Equal(["InvoiceText"], invoiceTexts["items"]!.AsArray().Select(i => (string)i!["kind"]!).Distinct());
        var lineLevel = (await s.Fabio.GetFromJsonAsync<JsonObject>($"{url}?f=level:in:Line&f=by:eq:fabio.billing", ct))!["items"]!.AsArray();
        Assert.NotEmpty(lineLevel);
        Assert.All(lineLevel, i => Assert.Equal(("Line", "fabio.billing"), ((string)i!["level"]!, (string)i["createdBy"]!)));
        Assert.Empty((await s.Fabio.GetFromJsonAsync<JsonObject>($"{url}?f=by:eq:ninguem", ct))!["items"]!.AsArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Fabio.GetAsync($"{url}?sort=text", ct)).StatusCode); // the text filters, never sorts
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Fabio.GetAsync($"{url}?sort=at&after=not-a-cursor", ct)).StatusCode);

        // Compose: the section's Narratives in day order, joined by ". ", never saved; or the arrangement's Redação.
        var composed = (await s.Fabio.PostAsJsonAsync($"{url}/compose", new { matterId = s.M1 }, ct).OkAsync(ct))!;
        Assert.Equal(("Pesquisa de jurisprudência. Minuta do parecer. Reunião com o cliente.", 3, false),
            ((string)composed["text"]!, (int)composed["lines"]!, (bool)composed["truncated"]!));
        var arrangement = (await s.Fabio.PostAsJsonAsync($"{url}/compose", new { source = "Arrangement" }, ct).OkAsync(ct))!;
        Assert.Equal("", (string)arrangement["text"]!);
        Assert.Equal(5, (await s.Fabio.GetFromJsonAsync<JsonObject>(url, ct))!["items"]!.AsArray().Count);

        // Replicate the Pre-bill's text: M2 gets it, M1 keeps its own; with overwrite M1 takes it too.
        await Problem(s.Fabio.PostAsJsonAsync($"{url}/replicate", new { kind = "InvoiceText" }, ct), "no-prebill-text");
        await Created(s.Fabio.PostAsJsonAsync(url, new { level = "Prebill", kind = "InvoiceText", text = "Honorários de outubro" }, ct), ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Carla.PostAsJsonAsync($"{url}/replicate", new { kind = "InvoiceText" }, ct)).StatusCode);
        var replicated = (await s.Fabio.PostAsJsonAsync($"{url}/replicate", new { kind = "InvoiceText" }, ct).OkAsync(ct))!;
        Assert.Equal((1, 0, 1), ((int)replicated["created"]!, (int)replicated["replaced"]!, (int)replicated["kept"]!));
        replicated = (await s.Fabio.PostAsJsonAsync($"{url}/replicate", new { kind = "InvoiceText", matterIds = new[] { s.M1 }, overwrite = true }, ct).OkAsync(ct))!;
        Assert.Equal((0, 1, 0), ((int)replicated["created"]!, (int)replicated["replaced"]!, (int)replicated["kept"]!));
        var texts = (await s.Fabio.GetFromJsonAsync<JsonObject>($"{url}?kind=InvoiceText&level=Matter", ct))!["items"]!.AsArray();
        Assert.Equal(["Honorários de outubro", "Honorários de outubro"], texts.Select(t => (string)t!["text"]!));

        // Edit with the version; a stale one is a conflict; the same text again answers the row. Delete twice is fine.
        var stale = await s.Fabio.PutAsJsonAsync($"{url}/{general["id"]}", new { version = 7, text = "Faturar em janeiro" }, ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var edited = (await s.Fabio.PutAsJsonAsync($"{url}/{general["id"]}", new { version = 1, text = "Faturar em janeiro" }, ct).OkAsync(ct))!;
        Assert.Equal((2, "fabio.billing"), ((int)edited["version"]!, (string)edited["editedBy"]!));
        Assert.Equal(2, (int)(await s.Fabio.PutAsJsonAsync($"{url}/{general["id"]}", new { version = 1, text = "Faturar em janeiro" }, ct).OkAsync(ct))!["version"]!);
        await Problem(s.Fabio.DeleteAsync($"{url}/{payor["id"]}", ct), "required"); // DELETE carries the version read
        Assert.Equal(HttpStatusCode.NoContent, (await s.Fabio.DeleteAsync($"{url}/{payor["id"]}?version=1", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Fabio.DeleteAsync($"{url}/{payor["id"]}?version=1", ct)).StatusCode);

        // Two people write M2's service phrase at once: under the section's lock one saves it, the other is told it exists.
        var race = await Task.WhenAll(Enumerable.Range(0, 2).Select(n =>
            s.Fabio.PostAsJsonAsync(url, new { level = "Matter", kind = "ServicePhrase", matterId = s.M2, text = $"Serviços advocatícios {n}" }, ct)));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], race.Select(r => r.StatusCode).Order());
        Assert.Contains("\"code\":\"text-exists\"", await race.Single(r => r.StatusCode == HttpStatusCode.Conflict).Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // Each change is one event, with the level, kind and an excerpt; never the amounts.
        var history = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/history?pageSize=50", ct))!["items"]!.AsArray().Where(e => (string)e!["kind"]! == "Instruction").ToList();
        Assert.Equal(["added", "added", "added", "added", "added", "added", "deleted", "edited", "replicated", "replicated"],
            history.Select(e => (string)JsonNode.Parse((string)e!["detail"]!)!["action"]!).Order(StringComparer.Ordinal));
        var bulkEvent = JsonNode.Parse((string)history.First(e => ((string)e!["detail"]!).Contains("\"Line\"", StringComparison.Ordinal))!["detail"]!)!;
        Assert.Equal((2, 1, "Conferir horas"), ((int)bulkEvent["lines"]!, (int)bulkEvent["matters"]!, (string)bulkEvent["after"]!));

        // A canceled Pre-bill takes no more instructions.
        await s.Fabio.PostAsJsonAsync($"/api/prebills/{id}/cancel", new { version = (int)prebill["version"]!, reason = "Período errado" }, ct).OkAsync(ct);
        var closed = await s.Fabio.PostAsJsonAsync(url, new { level = "Prebill", text = "Tarde demais" }, ct);
        Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);
        Assert.Equal("prebill-not-in-review", (string)(await closed.Content.ReadFromJsonAsync<JsonObject>(ct))!["code"]!);
    }

    [Fact(Timeout = 120_000)]
    public async Task The_grants_migration_gives_review_edit_to_the_billing_Profiles_and_undoes_exactly_that()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "pb_instr_grant";
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        await PrebillDefaultReviewer.SetAsync(admin, ct); // required before a Pre-bill Batch (ADR-0060 §3)
        async Task<Dictionary<string, string[]>> BuiltInAsync() =>
            (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!
                .Where(p => (string?)p!["builtInKey"] is not null && !(bool)p!["locked"]!)
                .ToDictionary(p => (string)p!["builtInKey"]!, p => p!["permissions"]!.AsArray().Select(x => (string)x!).ToArray());
        string[] granted = [BuiltInProfiles.BillingClerk, BuiltInProfiles.BillingAdmin];
        foreach (var (key, permissions) in await BuiltInAsync())
        {
            Assert.Equal(granted.Contains(key), permissions.Contains(Permissions.PrebillsReviewEdit));
        }

        async Task RunAsync(bool up)
        {
            await using var scope = factory.Services.CreateTenantScope(tenant);
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var builder = new MigrationBuilder(db.Database.ProviderName);
            var oracle = database.Provider == DatabaseProvider.Oracle;
            if (up)
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.PrebillsReviewEditSeed.Up(builder, oracle);
            }
            else
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.PrebillsReviewEditSeed.Down(builder, oracle);
            }

            foreach (var sql in builder.Operations.OfType<SqlOperation>())
            {
                await db.Database.ExecuteSqlRawAsync(sql.Sql, ct);
            }
        }

        await RunAsync(up: false);
        await RunAsync(up: false);
        Assert.All((await BuiltInAsync()).Values, p => Assert.DoesNotContain(Permissions.PrebillsReviewEdit, p));
        await RunAsync(up: true);
        await RunAsync(up: true);
        foreach (var (key, permissions) in await BuiltInAsync())
        {
            Assert.Equal(granted.Contains(key), permissions.Contains(Permissions.PrebillsReviewEdit));
        }
    }

    private static async Task<JsonArray> Created(Task<HttpResponseMessage> call, CancellationToken ct)
    {
        var response = await call;
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<JsonArray>(ct))!;
    }

    private static async Task Problem(Task<HttpResponseMessage> call, string code)
    {
        var response = await call;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains($"\"code\":\"{code}\"", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static async Task<string> Id(Task<HttpResponseMessage> call, CancellationToken ct) => (string)(await call.OkAsync(ct, HttpStatusCode.Created))["id"]!;

    private async Task<Setup> SetupAsync(string tenant)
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
        var profiles = (await api.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        string Profile(string key) => (string)profiles.Single(p => (string?)p!["builtInKey"] == key)!["id"]!;
        await api.PutAsJsonAsync("/api/access/users/fabio.billing/profiles", new { profileIds = new[] { Profile(BuiltInProfiles.BillingClerk) } }, ct).OkAsync(ct);
        await api.PutAsJsonAsync("/api/access/users/carla.partner/profiles", new { profileIds = new[] { Profile(BuiltInProfiles.Partner) } }, ct).OkAsync(ct);
        var sr = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "SR", name = "Sócio" }, ct), ct);
        var table = await Id(api.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "Padrão", currency = "BRL", effectiveFrom = "2026-01-01" }, ct), ct);
        var created = (await api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{table}", ct))!;
        await api.PutAsJsonAsync($"/api/rate-tables/{table}/versions/2026-01", new { version = (int)created["version"]!, rates = new[] { new { categoryId = sr, rate = 400m } } }, ct).OkAsync(ct);
        var cf = await Id(api.PostAsJsonAsync("/api/professionals", new
        {
            personId = await Id(api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Carlos Fictício", taxId = "11144477735" }, ct), ct),
            initials = "CF",
            startedOn = "2024-01-02",
            period = new { officeId = await StaffReferences.OfficeAsync(api), practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = sr, partner = false, dailyHours = 8m },
        }, ct), ct);
        var client = await Id(api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct);
        await api.PutAsJsonAsync($"/api/clients/{client}/rate-default", new { version = 0, rateTableId = table }, ct).OkAsync(ct);
        var m1 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Consultoria Fictícia", openedOn = "2026-01-05" }, ct), ct);
        var m2 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Contencioso Fictício", openedOn = "2026-01-05" }, ct), ct);
        var activity = await Id(api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct);

        // One arrangement for both Matters, so one Pre-bill has two sections.
        var own1 = await api.OwnArrangementAsync(m1, ct);
        await api.OwnArrangementAsync(m2, ct);
        await api.PostAsJsonAsync($"/api/matters/{m2}/billing-coverage/move", new { itemKind = "Fees", arrangementId = (string)own1["id"]!, fromMonth = "2026-09-01", reason = "Mesmo contrato" }, ct)
            .OkAsync(ct);

        var fabio = factory.CreateClient().As("fabio.billing", tenant, "user");
        var carla = factory.CreateClient().As("carla.partner", tenant, "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        foreach (var user in new[] { fabio, carla, lawyer })
        {
            Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/me/access", ct)).StatusCode);
        }

        return new Setup(baseFactory, factory, api, fabio, carla, lawyer, ct, tenant, cf, m1, m2, activity);
    }

    private sealed record Setup(
        ApiFactory Base, WebApplicationFactory<Program> Factory, HttpClient Api, HttpClient Fabio, HttpClient Carla, HttpClient Lawyer, CancellationToken Ct, string Tenant,
        string Cf, string M1, string M2, string Activity) : IAsyncDisposable
    {
        public async Task<string> EntryAsync(string matter, string day, string narrative) =>
            (string)(await Api.PostAsJsonAsync("/api/time-entries",
                new { professionalId = Cf, matterId = matter, activityTypeId = Activity, workedOn = day, minutes = 60, narrative, billable = true }, Ct)
                .OkAsync(Ct, HttpStatusCode.Created))["id"]!;

        public async Task BatchAsync(object body)
        {
            var batch = (string)(await Api.PostAsJsonAsync("/api/prebill-batches", body, Ct).OkAsync(Ct, HttpStatusCode.Accepted))["id"]!;
            var runner = Factory.Services.GetRequiredService<JobRunner>();
            for (var pass = 0; pass < 50; pass++)
            {
                await runner.StartDueAsync([Tenant], Ct);
                await runner.DrainAsync();
                if ((string)(await Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", Ct))!["state"]! == "Finished")
                {
                    return;
                }

                await Task.Delay(100, Ct);
            }

            Assert.Fail($"Batch {batch} did not finish.");
        }

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await Base.DisposeAsync();
        }
    }
}
