using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Productive Time and the deferral date on the Time Entry (docs/specs/prebill-review.md §3.11, §3.6, plan step 2;
/// docs/specs/time-entries.md, amendment 2026-12-02): the <c>set-productive-time</c> review action on Revisão por caso (Matter
/// route, <c>time-entries.edit-productive-time</c>, rounded up, never above the Worked Time, never an amount), the list fields,
/// their visibility and export, the Tenant Setting, and the Permission's built-in grants. Synthetic data only.
/// </summary>
public sealed class ProductiveTimeApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_Matter_reviewer_sets_Productive_Time_within_the_Worked_Time()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "productive_time";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var admin = team.Admin;
        // Carla reviews the Matter (an Other Reviewer, Sócio revisor); Davi is Sócio revisor with no role on it.
        await WorkGroupTeam.GiveAsync(admin, BuiltInProfiles.Partner, ["carla.lider", "davi.lider"], ct);
        var matter = await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/matters/{team.Matter}", ct), ct);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/matters/{team.Matter}", new
        {
            version = (int)matter["version"]!,
            title = (string)matter["title"]!,
            openedOn = (string)matter["openedOn"]!,
            confidential = false,
            otherReviewerIds = new[] { team.Carla },
        }, ct), ct);
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var davi = factory.CreateClient().As("davi.lider", tenant, "user");
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3).AddDays(-1)).ToString("yyyy-MM-dd");

        var entry = await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = day,
            minutes = 100,
            narrative = "Pesquisa fictícia",
        }, ct), ct, HttpStatusCode.Created);
        var id = (string)entry["id"]!;
        async Task<JsonObject> GetAsync() => await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/time-entries/{id}", ct), ct);
        async Task<string?> ActAsync(HttpClient who, string action, int? productive)
        {
            var response = await who.PostAsJsonAsync("/api/time-entries/billing-review", new JsonObject
            {
                ["action"] = action,
                ["items"] = new JsonArray(new JsonObject { ["id"] = id, ["version"] = (int)(await GetAsync())["version"]!, ["productiveMinutes"] = productive }),
            }, ct);
            var result = (await WorkGroupTeam.JsonAsync(response, ct))["results"]![0]!.AsObject();
            return (bool)result["ok"]! ? null : (string)result["code"]!;
        }

        // It follows the Worked Time until set.
        var before = await GetAsync();
        Assert.Equal((100, false, 100), ((int)before["productiveMinutes"]!, (bool)before["productiveMinutesSet"]!, (int)before["billableMinutes"]!));

        // Rounded up to the Billing Increment (10); the worked and billable times never move.
        Assert.Null(await ActAsync(carla, "set-productive-time", 45));
        var set = await GetAsync();
        Assert.Equal((50, true, 100, 100), ((int)set["productiveMinutes"]!, (bool)set["productiveMinutesSet"]!, (int)set["minutes"]!, (int)set["billableMinutes"]!));

        // Never above the Worked Time (owner, 2026-12-02; LegalDesk 12 ValidaHoraProdutiva), never negative.
        Assert.Equal("productive-above-worked", await ActAsync(carla, "set-productive-time", 110));
        Assert.Equal("out-of-range", await ActAsync(carla, "set-productive-time", -10));
        Assert.Equal(50, (int)(await GetAsync())["productiveMinutes"]!);

        // The Matter route decides who, as for every billing action.
        Assert.Equal("not-your-matter", await ActAsync(davi, "set-productive-time", 30));

        // The worker cuts the Worked Time below it: it follows the Worked Time again.
        var current = await WorkGroupTeam.JsonAsync(await team.Lawyer.GetAsync($"/api/time-entries/{id}", ct), ct);
        await WorkGroupTeam.JsonAsync(await team.Lawyer.PutAsJsonAsync($"/api/time-entries/{id}", new
        {
            version = (int)current["version"]!,
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = day,
            minutes = 40,
            narrative = "Pesquisa fictícia",
        }, ct), ct);
        var cut = await GetAsync();
        Assert.Equal((40, false), ((int)cut["productiveMinutes"]!, (bool)cut["productiveMinutesSet"]!));

        // Zero is kept; back to following with null.
        Assert.Null(await ActAsync(carla, "set-productive-time", 0));
        Assert.Equal(0, (int)(await GetAsync())["productiveMinutes"]!);
        Assert.Null(await ActAsync(carla, "set-productive-time", null));
        Assert.Equal((40, false), ((int)(await GetAsync())["productiveMinutes"]!, (bool)(await GetAsync())["productiveMinutesSet"]!));

        // A Billing-Reviewed entry is frozen, as for Billable Time.
        Assert.Null(await ActAsync(carla, "mark-reviewed", null));
        Assert.Equal("entry-billing-reviewed", await ActAsync(carla, "set-productive-time", 20));

        // The Advogado sees none of it (time-entries.view-billing).
        var lawyers = await WorkGroupTeam.JsonAsync(await team.Lawyer.GetAsync($"/api/time-entries/{id}", ct), ct);
        Assert.Equal(((int?)null, (string?)null), ((int?)lawyers["productiveMinutes"], (string?)lawyers["deferredUntil"]));

        // Each change is a history row of the billing review.
        await using var scope = factory.Services.CreateTenantScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        Assert.Equal(4, await db.TimeEntryApprovalChanges.CountAsync(c => c.TimeEntryId == Guid.Parse(id) && c.Action == "productive-time", ct)); // 50, cleared by the cut, 0, null
    }

    [Fact]
    public async Task A_migrated_Productive_Time_above_the_Worked_Time_survives_saves_until_the_Worked_Time_drops_below_it()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "productive_time_kept";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3).AddDays(-1)).ToString("yyyy-MM-dd");
        object Body(int version, int minutes, string narrative) => new
        {
            version,
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = day,
            minutes,
            narrative,
        };
        var created = await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", Body(0, 120, "Audiência fictícia"), ct), ct, HttpStatusCode.Created);
        var id = Guid.Parse((string)created["id"]!);

        // As the Pre-load leaves it: LegalDesk 12 allowed 150 productive minutes on 120 worked, kept with a Data Issue.
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.ProductiveMinutesSet, 150), ct);
            await scope.ServiceProvider.GetRequiredService<IDataIssues>().RaiseMigrationIssueAsync(
                new DataIssueInput("time-entry", id, "productive-above-worked", "ts-x", "150"), ct);
        }

        async Task<JsonObject> GetAsync() => await WorkGroupTeam.JsonAsync(await team.Admin.GetAsync($"/api/time-entries/{id}", ct), ct);
        async Task<DataIssueStatus> IssueAsync()
        {
            await using var scope = factory.Services.CreateTenantScope(tenant);
            return (await scope.ServiceProvider.GetRequiredService<IDataIssues>().ForRecordAsync("time-entry", id, ct)).Single(i => i.Code == "productive-above-worked").Status;
        }

        async Task SaveAsync(int minutes, string narrative)
        {
            var version = (int)(await WorkGroupTeam.JsonAsync(await team.Lawyer.GetAsync($"/api/time-entries/{id}", ct), ct))["version"]!;
            await WorkGroupTeam.JsonAsync(await team.Lawyer.PutAsJsonAsync($"/api/time-entries/{id}", Body(version, minutes, narrative), ct), ct);
        }

        // A save that doesn't lower the Worked Time below it keeps it, and the issue stays open.
        await SaveAsync(120, "Audiência fictícia revista");
        Assert.Equal((150, true), ((int)(await GetAsync())["productiveMinutes"]!, (bool)(await GetAsync())["productiveMinutesSet"]!));
        Assert.Equal(DataIssueStatus.Open, await IssueAsync());

        // Lowering the Worked Time below it: Productive Time follows the Worked Time again, with a history row; the issue is settled.
        await SaveAsync(60, "Audiência fictícia revista");
        var after = await GetAsync();
        Assert.Equal((60, false), ((int)after["productiveMinutes"]!, (bool)after["productiveMinutesSet"]!));
        Assert.Equal(DataIssueStatus.Resolved, await IssueAsync());
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var change = await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntryApprovalChanges.AsNoTracking()
                .SingleAsync(c => c.TimeEntryId == id && c.Action == "productive-time", ct);
            Assert.Equal("bruno.lawyer", change.ChangedBy);
        }
    }

    [Fact]
    public async Task Productive_Time_and_Held_until_are_listed_filtered_sorted_and_exported_for_who_sees_billing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "productive_time_list";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3).AddDays(-1));
        var range = $"from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}";
        async Task<string> RecordAsync(int minutes, string narrative) => (string)(await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = day.ToString("yyyy-MM-dd"),
            minutes,
            narrative,
        }, ct), ct, HttpStatusCode.Created))["id"]!;
        var low = await RecordAsync(120, "Baixa produtividade");
        await RecordAsync(60, "Acompanha");
        var held = await RecordAsync(90, "Acumulado");
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            // Set as the review actions will (the defer action ships with the Pre-bill review, plan step 8).
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            await db.TimeEntries.Where(e => e.Id == Guid.Parse(low)).ExecuteUpdateAsync(u => u.SetProperty(e => e.ProductiveMinutesSet, 30), ct);
            await db.TimeEntries.Where(e => e.Id == Guid.Parse(held)).ExecuteUpdateAsync(u => u.SetProperty(e => e.DeferredUntil, new DateOnly(2026, 12, 1)), ct);
        }

        var sorted = await WorkGroupTeam.JsonAsync(await team.Admin.GetAsync($"/api/time-entries?{range}&sort=productiveMinutes", ct), ct);
        Assert.Equal(["Baixa produtividade:30", "Acompanha:60", "Acumulado:90"],
            sorted["items"]!.AsArray().Select(e => $"{(string)e!["narrative"]!}:{(int)e["productiveMinutes"]!}"));
        var filtered = await WorkGroupTeam.JsonAsync(await team.Admin.GetAsync($"/api/time-entries?{range}&f=productiveMinutes:lt:60", ct), ct);
        Assert.Equal(["Baixa produtividade"], filtered["items"]!.AsArray().Select(e => (string)e!["narrative"]!));
        var deferred = await WorkGroupTeam.JsonAsync(await team.Admin.GetAsync($"/api/time-entries?{range}&f=deferredUntil:gte:2026-11-01&sort=-deferredUntil", ct), ct);
        Assert.Equal([("Acumulado", "2026-12-01")], deferred["items"]!.AsArray().Select(e => ((string)e!["narrative"]!, (string)e["deferredUntil"]!)));

        var csv = await team.Admin.ExportStringAsync("time-entries", range, ct);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var headers = lines[0].TrimStart('﻿').Split(';').Select(h => h.Trim('"')).ToList();
        int Column(string key) => headers.FindIndex(h => h == ExportClient.Default.Header(key));
        var row = lines.Skip(1).Single(l => l.Contains("Acumulado", StringComparison.Ordinal)).Split(';');
        Assert.Equal("90", row[Column("productive_minutes")].Trim('"'));
        Assert.Contains("2026", row[Column("deferred_until")], StringComparison.Ordinal);
        Assert.Equal("30", lines.Single(l => l.Contains("Baixa produtividade", StringComparison.Ordinal)).Split(';')[Column("productive_minutes")].Trim('"'));

        // Without time-entries.view-billing: refused, never ignored; no column in the file.
        foreach (var query in new[] { "f=productiveMinutes:gt:10", "sort=productiveMinutes", "f=deferredUntil:gte:2026-01-01", "sort=deferredUntil" })
        {
            var refused = await team.Lawyer.GetAsync($"/api/time-entries?{range}&{query}", ct);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
            Assert.Contains("\"field-not-permitted\"", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }

        var header = (await team.Lawyer.ExportStringAsync("time-entries", range, ct)).Split("\r\n")[0];
        Assert.DoesNotContain(ExportClient.H("productive_minutes"), header, StringComparison.Ordinal);
        Assert.DoesNotContain(ExportClient.H("deferred_until"), header, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_Timesheet_settings_say_whether_Productive_Time_is_shown()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "productive_time_setting";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        Assert.False((bool)(await WorkGroupTeam.JsonAsync(await team.Lawyer.GetAsync("/api/time-entries/settings", ct), ct))["showProductiveTime"]!);
        var settings = await WorkGroupTeam.JsonAsync(await team.Admin.GetAsync("/api/configuration/settings", ct), ct);
        await WorkGroupTeam.JsonAsync(await team.Admin.PutAsJsonAsync("/api/configuration/settings", new
        {
            basedOn = (int)settings["version"]!,
            values = new Dictionary<string, object> { ["timeExpense.showProductiveTime"] = true },
        }, ct), ct);
        Assert.True((bool)(await WorkGroupTeam.JsonAsync(await team.Lawyer.GetAsync("/api/time-entries/settings", ct), ct))["showProductiveTime"]!);
    }

    [Fact]
    public async Task Sócio_revisor_Faturista_and_Administrador_de_faturamento_get_edit_productive_time()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "productive_time_seed";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Tenancy.Application.TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        async Task<Dictionary<string, string[]>> BuiltInAsync() =>
            (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!
                .Where(p => (string?)p!["builtInKey"] is not null && !(bool)p!["locked"]!)
                .ToDictionary(p => (string)p!["builtInKey"]!, p => p!["permissions"]!.AsArray().Select(x => (string)x!).Order(StringComparer.Ordinal).ToArray());
        string[] granted = [BuiltInProfiles.Partner, BuiltInProfiles.BillingClerk, BuiltInProfiles.BillingAdmin];
        var profiles = await BuiltInAsync();
        foreach (var (key, permissions) in profiles)
        {
            Assert.Equal(granted.Contains(key), permissions.Contains(Permissions.TimeEntriesEditProductiveTime));
        }

        async Task RunAsync(bool up)
        {
            await using var scope = factory.Services.CreateTenantScope(tenant);
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var builder = new MigrationBuilder(db.Database.ProviderName);
            var oracle = database.Provider == DatabaseProvider.Oracle;
            if (up)
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.EditProductiveTimeSeed.Up(builder, oracle);
            }
            else
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.EditProductiveTimeSeed.Down(builder, oracle);
            }

            foreach (var sql in builder.Operations.OfType<SqlOperation>())
            {
                await db.Database.ExecuteSqlRawAsync(sql.Sql, ct);
            }
        }

        // Down removes exactly what it granted, twice is harmless; Up grants it again.
        await RunAsync(up: false);
        await RunAsync(up: false);
        Assert.All((await BuiltInAsync()).Values, p => Assert.DoesNotContain(Permissions.TimeEntriesEditProductiveTime, p));
        await RunAsync(up: true);
        await RunAsync(up: true);
        var again = await BuiltInAsync();
        Assert.All(profiles, kv => Assert.Equal(kv.Value, again[kv.Key]));
    }
}
