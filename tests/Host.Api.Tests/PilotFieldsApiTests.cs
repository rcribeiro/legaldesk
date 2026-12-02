using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The pilot fields of Clients and Matters (docs/specs/pilot-fields.md §2; ADR-0051): Responsible Partner, Requesting and
/// Originating Professionals, Matter Reviewer, Client Group, Office, Practice Area and sub-area. Synthetic data only.
/// </summary>
public sealed class PilotFieldsApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Clients_and_Matters_keep_their_Professionals_and_Reference_List_entries_with_the_role_rules()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("pilot_fields", "Synthetic Firm pilot_fields", ct);
        }

        var api = factory.CreateClient().As("ana.admin", "pilot_fields", "tenant-admin", "user");
        var category = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var partner = await ProfessionalAsync(api, category, "AFS", "Ana Fictícia Sócia", "11144477735", partner: true, reviewer: false, ct);
        var reviewer = await ProfessionalAsync(api, category, "RFR", "Rui Fictício Revisor", "39053344705", partner: false, reviewer: true, ct);
        var associate = await ProfessionalAsync(api, category, "BFA", "Bia Fictícia Associada", "24681357928", partner: false, reviewer: false, ct);
        var leaver = await ProfessionalAsync(api, category, "LFS", "Leo Fictício Saiu", "13579246828", partner: true, reviewer: false, ct);
        var leaverRow = await JsonAsync(await api.GetAsync($"/api/professionals/{leaver}", ct), ct);
        await JsonAsync(await api.PostAsJsonAsync($"/api/professionals/{leaver}/deactivate", new { reason = "Saiu", on = "2025-01-31", version = (int)leaverRow["version"]! }, ct), ct);

        var group = await EntryAsync(api, "client-groups", new { code = "GE1", name = "Grupo Fictício" }, ct);
        var oldGroup = await EntryAsync(api, "client-groups", new { name = "Grupo Antigo", active = false }, ct);
        var sp = await EntryAsync(api, "offices", new { code = "SP", name = "São Paulo" }, ct);
        var rj = await EntryAsync(api, "offices", new { code = "RJ", name = "Rio de Janeiro" }, ct);
        var labour = await EntryAsync(api, "practice-areas", new { code = "TRAB", name = "Trabalhista" }, ct);
        var tax = await EntryAsync(api, "practice-areas", new { code = "TRIB", name = "Tributário" }, ct);
        var labourAdvice = await EntryAsync(api, "practice-subareas", new { name = "Consultivo", practiceAreaId = labour }, ct);

        // A Client's Responsible Partner is an active partner or reviewer; its Client Group an active entry.
        object ClientBody(string cnpj, string? responsible, string? clientGroup) => new
        {
            person = new { kind = "Company", name = "Empresa " + cnpj, taxId = cnpj },
            responsiblePartnerId = responsible,
            clientGroupId = clientGroup,
        };
        Assert.Equal("responsiblePartnerId:professional-not-partner", await ProblemAsync(await api.PostAsJsonAsync("/api/clients", ClientBody("11222333000181", associate, null), ct), ct));
        Assert.Equal("responsiblePartnerId:responsible-partner-inactive", await ProblemAsync(await api.PostAsJsonAsync("/api/clients", ClientBody("11222333000181", leaver, null), ct), ct));
        Assert.Equal("responsiblePartnerId:not-found", await ProblemAsync(await api.PostAsJsonAsync("/api/clients", ClientBody("11222333000181", Guid.NewGuid().ToString(), null), ct), ct));
        Assert.Equal("clientGroupId:entry-inactive", await ProblemAsync(await api.PostAsJsonAsync("/api/clients", ClientBody("11222333000181", partner, oldGroup), ct), ct));
        var acme = await JsonAsync(await api.PostAsJsonAsync("/api/clients", ClientBody("11222333000181", partner, group), ct), ct, HttpStatusCode.Created);
        Assert.Equal(("AFS", "Ana Fictícia Sócia"), ((string)acme["responsiblePartner"]!["initials"]!, (string)acme["responsiblePartner"]!["name"]!));
        Assert.Equal("GE1", (string)acme["clientGroup"]!["code"]!);
        var other = await JsonAsync(await api.PostAsJsonAsync("/api/clients", ClientBody("44555666000181", reviewer, null), ct), ct, HttpStatusCode.Created);

        // Matters: the Reviewer needs a partner or reviewer; the others any active Professional; the sub-area its own area.
        object MatterBody(string title, object? extra = null)
        {
            var body = new JsonObject { ["clientId"] = (string)acme["id"]!, ["title"] = title };
            foreach (var (k, v) in JsonSerializerExtensions.ToJsonObject(extra ?? new { }))
            {
                body[k] = v?.DeepClone();
            }

            return body;
        }

        Assert.Equal("reviewerProfessionalId:professional-not-partner",
            await ProblemAsync(await api.PostAsJsonAsync("/api/matters", MatterBody("A", new { reviewerProfessionalId = associate }), ct), ct));
        Assert.Equal("practiceSubareaId:subarea-of-other-area",
            await ProblemAsync(await api.PostAsJsonAsync("/api/matters", MatterBody("A", new { practiceAreaId = tax, practiceSubareaId = labourAdvice }), ct), ct));
        Assert.Equal("practiceSubareaId:subarea-without-area",
            await ProblemAsync(await api.PostAsJsonAsync("/api/matters", MatterBody("A", new { practiceSubareaId = labourAdvice }), ct), ct));
        var first = await JsonAsync(await api.PostAsJsonAsync("/api/matters", MatterBody("Reclamação Fictícia", new
        {
            responsiblePartnerId = partner,
            requestingProfessionalId = associate,
            originatingProfessionalId = associate,
            reviewerProfessionalId = reviewer,
            officeId = sp,
            practiceAreaId = labour,
            practiceSubareaId = labourAdvice,
        }), ct), ct, HttpStatusCode.Created);
        Assert.Equal(("AFS", "BFA", "RFR"), ((string)first["responsiblePartner"]!["initials"]!, (string)first["requestingProfessional"]!["initials"]!, (string)first["reviewerProfessional"]!["initials"]!));
        Assert.Equal(("SP", "Trabalhista", "Consultivo"), ((string)first["office"]!["code"]!, (string)first["practiceArea"]!["name"]!, (string)first["practiceSubarea"]!["name"]!));
        await JsonAsync(await api.PostAsJsonAsync("/api/matters", MatterBody("Parecer Fictício", new { officeId = rj, practiceAreaId = tax }), ct), ct, HttpStatusCode.Created);
        await JsonAsync(await api.PostAsJsonAsync("/api/matters", MatterBody("Sem Unidade"), ct), ct, HttpStatusCode.Created);

        // A saved value stays valid when its entry is later deactivated: an unchanged save is accepted.
        var spRow = await JsonAsync(await api.GetAsync($"/api/reference-lists/offices/{sp}", ct), ct);
        await JsonAsync(await api.PutAsJsonAsync($"/api/reference-lists/offices/{sp}", new { version = (int)spRow["version"]!, code = "SP", name = "São Paulo", active = false }, ct), ct);
        var loaded = await JsonAsync(await api.GetAsync($"/api/matters/{first["id"]}", ct), ct);
        var edit = new JsonObject
        {
            ["version"] = (int)loaded["version"]!,
            ["title"] = "Reclamação Fictícia (editada)",
            ["openedOn"] = (string)loaded["openedOn"]!,
            ["confidential"] = false,
            ["responsiblePartnerId"] = partner,
            ["requestingProfessionalId"] = associate,
            ["originatingProfessionalId"] = associate,
            ["reviewerProfessionalId"] = reviewer,
            ["officeId"] = sp,
            ["practiceAreaId"] = labour,
            ["practiceSubareaId"] = labourAdvice,
        };
        var edited = await JsonAsync(await api.PutAsJsonAsync($"/api/matters/{first["id"]}", edit, ct), ct);

        // PUT: a reference field left out keeps its saved value; an explicit null clears it (docs/specs/pilot-fields.md §2).
        var partial = new JsonObject
        {
            ["version"] = (int)edited["version"]!,
            ["title"] = "Reclamação Fictícia (editada)",
            ["openedOn"] = (string)loaded["openedOn"]!,
            ["confidential"] = false,
            ["officeId"] = null,
        };
        var kept = await JsonAsync(await api.PutAsJsonAsync($"/api/matters/{first["id"]}", partial, ct), ct);
        Assert.Equal(("AFS", "RFR", "Trabalhista"), ((string)kept["responsiblePartner"]!["initials"]!, (string)kept["reviewerProfessional"]!["initials"]!,
            (string)kept["practiceArea"]!["name"]!));
        Assert.Null(kept["office"]);

        // The partner flag is this month's: a Professional who becomes a partner only from next month can't be chosen yet.
        var future = await ProfessionalAsync(api, category, "FFS", "Fábio Fictício Sócio", "52998224725", partner: false, reviewer: false, ct);
        var futureRow = await JsonAsync(await api.GetAsync($"/api/professionals/{future}", ct), ct);
        var nextMonth = FirmClock.Today().AddMonths(1);
        await JsonAsync(await api.PutAsJsonAsync($"/api/professionals/{future}", new
        {
            version = (int)futureRow["version"]!,
            initials = "FFS",
            startedOn = "2020-01-02",
            reviewer = false,
            period = new { officeId = await StaffReferences.OfficeAsync(api), practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = category, partner = true, dailyHours = 8m, effectiveFrom = $"{nextMonth:yyyy-MM}-01" },
        }, ct), ct);
        Assert.Equal("responsiblePartnerId:professional-not-partner",
            await ProblemAsync(await api.PostAsJsonAsync("/api/clients", ClientBody("12345678000195", future, null), ct), ct));

        // Lists filter by every field; the Reference List fields sort by the entry's name; the Professional fields don't sort.
        var byPartner = await JsonAsync(await api.GetAsync($"/api/clients?f=responsiblePartnerId:in:{partner}", ct), ct);
        Assert.Equal([(string)acme["id"]!], byPartner["items"]!.AsArray().Select(c => (string)c!["id"]!));
        Assert.Equal("AFS", (string)byPartner["items"]![0]!["responsiblePartner"]!["initials"]!);
        Assert.Equal("Grupo Fictício", (string)byPartner["items"]![0]!["clientGroup"]!["name"]!);
        Assert.Equal([(string)other["id"]!], (await JsonAsync(await api.GetAsync("/api/clients?f=clientGroupId:empty", ct), ct))["items"]!.AsArray().Select(c => (string)c!["id"]!));
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetAsync("/api/clients?sort=responsiblePartnerId", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/clients?sort=-clientGroupId", ct)).StatusCode);

        var byOffice = await JsonAsync(await api.GetAsync("/api/matters?sort=officeId", ct), ct);
        // Rio first; the edited Matter's office was cleared above, so both without one come last (in id order, which differs by provider).
        var officeOrder = byOffice["items"]!.AsArray().Select(m => (string)m!["title"]!).ToList();
        Assert.Equal("Parecer Fictício", officeOrder[0]);
        Assert.Equal(["Reclamação Fictícia (editada)", "Sem Unidade"], officeOrder.Skip(1).Order(StringComparer.Ordinal));
        var byReviewer = await JsonAsync(await api.GetAsync($"/api/matters?f=reviewerProfessionalId:in:{reviewer}&f=practiceSubareaId:notEmpty", ct), ct);
        Assert.Equal(["RFR"], byReviewer["items"]!.AsArray().Select(m => (string)m!["reviewerProfessional"]!["initials"]!));
        Assert.Equal(2, (int)(await JsonAsync(await api.GetAsync($"/api/matters?f=practiceAreaId:in:{labour},{tax}", ct), ct))["total"]!);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetAsync("/api/matters?sort=reviewerProfessionalId", ct)).StatusCode);

        // The export carries codes and names.
        var clientsCsv = await api.ExportStringAsync("clients", $"f=responsiblePartnerId:in:{partner}", ct);
        Assert.Contains(ExportClient.H("responsible_partner_initials"), clientsCsv, StringComparison.Ordinal);
        Assert.Contains("AFS", clientsCsv, StringComparison.Ordinal);
        Assert.Contains("Grupo Fictício", clientsCsv, StringComparison.Ordinal);
        var mattersCsv = await api.ExportStringAsync("matters", "sort=officeId", ct);
        Assert.Contains(ExportClient.H("office_code"), mattersCsv, StringComparison.Ordinal);
        Assert.Contains("RFR", mattersCsv, StringComparison.Ordinal);
        Assert.Contains("Consultivo", mattersCsv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_Professional_Period_keeps_its_Office_and_Practice_Group_and_the_list_filters_and_sorts_by_them()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("pilot_prof", "Synthetic Firm pilot_prof", ct);
        }

        var api = factory.CreateClient().As("ana.admin", "pilot_prof", "tenant-admin", "user");
        var category = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var sp = await EntryAsync(api, "offices", new { code = "SP", name = "São Paulo" }, ct);
        var rj = await EntryAsync(api, "offices", new { code = "RJ", name = "Rio de Janeiro" }, ct);
        var closed = await EntryAsync(api, "offices", new { name = "Fechada", active = false }, ct);
        var tax = await EntryAsync(api, "practice-groups", new { code = "TRIB", name = "Tributário" }, ct);

        async Task<JsonObject> CreateAsync(string initials, string name, string cpf, string? office, string? group) =>
            await JsonAsync(await api.PostAsJsonAsync("/api/professionals", new
            {
                personId = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = cpf }, ct), ct, HttpStatusCode.Created))["id"]!,
                initials,
                startedOn = "2024-01-02",
                period = new { categoryId = category, partner = false, dailyHours = 8m, officeId = office, practiceGroupId = group },
            }, ct), ct, HttpStatusCode.Created);

        var refused = await api.PostAsJsonAsync("/api/professionals", new
        {
            personId = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Zé Fictício", taxId = "13579246828" }, ct), ct, HttpStatusCode.Created))["id"]!,
            initials = "ZF",
            startedOn = "2024-01-02",
            period = new { practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = category, partner = false, dailyHours = 8m, officeId = closed },
        }, ct);
        Assert.Equal("period.officeId:entry-inactive", await ProblemAsync(refused, ct));

        var ana = await CreateAsync("AFS", "Ana Fictícia Sócia", "11144477735", sp, tax);
        Assert.Equal(("SP", "Tributário"), ((string)ana["current"]!["office"]!["code"]!, (string)ana["current"]!["practiceGroup"]!["name"]!));
        await CreateAsync("BFA", "Bia Fictícia Associada", "39053344705", rj, tax);
        // Every Professional Period has an Office and a Practice Group (owner, 2026-12-01; ADR-0054 §4).
        var noOffice = await api.PostAsJsonAsync("/api/professionals", new
        {
            personId = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Caio Fictício Associado", taxId = "24681357928" }, ct), ct, HttpStatusCode.Created))["id"]!,
            initials = "CFA",
            startedOn = "2024-01-02",
            period = new { categoryId = category, partner = false, dailyHours = 8m },
        }, ct);
        Assert.Equal("period.officeId:required", await ProblemAsync(noOffice, ct));

        var byOffice = await JsonAsync(await api.GetAsync("/api/professionals?sort=officeId", ct), ct);
        Assert.Equal(["BFA", "AFS"], byOffice["items"]!.AsArray().Select(p => (string)p!["initials"]!)); // Rio, São Paulo
        var inTax = await JsonAsync(await api.GetAsync($"/api/professionals?f=practiceGroupId:in:{tax}", ct), ct);
        Assert.Equal(["AFS", "BFA"], inTax["items"]!.AsArray().Select(p => (string)p!["initials"]!));
        Assert.Equal(0, (int)(await JsonAsync(await api.GetAsync("/api/professionals?f=officeId:empty", ct), ct))["total"]!);
        var csv = await api.ExportStringAsync("professionals", "sort=officeId", ct);
        Assert.Contains(ExportClient.H("office_code"), csv, StringComparison.Ordinal);
        Assert.Contains("Tributário", csv, StringComparison.Ordinal);

        // A move to another office from a month on keeps the earlier months' office (ADR-0033).
        var edit = new
        {
            version = (int)ana["version"]!,
            initials = "AFS",
            startedOn = "2024-01-02",
            reviewer = false,
            period = new { categoryId = category, partner = false, dailyHours = 8m, officeId = rj, practiceGroupId = tax, effectiveFrom = "2025-03-01" },
        };
        var moved = await JsonAsync(await api.PutAsJsonAsync($"/api/professionals/{ana["id"]}", edit, ct), ct);
        Assert.Equal(["SP", "RJ"], moved["periods"]!.AsArray().Select(p => (string)p!["office"]!["code"]!));
    }

    private static async Task<string> ProfessionalAsync(
        HttpClient api, string category, string initials, string name, string cpf, bool partner, bool reviewer, CancellationToken ct)
    {
        var person = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = cpf }, ct), ct, HttpStatusCode.Created))["id"]!;
        var professional = await JsonAsync(await api.PostAsJsonAsync("/api/professionals", new
        {
            personId = person,
            initials,
            reviewer,
            startedOn = "2020-01-02",
            period = new { officeId = await StaffReferences.OfficeAsync(api), practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = category, partner, dailyHours = 8m },
        }, ct), ct, HttpStatusCode.Created);
        return (string)professional["id"]!;
    }

    private static async Task<string> EntryAsync(HttpClient api, string list, object body, CancellationToken ct) =>
        (string)(await JsonAsync(await api.PostAsJsonAsync($"/api/reference-lists/{list}", body, ct), ct, HttpStatusCode.Created))["id"]!;

    private static async Task<string> ProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        var problem = JsonNode.Parse(body)!["problems"]![0]!;
        return $"{problem["path"]}:{problem["code"]}";
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}

internal static class JsonSerializerExtensions
{
    public static JsonObject ToJsonObject(object value) => System.Text.Json.JsonSerializer.SerializeToNode(value)!.AsObject();
}
