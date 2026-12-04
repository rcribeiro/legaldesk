using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Rate Rules (docs/specs/rates-and-valuation.md, "Rate Rule"; ADR-0039). Synthetic data only.</summary>
public sealed partial class RateRuleApiTests(DatabaseFixture database)
{
    [Fact]
    [QueryBudget("GET /api/rate-rules (a later page)")]
    public async Task Rules_of_one_scope_and_target_never_share_a_month_and_each_scope_takes_its_targets()
    {
        var s = await SetupAsync("rate_rules");
        await using var _ = s.Factory;
        var ct = s.Ct;

        // Example 10: an open M1 ADV rule from 2026-11 refuses a second from 2027-03, until it ends in 2027-02.
        var first = await s.Api.PostAsJsonAsync("/api/rate-rules", Rule("Matter", s.M1, "Category", s.Adv, "AddAmount", amount: 50m, start: "2026-11-01"), ct).OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal(("BRL", "Stack"), ((string)first["currency"]!, (string)first["combine"]!));
        Assert.Equal("ADV", (string)first["target"]!["code"]!);
        Assert.Equal("startMonth:rule-overlap", await ProblemAsync(s.Api.PostAsJsonAsync("/api/rate-rules",
            Rule("Matter", s.M1, "Category", s.Adv, "AddPercent", percent: -5m, start: "2027-03-01"), ct), ct));
        var ended = await s.Api.PutAsJsonAsync($"/api/rate-rules/{first["id"]}", Rule("Matter", s.M1, "Category", s.Adv, "AddAmount", amount: 50m, start: "2026-11-01", end: "2027-02-01",
            version: (int)first["version"]!), ct).OkAsync(ct);
        Assert.Equal("2027-02-01", (string)ended["endMonth"]!);
        await s.Api.PostAsJsonAsync("/api/rate-rules", Rule("Matter", s.M1, "Category", s.Adv, "AddPercent", percent: -5m, start: "2027-03-01"), ct).OkAsync(ct, HttpStatusCode.Created);
        await s.Api.PostAsJsonAsync("/api/rate-rules", Rule("Matter", s.M2, "Category", s.Adv, "AddPercent", percent: -5m, start: "2027-03-01"), ct).OkAsync(ct, HttpStatusCode.Created);

        // A table rule targets a Professional only; "use the Category rate" too; a percentage is at least −100.
        Assert.Equal("targetKind:table-rule-needs-professional", await ProblemAsync(s.Api.PostAsJsonAsync("/api/rate-rules",
            Rule("RateTable", s.Table, "Category", s.Adv, "Fixed", amount: 650m, start: "2026-01-01"), ct), ct));
        Assert.Equal("adjustment:category-rate-needs-professional", await ProblemAsync(s.Api.PostAsJsonAsync("/api/rate-rules",
            Rule("Client", s.Client, "Category", s.Adv, "UseCategoryRate", start: "2026-01-01"), ct), ct));
        Assert.Equal("percent:invalid-percent", await ProblemAsync(s.Api.PostAsJsonAsync("/api/rate-rules",
            Rule("Client", s.Client, "Category", s.Adv, "AddPercent", percent: -101m, start: "2026-01-01"), ct), ct));
        Assert.Equal("endMonth:end-before-start", await ProblemAsync(s.Api.PostAsJsonAsync("/api/rate-rules",
            Rule("Client", s.Client, "Category", s.Adv, "AddPercent", percent: -10m, start: "2026-11-01", end: "2026-10-01"), ct), ct));

        // Examples 1 and 6: CF's personal rate on the table, and a CF "use Category rate" rule printing another Category.
        var personal = await s.Api.PostAsJsonAsync("/api/rate-rules", Rule("RateTable", s.Table, "Professional", s.Cf, "Fixed", amount: 650m, start: "2026-01-01"), ct).OkAsync(ct, HttpStatusCode.Created);
        Assert.Null(personal["combine"]);
        var c = await s.Api.PostAsJsonAsync("/api/rate-rules", Rule("Matter", s.M1, "Professional", s.Cf, "UseCategoryRate", start: "2026-11-01", invoiceCategory: s.Est), ct).OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal("EST", (string)c["invoiceCategory"]!["code"]!);
        Assert.Null(c["currency"]);

        // Client rule (example 2) and the Matter's card lists own, inherited and table rules with where each comes from.
        await s.Api.PostAsJsonAsync("/api/rate-rules", Rule("Client", s.Client, "Category", s.Adv, "AddPercent", percent: -10m, start: "2026-11-01"), ct).OkAsync(ct, HttpStatusCode.Created);
        var forM3 = (await s.Api.GetFromJsonAsync<JsonArray>($"/api/matters/{s.M3}/rate-rules", ct))!;
        Assert.Equal(["RateTable", "Client", "Matter", "Matter", "Matter"], forM3.Select(r => (string)r!["scopeKind"]!).ToArray());
        Assert.All(forM3.Where(r => (string)r!["scopeKind"]! == "Matter"), r => Assert.Equal(s.M1, (string)r!["scope"]!["id"]!));

        // The list pages by keyset in every order (ADR-0048): walked two rows a page, across ties (shared start months, kinds) and
        // nulls (currency, end month), it shows the rows of one page of all, none repeated or skipped.
        foreach (var sort in new[] { "", "startMonth", "-scopeKind", "targetKind,-startMonth", "currency", "-endMonth,adjustment" })
        {
            await KeysetWalk.AssertAsync(s.Api, $"/api/rate-rules?sort={sort}", ct);
        }

        var firstPage = (await s.Api.GetFromJsonAsync<JsonObject>("/api/rate-rules?pageSize=2", ct))!;
        await KeysetWalk.AssertRefusedAsync(s.Api, $"/api/rate-rules?sort=currency&after={Uri.EscapeDataString((string)firstPage["next"]!)}", ct);
        var later = await s.Api.MeasuredGetAsync("GET /api/rate-rules (a later page)", $"/api/rate-rules?pageSize=2&after={Uri.EscapeDataString((string)firstPage["next"]!)}", ct).OkAsync(ct);
        Assert.Null(later["total"]); // a later page: the client keeps the first page's total and counts

        // An amount on a scope without any Rate Table needs its currency typed: never a guess.
        var bare = await s.Api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Outra Empresa Fictícia", taxId = "12.ABC.345/01DE-35", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal("currency:currency-required", await ProblemAsync(s.Api.PostAsJsonAsync("/api/rate-rules",
            Rule("Client", (string)bare["id"]!, "Category", s.Adv, "AddAmount", amount: 10m, start: "2026-11-01", currency: null), ct), ct));

        // M3 stops inheriting: its card no longer lists M1's rules.
        var m3Terms = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/matters/{s.M3}/rate-terms", ct))!["terms"]!.AsArray().Single()!;
        await s.Api.PutAsJsonAsync($"/api/matters/{s.M3}/rate-terms", new
        {
            terms = new[] { new { id = (string)m3Terms["id"]!, version = (int)m3Terms["version"]!, effectiveFrom = (string)m3Terms["effectiveFrom"]!, rateTableId = (string)m3Terms["rateTable"]!["id"]!, inheritParentRules = false } },
        }, ct).OkAsync(ct);
        Assert.DoesNotContain((await s.Api.GetFromJsonAsync<JsonArray>($"/api/matters/{s.M3}/rate-rules", ct))!, r => (string)r!["scope"]!["id"]! == s.M1);

        // The list counts by status, filters and exports.
        var list = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-rules?scopeKind=Matter&scopeId={s.M1}", ct))!;
        Assert.Equal(3, (int)list["counts"]!["all"]!);
        var csv = await s.Api.ExportStringAsync("rate-rules", "sort=startMonth", ct);
        Assert.Contains(ExportClient.V(LegalDesk.Modules.Billing.Domain.RateAdjustment.UseCategoryRate), csv, StringComparison.Ordinal);
        Assert.Equal(6, csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length - 1);

        // A rule that already applied can't be deleted, only ended; one that hasn't started can.
        Assert.Equal("id:rule-in-use", await ProblemAsync(s.Api.DeleteAsync($"/api/rate-rules/{c["id"]}?version={(int)c["version"]!}", ct), ct));
        var future = await s.Api.PostAsJsonAsync("/api/rate-rules", Rule("Matter", s.M2, "Professional", s.Cf, "AddAmount", amount: 10m, start: "2099-01-01"), ct).OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Api.DeleteAsync($"/api/rate-rules/{future["id"]}?version={(int)future["version"]!}", ct)).StatusCode);
        var history = (await s.Api.GetFromJsonAsync<JsonArray>($"/api/rate-rules/{first["id"]}/history", ct))!;
        Assert.Equal(["Updated", "Created"], history.Select(h => (string)h!["kind"]!).ToArray());
        Assert.Contains("endMonth:  → 2027-02", (string)history[0]!["detail"]!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_overlapping_rules_saved_at_once_leave_one_and_a_lawyer_never_reads_rules()
    {
        var s = await SetupAsync("rate_rules_race");
        await using var _ = s.Factory;
        var ct = s.Ct;
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(i =>
            s.Factory.CreateClient().As("ana.admin", "rate_rules_race", "tenant-admin", "user")
                .PostAsJsonAsync("/api/rate-rules", Rule("Client", s.Client, "Category", s.Adv, "AddPercent", percent: -i, start: $"2026-{i + 1:00}-01"), ct)));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);

        var lawyer = s.Factory.CreateClient().As("bruno.lawyer", "rate_rules_race", "user");
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync("/api/rate-rules", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync($"/api/matters/{s.M1}/rate-rules", ct)).StatusCode);
    }

    [Fact]
    public async Task Explain_shows_every_step_of_a_rate_and_needs_rates_and_amounts()
    {
        var s = await SetupAsync("rate_explain");
        await using var _ = s.Factory;
        var ct = s.Ct;
        var table = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{s.Table}", ct))!;
        await s.Api.PutAsJsonAsync($"/api/rate-tables/{s.Table}/versions/2026-01", new
        {
            version = (int)table["version"]!,
            rates = new[] { new { categoryId = s.Sr, rate = 600m }, new { categoryId = s.Adv, rate = 400m }, new { categoryId = s.Est, rate = 150m } },
        }, ct).OkAsync(ct);
        var personal = await s.Api.PostAsJsonAsync("/api/rate-rules", Rule("RateTable", s.Table, "Professional", s.Cf, "Fixed", amount: 650m, start: "2026-01-01"), ct).OkAsync(ct, HttpStatusCode.Created);

        // Example 1: CF at his personal rate, the base and the personal rate traced.
        var one = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rates/explain?matterId={s.M1}&professionalId={s.Cf}&month=2026-11", ct))!;
        Assert.Equal((650m, "BRL", "SR", 650m), ((decimal)one["rate"]!, (string)one["currency"]!, (string)one["category"]!, (decimal)one["value"]!));
        var steps = one["steps"]!.AsArray();
        Assert.Equal(["base", "table-personal-rate", "value"], steps.Select(x => (string)x!["step"]!).ToArray());
        Assert.Equal((600m, 650m, (string)personal["id"]!), ((decimal)steps[1]!["before"]!, (decimal)steps[1]!["after"]!, (string)steps[1]!["sourceId"]!));

        // A Client rule −10% for SR stacks on it; on M3 (inherits M1) too; 70 minutes value with the cents rule.
        await s.Api.PostAsJsonAsync("/api/rate-rules", Rule("Client", s.Client, "Category", s.Sr, "AddPercent", percent: -10m, start: "2026-11-01"), ct).OkAsync(ct, HttpStatusCode.Created);
        var two = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rates/explain?matterId={s.M3}&professionalId={s.Cf}&month=2026-11&minutes=70", ct))!;
        Assert.Equal((585m, 682.50m), ((decimal)two["rate"]!, (decimal)two["value"]!));
        Assert.Equal("client", (string)two["steps"]!.AsArray().Single(x => (string)x!["step"]! == "category-rule")!["source"]!);

        // Amounts need billing.view-amounts as well as rates.view: the Administrador financeiro has amounts only, the lawyer neither.
        var profiles = (await s.Api.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var finance = profiles.Single(p => (string?)p!["builtInKey"] == "finance-admin")!;
        (await s.Api.PutAsJsonAsync("/api/access/users/fabio.finance/profiles", new { profileIds = new[] { (string)finance["id"]! } }, ct)).EnsureSuccessStatusCode();
        var fabio = s.Factory.CreateClient().As("fabio.finance", "rate_explain", "user");
        Assert.Equal(HttpStatusCode.Forbidden, (await fabio.GetAsync($"/api/rates/explain?matterId={s.M1}&professionalId={s.Cf}&month=2026-11", ct)).StatusCode);
        var lawyer = s.Factory.CreateClient().As("bruno.lawyer", "rate_explain", "user");
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync($"/api/rates/explain?matterId={s.M1}&professionalId={s.Cf}&month=2026-11", ct)).StatusCode);
    }

    [Fact]
    public async Task Saving_time_or_a_rule_publishes_a_change_and_the_worker_revalues_only_what_changed()
    {
        var s = await SetupAsync("rate_revalue");
        await using var _ = s.Factory;
        var ct = s.Ct;
        var table = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{s.Table}", ct))!;
        await s.Api.PutAsJsonAsync($"/api/rate-tables/{s.Table}/versions/2026-01", new
        {
            version = (int)table["version"]!,
            rates = new[] { new { categoryId = s.Sr, rate = 600m }, new { categoryId = s.Adv, rate = 400m } },
        }, ct).OkAsync(ct);
        var activity = (string)(await s.Api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var entry = (string)(await s.Api.PostAsJsonAsync("/api/time-entries",
            new { professionalId = s.Cf, matterId = s.M1, activityTypeId = activity, workedOn = "2026-11-03", minutes = 70, narrative = "Pesquisa fictícia", billable = true }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;

        // Example 17: the save returns at once; the worker values the entry (SR 600 for 70 minutes, cents).
        var before = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{entry}/valuation", ct))!;
        Assert.True((bool)before["updating"]!);
        await DrainAsync(s.Factory, "rate_revalue", ct);
        var first = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{entry}/valuation", ct))!;
        Assert.Equal((600m, 700m, "Current", false), ((decimal)first["current"]!["rate"]!, (decimal)first["current"]!["value"]!, (string)first["current"]!["state"]!, (bool)first["updating"]!));

        // A Client rule −10% for SR: revalued (540 → 630.00), the old valuation in history with what replaced it.
        await s.Api.PostAsJsonAsync("/api/rate-rules", Rule("Client", s.Client, "Category", s.Sr, "AddPercent", percent: -10m, start: "2026-11-01"), ct).OkAsync(ct, HttpStatusCode.Created);
        await DrainAsync(s.Factory, "rate_revalue", ct);
        var second = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{entry}/valuation", ct))!;
        Assert.Equal((540m, 630m), ((decimal)second["current"]!["rate"]!, (decimal)second["current"]!["value"]!));
        var history = second["history"]!.AsArray();
        Assert.Equal(700m, (decimal)Assert.Single(history)!["value"]!);
        Assert.StartsWith("outbox:", (string)history[0]!["newCause"]!, StringComparison.Ordinal);

        // Example 22: a change that alters no input (the table's name) adds no history row.
        table = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{s.Table}", ct))!;
        await s.Api.PutAsJsonAsync($"/api/rate-tables/{s.Table}", new { version = (int)table["version"]!, code = "PAD", name = "Padrão 2026", active = true }, ct).OkAsync(ct);
        await DrainAsync(s.Factory, "rate_revalue", ct);
        Assert.Single((await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{entry}/valuation", ct))!["history"]!.AsArray());

        // Amounts need billing.view-amounts.
        var lawyer = s.Factory.CreateClient().As("bruno.lawyer", "rate_revalue", "user");
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync($"/api/time-entries/{entry}/valuation", ct)).StatusCode);
    }

    [Fact]
    public async Task A_moved_rule_revalues_both_Matters_and_a_change_joining_a_started_one_restarts_it()
    {
        var s = await SetupAsync("rate_move");
        await using var _ = s.Factory;
        var ct = s.Ct;
        var table = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{s.Table}", ct))!;
        await s.Api.PutAsJsonAsync($"/api/rate-tables/{s.Table}/versions/2026-01", new
        {
            version = (int)table["version"]!,
            rates = new[] { new { categoryId = s.Sr, rate = 600m } },
        }, ct).OkAsync(ct);
        var activity = (string)(await s.Api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        async Task<string> EntryAsync(string matter) => (string)(await s.Api.PostAsJsonAsync("/api/time-entries",
            new { professionalId = s.Cf, matterId = matter, activityTypeId = activity, workedOn = "2026-11-03", minutes = 60, narrative = "Pesquisa fictícia", billable = true }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var onM1 = await EntryAsync(s.M1);
        var onM2 = await EntryAsync(s.M2);
        async Task<decimal> RateAsync(string entry) =>
            (decimal)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{entry}/valuation", ct))!["current"]!["rate"]!;

        var rule = await s.Api.PostAsJsonAsync("/api/rate-rules", Rule("Matter", s.M1, "Category", s.Sr, "Fixed", amount: 450m, start: "2026-11-01"), ct).OkAsync(ct, HttpStatusCode.Created);
        await DrainAsync(s.Factory, "rate_move", ct);
        Assert.Equal((450m, 600m), (await RateAsync(onM1), await RateAsync(onM2)));

        // Moving it to M2 revalues both: M1 back to the table, M2 at the rule.
        rule = await s.Api.PutAsJsonAsync($"/api/rate-rules/{rule["id"]}", Rule("Matter", s.M2, "Category", s.Sr, "Fixed", amount: 450m, start: "2026-11-01",
            version: (int)rule["version"]!), ct).OkAsync(ct);
        await DrainAsync(s.Factory, "rate_move", ct);
        Assert.Equal((600m, 450m), (await RateAsync(onM1), await RateAsync(onM2)));

        // A change to 420 that joins a pending identical one already past the entry (a worker stopped mid-way) starts it over.
        var started = LegalDesk.Platform.Messaging.Contracts.OutboxMessage.Create("valuation",
            new LegalDesk.Platform.Messaging.Contracts.ValuationScope(Matters: [Guid.Parse(s.M2)]).ToJson(), DateTimeOffset.UtcNow.AddMinutes(-5));
        started.Progress($"matters:{Guid.Parse(s.M2):N}|ffffffff-ffff-ffff-ffff-ffffffffffff");
        await using (var scope = s.Factory.Services.CreateTenantScope("rate_move"))
        {
            var messaging = scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Messaging.Infrastructure.MessagingDbContext>();
            messaging.Messages.Add(started);
            await messaging.SaveChangesAsync(ct);
        }

        await s.Api.PutAsJsonAsync($"/api/rate-rules/{rule["id"]}", Rule("Matter", s.M2, "Category", s.Sr, "Fixed", amount: 420m, start: "2026-11-01",
            version: (int)rule["version"]!), ct).OkAsync(ct);
        await DrainAsync(s.Factory, "rate_move", ct);
        Assert.Equal(420m, await RateAsync(onM2));
    }

    private static async Task DrainAsync(ApiFactory factory, string tenant, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateTenantScope(tenant);
        await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Messaging.Contracts.IOutboxDrain>().DrainAsync("valuation", ct);
    }

    private static object Rule(string scopeKind, string scopeId, string targetKind, string targetId, string adjustment, decimal? amount = null, decimal? percent = null,
        string start = "2026-11-01", string? end = null, string? invoiceCategory = null, int? version = null, string? currency = "BRL") =>
        new { version, scopeKind, scopeId, targetKind, targetId, adjustment, amount, percent, currency, startMonth = start, endMonth = end, invoiceCategoryId = invoiceCategory };

    private static async Task<string> ProblemAsync(Task<HttpResponseMessage> call, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{(int)response.StatusCode}: {body}");
        var problem = JsonNode.Parse(body)!["problems"]!.AsArray().First()!;
        return $"{problem["path"]}:{problem["code"]}";
    }

    /// <summary>The Spec's Acceptance Examples setting: table PAD (BRL), Categories SR, ADV, EST, Professional CF, Client, M1, M2 and M3 child of M1.</summary>
    private async Task<Setup> SetupAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }

        var ct = TestContext.Current.CancellationToken;
        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        async Task<string> Id(Task<HttpResponseMessage> call) => (string)(await call.OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var sr = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "SR", name = "Sócio" }, ct));
        var adv = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct));
        var est = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "EST", name = "Estagiário" }, ct));
        var table = await Id(api.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "Padrão", currency = "BRL", effectiveFrom = "2026-01-01" }, ct));
        var person = await Id(api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Carlos Fictício", taxId = "11144477735" }, ct));
        var cf = await Id(api.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials = "CF", startedOn = "2024-01-02", period = new { officeId = await StaffReferences.OfficeAsync(api), practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = sr, partner = true, dailyHours = 8m } }, ct));
        var client = await Id(api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct));
        await api.PutAsJsonAsync($"/api/clients/{client}/rate-default", new { version = 0, rateTableId = table }, ct).OkAsync(ct);
        var m1 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Consultoria Fictícia", openedOn = "2026-01-05" }, ct));
        var m2 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Contencioso Fictício", openedOn = "2026-01-05" }, ct));
        var m3 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Recurso Fictício", openedOn = "2026-01-05", parentMatterId = m1 }, ct));
        return new(factory, api, ct, table, client, m1, m2, m3, sr, adv, est, cf, tenant);
    }

    private sealed record Setup(ApiFactory Factory, HttpClient Api, CancellationToken Ct, string Table, string Client, string M1, string M2, string M3,
        string Sr, string Adv, string Est, string Cf, string Tenant);
}
