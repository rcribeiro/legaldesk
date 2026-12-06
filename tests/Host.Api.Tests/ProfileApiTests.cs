using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LegalDesk.Platform.Identity.Application;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Profiles, Permissions, Users' Profiles and the Active Profile (ADR-0036). Synthetic Users only.</summary>
public sealed class ProfileApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Every_Tenant_starts_with_the_built_in_Profiles_and_Users_without_one_get_the_default()
    {
        var (factory, admin, lawyer) = await StartAsync("acc_builtin");
        await using var _ = factory;
        var ct = TestContext.Current.CancellationToken;

        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        Assert.Equal(
            ["administrator", "billing-admin", "billing-clerk", "coordinator", "finance-admin", "lawyer", "paralegal", "partner", "practice-group-leader", "read-only", "secretary", "trainee"],
            profiles.Select(p => (string)p!["builtInKey"]!).Order(StringComparer.Ordinal));
        var administrator = profiles.Single(p => (string)p!["builtInKey"]! == BuiltInProfiles.Administrator)!;
        Assert.True((bool)administrator["locked"]!);
        Assert.Equal(Permissions.All.Count, administrator["permissions"]!.AsArray().Count);
        Assert.Equal("lawyer", (string)profiles.Single(p => (bool)p!["isDefault"]!)!["builtInKey"]!);
        var billing = profiles.Single(p => (string)p!["builtInKey"]! == BuiltInProfiles.BillingClerk)!;
        Assert.Contains(Permissions.TimeEntriesClosedMatter, billing["permissions"]!.AsArray().Select(p => (string)p!));
        Assert.Contains(Permissions.IndicatorsManage, billing["permissions"]!.AsArray().Select(p => (string)p!)); // currencies, rates and indices (billing-methods-m3b.md §3.5)
        // Edit Total (prebill-review.md §3.13): the Faturista lowers totals only; the Sócio revisor lowers and raises.
        Assert.Contains(Permissions.PrebillsLowerTotal, billing["permissions"]!.AsArray().Select(p => (string)p!));
        Assert.DoesNotContain(Permissions.PrebillsRaiseTotal, billing["permissions"]!.AsArray().Select(p => (string)p!));

        // The billing registries' Profile keeps Clients, Matters and Fee Types and sees everyone's time (time-review-by-matter.md §3.10)
        // but never records or reviews it; the finance one waits for Finance (ADR-0036 §10).
        var billingAdmin = profiles.Single(p => (string)p!["builtInKey"]! == BuiltInProfiles.BillingAdmin)!;
        Assert.Equal("Administrador de faturamento", (string)billingAdmin["name"]!);
        Assert.Equal(
            [Permissions.ActivityTypesManage, Permissions.BillingArrangementsEdit, Permissions.BillingArrangementsFeeTypes, Permissions.BillingArrangementsView, Permissions.BillingIssuesView, Permissions.BillingViewAmounts, Permissions.ClientsEdit, Permissions.ClientsExportContacts, Permissions.ClientsExportTaxIds, Permissions.DraftInvoicesApprove, Permissions.DraftInvoicesCancel, Permissions.DraftInvoicesIssue, Permissions.EbillingManage, Permissions.IndicatorsManage, Permissions.InvoiceSeriesManage, Permissions.InvoicesCancel, Permissions.InvoicesIssue, Permissions.InvoicesIssueUnapproved, Permissions.InvoicesReissue, Permissions.InvoicesView, Permissions.MattersEdit, Permissions.PersonsMerge, Permissions.PersonsViewTaxIds, Permissions.PrebillBatchesRun, Permissions.PrebillsCancel, Permissions.PrebillsDelegate, Permissions.PrebillsForward, Permissions.PrebillsLowerTotal, Permissions.PrebillsRaiseTotal, Permissions.PrebillsRecall, Permissions.PrebillsReviewEdit, Permissions.PrebillsView, Permissions.RatesEdit, Permissions.RatesView, Permissions.TimeEntriesBillingReview, Permissions.TimeEntriesChangeActivityType, Permissions.TimeEntriesEditBillableTime, Permissions.TimeEntriesEditDay, Permissions.TimeEntriesEditNarrative, Permissions.TimeEntriesEditProductiveTime, Permissions.TimeEntriesRecordOnReview, Permissions.TimeEntriesSetBillable, Permissions.TimeEntriesTransfer, Permissions.TimeEntriesViewAll, Permissions.TimeEntriesViewBilling],
            billingAdmin["permissions"]!.AsArray().Select(p => (string)p!).Order(StringComparer.Ordinal));
        // billing-arrangements.view (access-by-permission.md §3.2): the billing and finance Profiles and the reviewing partner only.
        string[] PermissionsOf(string key) => profiles.Single(p => (string)p!["builtInKey"]! == key)!["permissions"]!.AsArray().Select(p => (string)p!).ToArray();
        Assert.All([BuiltInProfiles.Partner, BuiltInProfiles.BillingClerk, BuiltInProfiles.BillingAdmin, BuiltInProfiles.FinanceAdmin],
            key => Assert.Contains(Permissions.BillingArrangementsView, PermissionsOf(key)));
        Assert.All([BuiltInProfiles.Lawyer, BuiltInProfiles.Paralegal, BuiltInProfiles.Trainee, BuiltInProfiles.Secretary, BuiltInProfiles.ReadOnly],
            key => Assert.DoesNotContain(Permissions.BillingArrangementsView, PermissionsOf(key)));
        var financeAdmin = profiles.Single(p => (string)p!["builtInKey"]! == BuiltInProfiles.FinanceAdmin)!;
        Assert.Equal("Administrador financeiro", (string)financeAdmin["name"]!);
        Assert.Equal([Permissions.BillingArrangementsView, Permissions.BillingViewAmounts, Permissions.ClientsExportTaxIds, Permissions.IndicatorsManage, Permissions.InvoicesView, Permissions.PersonsViewTaxIds, Permissions.PrebillsView], financeAdmin["permissions"]!.AsArray().Select(p => (string)p!).Order(StringComparer.Ordinal)); // amounts, no rates (rates spec §3)

        // The Keycloak tenant-admin realm role always holds the Administrator Profile (the bootstrap), active by default.
        var mine = (await admin.GetFromJsonAsync<JsonObject>("/api/me/access", ct))!;
        Assert.Equal("administrator", (string)mine["activeProfile"]!["builtInKey"]!);
        Assert.Contains(Permissions.ProfilesManage, mine["permissions"]!.AsArray().Select(p => (string)p!));

        // A User nobody gave a Profile gets the default one: what every User could do before Profiles existed.
        var theirs = (await lawyer.GetFromJsonAsync<JsonObject>("/api/me/access", ct))!;
        Assert.True((bool)theirs["defaultOnly"]!);
        Assert.Equal("lawyer", (string)theirs["activeProfile"]!["builtInKey"]!);
        Assert.Equal([Permissions.TimeEntriesRecord], theirs["permissions"]!.AsArray().Select(p => (string)p!));
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/clients", new { }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/matters", new { }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync("/api/access/profiles", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync("/api/data-issues", ct)).StatusCode);

        // Signing in made them known: the Tenant Admin finds them in the Users list.
        var users = (await admin.GetFromJsonAsync<JsonObject>("/api/access/users?search=bruno", ct))!;
        Assert.Equal("bruno.lawyer", (string)users["items"]![0]!["login"]!);
    }

    [Fact]
    public async Task By_default_only_the_billing_Profiles_register_Clients_and_Matters_and_set_billable_and_the_history_says_so()
    {
        var (factory, admin, _) = await StartAsync("acc_registers");
        await using var _f = factory;
        var ct = TestContext.Current.CancellationToken;

        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        ISet<string> Granted(string key) => profiles.Single(p => (string?)p!["builtInKey"] == key)!["permissions"]!.AsArray().Select(p => (string)p!).ToHashSet();
        foreach (var key in new[] { "billing-admin", "billing-clerk" })
        {
            Assert.Superset(new HashSet<string> { Permissions.ClientsEdit, Permissions.MattersEdit, Permissions.TimeEntriesSetBillable }, Granted(key));
        }

        foreach (var key in new[] { "partner", "lawyer", "paralegal", "trainee", "secretary", "read-only", "finance-admin" })
        {
            Assert.DoesNotContain(Permissions.ClientsEdit, Granted(key));
            Assert.DoesNotContain(Permissions.MattersEdit, Granted(key));
        }

        Assert.Contains(Permissions.TimeEntriesSetBillable, Granted("partner"));
        foreach (var key in new[] { "lawyer", "paralegal", "trainee", "secretary", "read-only", "finance-admin" })
        {
            Assert.DoesNotContain(Permissions.TimeEntriesSetBillable, Granted(key));
        }

        // Descriptions say what the Profiles now do; versions moved, so an edit opened before the release can't overwrite it.
        var lawyerProfile = profiles.Single(p => (string?)p!["builtInKey"] == "lawyer")!;
        Assert.StartsWith("Lança as próprias horas", (string)lawyerProfile["description"]!, StringComparison.Ordinal);
        Assert.Equal(1, (int)lawyerProfile["version"]!);
        Assert.StartsWith("Cadastra clientes e casos", (string)profiles.Single(p => (string?)p!["builtInKey"] == "billing-clerk")!["description"]!, StringComparison.Ordinal);

        // The Profiles history records each change, by "system".
        var history = (await admin.GetFromJsonAsync<JsonObject>("/api/access/changes?pageSize=100", ct))!["items"]!.AsArray();
        Assert.Contains(history, h => (string)h!["changedBy"]! == "system" && (string?)h["profileName"] == "Sócio revisor"
            && (string?)h["detail"] == "-clients.edit -matters.edit +time-entries.set-billable (description) (defaults-2026-11-30)");
        Assert.Contains(history, h => (string)h!["changedBy"]! == "system" && (string?)h["profileName"] == "Advogado" && (string?)h["detail"] == "-clients.edit -matters.edit (description) (defaults-2026-11-30)");
        Assert.Contains(history, h => (string)h!["changedBy"]! == "system" && (string?)h["profileName"] == "Faturista" && (string?)h["detail"] == "+time-entries.set-billable (description) (defaults-2026-11-30)");
        Assert.DoesNotContain(history, h => (string?)h!["profileName"] == "Estagiário"); // it never had them: nothing changed
    }

    [Fact]
    public async Task A_Tenant_Admin_creates_changes_and_deletes_Profiles_but_never_the_Administrator_and_every_change_is_recorded()
    {
        var (factory, admin, _) = await StartAsync("acc_crud");
        await using var _f = factory;
        var ct = TestContext.Current.CancellationToken;

        await AssertProblemAsync(admin.PostAsJsonAsync("/api/access/profiles", new { name = "Revisor", permissions = new[] { "no.such-permission" } }, ct), "unknown-permission", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/access/profiles", new { name = "advogado" }, ct), "duplicate-name", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/access/profiles", new { name = " " }, ct), "required", ct);

        var created = await JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles",
            new { name = "Revisor externo", description = "Só consulta horas", permissions = new[] { Permissions.TimeEntriesViewAll } }, ct), ct, HttpStatusCode.Created);
        var id = (string)created["id"]!;
        var changed = await JsonAsync(await admin.PutAsJsonAsync($"/api/access/profiles/{id}", new
        {
            version = (int)created["version"]!,
            name = "Revisor externo",
            isDefault = true,
            permissions = new[] { Permissions.TimeEntriesViewAll, Permissions.TimeEntriesClosedMatter },
        }, ct), ct);
        Assert.True((bool)changed["isDefault"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/access/profiles/{id}", new { version = (int)created["version"]!, name = "X" }, ct)).StatusCode);

        // One default per Tenant: the Lawyer Profile no longer is.
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        Assert.Equal([id], profiles.Where(p => (bool)p!["isDefault"]!).Select(p => (string)p!["id"]!));

        // The Administrator can't be changed or deleted.
        var administrator = profiles.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.Administrator)!;
        await AssertProblemAsync(admin.PutAsJsonAsync($"/api/access/profiles/{(string)administrator["id"]!}", new { version = (int)administrator["version"]!, name = "Chefe" }, ct), "profile-locked", ct);
        await AssertProblemAsync(admin.DeleteAsync($"/api/access/profiles/{(string)administrator["id"]!}?version={(int)administrator["version"]!}", ct), "profile-locked", ct);

        // The default can't be deleted or un-defaulted: Users without a Profile need one. Another one takes its place instead.
        await AssertProblemAsync(admin.PutAsJsonAsync($"/api/access/profiles/{id}", new { version = (int)changed["version"]!, name = "Revisor externo", isDefault = false, permissions = new[] { Permissions.TimeEntriesViewAll } }, ct), "default-required", ct);
        await AssertProblemAsync(admin.DeleteAsync($"/api/access/profiles/{id}?version={(int)changed["version"]!}", ct), "profile-is-default", ct);

        // A held Profile can't be deleted until nobody holds it.
        var held = await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/carla.revisora/profiles", new { profileIds = new[] { id } }, ct), ct);
        Assert.Equal("Revisor externo", (string)held["profiles"]![0]!["name"]!);
        var lawyerProfile = profiles.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.Lawyer)!;
        var lawyerAgain = await JsonAsync(await admin.PutAsJsonAsync($"/api/access/profiles/{(string)lawyerProfile["id"]!}", new
        {
            version = (int)lawyerProfile["version"]!,
            name = (string)lawyerProfile["name"]!,
            description = (string?)lawyerProfile["description"],
            isDefault = true,
            permissions = lawyerProfile["permissions"]!.AsArray().Select(x => (string)x!).ToArray(),
        }, ct), ct);
        Assert.True((bool)lawyerAgain["isDefault"]!);
        var current = await JsonAsync(await admin.GetAsync($"/api/access/profiles/{id}", ct), ct);
        Assert.False((bool)current["isDefault"]!);
        await AssertProblemAsync(admin.DeleteAsync($"/api/access/profiles/{id}?version={(int)current["version"]!}", ct), "profile-in-use", ct);
        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/carla.revisora/profiles", new { version = (int)held["version"]!, profileIds = Array.Empty<string>() }, ct), ct);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/access/profiles/{id}?version={(int)current["version"]!}", ct)).StatusCode);

        var history = (await admin.GetFromJsonAsync<JsonObject>("/api/access/changes", ct))!["items"]!.AsArray();
        Assert.Equal("ProfileDeleted", (string)history[0]!["kind"]!);
        Assert.Contains(history, h => (string?)h!["detail"] == "+time-entries.closed-matter (default)");
        Assert.Contains(history, h => (string?)h!["login"] == "carla.revisora" && (string?)h!["detail"] == "+Revisor externo");
        Assert.Contains(history, h => (string?)h!["login"] == "carla.revisora" && (string?)h!["detail"] == "-Revisor externo");
        // Besides the built-in Profiles' release changes (RegistersAndBillableDefaults, by "system"), every change is hers.
        Assert.All(history.Where(h => (string)h!["changedBy"]! != "system"), h => Assert.Equal("ana.admin", (string)h!["changedBy"]!));
    }

    [Fact]
    public async Task Nobody_raises_their_own_access_and_the_last_Administrator_stays()
    {
        var (factory, admin, _) = await StartAsync("acc_escalate");
        await using var _f = factory;
        var ct = TestContext.Current.CancellationToken;
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        string ProfileId(string key) => (string)profiles.Single(p => (string?)p!["builtInKey"] == key)!["id"]!;

        // The Administrator creates a Profile that manages profiles and gives it to Gil.
        var manager = await JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles", new { name = "Gestor de acesso", permissions = new[] { Permissions.ProfilesManage } }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/gil.gestor/profiles", new { profileIds = new[] { (string)manager["id"]! } }, ct), ct);
        var gil = factory.CreateClient().As("gil.gestor", "acc_escalate", "user");

        // Gil manages ordinary Profiles and Users...
        await JsonAsync(await gil.PutAsJsonAsync("/api/access/users/hugo.advogado/profiles", new { profileIds = new[] { ProfileId(BuiltInProfiles.Lawyer) } }, ct), ct);
        await JsonAsync(await gil.PostAsJsonAsync("/api/access/profiles", new { name = "Consulta de horas", permissions = new[] { Permissions.TimeEntriesViewAll } }, ct), ct, HttpStatusCode.Created);

        // ...but never grants, changes or takes away a privileged one, himself included.
        await AssertDeniedAsync(gil.PutAsJsonAsync("/api/access/users/gil.gestor/profiles",
            new { version = 1, profileIds = new[] { (string)manager["id"]!, ProfileId(BuiltInProfiles.Administrator) } }, ct), ct);
        await AssertDeniedAsync(gil.PostAsJsonAsync("/api/access/profiles", new { name = "Outro gestor", permissions = new[] { Permissions.ProfilesManage } }, ct), ct);
        await AssertDeniedAsync(gil.PutAsJsonAsync($"/api/access/profiles/{(string)manager["id"]!}",
            new { version = (int)manager["version"]!, name = "Gestor de acesso", permissions = new[] { Permissions.ProfilesManage, Permissions.ConfigurationManage } }, ct), ct);
        await AssertDeniedAsync(gil.PutAsJsonAsync("/api/access/users/hugo.advogado/profiles",
            new { version = 1, profileIds = new[] { ProfileId(BuiltInProfiles.Lawyer), (string)manager["id"]! } }, ct), ct);

        // A known User's Profiles are never replaced unseen: without the version read, 409.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync("/api/access/users/hugo.advogado/profiles", new { profileIds = Array.Empty<string>() }, ct)).StatusCode);
        var hugo = await JsonAsync(await admin.GetAsync("/api/access/users/hugo.advogado", ct), ct);
        Assert.Equal("Advogado", (string)hugo["profiles"]![0]!["name"]!);

        // The last User explicitly holding the Administrator keeps it.
        var ivo = await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/ivo.admin/profiles", new { profileIds = new[] { ProfileId(BuiltInProfiles.Administrator) } }, ct), ct);
        await AssertProblemAsync(admin.PutAsJsonAsync("/api/access/users/ivo.admin/profiles", new { version = (int)ivo["version"]!, profileIds = Array.Empty<string>() }, ct), "last-administrator", ct);
    }

    [Fact]
    public async Task A_custom_Profile_opens_exactly_the_administrative_areas_it_grants()
    {
        var (factory, admin, lawyer) = await StartAsync("acc_custom");
        await using var _f = factory;
        var ct = TestContext.Current.CancellationToken;
        var operations = await JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles", new
        {
            name = "Operações",
            permissions = new[] { Permissions.ConfigurationManage, Permissions.DataIssuesManage, Permissions.MigrationReportManage, Permissions.ProfessionalsManage, Permissions.PersonsMerge, Permissions.PersonsViewTaxIds },
        }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/olga.operacoes/profiles", new { profileIds = new[] { (string)operations["id"]! } }, ct), ct);
        var olga = factory.CreateClient().As("olga.operacoes", "acc_custom", "user");

        foreach (var path in new[] { "/api/configuration/draft", "/api/data-issues", "/api/migration/report", "/api/persons/merge-candidates?taxId=39053344705" })
        {
            Assert.Equal(HttpStatusCode.OK, (await olga.GetAsync(path, ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync(path, ct)).StatusCode);
        }

        // Managing Professionals: she creates the Person and sees its CPF (persons.view-tax-ids); a lawyer doesn't.
        var person = await JsonAsync(await olga.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Pessoa Fictícia", taxId = "39053344705" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "X", taxId = "11144477735" }, ct)).StatusCode);
        var category = await JsonAsync(await olga.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created);
        var professional = await JsonAsync(await olga.PostAsJsonAsync("/api/professionals",
            new { personId = (string)person["id"]!, initials = "PF", startedOn = "2024-01-02", period = new { officeId = await StaffReferences.OfficeAsync(olga), practiceGroupId = await StaffReferences.PracticeGroupAsync(olga), categoryId = (string)category["id"]!, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created);
        var id = (string)professional["id"]!;
        Assert.Equal("39053344705", (string?)(await olga.GetFromJsonAsync<JsonObject>($"/api/professionals/{id}", ct))!["person"]!["taxId"]);
        Assert.Null((string?)(await lawyer.GetFromJsonAsync<JsonObject>($"/api/professionals/{id}", ct))!["person"]!["taxId"]);

        // Users without a Profile show as implicit holders of the default one; the bootstrap Administrator is marked.
        await lawyer.GetAsync("/api/me/access", ct);
        await admin.GetAsync("/api/me/access", ct);
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        Assert.True((int)profiles.Single(p => (bool)p!["isDefault"]!)!["implicitUsers"]! >= 1);
        var users = (await admin.GetFromJsonAsync<JsonObject>("/api/access/users", ct))!["items"]!.AsArray();
        Assert.Contains(users, u => (string)u!["login"]! == "ana.admin" && (bool)u["signInAdministrator"]!);
    }

    [Fact]
    public async Task A_User_with_several_Profiles_switches_and_only_the_Active_Profile_counts()
    {
        var (factory, admin, lawyer) = await StartAsync("acc_switch");
        await using var _ = factory;
        var ct = TestContext.Current.CancellationToken;

        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        string ProfileId(string key) => (string)profiles.Single(p => (string?)p!["builtInKey"] == key)!["id"]!;
        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/bruno.lawyer/profiles",
            new { profileIds = new[] { ProfileId(BuiltInProfiles.ReadOnly), ProfileId(BuiltInProfiles.BillingClerk) } }, ct), ct);

        // First by name until they choose: "Faturista" before "Somente consulta".
        var access = (await lawyer.GetFromJsonAsync<JsonObject>("/api/me/access", ct))!;
        Assert.Equal("billing-clerk", (string)access["activeProfile"]!["builtInKey"]!);
        Assert.Equal(2, access["profiles"]!.AsArray().Count);

        var switched = await JsonAsync(await lawyer.PutAsJsonAsync("/api/me/active-profile", new { profileId = ProfileId(BuiltInProfiles.ReadOnly) }, ct), ct);
        Assert.Equal("read-only", (string)switched["activeProfile"]!["builtInKey"]!);
        Assert.Empty(switched["permissions"]!.AsArray());
        // Read-only: no changes to Clients (the Billing clerk Profile he also holds doesn't count while inactive).
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/clients", new { }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/matters", new { }, ct)).StatusCode);
        Assert.Equal("read-only", (string)(await lawyer.GetFromJsonAsync<JsonObject>("/api/me/access", ct))!["activeProfile"]!["builtInKey"]!);

        await AssertProblemAsync(lawyer.PutAsJsonAsync("/api/me/active-profile", new { profileId = ProfileId(BuiltInProfiles.Administrator) }, ct), "profile-not-held", ct);

        // Taking the active Profile away falls back to the first one held.
        var user = (await admin.GetFromJsonAsync<JsonObject>("/api/access/users?search=bruno.lawyer", ct))!["items"]![0]!;
        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/bruno.lawyer/profiles",
            new { version = (int)user["version"]!, profileIds = new[] { ProfileId(BuiltInProfiles.BillingClerk) } }, ct), ct);
        Assert.Equal("billing-clerk", (string)(await lawyer.GetFromJsonAsync<JsonObject>("/api/me/access", ct))!["activeProfile"]!["builtInKey"]!);

        var history = (await admin.GetFromJsonAsync<JsonObject>("/api/access/changes", ct))!["items"]!.AsArray();
        Assert.Contains(history, h => (string)h!["kind"]! == "ActiveProfileSwitched" && (string?)h["login"] == "bruno.lawyer" && (string?)h["detail"] == "Faturista → Somente consulta");
    }

    [Fact]
    public async Task A_built_in_Profile_added_later_never_takes_the_name_of_a_Tenants_own_Profile()
    {
        var (factory, admin, _) = await StartAsync("acc_addlater");
        await using var _f = factory;
        var ct = TestContext.Current.CancellationToken;

        // As a Tenant created before the migration: no Administrador de faturamento yet, and one of its own by that name.
        await using (var scope = factory.Services.CreateTenantScope("acc_addlater"))
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            await db.Database.ExecuteSqlRawAsync("DELETE FROM profile_permission WHERE profile_id IN (SELECT id FROM profile WHERE built_in_key = 'billing-admin')", ct);
            await db.Database.ExecuteSqlRawAsync("DELETE FROM profile WHERE built_in_key = 'billing-admin'", ct);
        }

        await JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles", new { name = "administrador de faturamento", permissions = new[] { Permissions.ClientsEdit } }, ct), ct, HttpStatusCode.Created);

        // The migration's SQL, twice: the second run adds nothing.
        await using (var scope = factory.Services.CreateTenantScope("acc_addlater"))
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            for (var run = 0; run < 2; run++)
            {
                var builder = new MigrationBuilder(db.Database.ProviderName);
                LegalDesk.Platform.Identity.Infrastructure.Migrations.AdminProfilesSeed.Up(builder, oracle: database.Provider == DatabaseProvider.Oracle);
                foreach (var sql in builder.Operations.OfType<SqlOperation>())
                {
                    await db.Database.ExecuteSqlRawAsync(sql.Sql, ct);
                }
            }
        }

        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        Assert.Contains(profiles, p => (string)p!["name"]! == "administrador de faturamento" && (string?)p["builtInKey"] is null);
        var added = profiles.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.BillingAdmin)!;
        Assert.Equal("Administrador de faturamento (LegalDesk)", (string)added["name"]!);
        Assert.Equal(5, added["permissions"]!.AsArray().Count);
        Assert.Single(profiles, p => (string?)p!["builtInKey"] == BuiltInProfiles.FinanceAdmin);
    }

    [Fact]
    public async Task Billing_arrangements_view_keeps_the_screens_of_Profiles_that_edit_arrangements_with_a_system_history_row_and_its_Down_undoes_only_that()
    {
        // access-by-permission.md example 3: a Tenant Profile "Contratos" with billing-arrangements.edit before the migration has
        // billing-arrangements.view after it, with a history row by "system".
        var (factory, admin, _) = await StartAsync("acc_baview");
        await using var _f = factory;
        var ct = TestContext.Current.CancellationToken;
        async Task RunAsync(bool up)
        {
            await using var scope = factory.Services.CreateTenantScope("acc_baview");
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var builder = new MigrationBuilder(db.Database.ProviderName);
            var oracle = database.Provider == DatabaseProvider.Oracle;
            if (up)
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.BillingArrangementsViewSeed.Up(builder, oracle);
            }
            else
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.BillingArrangementsViewSeed.Down(builder, oracle);
            }

            foreach (var sql in builder.Operations.OfType<SqlOperation>())
            {
                await db.Database.ExecuteSqlRawAsync(sql.Sql, ct);
            }
        }

        async Task<string[]> PermissionsOfAsync(string name) =>
            (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!.Single(p => (string)p!["name"]! == name)!["permissions"]!.AsArray()
                .Select(x => (string)x!).Order(StringComparer.Ordinal).ToArray();
        async Task<List<string?>> SystemDetailsAsync(string profileName) =>
            (await admin.GetFromJsonAsync<JsonObject>("/api/access/changes?pageSize=200", ct))!["items"]!.AsArray()
                .Where(h => (string)h!["changedBy"]! == "system" && (string?)h["profileName"] == profileName).Select(h => (string?)h!["detail"]).ToList();

        await RunAsync(up: false); // as before the migration
        Assert.DoesNotContain(Permissions.BillingArrangementsView, await PermissionsOfAsync("Faturista"));
        await JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles", new { name = "Contratos", permissions = new[] { Permissions.BillingArrangementsEdit } }, ct), ct, HttpStatusCode.Created);

        await RunAsync(up: true);
        Assert.Equal([Permissions.BillingArrangementsEdit, Permissions.BillingArrangementsView], await PermissionsOfAsync("Contratos"));
        Assert.Contains(Permissions.BillingArrangementsView, await PermissionsOfAsync("Faturista"));
        Assert.DoesNotContain(Permissions.BillingArrangementsView, await PermissionsOfAsync("Advogado"));
        Assert.Contains("+billing-arrangements.view (view-gates-2026-12-01)", await SystemDetailsAsync("Contratos"));

        await RunAsync(up: true); // again: nothing more
        Assert.Single(await SystemDetailsAsync("Contratos"), d => d == "+billing-arrangements.view (view-gates-2026-12-01)");

        await RunAsync(up: false);
        Assert.Equal([Permissions.BillingArrangementsEdit], await PermissionsOfAsync("Contratos"));
        Assert.Contains("-billing-arrangements.view (view-gates-2026-12-01-undone)", await SystemDetailsAsync("Contratos"));
    }

    [Fact]
    public async Task The_registers_and_billable_defaults_undo_exactly_what_they_changed_and_leave_Tenant_choices_alone()
    {
        var (factory, admin, _) = await StartAsync("acc_regdown");
        await using var _f = factory;
        var ct = TestContext.Current.CancellationToken;
        async Task RunAsync(bool up)
        {
            await using var scope = factory.Services.CreateTenantScope("acc_regdown");
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var builder = new MigrationBuilder(db.Database.ProviderName);
            var oracle = database.Provider == DatabaseProvider.Oracle;
            if (up)
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.RegistersAndBillableDefaultsSeed.Up(builder, oracle);
            }
            else
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.RegistersAndBillableDefaultsSeed.Down(builder, oracle);
            }

            foreach (var sql in builder.Operations.OfType<SqlOperation>())
            {
                await db.Database.ExecuteSqlRawAsync(sql.Sql, ct);
            }
        }

        async Task<Dictionary<string, (string[] Permissions, string? Description)>> BuiltInAsync() =>
            (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!
                .Where(p => (string?)p!["builtInKey"] is not null && !(bool)p!["locked"]!)
                .ToDictionary(p => (string)p!["builtInKey"]!, p => (p!["permissions"]!.AsArray().Select(x => (string)x!).Order(StringComparer.Ordinal).ToArray(), (string?)p["description"]));

        var after = await BuiltInAsync();
        await RunAsync(up: false);
        var before = await BuiltInAsync();
        Assert.Contains(Permissions.ClientsEdit, before["lawyer"].Permissions);
        Assert.DoesNotContain(Permissions.ClientsEdit, before["trainee"].Permissions); // it never had them
        Assert.DoesNotContain(Permissions.TimeEntriesSetBillable, before["partner"].Permissions);
        Assert.StartsWith("Cadastra clientes e casos", before["lawyer"].Description!, StringComparison.Ordinal);
        // The history stays append-only: Down adds a compensating row by "system".
        async Task<List<string?>> SystemDetailsAsync(string profileName) =>
            (await admin.GetFromJsonAsync<JsonObject>("/api/access/changes?pageSize=200", ct))!["items"]!.AsArray()
                .Where(h => (string)h!["changedBy"]! == "system" && (string?)h["profileName"] == profileName).Select(h => (string?)h!["detail"]).ToList();
        Assert.Equal(
            ["+clients.edit +matters.edit (description) (defaults-2026-11-30-undone)", "-clients.edit -matters.edit (description) (defaults-2026-11-30)"],
            await SystemDetailsAsync("Advogado"));

        // Up again gives the same result; a Tenant's own edit of a built-in Profile between Up and Down survives the Down.
        await RunAsync(up: true);
        var again = await BuiltInAsync();
        Assert.Equal(after.Keys.Order(), again.Keys.Order());
        Assert.All(after, kv => Assert.Equal(kv.Value.Permissions, again[kv.Key].Permissions));
        Assert.All(after, kv => Assert.Equal(kv.Value.Description, again[kv.Key].Description));

        var paralegal = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.Paralegal)!;
        await JsonAsync(await admin.PutAsJsonAsync($"/api/access/profiles/{(string)paralegal["id"]!}", new
        {
            version = (int)paralegal["version"]!,
            name = (string)paralegal["name"]!,
            description = "Descrição do escritório",
            isDefault = false,
            permissions = new[] { Permissions.TimeEntriesRecord, Permissions.ClientsEdit },
        }, ct), ct);
        await RunAsync(up: false);
        var restored = await BuiltInAsync();
        Assert.Equal("Descrição do escritório", restored["paralegal"].Description);
        Assert.Equal([Permissions.ClientsEdit, Permissions.MattersEdit, Permissions.TimeEntriesRecord], restored["paralegal"].Permissions);

        // A customised Profile keeps the Tenant's choices: the lawyer's Profile, saved by a Tenant Admin, is left alone by Up.
        var lawyerProfile = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.Lawyer)!;
        await JsonAsync(await admin.PutAsJsonAsync($"/api/access/profiles/{(string)lawyerProfile["id"]!}", new
        {
            version = (int)lawyerProfile["version"]!,
            name = (string)lawyerProfile["name"]!,
            description = (string?)lawyerProfile["description"],
            isDefault = true,
            permissions = lawyerProfile["permissions"]!.AsArray().Select(x => (string)x!).ToArray(),
        }, ct), ct);
        var lawyerHistory = await SystemDetailsAsync("Advogado");
        await RunAsync(up: true);
        var customised = await BuiltInAsync();
        Assert.Equal(restored["lawyer"].Permissions, customised["lawyer"].Permissions);
        Assert.Equal(restored["lawyer"].Description, customised["lawyer"].Description);
        Assert.Contains(Permissions.ClientsEdit, customised["lawyer"].Permissions);
        Assert.Equal(lawyerHistory, await SystemDetailsAsync("Advogado")); // no history row: nothing changed
        Assert.Equal(restored["paralegal"].Permissions, customised["paralegal"].Permissions);
        Assert.DoesNotContain(Permissions.ClientsEdit, customised["secretary"].Permissions); // untouched: revoked again
    }

    [Fact]
    public async Task The_demo_seed_gives_the_demo_Users_their_built_in_Profiles()
    {
        var (factory, admin, _) = await StartAsync("acc_seed");
        await using var _f = factory;
        var ct = TestContext.Current.CancellationToken;
        await using (var scope = factory.Services.CreateTenantScope("acc_seed"))
        {
            var assignments = scope.ServiceProvider.GetRequiredService<IProfileAssignments>();
            await assignments.AssignBuiltInAsync("ana.admin", BuiltInProfiles.Administrator, "seed", ct);
            await assignments.AssignBuiltInAsync("bruno.lawyer", BuiltInProfiles.Lawyer, "seed", ct);
            await assignments.AssignBuiltInAsync("bruno.lawyer", BuiltInProfiles.Lawyer, "seed", ct); // idempotent
        }

        var users = (await admin.GetFromJsonAsync<JsonObject>("/api/access/users", ct))!["items"]!.AsArray();
        Assert.Equal(
            [("ana.admin", "Administrador"), ("bruno.lawyer", "Advogado")],
            users.Select(u => ((string)u!["login"]!, (string)u["profiles"]![0]!["name"]!)));
    }

    [Fact]
    [QueryBudget("GET /api/access/changes (a later page)")]
    [QueryBudget("GET /api/access/users (a later page)")]
    public async Task The_history_and_the_users_page_by_keyset_without_gaps_or_repeats()
    {
        var (factory, admin, _) = await StartAsync("acc_keyset");
        await using var _f = factory;
        var ct = TestContext.Current.CancellationToken;
        // Users prepared by sign-in name (one change each); the provisioning's seeds record several changes at one instant, so the
        // history has ties only the id breaks (ADR-0048: keyset pages, never OFFSET).
        var lawyer = (string)(await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.Lawyer)!["id"]!;
        foreach (var login in new[] { "dora.d", "caio.c", "beto.b", "eva.e", "abel.a" })
        {
            await JsonAsync(await admin.PutAsJsonAsync($"/api/access/users/{login}/profiles", new { profileIds = new[] { lawyer } }, ct), ct);
        }

        Assert.True(await KeysetWalk.AssertAsync(admin, "/api/access/changes?r=1", ct, pageSize: 3) >= 5);
        Assert.True(await KeysetWalk.AssertAsync(admin, "/api/access/users?r=1", ct, pageSize: 2, id: u => (string)u["login"]!) >= 5);
        var users = (await admin.GetFromJsonAsync<JsonObject>("/api/access/users?pageSize=100", ct))!["items"]!.AsArray().Select(u => (string)u!["login"]!).ToList();
        Assert.Equal(users.Order(StringComparer.Ordinal), users);

        var changes = (await admin.GetFromJsonAsync<JsonObject>("/api/access/changes?pageSize=2", ct))!;
        await admin.MeasuredGetAsync("GET /api/access/changes (a later page)", $"/api/access/changes?pageSize=2&after={Uri.EscapeDataString((string)changes["next"]!)}", ct).OkAsync(ct);
        await admin.MeasuredGetAsync("GET /api/access/users (a later page)", "/api/access/users?pageSize=2&after=caio.c", ct).OkAsync(ct);
        await KeysetWalk.AssertRefusedAsync(admin, "/api/access/changes?after=not-a-cursor", ct);

        // The next page starts an index range on (occurred_at, id): one parameter and <=, never "a < @x OR a = @y" (ADR-0048).
        await using var scope = factory.Services.CreateTenantScope("acc_keyset");
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var sql = AccessChangeCursor.Parse((string)changes["next"]!)!.Value.Before(db.Changes.AsNoTracking()).ToQueryString();
        Assert.Matches(new Regex(@"occurred_at""?\s*<=\s*[@:]", RegexOptions.IgnoreCase), sql);
    }

    private async Task<(ApiFactory Factory, HttpClient Admin, HttpClient Lawyer)> StartAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        return (factory, factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), factory.CreateClient().As("bruno.lawyer", tenant, "user"));
    }

    private static async Task AssertProblemAsync(Task<HttpResponseMessage> call, string code, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
    }

    private static async Task AssertDeniedAsync(Task<HttpResponseMessage> call, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{response.StatusCode}: {body}");
        Assert.Contains("administrator-only", body, StringComparison.Ordinal);
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
