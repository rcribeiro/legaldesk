using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Firm Holidays and business days (glossary; ADR-0042). Synthetic data only.</summary>
public sealed class FirmHolidayApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Tenant_Admins_keep_the_firm_holidays_and_everyone_reads_the_business_days()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("cal_holidays", "Synthetic Firm cal_holidays", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", "cal_holidays", "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", "cal_holidays", "user");

        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-01-01", name = "Ano Novo" }, ct)).StatusCode);
        var newYear = await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-01-01", everyYear = true, name = "Confraternização Universal" }, ct), ct, HttpStatusCode.Created);
        var bridge = await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2026-12-24", name = "Véspera de Natal" }, ct), ct, HttpStatusCode.Created);

        // One holiday per day: a yearly one on the same day and month, or a dated one on the same date, is a duplicate.
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2030-01-01", everyYear = true, name = "De novo" }, ct), "duplicate-holiday", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2026-12-24", name = "De novo" }, ct), "duplicate-holiday", ct);
        // A dated holiday on a yearly holiday's day and month, or a yearly one on a dated holiday's, is the same day too.
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-01-01", name = "Duplicado" }, ct), "duplicate-yearly-holiday", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2026-12-25", name = " " }, ct), "required", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { name = "Sem data" }, ct), "required", ct);

        // A year's list holds its dated holidays and every yearly one.
        var list2026 = (await lawyer.GetFromJsonAsync<JsonArray>("/api/firm-holidays?year=2026", ct))!;
        Assert.Equal(["Confraternização Universal", "Véspera de Natal"], list2026.Select(h => (string)h!["name"]!));
        Assert.Single((await lawyer.GetFromJsonAsync<JsonArray>("/api/firm-holidays?year=2028", ct))!);

        // Business days skip weekends and holidays: from Thursday 24/12/2026 to Monday 04/01/2027.
        var days = await JsonAsync(await lawyer.GetAsync("/api/business-days?from=2026-12-24&to=2027-01-04", ct), ct);
        Assert.Equal(["2026-12-25", "2026-12-28", "2026-12-29", "2026-12-30", "2026-12-31", "2027-01-04"], days["businessDays"]!.AsArray().Select(d => (string)d!));
        Assert.Equal(["2026-12-24", "2027-01-01"], days["holidays"]!.AsArray().Select(h => (string)h!["date"]!));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await lawyer.GetAsync("/api/business-days?from=2026-01-01&to=2028-01-01", ct)).StatusCode);

        // An unknown Office gets the Tenant calendar (ADR-0054 §3).
        await using (var tenantScope = factory.Services.CreateTenantScope("cal_holidays"))
        {
            var businessDays = tenantScope.ServiceProvider.GetRequiredService<IBusinessDays>();
            Assert.Equal((await businessDays.GetAsync(ct)).Holidays, (await businessDays.GetAsync(Guid.NewGuid(), ct)).Holidays);
        }

        // Edit with the version read; a stale version is refused; delete needs the version.
        var id = (string)bridge["id"]!;
        var moved = await JsonAsync(await admin.PutAsJsonAsync($"/api/firm-holidays/{id}", new { version = (int)bridge["version"]!, date = "2026-12-31", name = "Véspera de Ano Novo" }, ct), ct);
        Assert.Equal("2026-12-31", (string)moved["date"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/firm-holidays/{id}", new { version = (int)bridge["version"]!, date = "2026-12-30", name = "X" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.DeleteAsync($"/api/firm-holidays/{id}?version={(int)moved["version"]!}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/firm-holidays/{id}?version={(int)moved["version"]!}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/firm-holidays/{id}", ct)).StatusCode);
        Assert.Equal((string)newYear["id"]!, (string)(await lawyer.GetFromJsonAsync<JsonArray>("/api/firm-holidays", ct))!.Single()!["id"]!);
    }

    [Fact]
    public async Task Each_Office_has_the_holidays_of_its_scopes_and_the_Tenant_calendar_the_whole_firm_and_national_ones()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("cal_scopes", "Synthetic Firm cal_scopes", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", "cal_scopes", "tenant-admin", "user");
        var sp = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/offices",
            new { code = "SP", name = "Paulista", countryCode = "BR", municipalityCode = "3550308" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var rj = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/offices",
            new { code = "RJ", name = "Carioca", countryCode = "BR", municipalityCode = "3304557" }, ct), ct, HttpStatusCode.Created))["id"]!;

        await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-12-25", everyYear = true, name = "Natal", scope = "National" }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-07-09", everyYear = true, name = "Revolução Constitucionalista", scope = "State", uf = "SP" }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-01-20", everyYear = true, name = "São Sebastião", scope = "Municipality", municipalityCode = "3304557" }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-12-24", name = "Véspera de Natal", hoursOff = 4, countsForDeadlines = true, code = "VESP" }, ct), ct, HttpStatusCode.Created);
        // The same day in another scope is fine; the same day and scope is a duplicate; each scope needs its key.
        await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-12-25", everyYear = true, name = "Natal (RJ)", scope = "Office", officeId = rj }, ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2030-07-09", everyYear = true, name = "X", scope = "State", uf = "SP" }, ct), "duplicate-holiday", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-03-01", name = "X", scope = "State" }, ct), "required", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-03-01", name = "X", scope = "Office", officeId = Guid.NewGuid() }, ct), "not-found", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-03-01", name = "X", hoursOff = 24 }, ct), "invalid-hours", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-03-02", name = "X", code = "VESP" }, ct), "duplicate-code", ct);

        await using var tenant = factory.Services.CreateTenantScope("cal_scopes");
        var calendars = await tenant.ServiceProvider.GetRequiredService<IBusinessDays>().GetAllAsync(ct);
        var july9 = new DateOnly(2027, 7, 9);
        var jan20 = new DateOnly(2027, 1, 20);
        Assert.False(calendars.For(Guid.Parse(sp)).IsBusinessDay(july9));
        Assert.True(calendars.For(Guid.Parse(rj)).IsBusinessDay(july9));
        Assert.False(calendars.For(Guid.Parse(rj)).IsBusinessDay(jan20));
        Assert.True(calendars.For(Guid.Parse(sp)).IsBusinessDay(jan20));
        Assert.True(calendars.Tenant.IsBusinessDay(july9));
        Assert.Equal(4m, calendars.Tenant.PartialHoursOff(new DateOnly(2027, 12, 24)));
        Assert.Equal("Paulista", calendars.Names[Guid.Parse(sp)]);

        // An Office's calendar lists its own holidays and every one it inherits; a scope lists only its own.
        var spList = (await admin.GetFromJsonAsync<JsonArray>($"/api/firm-holidays?year=2027&officeId={sp}", ct))!;
        Assert.Equal(["Revolução Constitucionalista", "Véspera de Natal", "Natal"], spList.Select(h => (string)h!["name"]!));
        var offices = (await admin.GetFromJsonAsync<JsonArray>("/api/firm-holidays?scope=Office", ct))!;
        Assert.Equal([("Natal (RJ)", rj)], offices.Select(h => ((string)h!["name"]!, (string)h["officeId"]!)));
        var days = await JsonAsync(await admin.GetAsync($"/api/business-days?from=2027-07-08&to=2027-07-09&officeId={sp}", ct), ct);
        Assert.Equal(["2027-07-08"], days["businessDays"]!.AsArray().Select(d => (string)d!));
    }

    /// <summary>Refuses any change that touches a day on or before 2026-11-30, as the Cut-off does for days it closed.</summary>
    private sealed class ClosedThroughNovember : IFirmHolidayGuard
    {
        public Task<FirmHolidayRefusal?> CheckAsync(FirmHolidayChange change, CancellationToken cancellationToken) =>
            Task.FromResult(change.Touched.Any(h => !h.EveryYear && h.Date <= new DateOnly(2026, 11, 30))
                ? new FirmHolidayRefusal("holiday-in-closed-period", "Closed.", new Dictionary<string, string> { ["date"] = "2026-11-30" })
                : null);
    }

    [Fact]
    public async Task Other_modules_may_refuse_a_holiday_change_and_a_yearly_holiday_is_stored_by_day_and_month()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IFirmHolidayGuard, ClosedThroughNovember>()));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("cal_guard", "Synthetic Firm cal_guard", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", "cal_guard", "tenant-admin", "user");
        var response = await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2026-11-20", name = "Consciência Negra" }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<JsonObject>(ct))!["problems"]![0]!;
        Assert.Equal(("holiday-in-closed-period", "2026-11-30"), ((string)problem["code"]!, (string)problem["params"]!["date"]!));

        // Moving a later holiday into the closed days, or deleting one there, is refused too; later days change freely.
        var december = await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2026-12-24", name = "Véspera de Natal" }, ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(admin.PutAsJsonAsync($"/api/firm-holidays/{(string)december["id"]!}", new { version = (int)december["version"]!, date = "2026-11-24", name = "X" }, ct), "holiday-in-closed-period", ct);

        // A yearly holiday on a dated holiday's day and month is refused while that date is this year or later (2099)…
        await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2099-06-10", name = "Ponte futura" }, ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2031-06-10", everyYear = true, name = "Duplicado" }, ct), "duplicate-dated-holiday", ct);

        // …but a past dated holiday is history: with a closed 25/12/2025 that can't be deleted (a migrated row), a yearly Natal
        // is accepted, and renaming the old row (same day, same kind) is neither re-checked nor refused by the Cut-off.
        string pastId;
        await using (var tenantScope = factory.Services.CreateTenantScope("cal_guard"))
        {
            var db = tenantScope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Calendar.Infrastructure.CalendarDbContext>();
            var past = LegalDesk.Platform.Calendar.Domain.FirmHoliday.Create(new(new DateOnly(2025, 12, 25), false, "Natal 2025"), "migration", DateTimeOffset.UtcNow);
            db.FirmHolidays.Add(past);
            await db.SaveChangesAsync(ct);
            pastId = past.Id.ToString();
        }

        var natal = await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2026-12-25", everyYear = true, name = "Natal" }, ct), ct, HttpStatusCode.Created);
        var past2025 = await JsonAsync(await admin.GetAsync($"/api/firm-holidays/{pastId}", ct), ct);
        await JsonAsync(await admin.PutAsJsonAsync($"/api/firm-holidays/{pastId}", new { version = (int)past2025["version"]!, date = "2025-12-25", name = "Natal (2025)" }, ct), ct);
        await JsonAsync(await admin.PutAsJsonAsync($"/api/firm-holidays/{(string)natal["id"]!}", new { version = (int)natal["version"]!, date = "2026-12-25", everyYear = true, name = "Natal de Jesus" }, ct), ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2027-12-25", name = "Outro" }, ct), "duplicate-yearly-holiday", ct);

        // A yearly holiday keeps only its day and month (stored in 2000, a leap year, so 29 February fits).
        var leap = await JsonAsync(await admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2028-02-29", everyYear = true, name = "Dia bissexto fictício" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal("2000-02-29", (string)leap["date"]!);
        var days = await JsonAsync(await admin.GetAsync("/api/business-days?from=2027-02-26&to=2027-03-01", ct), ct);
        Assert.Empty(days["holidays"]!.AsArray()); // no 29 February in 2027
        days = await JsonAsync(await admin.GetAsync("/api/business-days?from=2028-02-28&to=2028-03-01", ct), ct);
        Assert.Equal(["2028-02-29"], days["holidays"]!.AsArray().Select(h => (string)h!["date"]!));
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
