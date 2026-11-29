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
        var carlaPerson = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Carla Fictícia", taxId = "11144477735" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var carla = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
            new { personId = carlaPerson, initials = "CF", startedOn = "2024-01-02", period = new { categoryId = category, partner = true, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created))["id"]!;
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
        var refused = await lawyer.PostAsJsonAsync("/api/time-entries", Entry("2026-11-27"), ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        // The problem names the period and when it closed, for the screen to word it (ADR-0042 §3).
        var closedProblem = (await refused.Content.ReadFromJsonAsync<JsonObject>(ct))!["problems"]![0]!;
        Assert.Equal(("period-closed", "2026-11-01", "2026-11-30", "2026-12-02T12:00:00-03:00"),
            ((string)closedProblem["code"]!, (string)closedProblem["params"]!["from"]!, (string)closedProblem["params"]!["to"]!, (string)closedProblem["params"]!["closedAt"]!));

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

        // A reviewer who may change who time is billed as, without the closed-period exemption, still corrects it on a closed
        // entry: a billing correction, like approval (ADR-0042 §3).
        var reviewerProfile = await JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles",
            new { name = "Revisor de teste", permissions = new[] { "time-entries.view-all", "time-entries.change-billed-as" } }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/rita.revisora/profiles", new { profileIds = new[] { (string)reviewerProfile["id"]! } }, ct), ct);
        var reviewer = factory.CreateClient().As("rita.revisora", tenant, "user");
        var billedAs = await JsonAsync(await reviewer.PutAsJsonAsync($"/api/time-entries/{(string)november["id"]!}",
            new { version = (int)november["version"]!, professionalId = bruno, matterId = matter, activityTypeId = type, workedOn = "2026-11-27", minutes = 60, narrative = "Análise fictícia", billedAsProfessionalId = carla }, ct), ct);
        Assert.Equal(carla, (string)billedAs["billedAs"]!["id"]!);
        // Any other change by the same reviewer is still refused: she has no right to record Bruno's time anyway (403).
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.PutAsJsonAsync($"/api/time-entries/{(string)november["id"]!}",
            new { version = (int)billedAs["version"]!, professionalId = bruno, matterId = matter, activityTypeId = type, workedOn = "2026-11-27", minutes = 90, narrative = "Análise fictícia" }, ct)).StatusCode);

        // Firm Holidays can't change the days the Cut-off has closed (last close: 2026-12-02 12:00): not on or before that day,
        // nor a yearly one that would reopen November (01/12 counts in its tolerance). Later ones, or ones inside the period, can.
        var holidayRefused = await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2026-12-01", name = "Ponte fictícia" }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, holidayRefused.StatusCode);
        var holidayProblem = (await holidayRefused.Content.ReadFromJsonAsync<JsonObject>(ct))!["problems"]![0]!;
        Assert.Equal(("holiday-in-closed-period", "2026-12-02"), ((string)holidayProblem["code"]!, (string)holidayProblem["params"]!["date"]!));
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2030-12-01", everyYear = true, name = "Feriado anual fictício" }, ct), "holiday-in-closed-period", ct);
        await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2030-11-25", everyYear = true, name = "Aniversário fictício" }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2026-12-24", name = "Véspera de Natal" }, ct), ct, HttpStatusCode.Created);

        // Example 14 (in part): a Profile with time-entries.closed-period (the Administrator here) records and deletes in closed periods.
        Assert.True((bool)(await JsonAsync(await admin.GetAsync("/api/time-entries/cutoff/status", ct), ct))["exempt"]!);
        await JsonAsync(await admin.PostAsJsonAsync("/api/time-entries", Entry("2026-10-15"), ct), ct, HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/time-entries/{(string)october["id"]!}?version={(int)october["version"]!}", ct)).StatusCode);
    }

    [Fact]
    public async Task Unlocks_reopen_a_Professionals_days_and_reclassification_windows_allow_moving_closed_entries()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new TestClock(At(2026, 12, 9, 10, 0));
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        const string tenant = "cut_unlocks";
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
        var client = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created))["id"]!;
        var m1 = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = client, title = "Consultoria Fictícia", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var m2 = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = client, title = "Contencioso Fictício", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var type = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct, HttpStatusCode.Created))["id"]!;
        object Entry(string day, string matter, int minutes = 60, int? version = null) =>
            new { version, professionalId = bruno, matterId = matter, activityTypeId = type, workedOn = day, minutes, narrative = "Análise fictícia" };

        // Before the Cut-off: an October entry. Then monthly with no tolerance: October and November are closed on 09/12.
        var october = await JsonAsync(await lawyer.PostAsJsonAsync("/api/time-entries", Entry("2026-10-20", m1), ct), ct, HttpStatusCode.Created);
        var settings = await JsonAsync(await admin.GetAsync("/api/configuration/settings", ct), ct);
        await JsonAsync(await admin.PutAsJsonAsync("/api/configuration/settings", new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object?> { ["timeExpense.cutoff.monthly"] = true } }, ct), ct);
        await AssertProblemAsync(lawyer.PostAsJsonAsync("/api/time-entries", Entry("2026-11-20", m1), ct), "period-closed", ct);

        // Example 9: a User without the Permission can't unlock (403); one with it (the Administrator) unlocks November for BF.
        object Unlock(string until) => new { professionalId = bruno, from = "2026-11-01", to = "2026-11-30", until, reason = "Viagem a trabalho" };
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/cutoff-unlocks", Unlock("2026-12-10T18:00:00-03:00"), ct)).StatusCode);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/cutoff-unlocks", Unlock("2027-02-10T18:00:00-03:00"), ct), "invalid-until", ct); // over 30 days
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/cutoff-unlocks", new { professionalId = bruno, from = "2026-11-01", to = "2026-11-30", until = "2026-12-10T18:00:00-03:00" }, ct), "reason-required", ct);
        var unlock = await JsonAsync(await admin.PostAsJsonAsync("/api/cutoff-unlocks", Unlock("2026-12-10T18:00:00-03:00"), ct), ct, HttpStatusCode.Created);
        Assert.True((bool)unlock["active"]!);
        var november = await JsonAsync(await lawyer.PostAsJsonAsync("/api/time-entries", Entry("2026-11-20", m1), ct), ct, HttpStatusCode.Created);
        var status = await JsonAsync(await lawyer.GetAsync("/api/time-entries/cutoff/status", ct), ct);
        Assert.Single(status["unlocks"]!.AsArray());
        clock.Now = At(2026, 12, 11, 9, 0);
        await AssertProblemAsync(lawyer.PutAsJsonAsync($"/api/time-entries/{(string)november["id"]!}", Entry("2026-11-20", m1, 30, (int)november["version"]!), ct), "period-closed", ct);
        Assert.Single((await admin.GetFromJsonAsync<JsonArray>("/api/cutoff-unlocks?active=false", ct))!);
        await AssertProblemAsync(admin.PostAsync($"/api/cutoff-unlocks/{(string)unlock["id"]!}/end", null, ct), "already-ended", ct);

        // Example 10: a window for the Client's October entries, for anyone: BF moves his entry from M1 to M2, but can't change
        // its minutes or delete it.
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/reclassification-windows", new { clientId = client, from = "2026-10-01", to = "2026-10-31", until = "2026-12-15T23:59:00-03:00", reason = "Contrato reclassificado" }, ct)).StatusCode);
        var window = await JsonAsync(await admin.PostAsJsonAsync("/api/reclassification-windows", new { clientId = client, from = "2026-10-01", to = "2026-10-31", until = "2026-12-15T23:59:00-03:00", reason = "Contrato reclassificado" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal("Empresa Fictícia Ltda", (string)window["client"]!["name"]!);
        Assert.True((bool)(await JsonAsync(await lawyer.GetAsync("/api/time-entries/cutoff/status", ct), ct))["reclassification"]!);
        var moved = await JsonAsync(await lawyer.PutAsJsonAsync($"/api/time-entries/{(string)october["id"]!}", Entry("2026-10-20", m2, 60, (int)october["version"]!), ct), ct);
        Assert.Equal(m2, (string)moved["matter"]!["id"]!);
        await AssertProblemAsync(lawyer.PutAsJsonAsync($"/api/time-entries/{(string)october["id"]!}", Entry("2026-10-20", m2, 90, (int)moved["version"]!), ct), "period-closed", ct);
        await AssertProblemAsync(lawyer.PutAsJsonAsync($"/api/time-entries/{(string)october["id"]!}", Entry("2026-10-21", m2, 60, (int)moved["version"]!), ct), "period-closed", ct);
        await AssertProblemAsync(lawyer.DeleteAsync($"/api/time-entries/{(string)october["id"]!}?version={(int)moved["version"]!}", ct), "period-closed", ct);

        // Ended early, it no longer applies.
        var ended = await JsonAsync(await admin.PostAsync($"/api/reclassification-windows/{(string)window["id"]!}/end", null, ct), ct);
        Assert.False((bool)ended["active"]!);
        Assert.Equal("ana.admin", (string)ended["endedBy"]!);
        await AssertProblemAsync(lawyer.PutAsJsonAsync($"/api/time-entries/{(string)october["id"]!}", Entry("2026-10-20", m1, 60, (int)moved["version"]!), ct), "period-closed", ct);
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
