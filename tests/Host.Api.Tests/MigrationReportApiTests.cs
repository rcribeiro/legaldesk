using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>The Migration Report and its sign-off (ADR-0028), from synthetic runs written as the migration tool writes them.</summary>
public sealed class MigrationReportApiTests(DatabaseFixture database)
{
    private static readonly IntentionalDivergence[] Catalogue = [new("branch-code", "spec:clients-matters")];

    [Fact]
    public async Task Only_Tenant_Admins_see_the_report_and_it_is_empty_before_any_run()
    {
        var (_, admin, lawyer) = await ApiAsync("mr_access");
        var ct = TestContext.Current.CancellationToken;

        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync("/api/migration/report", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync($"/api/migration/runs/{Guid.NewGuid()}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync($"/api/migration/runs/{Guid.NewGuid()}/acceptance", new { name = "x" }, ct)).StatusCode);

        var empty = (await admin.GetFromJsonAsync<JsonObject>("/api/migration/report", ct))!;
        Assert.Null(empty["latest"]);
        Assert.Empty(empty["runs"]!.AsArray());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/migration/runs/{Guid.NewGuid()}", ct)).StatusCode);
    }

    [Fact]
    public async Task The_report_reconciles_every_row_and_lists_Data_Issues_and_Intentional_Divergences()
    {
        var (factory, admin, _) = await ApiAsync("mr_content");
        var ct = TestContext.Current.CancellationToken;
        var scan = await RunAsync(factory, "mr_content", MigrationRunKind.ReadinessScan, withProblem: true, ct);
        var preload = await RunAsync(factory, "mr_content", MigrationRunKind.PreLoad, withProblem: true, ct);

        var report = (await admin.GetFromJsonAsync<JsonObject>("/api/migration/report", ct))!;
        Assert.Equal([preload.ToString(), scan.ToString()], report["runs"]!.AsArray().Select(r => (string)r!["id"]!));
        var latest = report["latest"]!;
        Assert.Equal((preload.ToString(), "pre-load", false), ((string)latest["id"]!, (string)latest["kind"]!, (bool)latest["ready"]!));

        // Rows read = created + updated + merged + not migrated.
        var client = latest["reconciliation"]!.AsArray().Single(r => (string)r!["entity"]! == "client")!;
        Assert.Equal((4L, 2L, 1L, 1L, true), ((long)client["read"]!, (long)client["created"]!, (long)client["updated"]!, (long)client["notMigrated"]!, (bool)client["balanced"]!));
        Assert.Equal(2, (long)client["totals"]!["status:Open"]!);
        var person = latest["reconciliation"]!.AsArray().Single(r => (string)r!["entity"]! == "person")!;
        Assert.Equal((2L, 1L, true), ((long)person["read"]!, (long)person["merged"]!, (bool)person["balanced"]!));
        Assert.DoesNotContain(latest["reconciliation"]!.AsArray(), r => (string)r!["entity"]! == "archive"); // reconciled per legacy table
        var periods = latest["reconciliation"]!.AsArray().Single(r => (string)r!["entity"]! == "professional-period")!;
        Assert.Null(periods["balanced"]); // rebuilt from the legacy rows, not one per row: no row-for-row check

        var table = latest["legacyTables"]!.AsArray().Single()!;
        Assert.Equal(("LDESK.CAD_CLIENTE", 4L, true), ((string)table["table"]!, (long)table["rows"]!, (bool)table["balanced"]!));
        Assert.Equal(["CODIGO"], table["mappedColumns"]!.AsArray().Select(c => (string)c!));
        Assert.Equal(["ID_PROFISSIONAL_RESP"], table["archivedOnlyColumns"]!.AsArray().Select(c => (string)c!));

        var problem = latest["problems"]!.AsArray().Single()!;
        Assert.Equal(("temporary-code", 1L, "c-temp"), ((string)problem["code"]!, (long)problem["count"]!, (string)problem["legacyIds"]![0]!));
        Assert.Equal(("invalid-tax-id", 1L), ((string)latest["dataIssues"]![0]!["code"]!, (long)latest["dataIssues"]![0]!["count"]!));
        Assert.Equal(
            ["branch-code:client:2:spec:clients-matters", "uncatalogued-code:client:1:"],
            latest["divergences"]!.AsArray().Select(d => $"{d!["code"]}:{d["entity"]}:{d["count"]}:{(string?)d["decidedIn"]}"));
        Assert.Equal("not-ready", (string)latest["acceptBlockedBy"]!);

        // The full list of rows left behind, for Excel: codes and legacy IDs only.
        var csv = await admin.GetAsync($"/api/migration/runs/{preload}/problems.csv", ct);
        var bytes = await csv.Content.ReadAsByteArrayAsync(ct);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("entity;problem;legacy_id\r\nclient;temporary-code;\"c-temp\"\r\n", System.Text.Encoding.UTF8.GetString(bytes[3..]));
        Assert.DoesNotContain("Never stored", System.Text.Encoding.UTF8.GetString(bytes));

        // The Readiness Scan copies nothing, so its tables have no archive balance.
        var scanned = (await admin.GetFromJsonAsync<JsonObject>($"/api/migration/runs/{scan}", ct))!;
        Assert.Null(scanned["legacyTables"]![0]!["balanced"]);
        Assert.Equal("readiness-scan", (string)scanned["acceptBlockedBy"]!);
    }

    [Fact]
    public async Task The_latest_ready_Pre_load_is_signed_once_and_the_sign_off_never_changes()
    {
        var (factory, admin, _) = await ApiAsync("mr_accept");
        var ct = TestContext.Current.CancellationToken;
        var scan = await RunAsync(factory, "mr_accept", MigrationRunKind.ReadinessScan, withProblem: false, ct);
        var older = await RunAsync(factory, "mr_accept", MigrationRunKind.PreLoad, withProblem: false, ct);
        var run = await RunAsync(factory, "mr_accept", MigrationRunKind.PreLoad, withProblem: false, ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.PostAsJsonAsync($"/api/migration/runs/{run}/acceptance", new { name = "  " }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.PostAsJsonAsync($"/api/migration/runs/{run}/acceptance", new { name = new string('x', 201) }, ct)).StatusCode);
        await AssertConflictAsync(admin, scan, "readiness-scan", ct);
        await AssertConflictAsync(admin, older, "newer-run", ct);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/migration/runs/{Guid.NewGuid()}/acceptance", new { name = "Ana" }, ct)).StatusCode);

        // A newer Pre-load that is still running (or stopped part-way) blocks the one before it: it already rewrote data.
        Guid running;
        await using (var scope = factory.Services.CreateTenantScope("mr_accept"))
        {
            running = await scope.ServiceProvider.GetRequiredService<IMigrationRunLog>().StartAsync(MigrationRunKind.PreLoad, ct);
        }

        await AssertConflictAsync(admin, run, "run-in-progress", ct);
        await AssertConflictAsync(admin, running, "unfinished", ct);
        Assert.Equal(run.ToString(), (string)(await admin.GetFromJsonAsync<JsonObject>("/api/migration/report", ct))!["latest"]!["id"]!); // an unfinished run is never the latest
        run = await RunAsync(factory, "mr_accept", MigrationRunKind.PreLoad, withProblem: false, ct);

        var accepted = await admin.PostAsJsonAsync($"/api/migration/runs/{run}/acceptance", new { name = " Ana Admin ", role = "Sócia", note = "Conferido." }, ct);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var acceptance = (await accepted.Content.ReadFromJsonAsync<JsonObject>(ct))!["acceptance"]!;
        Assert.Equal(("ana.admin", "Ana Admin", "Sócia", "Conferido."),
            ((string)acceptance["acceptedBy"]!, (string)acceptance["signerName"]!, (string)acceptance["signerRole"]!, (string)acceptance["note"]!));

        // Immutable: a second sign-off is refused and the first stays as it was.
        await AssertConflictAsync(admin, run, "already-accepted", ct);
        var shown = (await admin.GetFromJsonAsync<JsonObject>($"/api/migration/runs/{run}", ct))!;
        Assert.Equal(("Ana Admin", "already-accepted"), ((string)shown["acceptance"]!["signerName"]!, (string)shown["acceptBlockedBy"]!));
        var history = (await admin.GetFromJsonAsync<JsonObject>("/api/migration/report", ct))!["runs"]!.AsArray();
        Assert.Equal("Ana Admin", (string)history.Single(r => (string)r!["id"]! == run.ToString())!["acceptance"]!["signerName"]!);
    }

    private static async Task AssertConflictAsync(HttpClient admin, Guid run, string code, CancellationToken ct)
    {
        var response = await admin.PostAsJsonAsync($"/api/migration/runs/{run}/acceptance", new { name = "Ana" }, ct);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(code, (string)(await response.Content.ReadFromJsonAsync<JsonObject>(ct))!["code"]!);
    }

    /// <summary>A run as the migration tool stores it, from a synthetic report: codes, counts and legacy IDs only.</summary>
    private static async Task<Guid> RunAsync(ApiFactory factory, string tenant, string kind, bool withProblem, CancellationToken ct)
    {
        var report = new PreloadReport();
        var person = report.For("person");
        person.AddRead(2);
        person.CountCreated();
        person.CountMerged();
        person.Issue("invalid-tax-id", "p-1");
        var client = report.For("client");
        client.AddRead(withProblem ? 4 : 3);
        client.AddCreated(2);
        client.CountUpdated();
        client.Warning("branch-code", "c-1");
        client.Warning("branch-code", "c-2");
        client.Warning("uncatalogued-code", "c-3");
        client.Totals["status:Open"] = 2;
        if (withProblem)
        {
            client.Problem("temporary-code", "c-temp", "Never stored: local detail");
        }

        var periods = report.For("professional-period");
        periods.RowForRow = false;
        periods.AddRead(3);
        periods.AddCreated(2);

        var archive = report.For("archive");
        archive.AddRead(4);
        report.LegacyTables["LDESK.CAD_CLIENTE"] = kind == MigrationRunKind.ReadinessScan
            ? new LegacyTableReport { Rows = 4, Columns = ["CODIGO", "ID_PROFISSIONAL_RESP"], MappedColumns = ["CODIGO"] }
            : new LegacyTableReport { Rows = 4, Archived = 3, Unchanged = 1, Columns = ["CODIGO", "ID_PROFISSIONAL_RESP"], MappedColumns = ["CODIGO"] };

        await using var scope = factory.Services.CreateTenantScope(tenant);
        var runs = scope.ServiceProvider.GetRequiredService<IMigrationRunLog>();
        var id = await runs.StartAsync(kind, ct);
        await runs.FinishAsync(id, report, Catalogue, ct);
        await Task.Delay(5, ct); // distinct start times
        return id;
    }

    private async Task<(ApiFactory Factory, HttpClient Admin, HttpClient Lawyer)> ApiAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }
        return (factory, factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), factory.CreateClient().As("bruno.lawyer", tenant, "user"));
    }
}
