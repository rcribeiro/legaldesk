using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Billing Issues list (docs/specs/billing-arrangements.md §13, §13a): filters, keyset pages, counts, dismiss and reopen with
/// their history, the reopen rule of the Coverage Check, Permissions, export and the Home Dashboard Dataset. Synthetic data only:
/// Ana (ana.admin, Administrador), Fábio (fabio.billing, Faturista), Bruno (bruno.lawyer, Advogado).
/// </summary>
public sealed class BillingIssueApiTests(DatabaseFixture database)
{
    [Fact]
    [ScopeParity("billing-issues")]
    public async Task The_list_filters_pages_by_keyset_counts_and_the_Faturista_dismisses_and_reopens_with_history()
    {
        var s = await StartAsync("bi_list");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        // Two Matters whose fees are covered only from 2026-11: time in 2026-08, 2026-09 and 2026-10 is not covered (3 + 1 issues).
        var first = await UncoveredMatterAsync(s, "11.222.333/0001-81", "Consultoria", ct);
        var second = await UncoveredMatterAsync(s, "45.997.418/0001-53", "Contencioso", ct);
        foreach (var day in new[] { "2026-08-10", "2026-09-10", "2026-10-10" })
        {
            await EntryAsync(s, first.MatterId, day, ct);
        }

        await EntryAsync(s, second.MatterId, "2026-10-12", ct);

        // Bruno (Advogado) has no billing-issues.view.
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.GetAsync("/api/billing-issues", ct)).StatusCode);

        var all = (await s.Fabio.GetFromJsonAsync<JsonObject>("/api/billing-issues?state=Open", ct))!;
        Assert.Equal(4, (int)all["total"]!);
        Assert.Equal((4, 0, 0, 4), Counts(all));
        Assert.Equal(["not-covered:4"], all["codes"]!.AsArray().Select(c => $"{c!["code"]}:{c["count"]}"));
        var row = all["items"]!.AsArray().First(i => (string)i!["matter"]!["id"]! == first.MatterId)!;
        Assert.Equal(first.ClientId, (string)row["client"]!["id"]!);
        Assert.False(string.IsNullOrEmpty((string)row["matter"]!["code"]!));
        Assert.Null(row["arrangement"]);

        // Filters: Client, Matter, advanced conditions (month, Item Kind).
        Assert.Equal(1, (int)(await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/billing-issues?clientId={second.ClientId}", ct))!["total"]!);
        Assert.Equal(3, (int)(await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/billing-issues?matterId={first.MatterId}", ct))!["total"]!);
        Assert.Equal(2, (int)(await s.Fabio.GetFromJsonAsync<JsonObject>("/api/billing-issues?f=month:eq:2026-10-01", ct))!["total"]!);
        Assert.Equal(0, (int)(await s.Fabio.GetFromJsonAsync<JsonObject>("/api/billing-issues?f=itemKind:in:Expenses", ct))!["total"]!);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Fabio.GetAsync("/api/billing-issues?f=nope:eq:1", ct)).StatusCode);

        // Keyset pages of one, newest first: every issue exactly once, then no next page.
        var seen = new List<string>();
        string? after = null;
        do
        {
            var page = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/billing-issues?pageSize=1{(after is null ? "" : $"&after={after}")}", ct))!;
            seen.AddRange(page["items"]!.AsArray().Select(i => (string)i!["id"]!));
            after = (string?)page["next"];
        }
        while (after is not null);
        Assert.Equal(4, seen.Distinct().Count());
        Assert.Equal(4, seen.Count);

        // Dismiss needs a reason, then Fábio dismisses October's issue of the first Matter.
        var october = all["items"]!.AsArray().Single(i => (string)i!["matter"]!["id"]! == first.MatterId && (string)i["month"]! == "2026-10-01")!;
        var id = (string)october["id"]!;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await s.Fabio.PostAsJsonAsync($"/api/billing-issues/{id}/dismiss", new { reason = " " }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.PostAsJsonAsync($"/api/billing-issues/{id}/dismiss", new { reason = "Não" }, ct)).StatusCode);
        var dismissed = await s.Fabio.PostAsJsonAsync($"/api/billing-issues/{id}/dismiss", new { reason = "Faturar em dezembro" }, ct).OkAsync(ct);
        Assert.Equal(("Dismissed", "Faturar em dezembro", "fabio.billing"), ((string)dismissed["state"]!, (string)dismissed["dismissReason"]!, (string)dismissed["closedBy"]!));
        Assert.Equal(HttpStatusCode.Conflict, (await s.Fabio.PostAsJsonAsync($"/api/billing-issues/{id}/dismiss", new { reason = "De novo" }, ct)).StatusCode);
        Assert.Equal((3, 0, 1, 4), Counts((await s.Fabio.GetFromJsonAsync<JsonObject>("/api/billing-issues", ct))!));

        // The check meets the same items again: it stays dismissed. New work in October reopens it (spec §13a).
        var rechecked = (await (await s.Fabio.PostAsJsonAsync("/api/billing-issues/recheck", new { ids = new[] { id } }, ct)).Content.ReadFromJsonAsync<JsonArray>(ct))!;
        Assert.Equal("Dismissed", (string)rechecked.Single()!["state"]!);
        Assert.Equal("Dismissed", await StateAsync(s, id, ct));
        await EntryAsync(s, first.MatterId, "2026-10-20", ct);
        Assert.Equal("Open", await StateAsync(s, id, ct));

        // Dismissed again and reopened by Fábio; reopening an open issue is a conflict.
        await s.Fabio.PostAsJsonAsync($"/api/billing-issues/{id}/dismiss", new { reason = "Cliente pediu para não faturar" }, ct).OkAsync(ct);
        var reopened = await s.Fabio.PostAsJsonAsync($"/api/billing-issues/{id}/reopen", new { reason = "Faturar agora" }, ct).OkAsync(ct);
        Assert.Equal("Open", (string)reopened["state"]!);
        Assert.Null(reopened["dismissReason"]);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Fabio.PostAsJsonAsync($"/api/billing-issues/{id}/reopen", new { }, ct)).StatusCode);

        var history = (await s.Fabio.GetFromJsonAsync<JsonArray>($"/api/billing-issues/{id}/history", ct))!;
        Assert.Equal(["Reopened", "Dismissed", "Recurred", "Dismissed", "Raised"], history.Select(e => (string)e!["kind"]!));
        Assert.Equal("Faturar em dezembro", (string)history[3]!["reason"]!);
        Assert.Equal("fabio.billing", (string)history[0]!["by"]!);

        // Covering October resolves both October issues of the first Matter by itself.
        var hourly = (string)(await s.Admin.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "HORA")!["id"]!;
        var monthly = await s.Admin.PostAsJsonAsync("/api/billing-arrangements", new { billingOfficeId = await StaffReferences.OfficeAsync(s.Admin), clientId = first.ClientId, name = "Mensal", feeTypeId = hourly }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        await s.Admin.PostAsJsonAsync($"/api/matters/{first.MatterId}/billing-coverage/move",
            new { itemKind = "Fees", arrangementId = (string)monthly["id"]!, fromMonth = "2026-08-01", reason = "Cobrir" }, ct).OkAsync(ct);
        var resolved = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/billing-issues?state=Resolved&matterId={first.MatterId}", ct))!;
        Assert.Equal(3, (int)resolved["total"]!);

        // Export: the same rows as the list, with names.
        var csv = await s.Fabio.ExportStringAsync("billing-issues", "state=Resolved", ct);
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith(ExportClient.Headers("code", "state", "client_code", "client_name", "matter_code"), lines[0], StringComparison.Ordinal);
        Assert.Equal(4, lines.Length);
        Assert.All(lines.Skip(1), l => Assert.StartsWith("\"not-covered\";" + ExportClient.V(LegalDesk.Modules.Billing.Domain.BillingIssueState.Resolved) + ";", l, StringComparison.Ordinal));

        // Home Dashboard: the Widget counts the open issues by code, and the Dataset counts what the list counts, per state.
        var widget = await WidgetAsync(s.Fabio, "billing.billing-issues", ct);
        Assert.Equal(1m, (decimal)widget["data"]!["total"]!);
        Assert.Equal("/billing-issues?state=Open&code=not-covered", (string)widget["data"]!["categories"]![0]!["link"]!);
        Assert.Equal("/billing-issues?state=Open", (string)widget["link"]!);
        await using var scope = s.Factory.Services.CreateTenantScope("bi_list");
        var dataset = scope.ServiceProvider.GetServices<IDataset>().Single(d => d.Key == "billing-issues");
        var fabio = await AccessOfAsync(scope.ServiceProvider, "fabio.billing", "bi_list", ct);
        foreach (var state in new[] { "Open", "Resolved", "Dismissed" })
        {
            var list = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/billing-issues?state={state}&pageSize=1", ct))!;
            var rows = await dataset.QueryAsync(new DatasetQuery([new("code")], [DatasetMeasure.Count], [new("state", [state])]), fabio, ct);
            Assert.Equal((int)list["total"]!, (int)rows.Rows.Sum(r => r.Measures[0]));
            Assert.Equal(list["codes"]!.AsArray().Select(c => $"{c!["code"]}:{c["count"]}").Order(), rows.Rows.Select(r => $"{r.Dimensions[0].Key}:{r.Measures[0]}").Order());
        }

        var bruno = await AccessOfAsync(scope.ServiceProvider, "bruno.lawyer", "bi_list", ct);
        Assert.Empty((await dataset.QueryAsync(new DatasetQuery([], [DatasetMeasure.Count]), bruno, ct)).Rows);
    }

    [Fact]
    public async Task A_dismissal_covers_only_the_items_it_saw_and_a_closed_gap_resolves_a_dismissed_issue()
    {
        var s = await StartAsync("bi_mark");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var m = await UncoveredMatterAsync(s, "11.222.333/0001-81", "Consultoria", ct);
        var first = new List<string>();
        foreach (var day in new[] { "2026-08-03", "2026-08-04", "2026-08-05" })
        {
            first.Add(await EntryAsync(s, m.MatterId, day, ct));
        }

        var id = (string)(await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/billing-issues?matterId={m.MatterId}", ct))!["items"]![0]!["id"]!;
        await s.Fabio.PostAsJsonAsync($"/api/billing-issues/{id}/dismiss", new { reason = "Faturar depois" }, ct).OkAsync(ct);

        // Two of the three are billed: fewer items, nothing new, so it stays dismissed.
        await using (var scope = s.Factory.Services.CreateTenantScope("bi_mark"))
        {
            var billed = first.Take(2).Select(Guid.Parse).ToList();
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => billed.Contains(e.Id))
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.BillingStatus, BillingStatus.Billed), ct);
        }

        await s.Fabio.PostAsJsonAsync("/api/billing-issues/recheck", new { ids = new[] { id } }, ct);
        Assert.Equal("Dismissed", await StateAsync(s, id, ct));

        // One new item: still fewer than the three dismissed, but new work, so it reopens.
        await EntryAsync(s, m.MatterId, "2026-08-06", ct);
        var reopened = await IssueAsync(s, id, ct);
        Assert.Equal(("Open", 2), ((string)reopened["state"]!, (int)reopened["items"]!));

        // Dismissed again, then the month gets covered: the gap is closed, so it is Resolved, never left hidden as dismissed.
        await s.Fabio.PostAsJsonAsync($"/api/billing-issues/{id}/dismiss", new { reason = "Cliente pediu para esperar" }, ct).OkAsync(ct);
        var hourly = (string)(await s.Admin.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "HORA")!["id"]!;
        var monthly = await s.Admin.PostAsJsonAsync("/api/billing-arrangements", new { billingOfficeId = await StaffReferences.OfficeAsync(s.Admin), clientId = m.ClientId, name = "Mensal", feeTypeId = hourly }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        await s.Admin.PostAsJsonAsync($"/api/matters/{m.MatterId}/billing-coverage/move",
            new { itemKind = "Fees", arrangementId = (string)monthly["id"]!, fromMonth = "2026-08-01", reason = "Cobrir" }, ct).OkAsync(ct);
        var resolved = await IssueAsync(s, id, ct);
        Assert.Equal("Resolved", (string)resolved["state"]!);
        Assert.Equal("Cliente pediu para esperar", (string)resolved["dismissReason"]!);
        var history = (await s.Fabio.GetFromJsonAsync<JsonArray>($"/api/billing-issues/{id}/history", ct))!;
        Assert.Equal(["Resolved", "Dismissed", "Recurred", "Dismissed", "Raised"], history.Select(e => (string)e!["kind"]!));

        // Rechecking changes state, so it needs billing-issues.dismiss; reading the list doesn't.
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.PostAsJsonAsync("/api/billing-issues/recheck", new { ids = new[] { id } }, ct)).StatusCode);
    }

    [Fact]
    public async Task The_built_in_Profiles_get_the_Billing_Issues_Permissions()
    {
        var s = await StartAsync("bi_perms");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var profiles = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        string[] Of(string key) => [.. profiles.Single(p => (string?)p!["builtInKey"] == key)!["permissions"]!.AsArray().Select(p => (string)p!)
            .Where(p => p.StartsWith("billing-issues.", StringComparison.Ordinal)).Order()];
        Assert.Equal(["billing-issues.dismiss", "billing-issues.view"], Of(BuiltInProfiles.BillingClerk));
        Assert.Equal(["billing-issues.view"], Of(BuiltInProfiles.Partner));
        Assert.Equal(["billing-issues.view"], Of(BuiltInProfiles.BillingAdmin));
        Assert.Empty(Of(BuiltInProfiles.Lawyer));
    }

    private static (int, int, int, int) Counts(JsonObject page)
    {
        var c = page["counts"]!;
        return ((int)c["open"]!, (int)c["resolved"]!, (int)c["dismissed"]!, (int)c["all"]!);
    }

    private static async Task<string> StateAsync(Setup s, string id, CancellationToken ct) => (string)(await IssueAsync(s, id, ct))["state"]!;

    private static async Task<JsonObject> IssueAsync(Setup s, string id, CancellationToken ct) =>
        (await s.Fabio.GetFromJsonAsync<JsonObject>("/api/billing-issues?pageSize=100", ct))!["items"]!.AsArray()
            .Single(i => (string)i!["id"]! == id)!.AsObject();

    private static async Task<JsonObject> WidgetAsync(HttpClient client, string key, CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync("/api/dashboard/data", new { widgets = new[] { new { key } } }, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadAsStringAsync(ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => JsonNode.Parse(l)!.AsObject()).Single(l => (string)l["key"]! == key);
    }

    private static async Task<AccessSnapshot> AccessOfAsync(IServiceProvider services, string login, string tenant, CancellationToken ct) =>
        await services.GetRequiredService<IAccess>().OfAsync(
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(LegalDeskClaims.UserName, login), new Claim(LegalDeskClaims.Tenant, tenant)], "test", LegalDeskClaims.UserName, LegalDeskClaims.Roles)), ct);

    /// <summary>A Client and Matter opened in 2026-08 whose own arrangement covers its fees only from 2026-11.</summary>
    private static async Task<(string ClientId, string MatterId)> UncoveredMatterAsync(Setup s, string cnpj, string title, CancellationToken ct)
    {
        var client = await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa " + title, taxId = cnpj, addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await s.Admin.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(s.Admin), clientId = (string)client["id"]!, title, openedOn = "2026-08-01" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matterId = (string)matter["id"]!;
        var own = await s.Admin.OwnArrangementAsync(matterId, ct);
        await s.Admin.PutAsJsonAsync($"/api/billing-arrangements/{own["id"]}/coverage", new
        {
            version = (int)own["version"]!,
            coverage = own["coverage"]!.AsArray().Select(c => new
            {
                matterId = (string)c!["matterId"]!,
                itemKind = (string)c["itemKind"]!,
                fromMonth = (string)c["itemKind"]! == "Fees" ? "2026-11-01" : (string)c["fromMonth"]!,
            }),
        }, ct).OkAsync(ct);
        return ((string)client["id"]!, matterId);
    }

    private static async Task<string> EntryAsync(Setup s, string matterId, string day, CancellationToken ct) =>
        (string)(await s.Admin.PostAsJsonAsync("/api/time-entries",
            new { professionalId = s.ProfessionalId, matterId, activityTypeId = s.ActivityTypeId, workedOn = day, minutes = 60, narrative = "Pesquisa fictícia", billable = true }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;

    private async Task<Setup> StartAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var clerk = (string)profiles.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.BillingClerk)!["id"]!;
        await admin.PutAsJsonAsync("/api/access/users/fabio.billing/profiles", new { profileIds = new[] { clerk } }, ct).OkAsync(ct);

        var category = (string)(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var person = (string)(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Ana Fictícia", taxId = "11144477735" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var professional = (string)(await admin.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials = "AF", startedOn = "2024-01-02", login = "ana.admin", period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var type = (string)(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        return new Setup(factory, admin, factory.CreateClient().As("fabio.billing", tenant, "user"), factory.CreateClient().As("bruno.lawyer", tenant, "user"), professional, type);
    }

    private sealed record Setup(ApiFactory Factory, HttpClient Admin, HttpClient Fabio, HttpClient Lawyer, string ProfessionalId, string ActivityTypeId);
}
