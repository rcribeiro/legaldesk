using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// What the Billing Arrangement API test classes share: the synthetic Tenant, Client, Matter and Fee Type helpers. The tests are split
/// over two classes so they run in parallel (a class's tests run one after another; on Oracle one class took 27 minutes).
/// </summary>
public abstract class BillingArrangementApiTestBase(DatabaseFixture database)
{
    protected static readonly string ThisMonth = FirmClock.ThisMonth().ToString("yyyy-MM-01");

    protected static string TenantMonth() =>
        TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, LegalDesk.Platform.Calendar.Contracts.BusinessCalendar.DefaultTimeZone).ToString("yyyy-MM-01", System.Globalization.CultureInfo.InvariantCulture);

    protected static async Task<string> ProfileIdAsync(HttpClient api, string builtInKey, CancellationToken ct) =>
        (string)(await api.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!.Single(p => (string?)p!["builtInKey"] == builtInKey)!["id"]!;

    protected static async Task<string> OwnProfessionalAsync(HttpClient api, CancellationToken ct)
    {
        var category = (string)(await api.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var person = (string)(await api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Ana Fictícia", taxId = "11144477735" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        return (string)(await api.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials = "AF", startedOn = "2024-01-02", login = "ana.admin", period = new { officeId = await StaffReferences.OfficeAsync(api), practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = category, partner = false, dailyHours = 8m } }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
    }

    protected static string Literal(DbContext db, Guid id) => db.IsOracle() ? $"HEXTORAW('{Convert.ToHexString(id.ToByteArray())}')" : $"'{id}'";

    protected static string Path(JsonObject problem) => $"{problem["path"]}:{problem["code"]}";

    protected static async Task<JsonObject> ProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{(int)response.StatusCode}: {body}");
        return JsonNode.Parse(body)!["problems"]!.AsArray().First()!.AsObject();
    }

    protected static async Task<string> FeeTypeAsync(HttpClient api, string code, CancellationToken ct) =>
        (string)(await api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == code)!["id"]!;

    protected static Task<JsonObject> ClientAsync(HttpClient api, string cnpj, CancellationToken ct) =>
        api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa " + cnpj, taxId = cnpj, addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);

    /// <summary>A Matter in the test Office, so its own arrangement has a billing office and can bill.</summary>
    protected static async Task<JsonObject> MatterAsync(HttpClient api, JsonObject client, string title, CancellationToken ct, string? openedOn = null) =>
        await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title, openedOn, officeId = await StaffReferences.OfficeAsync(api) }, ct)
            .OkAsync(ct, HttpStatusCode.Created);

    /// <param name="realMigrations">For tests of the migrations themselves: the Tenant is provisioned with them (<see cref="ApiFactory.RealMigrations"/>).</param>
    protected async Task<(ApiFactory Factory, HttpClient Api, CancellationToken Ct)> ApiAsync(string tenant, bool realMigrations = false)
    {
        var factory = new ApiFactory(database) { RealMigrations = realMigrations };
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }

        return (factory, factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), TestContext.Current.CancellationToken);
    }
}
