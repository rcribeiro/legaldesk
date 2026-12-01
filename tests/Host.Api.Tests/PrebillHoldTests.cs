using System.Net;
using System.Net.Http.Json;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The hold setting's building blocks (docs/specs/time-review-by-matter.md plan step 8, Example 19 without the Pre-bill):
/// <c>billing.holdPrebillsUntilTimeReviewed</c> is off by default, and <see cref="ITimeBillingReview"/> counts a Matter's
/// billable entries still waiting for Billing Review. Synthetic data only.
/// </summary>
public sealed class PrebillHoldTests(DatabaseFixture database)
{
    [Fact]
    public async Task The_setting_is_off_by_default_and_unreviewed_billable_time_is_counted_per_Matter()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "prebill_hold";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var settings = await WorkGroupTeam.JsonAsync(await team.Admin.GetAsync("/api/configuration/settings", ct), ct);
        Assert.False((bool)settings["values"]!["billing.holdPrebillsUntilTimeReviewed"]!);

        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3).AddDays(-1));
        var ids = new List<string>();
        foreach (var minutes in new[] { 60, 30 })
        {
            ids.Add((string)(await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", new
            {
                professionalId = team.Bruno,
                matterId = team.Matter,
                activityTypeId = team.ActivityType,
                workedOn = $"{day:yyyy-MM-dd}",
                minutes,
                narrative = "Pesquisa fictícia",
            }, ct), ct, HttpStatusCode.Created))["id"]!);
        }

        async Task<IReadOnlyList<UnreviewedTime>> WaitingAsync()
        {
            await using var scope = factory.Services.CreateTenantScope(tenant);
            return await scope.ServiceProvider.GetRequiredService<ITimeBillingReview>().UnreviewedAsync([Guid.Parse(team.Matter)], day.AddDays(-3), day, ct);
        }

        Assert.Equal(2, Assert.Single(await WaitingAsync()).Entries);
        var entry = await WorkGroupTeam.JsonAsync(await team.Admin.GetAsync($"/api/time-entries/{ids[0]}", ct), ct);
        await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/time-entries/billing-review", new
        {
            action = "mark-reviewed",
            items = new[] { new { id = ids[0], version = (int)entry["version"]! } },
        }, ct), ct);
        Assert.Equal(1, Assert.Single(await WaitingAsync()).Entries);

        // PrebillHold: off (the default), nothing holds; on, the arrangement waits with time-not-reviewed and the Matter's count.
        async Task<LegalDesk.Modules.Billing.Application.PrebillHoldResult?> CheckAsync()
        {
            await using var scope = factory.Services.CreateTenantScope(tenant);
            return await scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.Billing.Application.PrebillHold>()
                .CheckAsync([Guid.Parse(team.Matter)], day.AddDays(-3), day, ct);
        }

        Assert.Null(await CheckAsync());
        settings = await WorkGroupTeam.JsonAsync(await team.Admin.GetAsync("/api/configuration/settings", ct), ct);
        await WorkGroupTeam.JsonAsync(await team.Admin.PutAsJsonAsync("/api/configuration/settings", new
        {
            basedOn = (int)settings["version"]!,
            values = new Dictionary<string, object?> { ["billing.holdPrebillsUntilTimeReviewed"] = true },
        }, ct), ct);
        var held = await CheckAsync();
        Assert.Equal(("time-not-reviewed", 1), (held!.Code, Assert.Single(held.Matters).Entries));
    }
}
