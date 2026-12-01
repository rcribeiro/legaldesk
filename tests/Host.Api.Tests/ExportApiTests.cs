using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Exports.Application;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Exports.Domain;
using LegalDesk.Platform.Exports.Infrastructure;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Exports (ADR-0048, docs/specs/exports.md §6 Acceptance Examples). Synthetic Clients only.</summary>
public sealed class ExportApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_small_export_is_ready_at_once_audited_and_only_its_requester_downloads_it_once_per_link()
    {
        await using var s = await StartAsync("exp_small");
        var ct = TestContext.Current.CancellationToken;
        await s.ClientsAsync(3);

        var created = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "sort=name" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal("Ready", (string)created["state"]!);
        Assert.Equal(3, (int)created["rowsWritten"]!);
        Assert.Matches(@"^clientes-\d{4}-\d{2}-\d{2}-\d{4}\.csv$", (string)created["fileName"]!);
        Assert.False((bool)created["fullTaxIds"]!);
        var id = (string)created["id"]!;

        // Someone else's: not found to download, not listed as theirs; a User with exports.view-all sees the record only.
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.PostAsync($"/api/exports/{id}/download", null, ct)).StatusCode);
        Assert.Empty((await s.Admin.GetFromJsonAsync<JsonObject>("/api/exports", ct))!["items"]!.AsArray());
        var audit = (await s.Admin.GetFromJsonAsync<JsonObject>("/api/exports?scope=all", ct))!["items"]!.AsArray();
        Assert.Contains(audit, e => (string)e!["id"]! == id && (string)e["requestedBy"]! == "bruno.lawyer" && (int)e["rowsWritten"]! == 3);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.GetAsync("/api/exports?scope=all", ct)).StatusCode);

        var url = await s.LinkAsync(s.Lawyer, id);
        Assert.Equal(0, await s.DbAsync(db => db.Downloads.CountAsync(d => d.ExportId == Guid.Parse(id), ct))); // recorded when served
        var anonymous = s.Factory.CreateClient();
        var file = await anonymous.GetAsync(url, ct);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("attachment", file.Content.Headers.ContentDisposition?.DispositionType);
        // In the requester's language (no preference: pt-BR), the columns in their usual order (I-20).
        Assert.StartsWith("\"Código\";\"Nome\";", System.Text.Encoding.UTF8.GetString(await file.Content.ReadAsByteArrayAsync(ct)).TrimStart('﻿'), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(url, ct)).StatusCode); // one use
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/exports/{id}/file?token=exp_small.wrong", ct)).StatusCode);

        await anonymous.GetAsync(await s.LinkAsync(s.Lawyer, id), ct); // a second download within the retention
        Assert.Equal(2, await s.DbAsync(db => db.Downloads.CountAsync(d => d.ExportId == Guid.Parse(id) && d.DownloadedBy == "bruno.lawyer" && d.Via == ExportDownloadVia.Api, ct)));

        // A User who chose English gets English headers and labels.
        Assert.Equal(HttpStatusCode.NoContent, (await s.Lawyer.PutAsJsonAsync("/api/me/preferences/locale", new { value = "en" }, ct)).StatusCode);
        var english = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "sort=name" }, ct), ct, HttpStatusCode.Created);
        var text = System.Text.Encoding.UTF8.GetString(await (await anonymous.GetAsync(await s.LinkAsync(s.Lawyer, (string)english["id"]!), ct)).Content.ReadAsByteArrayAsync(ct));
        Assert.StartsWith("\"Code\";\"Name\";", text.TrimStart('\uFEFF'), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_large_export_runs_in_the_worker_shows_progress_notifies_and_matches_the_inline_file_byte_for_byte()
    {
        await using var s = await StartAsync("exp_large");
        var ct = TestContext.Current.CancellationToken;
        await s.ClientsAsync(5);
        var inline = System.Text.Encoding.UTF8.GetString(await s.Lawyer.ExportBytesAsync("clients", "sort=-name", ct));

        s.Options.InlineRowLimit = 2;
        var queued = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "sort=-name" }, ct), ct, HttpStatusCode.Accepted);
        Assert.Equal("Queued", (string)queued["state"]!);
        Assert.Equal(0, (int)queued["percent"]!);
        var id = (string)queued["id"]!;

        Assert.Equal(1, await s.PassAsync());
        var ready = await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/exports/{id}", ct);
        Assert.Equal("Ready", (string)ready!["state"]!);
        Assert.Equal(100, (int)ready["percent"]!);
        Assert.Equal(5, (int)ready["rowsWritten"]!);

        var background = System.Text.Encoding.UTF8.GetString(await s.Factory.CreateClient().GetByteArrayAsync(await s.LinkAsync(s.Lawyer, id), ct));
        Assert.Equal(inline, background); // the same source in the request and in the worker: masking and order included

        var bell = (await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!["items"]!.AsArray();
        var notice = Assert.Single(bell, n => (string)n!["kind"]! == "export.finished")!;
        Assert.Equal("ready", (string)notice["values"]!["outcome"]!);
        Assert.Equal("5", (string)notice["values"]!["rows"]!);
        Assert.Equal("Clientes", (string)notice["values"]!["name.pt-BR"]!);
        Assert.Equal($"/exports?id={id}", (string)notice["link"]!); // the Export in the app, never the file
    }

    [Fact]
    public async Task Limits_refuse_empty_too_large_and_too_many_exports_and_lists_the_User_may_not_see()
    {
        await using var s = await StartAsync("exp_limits");
        var ct = TestContext.Current.CancellationToken;
        await s.ClientsAsync(4);

        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "f=name:eq:nobody" }, ct), 422, "export-empty", ct);
        s.Options.SafetyLimit = 3;
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct), 422, "export-too-large", ct);
        s.Options.SafetyLimit = 1_000_000;
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "nope", query = "" }, ct), 400, "unknown-list", ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "sort=unknownField" }, ct), 400, "unknown-sort-field", ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "status=Sideways" }, ct), 400, "bad-value", ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "data-issues", query = "" }, ct)).StatusCode);

        s.Options.InlineRowLimit = 1;
        s.Options.PerUser = 2;
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct)).StatusCode);
        }

        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct), 429, "too-many-exports", ct);
    }

    [Fact]
    public async Task A_queued_export_is_canceled_at_once_and_an_administrator_canceling_it_notifies_its_requester()
    {
        await using var s = await StartAsync("exp_cancel");
        var ct = TestContext.Current.CancellationToken;
        await s.ClientsAsync(3);
        s.Options.InlineRowLimit = 1;

        var own = (string)(await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct), ct, HttpStatusCode.Accepted))["id"]!;
        Assert.Equal(HttpStatusCode.NoContent, (await s.Lawyer.PostAsync($"/api/exports/{own}/cancel", null, ct)).StatusCode);
        Assert.Equal("Canceled", (string)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/exports/{own}", ct))!["state"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Lawyer.PostAsync($"/api/exports/{own}/cancel", null, ct)).StatusCode);

        var other = (string)(await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct), ct, HttpStatusCode.Accepted))["id"]!;
        Assert.Equal(HttpStatusCode.NoContent, (await s.Admin.PostAsync($"/api/exports/{other}/cancel", null, ct)).StatusCode);
        Assert.Equal(0, await s.PassAsync()); // nothing left to run
        var bell = (await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!["items"]!.AsArray();
        Assert.Single(bell, n => (string)n!["values"]!["outcome"]! == "canceled"); // only the administrator's cancel
        Assert.DoesNotContain(InMemoryFileStore.Files.Keys, k => k.StartsWith("tenants/exp_cancel/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_worker_checks_the_Profile_again_and_a_download_checks_the_User_again()
    {
        await using var s = await StartAsync("exp_permission");
        var ct = TestContext.Current.CancellationToken;
        await s.ClientsAsync(3);

        // A file with full CPFs, then the same sign-in name without the Administrator: the file is theirs, the Permission is gone.
        var full = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct), ct, HttpStatusCode.Created);
        Assert.True((bool)full["fullTaxIds"]!);
        var plainAna = s.Factory.CreateClient().As("ana.admin", "exp_permission", "user");
        await AssertProblemAsync(plainAna.PostAsync($"/api/exports/{(string)full["id"]!}/download", null, ct), 403, "permission-lost", ct);

        // A background Export whose requester no longer holds its Profile when the worker starts it.
        s.Options.InlineRowLimit = 1;
        var queued = (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct), ct, HttpStatusCode.Accepted))["id"]!;
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            // Ana signed in again without the tenant-admin role: the worker reads the role as of that sign-in.
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Identity.Infrastructure.IdentityDbContext>().Users
                .Where(u => u.Login == "ana.admin").ExecuteUpdateAsync(u => u.SetProperty(x => x.SignInAdministrator, false), ct);
        }

        await s.PassAsync();
        var failed = await s.Admin.GetFromJsonAsync<JsonObject>($"/api/exports/{queued}", ct);
        Assert.Equal("Failed", (string)failed!["state"]!);
        Assert.Equal("permission-lost", (string)failed["errorCode"]!);
    }

    [Fact]
    public async Task An_API_client_that_never_opened_the_web_app_gets_its_background_export_and_the_worker_reads_this_sign_in()
    {
        await using var s = await StartAsync("exp_api_client");
        var ct = TestContext.Current.CancellationToken;
        await s.ClientsAsync(3);
        s.Options.InlineRowLimit = 1;

        // Never called /api/me/access: requesting the Export records the sign-in the worker re-checks.
        var carla = s.Factory.CreateClient().As("carla.api", "exp_api_client", "tenant-admin", "user");
        var first = (string)(await JsonAsync(await carla.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct), ct, HttpStatusCode.Accepted))["id"]!;

        // Ana's record says her last sign-in had no tenant-admin role; this request has it, and the worker goes by this one.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Identity.Infrastructure.IdentityDbContext>().Users
                .Where(u => u.Login == "ana.admin").ExecuteUpdateAsync(u => u.SetProperty(x => x.SignInAdministrator, false), ct);
        }

        var second = (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct), ct, HttpStatusCode.Accepted))["id"]!;
        await s.PassAsync();
        foreach (var (client, id) in new[] { (carla, first), (s.Admin, second) })
        {
            var export = (await client.GetFromJsonAsync<JsonObject>($"/api/exports/{id}", ct))!;
            Assert.True((string?)export["state"] == "Ready", export.ToJsonString());
            Assert.Equal(3, (int)export["rowsWritten"]!);
        }
    }

    [Fact]
    public async Task Files_expire_after_the_retention_and_the_record_stays()
    {
        await using var s = await StartAsync("exp_expiry");
        var ct = TestContext.Current.CancellationToken;
        await s.ClientsAsync(2);
        var created = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct), ct, HttpStatusCode.Created);
        var id = Guid.Parse((string)created["id"]!);
        var expiresAt = DateTimeOffset.Parse((string)created["expiresAt"]!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange((expiresAt - DateTimeOffset.UtcNow).TotalDays, 6.9, 7.1); // the default Tenant Setting: 7 days

        await s.DbAsync(db => db.Exports.Where(e => e.Id == id).ExecuteUpdateAsync(u => u.SetProperty(e => e.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)), ct));
        await using (var scope = s.Factory.Services.CreateTenantScope("exp_expiry"))
        {
            await ActivatorUtilities.CreateInstance<ExportsCleanup>(scope.ServiceProvider).RunAsync(ct);
        }

        var expired = await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/exports/{id}", ct);
        Assert.Equal("Expired", (string)expired!["state"]!);
        await AssertProblemAsync(s.Lawyer.PostAsync($"/api/exports/{id}/download", null, ct), 409, "export-expired", ct);
        Assert.DoesNotContain(InMemoryFileStore.Files.Keys, k => k.StartsWith("tenants/exp_expiry/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_export_that_fails_or_is_cut_off_never_stays_running_and_leaves_no_file()
    {
        await using var s = await StartAsync("exp_broken");
        var ct = TestContext.Current.CancellationToken;

        // Inline: the write fails half-way; the request fails, the Export is Failed, the part written is gone.
        var inline = await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = BrokenSource.ListKey, query = "" }, ct);
        Assert.Equal(HttpStatusCode.InternalServerError, inline.StatusCode);
        var failed = await s.DbAsync(db => db.Exports.AsNoTracking().SingleAsync(e => e.ListKey == BrokenSource.ListKey, ct));
        Assert.Equal((ExportState.Failed, "failed", true), (failed.State, failed.ErrorCode, failed.FilesCleared));

        // In the worker: after its retries it fails for good, and nothing is left in the store.
        s.Options.InlineRowLimit = 1;
        BrokenSource.Rows = 3;
        var queued = (string)(await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = BrokenSource.ListKey, query = "" }, ct), ct, HttpStatusCode.Accepted))["id"]!;
        for (var i = 0; i < 3; i++)
        {
            await s.PassAsync();
        }

        var background = await s.DbAsync(db => db.Exports.AsNoTracking().SingleAsync(e => e.Id == Guid.Parse(queued), ct));
        Assert.Equal((ExportState.Failed, true), (background.State, background.FilesCleared));
        Assert.DoesNotContain(InMemoryFileStore.Files.Keys, k => k.StartsWith("tenants/exp_broken/", StringComparison.Ordinal));

        // An inline Export whose request died before recording anything is failed by the clean-up.
        var stale = await s.DbAsync(async db =>
        {
            var e = Export.Request("clients", "", "csv", "bruno.lawyer", Guid.NewGuid(), false, false, 1, "clientes.csv", inline: true, DateTimeOffset.UtcNow.AddHours(-1));
            e.Start(1, DateTimeOffset.UtcNow.AddHours(-1));
            db.Exports.Add(e);
            await db.SaveChangesAsync(ct);
            return e.Id;
        });
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await ActivatorUtilities.CreateInstance<ExportsCleanup>(scope.ServiceProvider).RunAsync(ct);
        }

        Assert.Equal("interrupted", await s.DbAsync(db => db.Exports.Where(e => e.Id == stale).Select(e => e.ErrorCode).SingleAsync(ct)));
    }

    [Fact]
    public async Task Canceling_an_export_that_already_ended_is_refused()
    {
        await using var s = await StartAsync("exp_cancel_ended");
        var ct = TestContext.Current.CancellationToken;
        await s.ClientsAsync(2);
        s.Options.InlineRowLimit = 1;
        var id = (string)(await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct), ct, HttpStatusCode.Accepted))["id"]!;
        await s.PassAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await s.Admin.PostAsync($"/api/exports/{id}/cancel", null, ct)).StatusCode);
        var ready = (await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/exports/{id}", ct))!;
        Assert.Equal("Ready", (string)ready["state"]!);
        Assert.Null(ready["canceledBy"]?.GetValue<string>());
        Assert.Equal(1, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/exports/limits", ct))!["inlineRowLimit"]!);
    }

    [Fact]
    public async Task An_administrator_cancels_a_running_export_and_its_requester_is_told()
    {
        await using var s = await StartAsync("exp_admin_cancel");
        var ct = TestContext.Current.CancellationToken;
        s.Options.InlineRowLimit = 1;
        var id = (string)(await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = SlowSource.ListKey, query = "" }, ct), ct, HttpStatusCode.Accepted))["id"]!;
        await s.Runner.StartDueAsync([s.Tenant], ct);
        for (var i = 0; i < 100 && (string)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/exports/{id}", ct))!["state"]! != "Running"; i++)
        {
            await Task.Delay(100, ct);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await s.Admin.PostAsync($"/api/exports/{id}/cancel", null, ct)).StatusCode);
        await s.Runner.DrainAsync().WaitAsync(TimeSpan.FromSeconds(60), ct);

        var canceled = (await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/exports/{id}", ct))!;
        Assert.Equal("Canceled", (string)canceled["state"]!);
        Assert.Equal("ana.admin", (string)canceled["canceledBy"]!);
        var bell = (await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!["items"]!.AsArray();
        Assert.Single(bell, n => (string)n!["values"]!["outcome"]! == "canceled");
        Assert.DoesNotContain(InMemoryFileStore.Files.Keys, k => k.StartsWith("tenants/exp_admin_cancel/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_background_export_left_without_a_job_or_a_notice_is_recovered_and_the_audit_pages_by_keyset()
    {
        await using var s = await StartAsync("exp_recover");
        var ct = TestContext.Current.CancellationToken;
        await s.ClientsAsync(3);
        s.Options.InlineRowLimit = 1;

        // Saved, but the request died before its job was queued.
        var orphan = await s.DbAsync(async db =>
        {
            var e = Export.Request("clients", "", "csv", "bruno.lawyer", Guid.NewGuid(), false, false, 3, "clientes.csv", inline: false, DateTimeOffset.UtcNow.AddMinutes(-10));
            db.Exports.Add(e);
            await db.SaveChangesAsync(ct);
            return e.Id;
        });
        await s.DbAsync(db => db.Exports.Where(e => e.Id == orphan).ExecuteUpdateAsync(u => u.SetProperty(e => e.ProfileId, s.LawyerProfile), ct));
        await s.NotifierAsync();
        Assert.NotNull(await s.DbAsync(db => db.Exports.Where(e => e.Id == orphan).Select(e => e.JobId).SingleAsync(ct)));
        Assert.Equal(1, await s.PassAsync());
        Assert.Equal(ExportState.Ready, await s.DbAsync(db => db.Exports.Where(e => e.Id == orphan).Select(e => e.State).SingleAsync(ct)));

        // Its notice was lost (as if the notification failed): the notifier announces it once.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Notifications.Infrastructure.NotificationsDbContext>().Notifications.ExecuteDeleteAsync(ct);
        }

        await s.DbAsync(db => db.Exports.Where(e => e.Id == orphan).ExecuteUpdateAsync(u => u
            .SetProperty(e => e.NotifiedAt, (DateTimeOffset?)null).SetProperty(e => e.FinishedAt, DateTimeOffset.UtcNow.AddMinutes(-5)), ct));
        await s.NotifierAsync();
        await s.NotifierAsync();
        Assert.Single((await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!["items"]!.AsArray(), n => (string)n!["values"]!["outcome"]! == "ready");

        // The audit, newest first, in keyset pages of 2.
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await s.Admin.PostAsJsonAsync("/api/exports", new { list = "clients", query = $"sort=name&n={i}" }, ct)).StatusCode);
        }

        var seen = new List<string>();
        string? after = null;
        do
        {
            var page = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/exports?scope=all&pageSize=2{(after is null ? "" : $"&after={after}")}", ct))!;
            seen.AddRange(page["items"]!.AsArray().Select(e => (string)e!["id"]!));
            after = (string?)page["next"];
        }
        while (after is not null && seen.Count < 20);

        Assert.Equal(4, seen.Count);
        Assert.Equal(4, seen.Distinct().Count());
        Assert.Equal(orphan.ToString(), seen[^1]); // the oldest last
    }

    [Fact]
    public async Task Contacts_are_in_the_Clients_export_only_with_clients_export_contacts_and_the_worker_checks_it_again()
    {
        await using var s = await StartAsync("exp_contacts");
        var ct = TestContext.Current.CancellationToken;
        var created = await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new
            {
                kind = "Foreign",
                name = "Contato Fictício",
                emails = new[] { new { address = "contato@empresa.example", main = true } },
                phones = new[] { new { number = "(11) 98765-4321", main = true } },
                socialProfiles = new[] { new { handle = "https://www.linkedin.com/company/exemplo", main = true } },
            },
        }, ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        // The Administrator has every Permission: the file has the main contacts, and the Export says so.
        var full = await s.Admin.ExportStringAsync("clients", "", ct);
        Assert.Contains(";\"E-mail\";\"Telefone\";\"Rede social\"", full.Split('\n')[0], StringComparison.Ordinal);
        Assert.Contains("contato@empresa.example", full, StringComparison.Ordinal);
        Assert.Contains("(11) 98765-4321", full, StringComparison.Ordinal);
        Assert.Contains("linkedin.com/company/exemplo", full, StringComparison.Ordinal);

        // The default Advogado hasn't it: no contact columns at all.
        var plain = await s.Lawyer.ExportStringAsync("clients", "", ct);
        Assert.DoesNotContain("E-mail", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("contato@empresa.example", plain, StringComparison.Ordinal);

        // Granted to the lawyer's Profile: a background Export records it; revoked before the worker starts: permission-lost.
        await PermissionAsync(s, grant: true);
        s.Options.InlineRowLimit = 0;
        var queued = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct), ct, HttpStatusCode.Accepted);
        Assert.True((bool)queued["contacts"]!);
        await PermissionAsync(s, grant: false);
        await s.PassAsync();
        var failed = await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/exports/{queued["id"]}", ct);
        Assert.Equal(("Failed", "permission-lost"), ((string)failed!["state"]!, (string)failed["errorCode"]!));

        // Asked without it, granted meanwhile: the file stays without contacts (never more than was asked for).
        var without = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "clients", query = "" }, ct), ct, HttpStatusCode.Accepted);
        Assert.False((bool)without["contacts"]!);
        await PermissionAsync(s, grant: true);
        await s.PassAsync();
        var ready = await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/exports/{without["id"]}", ct);
        Assert.Equal(("Ready", false), ((string)ready!["state"]!, (bool)ready["contacts"]!));
        var file = System.Text.Encoding.UTF8.GetString(await s.Factory.CreateClient().GetByteArrayAsync(await s.LinkAsync(s.Lawyer, (string)without["id"]!), ct));
        Assert.DoesNotContain("contato@empresa.example", file, StringComparison.Ordinal);
    }

    /// <summary>Grants or revokes <c>clients.export-contacts</c> on the lawyer's Active Profile, as a Tenant Admin's change would.</summary>
    private static async Task PermissionAsync(Setup s, bool grant)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Identity.Infrastructure.IdentityDbContext>();
        var oracle = db.Database.ProviderName?.Contains("Oracle", StringComparison.Ordinal) == true;
        var sql = (grant, oracle) switch
        {
            (true, false) => "INSERT INTO profile_permission (profile_id, permission) VALUES ({0}, 'clients.export-contacts')",
            (true, true) => "INSERT INTO PROFILE_PERMISSION (PROFILE_ID, PERMISSION) VALUES ({0}, 'clients.export-contacts')",
            (false, false) => "DELETE FROM profile_permission WHERE profile_id = {0} AND permission = 'clients.export-contacts'",
            (false, true) => "DELETE FROM PROFILE_PERMISSION WHERE PROFILE_ID = {0} AND PERMISSION = 'clients.export-contacts'",
        };
        await db.Database.ExecuteSqlRawAsync(sql, [s.LawyerProfile], TestContext.Current.CancellationToken);
    }

    private sealed record Setup(ApiFactory Base, WebApplicationFactory<Program> Factory, string Tenant, HttpClient Admin, HttpClient Lawyer) : IAsyncDisposable
    {
        public ExportsOptions Options => Factory.Services.GetRequiredService<ExportsOptions>();

        public JobRunner Runner => Factory.Services.GetRequiredService<JobRunner>();

        /// <summary>The lawyer's Active Profile (the Tenant's default), as an Export stores it.</summary>
        public Guid LawyerProfile { get; init; }

        public async Task NotifierAsync()
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            await ActivatorUtilities.CreateInstance<ExportsNotifier>(scope.ServiceProvider).RunAsync(TestContext.Current.CancellationToken);
        }

        public async Task ClientsAsync(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var created = await Admin.PostAsJsonAsync("/api/clients", new
                {
                    person = new
                    {
                        kind = i == 0 ? "Individual" : "Foreign",
                        name = $"Cliente Fictício {i:D2}",
                        taxId = i == 0 ? "39053344705" : null,
                        addresses = i == 0
                            ? new object[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } }
                            : [new { street = "Main St", city = "Austin", country = "US", main = true }],
                    },
                }, TestContext.Current.CancellationToken);
                Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            }
        }

        public async Task<string> LinkAsync(HttpClient user, string id)
        {
            var link = await JsonAsync(await user.PostAsync($"/api/exports/{id}/download", null, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
            return (string)link["url"]!;
        }

        public async Task<T> DbAsync<T>(Func<ExportsDbContext, Task<T>> work)
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            return await work(scope.ServiceProvider.GetRequiredService<ExportsDbContext>());
        }

        public async Task<int> PassAsync()
        {
            var runner = Factory.Services.GetRequiredService<JobRunner>();
            var started = await runner.StartDueAsync([Tenant], TestContext.Current.CancellationToken);
            await runner.DrainAsync();
            return started;
        }

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await Base.DisposeAsync();
        }
    }

    private async Task<Setup> StartAsync(string tenant)
    {
        var baseFactory = new ApiFactory(database);
        var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddSingleton(TestJob.Options);
            services.AddListExportSource<BrokenSource>();
            services.AddListExportSource<SlowSource>();
        }));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        foreach (var user in new[] { admin, lawyer })
        {
            // The Tenant knows a User once they signed in (the web reads their access first); the worker runs only for known Users.
            Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/me/access", TestContext.Current.CancellationToken)).StatusCode);
        }

        var access = (await lawyer.GetFromJsonAsync<JsonObject>("/api/me/access", TestContext.Current.CancellationToken))!;
        return new Setup(baseFactory, factory, tenant, admin, lawyer) { LawyerProfile = Guid.Parse((string)access["activeProfile"]!["id"]!) };
    }

    /// <summary>A long list: a row every 20 ms, so a test can cancel it while it runs.</summary>
    private sealed class SlowSource : IListExportSource
    {
        public const string ListKey = "slow-test-list";

        public string Key => ListKey;

        public string FileStem => "lenta";

        public IReadOnlyDictionary<string, string> Names { get; } = new Dictionary<string, string> { ["pt-BR"] = "Lenta" };

        public IReadOnlyList<string> Permissions => [];

        public Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken) =>
            Task.FromResult(new ListExportPlan(ListExport.Of(5_000, () => RowsAsync(cancellationToken), [("n", (int n) => n)]), []));

        private static async IAsyncEnumerable<int> RowsAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            for (var i = 0; i < 5_000; i++)
            {
                await Task.Delay(20, ct);
                yield return i;
            }
        }
    }

    /// <summary>A list whose rows fail after the first one, as a database error half-way would.</summary>
    private sealed class BrokenSource : IListExportSource
    {
        public const string ListKey = "broken-test-list";

        public static int Rows { get; set; } = 1;

        public string Key => ListKey;

        public string FileStem => "quebrada";

        public IReadOnlyDictionary<string, string> Names { get; } = new Dictionary<string, string> { ["pt-BR"] = "Quebrada" };

        public IReadOnlyList<string> Permissions => [];

        public Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken) =>
            Task.FromResult(new ListExportPlan(ListExport.Of(Rows, RowsAsync, [("n", (int n) => n)]), []));

        private static async IAsyncEnumerable<int> RowsAsync()
        {
            yield return 1;
            await Task.Yield();
            throw new InvalidOperationException("synthetic failure half-way");
        }
    }

    private static async Task AssertProblemAsync(Task<HttpResponseMessage> call, int status, string code, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True((int)response.StatusCode == status, $"{response.StatusCode}: {body}");
        Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
