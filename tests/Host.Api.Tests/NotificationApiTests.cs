using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Domain;
using LegalDesk.Platform.Identity.Infrastructure;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Notifications.Application;
using LegalDesk.Platform.Notifications.Contracts;
using LegalDesk.Platform.Notifications.Domain;
using LegalDesk.Platform.Notifications.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Notifications (ADR-0047 §10): the bell, per-User preferences and e-mail through the worker. Synthetic Users only.</summary>
public sealed class NotificationApiTests(DatabaseFixture database)
{
    private const string Kind = "test.finished";

    [Fact]
    public async Task A_User_sees_their_own_notifications_in_the_bell_marks_them_read_and_nobody_else_sees_them()
    {
        await using var s = await StartAsync("notif_bell");
        var ct = TestContext.Current.CancellationToken;
        await s.NotifyAsync("bruno.lawyer", "1.204");
        await s.NotifyAsync("bruno.lawyer", "37");

        var bell = (await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!;
        Assert.Equal(2, (int)bell["unread"]!);
        var items = bell["items"]!.AsArray();
        Assert.Equal("37", (string)items[0]!["values"]!["rows"]!); // newest first
        Assert.Equal("/exports", (string)items[0]!["link"]!);
        Assert.Equal(0, (int)(await s.Admin.GetFromJsonAsync<JsonObject>("/api/notifications/unread-count", ct))!["unread"]!);

        var id = (string)items[0]!["id"]!;
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.PostAsync($"/api/notifications/{id}/read", null, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Lawyer.PostAsync($"/api/notifications/{id}/read", null, ct)).StatusCode);
        Assert.Equal(1, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/notifications/unread-count", ct))!["unread"]!);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Lawyer.PostAsync("/api/notifications/read-all", null, ct)).StatusCode);
        Assert.Equal(0, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/notifications/unread-count", ct))!["unread"]!);
    }

    [Fact]
    public async Task Each_User_chooses_in_app_and_e_mail_per_kind_and_the_e_mail_goes_out_through_the_worker_in_their_language()
    {
        await using var s = await StartAsync("notif_email");
        var ct = TestContext.Current.CancellationToken;
        await s.KnownUserAsync("bruno.lawyer", "bruno@example.invalid");

        var preferences = (await s.Lawyer.GetFromJsonAsync<JsonArray>("/api/notifications/preferences", ct))!;
        var mine = preferences.Single(p => (string)p!["kind"]! == Kind)!;
        Assert.True((bool)mine["inApp"]!);
        Assert.False((bool)mine["email"]!); // the kind's default

        await s.NotifyAsync("bruno.lawyer", "10");
        Assert.Equal(0, await s.PassAsync()); // no e-mail queued

        Assert.Equal(HttpStatusCode.NoContent, (await s.Lawyer.PutAsJsonAsync($"/api/notifications/preferences/{Kind}", new { inApp = false, email = true }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Lawyer.PutAsJsonAsync("/api/notifications/preferences/unknown.kind", new { inApp = true, email = true }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Lawyer.PutAsJsonAsync($"/api/me/preferences/locale", new { value = "es" }, ct)).StatusCode);
        await s.NotifyAsync("bruno.lawyer", "20");

        Assert.Equal(1, await s.PassAsync());
        var sent = Assert.Single(FakeEmail.Sent, m => m.To == "bruno@example.invalid");
        Assert.Equal("Prueba lista: 20 filas", sent.Subject);
        Assert.Contains("http://app.invalid/exports", sent.Body, StringComparison.Ordinal);
        Assert.Equal(1, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/notifications/unread-count", ct))!["unread"]!); // e-mail only: not in the bell
    }

    [Fact]
    public async Task An_e_mail_whose_queueing_failed_goes_out_through_the_outbox_and_links_are_app_paths_only()
    {
        await using var s = await StartAsync("notif_outbox");
        var ct = TestContext.Current.CancellationToken;
        await s.KnownUserAsync("bruno.lawyer", "bruno.outbox@example.invalid");
        Assert.Equal(HttpStatusCode.NoContent, (await s.Lawyer.PutAsJsonAsync($"/api/notifications/preferences/{Kind}", new { inApp = true, email = true }, ct)).StatusCode);
        await s.NotifyAsync("bruno.lawyer", "30");
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            // As if the queue had failed after the notification was saved: no job, not marked queued, saved two minutes ago.
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Jobs.Infrastructure.JobsDbContext>().Jobs.ExecuteDeleteAsync(ct);
            await scope.ServiceProvider.GetRequiredService<NotificationsDbContext>().Notifications.ExecuteUpdateAsync(u => u
                .SetProperty(n => n.EmailQueuedAt, (DateTimeOffset?)null).SetProperty(n => n.CreatedAt, DateTimeOffset.UtcNow.AddMinutes(-2)), ct);
        }

        // Two workers' outboxes at the same moment: one queues it, the other finds it claimed.
        async Task OutboxAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            await ActivatorUtilities.CreateInstance<NotificationsOutbox>(scope.ServiceProvider).RunAsync(ct);
        }

        await Task.WhenAll(OutboxAsync(), OutboxAsync(), OutboxAsync());
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Jobs.Infrastructure.JobsDbContext>().Jobs.CountAsync(ct));
        }

        Assert.Equal(1, await s.PassAsync());
        Assert.Single(FakeEmail.Sent, m => m.To == "bruno.outbox@example.invalid");

        Assert.True(Notification.IsAppPath("/exports?id=1"));
        Assert.False(Notification.IsAppPath("//evil.example/x"));
        Assert.False(Notification.IsAppPath("https://evil.example"));
        Assert.False(Notification.IsAppPath("/\\evil"));
        Assert.False(Notification.IsAppPath("exports"));
    }

    private sealed record Setup(ApiFactory Base, WebApplicationFactory<Program> Factory, string Tenant, HttpClient Admin, HttpClient Lawyer) : IAsyncDisposable
    {
        public async Task NotifyAsync(string recipient, string rows)
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            await scope.ServiceProvider.GetRequiredService<INotifications>()
                .NotifyAsync(new Notice(recipient, Kind, new Dictionary<string, string> { ["rows"] = rows }, "/exports"), TestContext.Current.CancellationToken);
        }

        public async Task KnownUserAsync(string login, string email)
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var user = TenantUser.Create(login, DateTimeOffset.UtcNow);
            user.Seen("Bruno Fictício", email, false, DateTimeOffset.UtcNow);
            db.Users.Add(user);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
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
        var factory = baseFactory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Email:AppUrl", "http://app.invalid");
            b.ConfigureTestServices(services =>
            {
                services.AddSingleton<IEmailSender, FakeEmail>();
                services.AddSingleton(TestJob.Options);
                services.AddNotificationKind(new NotificationKind(Kind, EmailByDefault: false, (locale, values) => locale switch
                {
                    "es" => new EmailText($"Prueba lista: {values["rows"]} filas", "Texto"),
                    _ => new EmailText($"Teste pronto: {values["rows"]} linhas", "Texto"),
                }));
            });
        });
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }

        return new Setup(baseFactory, factory, tenant, factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), factory.CreateClient().As("bruno.lawyer", tenant, "user"));
    }

    private sealed class FakeEmail : IEmailSender
    {
        public static readonly ConcurrentBag<EmailMessage> Sent = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }
}
