using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// What the Time Entry API test classes share: the frozen clock, the synthetic Tenant (two Professionals, a Client, a Matter, an Activity
/// Type) and the request helpers. The tests are split over three classes so they run in parallel (a class's tests run one after
/// another; on Oracle the single class took about 20 minutes and hit the shard's time limit). Each test provisions its own Tenant.
/// </summary>
public abstract class TimeEntryApiTestBase(DatabaseFixture database)
{
    /// <summary>Noon of the real day in Brasília, frozen for the whole run, so no test straddles midnight.</summary>
    protected static readonly DateTimeOffset Noon = new(
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime).ToDateTime(new TimeOnly(12, 0)),
        TimeSpan.FromHours(-3));

    protected static readonly DateOnly Today = DateOnly.FromDateTime(Noon.DateTime);

    /// <summary>The server's clock in these tests: always <see cref="Noon"/>.</summary>
    protected sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Noon.ToUniversalTime();
    }

    /// <summary>Marks an entry non-billable through the billing action (the Tenant Admin holds <c>billing-review-any</c>).</summary>
    protected static async Task<JsonObject> NonBillableAsync(Setup s, string id, CancellationToken ct)
    {
        var current = await JsonAsync(await s.Admin.GetAsync($"/api/time-entries/{id}", ct), ct);
        var result = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries/billing-review", new
        {
            action = "set-billable",
            items = new[] { new { id, version = (int)current["version"]!, billable = false } },
        }, ct), ct);
        Assert.True((bool)result["results"]![0]!["ok"]!, result.ToJsonString());
        return await JsonAsync(await s.Admin.GetAsync($"/api/time-entries/{id}", ct), ct);
    }

    protected static object Settings(int basedOn, int? increment = null, string? clientId = null, string? matterId = null)
    {
        var values = new Dictionary<string, object?>();
        if (increment is not null)
        {
            values["timeExpense.billingIncrementMinutes"] = increment;
        }

        if (clientId is not null)
        {
            values["timeExpense.complementaryTimeClientId"] = clientId;
        }

        if (matterId is not null)
        {
            values["timeExpense.vacationMatterId"] = matterId;
        }

        return new { basedOn, values };
    }

    /// <summary>Monday of the week two weeks before this one: every day of it and of the week after is in the past.</summary>
    protected static DateOnly MondayTwoWeeksAgo => Today.AddDays(-((int)Today.DayOfWeek + 6) % 7 - 14);

    protected sealed record Setup(
        WebApplicationFactory<Program> Factory, HttpClient Admin, HttpClient Lawyer, string Bruno, string Carla, string ClientId, string MatterId, string ActivityTypeId);

    protected sealed record EntryRequest(
        int? version, string professionalId, string matterId, string activityTypeId, string workedOn, int minutes, string narrative, string? note, bool billable,
        string? billedAsProfessionalId = null);

    protected static EntryRequest Entry(Setup s, DateOnly day, int minutes, string narrative, bool billable = true) =>
        new(null, s.Bruno, s.MatterId, s.ActivityTypeId, day.ToString("yyyy-MM-dd"), minutes, narrative, null, billable);

    /// <summary>
    /// A Tenant with a Category, two Professionals (Bruno, linked to the lawyer's sign-in, and Carla, without one), a Client, a
    /// Matter and an Activity Type.
    /// </summary>
    protected async Task<Setup> StartAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedClock())));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        var category = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;

        async Task<string> ProfessionalAsync(string name, string cpf, string initials, string? login)
        {
            var person = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = cpf }, ct), ct, HttpStatusCode.Created))["id"]!;
            var professional = await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
                new { personId = person, initials, startedOn = "2024-01-02", login, period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created);
            return (string)professional["id"]!;
        }

        var bruno = await ProfessionalAsync("Bruno Fictício", "39053344705", "BF", "bruno.lawyer");
        var carla = await ProfessionalAsync("Carla Fictícia", "11144477735", "CF", null);
        var client = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        var matter = await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created);
        var type = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct, HttpStatusCode.Created))["id"]!;
        return new Setup(factory, admin, lawyer, bruno, carla, (string)client["id"]!, (string)matter["id"]!, type);
    }

    protected static async Task AssertProblemAsync(Task<HttpResponseMessage> call, string code, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
    }

    protected static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
