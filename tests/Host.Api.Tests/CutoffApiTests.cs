using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>The Cut-off enforced on Time Entries (ADR-0042; docs/specs/timesheet-policies.md, examples 1, 8 and 14). Synthetic data only.</summary>
public sealed class CutoffApiTests(DatabaseFixture database)
{
    /// <summary>A clock the test moves (Brasília times).</summary>
    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    private static DateTimeOffset At(int year, int month, int day, int hour, int minute = 0) => new(year, month, day, hour, minute, 0, TimeSpan.FromHours(-3));

    [Fact]
    public async Task Closed_periods_refuse_creating_changing_moving_and_deleting_entries_except_for_exempt_profiles()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new TestClock(At(2026, 12, 2, 12, 30));
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        const string tenant = "cut_rules";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        var category = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var person = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Bruno Fictício", taxId = "39053344705" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var bruno = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials = "BF", startedOn = "2024-01-02", login = "bruno.lawyer", period = new { categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created))["id"]!;
        var client = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        var matter = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var type = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct, HttpStatusCode.Created))["id"]!;
        object Entry(string day, int minutes = 60, int? version = null) =>
            new { version, professionalId = bruno, matterId = matter, activityTypeId = type, workedOn = day, minutes, narrative = "Análise fictícia" };

        // Before the Cut-off is on, anything goes; the status says it's off.
        var october = await JsonAsync(await lawyer.PostAsJsonAsync("/api/time-entries", Entry("2026-10-30"), ct), ct, HttpStatusCode.Created);
        Assert.False((bool)(await JsonAsync(await lawyer.GetAsync("/api/time-entries/cutoff/status", ct), ct))["enabled"]!);

        // The settings are checked: a time of day and a weekday.
        var settings = await JsonAsync(await admin.GetAsync("/api/configuration/settings", ct), ct);
        await AssertProblemAsync(admin.PutAsJsonAsync("/api/configuration/settings", new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object?> { ["timeExpense.cutoff.monthlyToleranceTime"] = "25:00" } }, ct), "invalid-time", ct);
        await AssertProblemAsync(admin.PutAsJsonAsync("/api/configuration/settings", new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object?> { ["timeExpense.cutoff.weekly"] = "funday" } }, ct), "invalid-weekday", ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PutAsJsonAsync("/api/configuration/settings", new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object?> { ["timeExpense.cutoff.monthly"] = false } }, ct)).StatusCode);

        // Example 1: monthly, 2 business days at 12:00.
        await JsonAsync(await admin.PutAsJsonAsync("/api/configuration/settings", new
        {
            basedOn = (int)settings["version"]!,
            values = new Dictionary<string, object?>
            {
                ["timeExpense.cutoff.monthly"] = true,
                ["timeExpense.cutoff.monthlyToleranceDays"] = 2,
                ["timeExpense.cutoff.monthlyToleranceTime"] = "12:00",
            },
        }, ct), ct);

        clock.Now = At(2026, 12, 2, 11, 59);
        var november = await JsonAsync(await lawyer.PostAsJsonAsync("/api/time-entries", Entry("2026-11-27"), ct), ct, HttpStatusCode.Created);
        clock.Now = At(2026, 12, 2, 12, 0);
        await AssertProblemAsync(lawyer.PostAsJsonAsync("/api/time-entries", Entry("2026-11-27"), ct), "period-closed", ct);

        var status = await JsonAsync(await lawyer.GetAsync("/api/time-entries/cutoff/status", ct), ct);
        Assert.True((bool)status["enabled"]!);
        Assert.False((bool)status["exempt"]!);
        Assert.Equal("2026-11-30", (string)status["closedThrough"]!);
        Assert.Equal("2026-12-01", (string)status["next"]!["from"]!);
        Assert.Equal("Monthly", (string)status["next"]!["kind"]!);

        // Example 8: a closed entry can't be changed, moved out or deleted; an open one can't be moved in.
        await AssertProblemAsync(lawyer.PutAsJsonAsync($"/api/time-entries/{(string)november["id"]!}", Entry("2026-11-27", 30, (int)november["version"]!), ct), "period-closed", ct);
        await AssertProblemAsync(lawyer.PutAsJsonAsync($"/api/time-entries/{(string)october["id"]!}", Entry("2026-12-01", 60, (int)october["version"]!), ct), "period-closed", ct);
        await AssertProblemAsync(lawyer.DeleteAsync($"/api/time-entries/{(string)october["id"]!}?version={(int)october["version"]!}", ct), "period-closed", ct);
        var december = await JsonAsync(await lawyer.PostAsJsonAsync("/api/time-entries", Entry("2026-12-01"), ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(lawyer.PutAsJsonAsync($"/api/time-entries/{(string)december["id"]!}", Entry("2026-10-30", 60, (int)december["version"]!), ct), "period-closed", ct);
        await AssertProblemAsync(lawyer.PostAsync($"/api/time-entries/{(string)december["id"]!}/duplicate", JsonContent.Create(new { workedOn = "2026-11-20" }), ct), "period-closed", ct);
        await JsonAsync(await lawyer.PutAsJsonAsync($"/api/time-entries/{(string)december["id"]!}", Entry("2026-12-02", 90, (int)december["version"]!), ct), ct);

        // Example 14 (in part): a Profile with time-entries.closed-period (the Administrator here) records and deletes in closed periods.
        Assert.True((bool)(await JsonAsync(await admin.GetAsync("/api/time-entries/cutoff/status", ct), ct))["exempt"]!);
        await JsonAsync(await admin.PostAsJsonAsync("/api/time-entries", Entry("2026-10-15"), ct), ct, HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/time-entries/{(string)october["id"]!}?version={(int)october["version"]!}", ct)).StatusCode);
    }

    private static async Task AssertProblemAsync(Task<HttpResponseMessage> call, string code, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
