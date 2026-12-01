using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Each Professional's days are counted on the calendar of the Office of that month's Professional Period (ADR-0054;
/// docs/specs/firm-holidays-per-office.md, Acceptance Examples 3, 4, 5, 6 and 7). Synthetic data only.
/// </summary>
public sealed class OfficeCalendarApiTests(DatabaseFixture database)
{
    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    [Fact]
    public async Task The_Cutoff_the_holiday_guard_and_the_Hours_Target_use_each_Professionals_Office_calendar()
    {
        var ct = TestContext.Current.CancellationToken;
        // Tuesday 13 July 2027: with a rolling close of 2 business days, SP (9 July is its state holiday) has closed up to
        // Thursday 8 July and RJ up to Friday 9 July.
        var clock = new TestClock(new DateTimeOffset(2027, 7, 13, 10, 0, 0, TimeSpan.FromHours(-3)));
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        const string tenant = "cal_offices";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        var sp = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/offices",
            new { code = "SP", name = "Paulista", countryCode = "BR", municipalityCode = "3550308" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var rj = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/offices",
            new { code = "RJ", name = "Carioca", countryCode = "BR", municipalityCode = "3304557" }, ct), ct, HttpStatusCode.Created))["id"]!;
        await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-07-09", everyYear = true, name = "Revolução Constitucionalista", scope = "State", uf = "SP" }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-12-24", name = "Véspera de Natal", hoursOff = 4 }, ct), ct, HttpStatusCode.Created);
        var rjOnly = await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-07-05", name = "Ponto fictício", scope = "Municipality", municipalityCode = "3304557" }, ct), ct, HttpStatusCode.Created);

        var category = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        async Task<string> ProfessionalAsync(string name, string taxId, string initials, string? login, string? office)
        {
            var person = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId }, ct), ct, HttpStatusCode.Created))["id"]!;
            return (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
                new { personId = person, initials, startedOn = "2027-01-04", login, period = new { practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m, officeId = office } }, ct), ct, HttpStatusCode.Created))["id"]!;
        }

        var bruno = await ProfessionalAsync("Bruno Fictício", "39053344705", "BF", "bruno.lawyer", sp);
        var carla = await ProfessionalAsync("Carla Fictícia", "11144477735", "CF", "carla.lawyer", rj);
        // Dora is a migrated Professional still without an Office (a Data Issue): every new one must have one (owner, 2026-12-01).
        var dora = await ProfessionalAsync("Dora Fictícia", "52998224725", "DF", "dora.lawyer", sp);
        await using (var legacy = factory.Services.CreateTenantScope(tenant))
        {
            await legacy.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().Database
                .ExecuteSqlAsync($"UPDATE professional_period SET office_id = NULL WHERE professional_id = {Guid.Parse(dora)}", ct);
        }
        var client = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        var matter = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2027-01-04" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var type = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct, HttpStatusCode.Created))["id"]!;
        object Entry(string professional, string day) =>
            new { professionalId = professional, matterId = matter, activityTypeId = type, workedOn = day, minutes = 60, narrative = "Análise fictícia" };

        var settings = await JsonAsync(await admin.GetAsync("/api/configuration/settings", ct), ct);
        await JsonAsync(await admin.PutAsJsonAsync("/api/configuration/settings", new
        {
            basedOn = (int)settings["version"]!,
            values = new Dictionary<string, object?> { ["timeExpense.cutoff.rollingBusinessDays"] = 2 },
        }, ct), ct);

        // Example 3: 9 July is open in SP (its holiday) and closed in RJ; without an Office, the Tenant calendar (like RJ here).
        // Each records their own time (the Administrator profile may record in closed periods).
        var carlaApi = factory.CreateClient().As("carla.lawyer", tenant, "user");
        var doraApi = factory.CreateClient().As("dora.lawyer", tenant, "user");
        await JsonAsync(await lawyer.PostAsJsonAsync("/api/time-entries", Entry(bruno, "2027-07-09"), ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(carlaApi.PostAsJsonAsync("/api/time-entries", Entry(carla, "2027-07-09"), ct), "period-closed", ct);
        await AssertProblemAsync(doraApi.PostAsJsonAsync("/api/time-entries", Entry(dora, "2027-07-09"), ct), "period-closed", ct);

        // Example 6: the status is on the User's own Office calendar and names it.
        var status = await JsonAsync(await lawyer.GetAsync("/api/time-entries/cutoff/status", ct), ct);
        Assert.Equal(("2027-07-08", "Paulista"), ((string)status["closedThrough"]!, (string?)status["officeName"]));
        var adminStatus = await JsonAsync(await admin.GetAsync("/api/time-entries/cutoff/status", ct), ct);
        Assert.Equal("2027-07-09", (string)adminStatus["closedThrough"]!);
        Assert.Null(adminStatus["officeName"]);
        // Recording for someone else: the status of that Professional's Office (here SP's), so the screen offers SP's open days.
        var forBruno = await JsonAsync(await admin.GetAsync($"/api/time-entries/cutoff/status?professionalId={bruno}", ct), ct);
        Assert.Equal(("2027-07-08", "Paulista"), ((string)forBruno["closedThrough"]!, (string?)forBruno["officeName"]));
        // A User who can't see that Professional's time gets their own calendar's status.
        var carlaAsksBruno = await JsonAsync(await carlaApi.GetAsync($"/api/time-entries/cutoff/status?professionalId={bruno}", ct), ct);
        Assert.Equal(("2027-07-09", "Carioca"), ((string)carlaAsksBruno["closedThrough"]!, (string?)carlaAsksBruno["officeName"]));

        // Example 4: an SP state holiday on a day SP has closed is refused naming SP; a future one for RJ only is fine.
        var refused = await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-07-07", name = "X", scope = "State", uf = "SP" }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var problem = (await refused.Content.ReadFromJsonAsync<JsonObject>(ct))!["problems"]![0]!;
        Assert.Equal(("holiday-in-closed-period", "Paulista"), ((string)problem["code"]!, (string)problem["params"]!["office"]!));
        await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-07-20", name = "Y", scope = "Office", officeId = rj }, ct), ct, HttpStatusCode.Created);
        // Deleting Rio's closed day is refused too: it would move RJ's closes.
        await AssertProblemAsync(admin.DeleteAsync($"/api/firm-holidays/{(string)rjOnly["id"]!}?version={(int)rjOnly["version"]!}", ct), "holiday-in-closed-period", ct);

        // Example 7: moving SP's Office to Rio de Janeiro would give it RJ's closed day of 5 July: refused.
        var office = await JsonAsync(await admin.GetAsync($"/api/reference-lists/offices/{sp}", ct), ct);
        await AssertProblemAsync(admin.PutAsJsonAsync($"/api/reference-lists/offices/{sp}",
            new { version = (int)office["version"]!, code = "SP", name = "Paulista", active = true, countryCode = "BR", municipalityCode = "3304557" }, ct), "holiday-in-closed-period", ct);

        // Example 5: the Hours Target expects 4 hours on the half day and nothing on SP's holiday.
        await using var scope2 = factory.Services.CreateTenantScope(tenant);
        var calendars = await scope2.ServiceProvider.GetRequiredService<IBusinessDays>().GetAllAsync(ct);
        var brunoPro = await scope2.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().Professionals.AsNoTracking().SingleAsync(p => p.Id == Guid.Parse(bruno), ct);
        var carlaPro = await scope2.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().Professionals.AsNoTracking().SingleAsync(p => p.Id == Guid.Parse(carla), ct);
        Assert.Equal(240m, HoursTarget.ExpectedDays(brunoPro, new(2027, 12, 24), new(2027, 12, 24), calendars).Single().ExpectedMinutes);
        Assert.Empty(HoursTarget.ExpectedDays(brunoPro, new(2027, 7, 9), new(2027, 7, 9), calendars));
        Assert.Equal(480m, HoursTarget.ExpectedDays(carlaPro, new(2027, 7, 9), new(2027, 7, 9), calendars).Single().ExpectedMinutes);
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
