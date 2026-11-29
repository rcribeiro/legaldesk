using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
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
