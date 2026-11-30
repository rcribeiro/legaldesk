using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Calendar.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Importing a year's holidays and the yearly reminder (ADR-0054 §9-§11; spec §3.7-§3.8, example 8). Synthetic data only.</summary>
public sealed class HolidayImportApiTests(DatabaseFixture database)
{
    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    [Fact]
    public async Task The_preview_offers_the_law_ticked_the_suggestions_unticked_and_the_curated_days_of_the_Offices_places()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("cal_import", "Synthetic Firm cal_import", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", "cal_import", "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", "cal_import", "user");
        await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/offices", new { code = "SP", name = "Paulista", countryCode = "BR", municipalityCode = "3550308" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/firm-holidays/import/preview", new { year = 2028 }, ct)).StatusCode);

        const string csv = "date;name;scope;uf;municipality_code;office_code;every_year;hours_off;counts_for_deadlines\n" +
            "24/12/2028;Véspera de Natal;todo;;;;N;4;N\n" +
            "2028-01-25;Aniversário;unidade;;;XX;N;;N\n";
        var preview = (await (await admin.PostAsJsonAsync("/api/firm-holidays/import/preview", new { year = 2028, csv }, ct)).Content.ReadFromJsonAsync<JsonArray>(ct))!;
        var byOrigin = preview.GroupBy(l => (string)l!["origin"]!).ToDictionary(g => g.Key, g => g.ToList());
        Assert.Equal(9, byOrigin["Law"].Count);
        Assert.All(byOrigin["Law"], l => Assert.True((bool)l!["ticked"]!));
        Assert.Equal(5, byOrigin["Suggestion"].Count);
        Assert.All(byOrigin["Suggestion"], l => Assert.False((bool)l!["ticked"]!));
        var sp = Assert.Single(byOrigin["Curated"]);
        Assert.Equal(("2028-07-09", "SP", true), ((string)sp!["date"]!, (string)sp["uf"]!, (bool)sp["ticked"]!));
        Assert.Equal(2, byOrigin["Csv"].Count);
        Assert.Equal(4m, (decimal)byOrigin["Csv"].Single(l => (string)l!["status"]! == "New")!["hoursOff"]!);
        Assert.Equal("invalid-line", (string)byOrigin["Csv"].Single(l => (string)l!["status"]! == "Refused")!["problem"]!); // unknown Office code

        // The ticked lines are saved; the same preview then shows them as already there.
        var ticked = new JsonArray(preview.Where(l => (bool)l!["ticked"]!).Select(l => l!.DeepClone()).ToArray());
        var results = (await (await admin.PostAsJsonAsync("/api/firm-holidays/import", new JsonObject { ["lines"] = ticked }, ct)).Content.ReadFromJsonAsync<JsonArray>(ct))!;
        Assert.Equal(11, results.Count(r => r!["id"] is not null));
        var again = (await (await admin.PostAsJsonAsync("/api/firm-holidays/import/preview", new { year = 2028 }, ct)).Content.ReadFromJsonAsync<JsonArray>(ct))!;
        Assert.All(again.Where(l => (string)l!["origin"]! == "Law"), l => Assert.Equal("Exists", (string)l!["status"]!));
        var list = (await admin.GetFromJsonAsync<JsonArray>("/api/firm-holidays?year=2028&scope=National", ct))!;
        Assert.Equal(9, list.Count);
        Assert.All(list, h => Assert.Equal("Law", (string)h!["source"]!));
        Assert.DoesNotContain(list, h => ((string)h!["name"]!).Contains("Carnaval", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_yearly_reminder_tells_the_administrators_once_or_adds_the_national_holidays_when_the_setting_is_on()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new TestClock(new DateTimeOffset(2027, 10, 31, 12, 0, 0, TimeSpan.FromHours(-3)));
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        foreach (var t in new[] { "cal_remind", "cal_autoadd" })
        {
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(t, $"Synthetic Firm {t}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", "cal_remind", "tenant-admin", "user");
        var autoAdmin = factory.CreateClient().As("ana.admin", "cal_autoadd", "tenant-admin", "user");
        await admin.GetAsync("/api/me/access", ct); // the User is known once the app has opened (ADR-0036 §9)
        await autoAdmin.GetAsync("/api/me/access", ct);
        var settings = await JsonAsync(await autoAdmin.GetAsync("/api/configuration/settings", ct), ct);
        await JsonAsync(await autoAdmin.PutAsJsonAsync("/api/configuration/settings", new
        {
            basedOn = (int)settings["version"]!,
            values = new Dictionary<string, object?> { ["calendar.autoAddNationalHolidays"] = true },
        }, ct), ct);

        async Task RunAsync(string tenant)
        {
            await using var scope = factory.Services.CreateTenantScope(tenant);
            await scope.ServiceProvider.GetServices<IPeriodicJob>().Single(j => j.Name == "calendar-holiday-reminder").RunAsync(ct);
        }

        // October: nothing yet.
        await RunAsync("cal_remind");
        Assert.Empty((await admin.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!["items"]!.AsArray());

        // From 1 November, once per year: a reminder, or the national holidays by law.
        clock.Now = new DateTimeOffset(2027, 11, 2, 9, 0, 0, TimeSpan.FromHours(-3));
        await RunAsync("cal_remind");
        await RunAsync("cal_remind");
        var bell = (await admin.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!["items"]!.AsArray();
        var notice = Assert.Single(bell);
        Assert.Equal(("calendar.holidays", "2028", "0"), ((string)notice!["kind"]!, (string)notice["values"]!["year"]!, (string)notice["values"]!["added"]!));
        Assert.Empty((await admin.GetFromJsonAsync<JsonArray>("/api/firm-holidays?year=2028", ct))!);

        await RunAsync("cal_autoadd");
        Assert.Equal(9, (await autoAdmin.GetFromJsonAsync<JsonArray>("/api/firm-holidays?year=2028&scope=National", ct))!.Count);
        var added = Assert.Single((await autoAdmin.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!["items"]!.AsArray());
        Assert.Equal("9", (string)added!["values"]!["added"]!);
        await using var check = factory.Services.CreateTenantScope("cal_autoadd");
        Assert.Equal(1, await check.ServiceProvider.GetRequiredService<CalendarDbContext>().CalendarReminders.CountAsync(ct));
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
