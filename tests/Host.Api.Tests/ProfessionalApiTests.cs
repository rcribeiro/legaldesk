using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Professionals and Categories (docs/specs/professionals.md, ADR-0033). Synthetic data only.</summary>
public sealed class ProfessionalApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Categories_are_a_Tenant_Admin_list_with_unique_codes()
    {
        var (factory, admin, lawyer) = await StartAsync("prof_categories");
        await using var _ = factory;
        var ct = TestContext.Current.CancellationToken;

        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/professional-categories", new { code = "SOC", name = "Sócio" }, ct)).StatusCode);
        var partner = await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "SOC", name = "Sócio" }, ct), ct, HttpStatusCode.Created);
        Assert.True((bool)partner["active"]!);

        var duplicate = await admin.PostAsJsonAsync("/api/professional-categories", new { code = "soc", name = "Outro" }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, duplicate.StatusCode);
        Assert.Contains("duplicate-code", await duplicate.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Contains("required", await (await admin.PostAsJsonAsync("/api/professional-categories", new { code = "X" }, ct)).Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // Rename and deactivate, with the version read; a stale version is refused.
        var id = (string)partner["id"]!;
        var updated = await JsonAsync(await admin.PutAsJsonAsync($"/api/professional-categories/{id}", new { version = (int)partner["version"]!, code = "SOC", name = "Sócio(a)", active = false }, ct), ct);
        Assert.False((bool)updated["active"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/professional-categories/{id}", new { version = (int)partner["version"]!, code = "SOC", name = "X" }, ct)).StatusCode);

        // Any User reads the list (pickers), filtered by active.
        var all = await lawyer.GetFromJsonAsync<JsonArray>("/api/professional-categories", ct);
        Assert.Single(all!);
        Assert.Empty((await lawyer.GetFromJsonAsync<JsonArray>("/api/professional-categories?active=true", ct))!);
    }

    [Fact]
    public async Task A_Professional_is_a_role_of_an_individual_Person_with_monthly_periods_and_a_status_history()
    {
        var (factory, admin, lawyer) = await StartAsync("prof_main");
        await using var _ = factory;
        var ct = TestContext.Current.CancellationToken;
        var associate = await CategoryAsync(admin, "ASS", "Associado", ct);
        var senior = await CategoryAsync(admin, "SEN", "Associado sênior", ct);
        var retired = await CategoryAsync(admin, "OLD", "Categoria antiga", ct, active: false);

        // The Person first (Legal's API: any User), then the Professional (Tenant Admin).
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "X", taxId = "11144477735" }, ct)).StatusCode);
        var person = await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new
        {
            kind = "Individual",
            name = "Maria Fictícia Souza",
            taxId = "111.444.777-35",
            email = "maria@exemplo.invalid",
            phone = "+55 11 90000-0001",
            stateRegistration = "IE-123",
            municipalRegistration = "IM-456",
        }, ct), ct, HttpStatusCode.Created);
        var personId = (string)person["id"]!;
        var request = new
        {
            personId,
            initials = "MFS",
            displayName = "Maria",
            barNumber = "SP123456",
            startedOn = "2024-03-10",
            login = (string?)"Maria.Ficticia",
            period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = associate, partner = false, dailyHours = 8m },
        };
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/professionals", request, ct)).StatusCode);
        var professional = await JsonAsync(await admin.PostAsJsonAsync("/api/professionals", request, ct), ct, HttpStatusCode.Created);
        var id = (string)professional["id"]!;
        Assert.Equal("maria.ficticia", (string)professional["login"]!); // Keycloak user names are lower case
        Assert.Equal("Maria Fictícia Souza", (string)professional["person"]!["name"]!);
        Assert.Equal("2024-03-01", (string)professional["periods"]![0]!["startsOn"]!); // the first period starts in the start month
        Assert.Equal("ASS", (string)professional["current"]!["category"]!["code"]!);

        // The signed-in User's Professional; a User without one gets 404 (can't record time).
        var me = factory.CreateClient().As("maria.ficticia", "prof_main", "user");
        Assert.Equal(id, (string)(await me.GetFromJsonAsync<JsonObject>("/api/professionals/me", ct))!["id"]!);
        Assert.Equal(HttpStatusCode.NotFound, (await lawyer.GetAsync("/api/professionals/me", ct)).StatusCode);

        // The rules: a Person holds one Professional; initials and sign-in are unique; a company is not a Professional;
        // an inactive Category can't be chosen; hours per day stay within 0–24.
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/professionals", request with { initials = "XYZ", login = null }, ct), "already-professional", ct);
        var other = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "João Fictício", taxId = "39053344705" }, ct), ct, HttpStatusCode.Created))["id"]!;
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/professionals", request with { personId = other, initials = "mfs", login = null }, ct), "duplicate-initials", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/professionals", request with { personId = other, initials = "JF", login = "MARIA.FICTICIA" }, ct), "duplicate-login", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/professionals", request with { personId = other, initials = "JF", login = "joão fictício" }, ct), "invalid-login", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/professionals", request with { personId = other, initials = "JF", login = null, period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = retired, partner = false, dailyHours = 8m } }, ct), "category-inactive", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/professionals", request with { personId = other, initials = "JF", login = null, period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = associate, partner = false, dailyHours = 25m } }, ct), "invalid-daily-hours", ct);
        var company = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181" }, ct), ct, HttpStatusCode.Created))["id"]!;
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/professionals", request with { personId = company, initials = "EF", login = null }, ct), "person-not-individual", ct);

        // A promotion scheduled from next month adds a period; this month's values are unchanged.
        var nextMonth = DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(1);
        var nextMonthStart = new DateOnly(nextMonth.Year, nextMonth.Month, 1);
        var update = new
        {
            version = (int)professional["version"]!,
            initials = "MFS",
            displayName = "Maria",
            barNumber = "SP123456",
            reviewer = true,
            startedOn = "2024-03-10",
            login = (string?)"maria.ficticia",
            period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = senior, partner = false, dailyHours = 7.5m, effectiveFrom = (string?)nextMonthStart.ToString("yyyy-MM-dd") },
        };
        professional = await JsonAsync(await admin.PutAsJsonAsync($"/api/professionals/{id}", update, ct), ct);
        Assert.Equal(2, professional["periods"]!.AsArray().Count);
        Assert.Equal("ASS", (string)professional["current"]!["category"]!["code"]!);
        Assert.Equal(nextMonthStart.ToString("yyyy-MM-dd"), (string)professional["periods"]![1]!["startsOn"]!);
        Assert.Equal(7.5m, (decimal)professional["periods"]![1]!["dailyHours"]!);

        // Saving other fields without a period leaves every period alone, whatever month the screen showed.
        professional = await JsonAsync(await admin.PutAsJsonAsync($"/api/professionals/{id}", new
        {
            version = (int)professional["version"]!,
            initials = "MFS",
            displayName = "Maria S.",
            barNumber = "SP123456",
            reviewer = true,
            startedOn = "2024-03-10",
            login = "maria.ficticia",
        }, ct), ct);
        Assert.Equal(("Maria S.", 2), ((string)professional["displayName"]!, professional["periods"]!.AsArray().Count));

        // The scheduled month's own values, sent for that month, change nothing (the scheduled change isn't cancelled), and
        // this month's values sent for this month change nothing either.
        var (testOffice, testGroup) = (await StaffReferences.OfficeAsync(admin), await StaffReferences.PracticeGroupAsync(admin));
        foreach (var (values, month) in new[] { (new { officeId = testOffice, practiceGroupId = testGroup, categoryId = senior, partner = false, dailyHours = 7.5m, effectiveFrom = (string?)nextMonthStart.ToString("yyyy-MM-dd") }, "next"),
                                                (new { officeId = testOffice, practiceGroupId = testGroup, categoryId = associate, partner = false, dailyHours = 8m, effectiveFrom = (string?)null }, "this") })
        {
            professional = await JsonAsync(await admin.PutAsJsonAsync($"/api/professionals/{id}", update with { version = (int)professional["version"]!, period = values }, ct), ct);
            Assert.True(professional["periods"]!.AsArray().Count == 2, month);
        }

        // A correction from the start month replaces every later period; equal neighbours merge into one.
        professional = await JsonAsync(await admin.PutAsJsonAsync($"/api/professionals/{id}", update with
        {
            version = (int)professional["version"]!,
            period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = senior, partner = true, dailyHours = 8m, effectiveFrom = (string?)"2024-03-01" },
        }, ct), ct);
        var period = Assert.Single(professional["periods"]!.AsArray())!;
        Assert.Equal(("SEN", true), ((string)period["category"]!["code"]!, (bool)period["partner"]!));
        await AssertProblemAsync(admin.PutAsJsonAsync($"/api/professionals/{id}", update with
        {
            version = (int)professional["version"]!,
            period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = senior, partner = false, dailyHours = 8m, effectiveFrom = (string?)"2024-01-01" },
        }, ct), "before-start-date", ct);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/professionals/{id}", update, ct)).StatusCode); // stale version

        // Deactivating needs a reason and an end date not in the future; it goes to the history.
        await AssertProblemAsync(admin.PostAsJsonAsync($"/api/professionals/{id}/deactivate", new { reason = "" }, ct), "reason-required", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync($"/api/professionals/{id}/deactivate", new { reason = "Saiu", on = "2024-01-01" }, ct), "before-start-date", ct);
        professional = await JsonAsync(await admin.PostAsJsonAsync($"/api/professionals/{id}/deactivate", new { reason = "Deixou o escritório", on = "2026-10-31" }, ct), ct);
        Assert.Equal(("Inactive", "2026-10-31"), ((string)professional["status"]!, (string)professional["leftOn"]!));
        await AssertProblemAsync(admin.PostAsJsonAsync($"/api/professionals/{id}/deactivate", new { reason = "De novo" }, ct), "already-inactive", ct);

        // The list: status tabs with counts, Category and partner filters, search by name, initials or CPF.
        var second = await JsonAsync(await admin.PostAsJsonAsync("/api/professionals", request with { personId = other, initials = "JF", login = null }, ct), ct, HttpStatusCode.Created);
        var page = (await lawyer.GetFromJsonAsync<JsonObject>("/api/professionals?status=Active", ct))!;
        Assert.Equal((1, 1, 2), ((int)page["counts"]!["active"]!, (int)page["counts"]!["inactive"]!, (int)page["counts"]!["all"]!));
        Assert.Equal("JF", (string)page["items"]![0]!["initials"]!);
        Assert.Equal(1, (int)(await lawyer.GetFromJsonAsync<JsonObject>($"/api/professionals?categoryId={senior}", ct))!["total"]!);
        Assert.Equal(1, (int)(await lawyer.GetFromJsonAsync<JsonObject>("/api/professionals?partner=true", ct))!["total"]!);
        Assert.Equal("MFS", (string)(await lawyer.GetFromJsonAsync<JsonObject>("/api/professionals?search=ficticia%20souza", ct))!["items"]![0]!["initials"]!);
        Assert.Equal("JF", (string)(await admin.GetFromJsonAsync<JsonObject>("/api/professionals?search=390533", ct))!["items"]![0]!["initials"]!);
        // The CPF is shown and searched by Tenant Admins only (LGPD): for other Users a CPF prefix finds nothing, and it is hidden.
        Assert.Equal(0, (int)(await lawyer.GetFromJsonAsync<JsonObject>("/api/professionals?search=390533", ct))!["total"]!);
        Assert.Null((string?)(await lawyer.GetFromJsonAsync<JsonObject>($"/api/professionals/{id}", ct))!["person"]!["taxId"]);
        Assert.Equal("11144477735", (string)(await admin.GetFromJsonAsync<JsonObject>($"/api/professionals/{id}", ct))!["person"]!["taxId"]!);
        Assert.Equal("11144477735", (string)(await me.GetFromJsonAsync<JsonObject>("/api/professionals/me", ct))!["person"]!["taxId"]!); // one's own
        Assert.Equal(1, (int)(await lawyer.GetFromJsonAsync<JsonObject>("/api/professionals?search=mfs", ct))!["total"]!);

        // Reactivating needs a reason, clears the end date, and both changes are in the history.
        professional = await JsonAsync(await admin.PostAsJsonAsync($"/api/professionals/{id}/reactivate", new { reason = "Voltou" }, ct), ct);
        Assert.Equal(("Active", null), ((string)professional["status"]!, (string?)professional["leftOn"]));
        var history = (await lawyer.GetFromJsonAsync<JsonArray>($"/api/professionals/{id}/history", ct))!;
        Assert.Equal(["Reactivated", "Deactivated"], history.Select(h => (string)h!["kind"]!));
        Assert.Equal("ana.admin", (string)history[0]!["changedBy"]!);

        // The Person's name, CPF and e-mail are edited through Legal by a Tenant Admin; every other field is kept.
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync($"/api/persons/{personId}", ct)).StatusCode);
        person = (await admin.GetFromJsonAsync<JsonObject>($"/api/persons/{personId}", ct))!;
        var identity = new { version = (int)person["version"]!, name = "Maria Fictícia Souza Lima", taxId = "11144477735", email = "maria@exemplo.invalid" };
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PutAsJsonAsync($"/api/persons/{personId}/identity", identity, ct)).StatusCode);
        person = await JsonAsync(await admin.PutAsJsonAsync($"/api/persons/{personId}/identity", identity, ct), ct);
        Assert.Equal(("Individual", "+55 11 90000-0001", "IE-123", "IM-456"),
            ((string)person["kind"]!, (string)person["phone"]!, (string)person["stateRegistration"]!, (string)person["municipalRegistration"]!));
        Assert.Equal("Maria Fictícia Souza Lima", (string)(await lawyer.GetFromJsonAsync<JsonObject>($"/api/professionals/{id}", ct))!["person"]!["name"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/persons/{personId}/identity", identity, ct)).StatusCode); // stale version

        // A Client's Person is edited on the Client screen, where the Client's rules apply.
        var client = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new { person = new { kind = "Company", name = "Cliente Fictício Ltda", taxId = "44555666000181" } }, ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(admin.PutAsJsonAsync($"/api/persons/{client["person"]!["id"]}/identity",
            new { version = (int)client["person"]!["version"]!, name = "Outro Nome", taxId = "44555666000181", email = (string?)null }, ct), "person-is-client", ct);

        // Status changes check the version when it is sent.
        var stale = (int)(await admin.GetFromJsonAsync<JsonObject>($"/api/professionals/{second["id"]}", ct))!["version"]! - 1;
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/professionals/{second["id"]}/deactivate", new { reason = "Saiu", version = stale }, ct)).StatusCode);
    }

    [Fact]
    public async Task Merging_Persons_moves_their_Professionals_to_the_kept_Person_and_flags_the_duplicate()
    {
        var (factory, admin, lawyer) = await StartAsync("prof_merge");
        await using var _ = factory;
        var ct = TestContext.Current.CancellationToken;
        const string cpf = "98765432100";
        var category = await CategoryAsync(admin, "EST", "Estagiário", ct);
        var kept = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Ana Fictícia", taxId = cpf }, ct), ct, HttpStatusCode.Created))["id"]!;

        // A migrated duplicate Person with the same CPF, also a Professional (two legacy rows for one person).
        Guid duplicate;
        await using (var scope = factory.Services.CreateTenantScope("prof_merge"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var person = Person.Create(new PersonData(PersonKind.Individual, "ANA FICTICIA", TaxId: cpf), "migration", DateTimeOffset.UtcNow);
            db.Persons.Add(person);
            await db.SaveChangesAsync(ct);
            duplicate = person.Id;
        }

        var first = await JsonAsync(await admin.PostAsJsonAsync("/api/professionals", new { personId = kept, initials = "AF", startedOn = "2025-01-02", period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 6m } }, ct), ct, HttpStatusCode.Created);
        var second = await JsonAsync(await admin.PostAsJsonAsync("/api/professionals", new { personId = duplicate, initials = "AF2", startedOn = "2025-06-01", period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 6m } }, ct), ct, HttpStatusCode.Created);

        var merged = await admin.PostAsJsonAsync("/api/persons/merge", new { keepId = kept, mergeIds = new[] { duplicate }, person = new { kind = "Individual", name = "Ana Fictícia", taxId = cpf } }, ct);
        Assert.Equal(HttpStatusCode.OK, merged.StatusCode);

        var moved = (await lawyer.GetFromJsonAsync<JsonObject>($"/api/professionals/{second["id"]}", ct))!;
        Assert.Equal(kept, (string)moved["personId"]!);
        Assert.Equal("Ana Fictícia", (string)moved["person"]!["name"]!);
        await using (var scope = factory.Services.CreateTenantScope("prof_merge"))
        {
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            Assert.Equal(2, await db.Professionals.CountAsync(p => p.PersonId == Guid.Parse(kept), ct));
            var issues = await scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                .Where(i => i.Entity == "professional" && i.Code == "shared-person" && i.Status == Platform.DataIssues.Contracts.DataIssueStatus.Open).ToListAsync(ct);
            Assert.Equal(2, issues.Count);
            Assert.Equal(1, (await db.Professionals.AsNoTracking().SingleAsync(p => p.Initials == "AF2", ct)).OpenDataIssues); // for "Com pendências"
        }

        Assert.Equal(1, (int)(await lawyer.GetFromJsonAsync<JsonObject>("/api/professionals?withIssues=true&search=AF2", ct))!["total"]!);

        // Deactivating the extra one leaves one active Professional for the Person: the issues resolve.
        await JsonAsync(await admin.PostAsJsonAsync($"/api/professionals/{second["id"]}/deactivate", new { reason = "Cadastro duplicado" }, ct), ct);
        Assert.Equal(0, (int)(await lawyer.GetFromJsonAsync<JsonObject>("/api/professionals?withIssues=true", ct))!["total"]!);
        Assert.NotNull(first);

        // Merging in a Person whose Professional is inactive moves it, but flags nothing: only one stays active.
        var third = await PersonWithProfessionalAsync(factory, admin, "prof_merge", cpf, "AF3", category, ct);
        await JsonAsync(await admin.PostAsJsonAsync($"/api/professionals/{third.ProfessionalId}/deactivate", new { reason = "Saiu" }, ct), ct);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/persons/merge",
            new { keepId = kept, mergeIds = new[] { third.PersonId }, person = new { kind = "Individual", name = "Ana Fictícia", taxId = cpf } }, ct)).StatusCode);
        Assert.Equal(kept, (string)(await lawyer.GetFromJsonAsync<JsonObject>($"/api/professionals/{third.ProfessionalId}", ct))!["personId"]!);
        Assert.Equal(0, (int)(await lawyer.GetFromJsonAsync<JsonObject>("/api/professionals?withIssues=true", ct))!["total"]!);

        // A Professional left on a merged Person (the merge handler failed after Legal committed) is repaired when read.
        var stranded = await PersonWithProfessionalAsync(factory, admin, "prof_merge", cpf, "AF4", category, ct);
        await using (var scope = factory.Services.CreateTenantScope("prof_merge"))
        {
            var keptId = Guid.Parse(kept);
            await scope.ServiceProvider.GetRequiredService<LegalDbContext>().Persons.Where(p => p.Id == stranded.PersonId)
                .ExecuteUpdateAsync(u => u.SetProperty(p => p.MergedIntoId, keptId), ct);
        }

        Assert.Equal(kept, (string)(await lawyer.GetFromJsonAsync<JsonObject>($"/api/professionals/{stranded.ProfessionalId}", ct))!["personId"]!);
        await using (var scope = factory.Services.CreateTenantScope("prof_merge"))
        {
            Assert.Equal(Guid.Parse(kept), (await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().Professionals.AsNoTracking()
                .SingleAsync(p => p.Initials == "AF4", ct)).PersonId);
        }
    }

    /// <summary>A migrated-style duplicate Person (same CPF, written directly) and a Professional for it.</summary>
    private static async Task<(Guid PersonId, string ProfessionalId)> PersonWithProfessionalAsync(
        ApiFactory factory, HttpClient admin, string tenant, string cpf, string initials, string category, CancellationToken ct)
    {
        Guid personId;
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var person = Person.Create(new PersonData(PersonKind.Individual, $"ANA FICTICIA {initials}", TaxId: cpf), "migration", DateTimeOffset.UtcNow);
            db.Persons.Add(person);
            await db.SaveChangesAsync(ct);
            personId = person.Id;
        }

        var professional = await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
            new { personId, initials, startedOn = "2025-01-02", period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 6m } }, ct), ct, HttpStatusCode.Created);
        return (personId, (string)professional["id"]!);
    }

    private async Task<(ApiFactory Factory, HttpClient Admin, HttpClient Lawyer)> StartAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", TestContext.Current.CancellationToken);
        }

        return (factory, factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), factory.CreateClient().As("bruno.lawyer", tenant, "user"));
    }

    private static async Task<string> CategoryAsync(HttpClient admin, string code, string name, CancellationToken ct, bool active = true)
    {
        var created = await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code, name, active }, ct), ct, HttpStatusCode.Created);
        return (string)created["id"]!;
    }

    [Fact]
    public async Task A_migrated_Professional_without_an_Office_is_asked_for_it_and_its_past_periods_are_corrected_until_the_issue_resolves()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("prof_fix", "Synthetic Firm prof_fix", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", "prof_fix", "tenant-admin", "user");
        var (office, group) = (await StaffReferences.OfficeAsync(admin), await StaffReferences.PracticeGroupAsync(admin));
        var category = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var senior = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "SEN", name = "Sênior" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var person = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Rita Fictícia", taxId = "39053344705" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var created = await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials = "RF", startedOn = "2023-01-02", period = new { officeId = office, practiceGroupId = group, categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created);
        var id = (string)created["id"]!;
        // A second period from 2024 (another Category), then both made as a migration leaves them: no Office, no group.
        await JsonAsync(await admin.PutAsJsonAsync($"/api/professionals/{id}", new
        {
            version = (int)created["version"]!,
            initials = "RF",
            startedOn = "2023-01-02",
            reviewer = false,
            period = new { officeId = office, practiceGroupId = group, categoryId = senior, partner = false, dailyHours = 8m, effectiveFrom = "2024-01-01" },
        }, ct), ct);
        await using (var legacy = factory.Services.CreateTenantScope("prof_fix"))
        {
            await legacy.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().Database
                .ExecuteSqlAsync($"UPDATE professional_period SET office_id = NULL, practice_group_id = NULL WHERE professional_id = {Guid.Parse(id)}", ct);
            var issues = legacy.ServiceProvider.GetRequiredService<LegalDesk.Platform.DataIssues.Contracts.IDataIssues>();
            foreach (var code in new[] { "office-missing", "practice-group-missing" })
            {
                await issues.RaiseMigrationIssueAsync(new("professional", Guid.Parse(id), code, "prof-x", "current; 2023-01"), ct);
            }
        }

        async Task<string[]> OpenAsync()
        {
            await using var scope = factory.Services.CreateTenantScope("prof_fix");
            return (await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.DataIssues.Contracts.IDataIssues>().ForRecordAsync("professional", Guid.Parse(id), ct))
                .Where(i => i.Status == LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Open).Select(i => i.Code).Order(StringComparer.Ordinal).ToArray();
        }

        // Saving only the nickname is refused: the current period needs its Office and Practice Group.
        var row = await JsonAsync(await admin.GetAsync($"/api/professionals/{id}", ct), ct);
        var nickname = new { version = (int)row["version"]!, initials = "RF", displayName = "Rita", startedOn = "2023-01-02", reviewer = false };
        await AssertProblemAsync(admin.PutAsJsonAsync($"/api/professionals/{id}", nickname, ct), "required", ct);

        // Given for this month on, the save works, but the earlier months still lack them: the issues stay open.
        row = await JsonAsync(await admin.PutAsJsonAsync($"/api/professionals/{id}", new
        {
            version = (int)row["version"]!,
            initials = "RF",
            displayName = "Rita",
            startedOn = "2023-01-02",
            reviewer = false,
            period = new { officeId = office, practiceGroupId = group, categoryId = senior, partner = false, dailyHours = 8m },
        }, ct), ct);
        Assert.Equal(["office-missing", "practice-group-missing"], await OpenAsync());

        // "Corrigir período" fills each past period without touching its Category or the later ones; then the issues resolve.
        foreach (var period in row["periods"]!.AsArray().Where(p => p!["office"] is null))
        {
            await AssertProblemAsync(admin.PostAsJsonAsync($"/api/professionals/{id}/periods/{(string)period!["id"]!}/correct",
                new { version = (int)row["version"]!, officeId = office, practiceGroupId = group, reason = " " }, ct), "reason-required", ct);
            row = await JsonAsync(await admin.PostAsJsonAsync($"/api/professionals/{id}/periods/{(string)period["id"]!}/correct",
                new { version = (int)row["version"]!, officeId = office, practiceGroupId = group, reason = "Unidade da época" }, ct), ct);
            Assert.Equal((string)period["category"]!["code"]!, (string)row["periods"]!.AsArray().Single(p => (string)p!["id"]! == (string)period["id"]!)!["category"]!["code"]!);
        }

        Assert.All(row["periods"]!.AsArray(), p => Assert.Equal(office, (string)p!["office"]!["id"]!));
        Assert.Empty(await OpenAsync());
        var history = (await admin.GetFromJsonAsync<JsonArray>($"/api/professionals/{id}/history", ct))!;
        Assert.Contains(history, h => (string)h!["kind"]! == "PeriodCorrected" && ((string)h["reason"]!).EndsWith("Unidade da época", StringComparison.Ordinal));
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
