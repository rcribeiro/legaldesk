using System.Net.Http.Json;
using System.Text.Json.Nodes;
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
/// The review-by-Matter Permissions' built-in grants (docs/specs/time-review-by-matter.md §3.10, plan step 4; ADR-0053 §3):
/// the billing and review-edit Permissions only to Sócio revisor, <c>billing-review-any</c> to no built-in Profile but the
/// Administrator, <c>view-all</c> to Administrador de faturamento; the migration undoes exactly what it granted.
/// </summary>
public sealed class TimeReviewPermissionsTests(DatabaseFixture database)
{
    private static readonly string[] ReviewKeys =
    [
        Permissions.TimeEntriesBillingReview, Permissions.TimeEntriesEditBillableTime, Permissions.TimeEntriesEditNarrative,
        Permissions.TimeEntriesTransfer, Permissions.TimeEntriesEditDay, Permissions.TimeEntriesRecordOnReview,
    ];

    [Fact]
    public async Task Sócio_revisor_gets_the_review_by_Matter_Permissions_and_Administrador_de_faturamento_sees_all_time()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "time_review_seed";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Tenancy.Application.TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        async Task<Dictionary<string, string[]>> BuiltInAsync() =>
            (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!
                .Where(p => (string?)p!["builtInKey"] is not null && !(bool)p!["locked"]!)
                .ToDictionary(p => (string)p!["builtInKey"]!, p => p!["permissions"]!.AsArray().Select(x => (string)x!).Order(StringComparer.Ordinal).ToArray());
        var profiles = await BuiltInAsync();
        Assert.Subset(profiles[BuiltInProfiles.Partner].ToHashSet(), ReviewKeys.ToHashSet());
        Assert.Contains(Permissions.TimeEntriesViewAll, profiles[BuiltInProfiles.BillingAdmin]);
        // Faturista and Administrador de faturamento get them for the Pre-bill review (GrantPrebillReviewEdits, prebill-review.md §3.13);
        // without a Matter route they use none outside a Pre-bill.
        var billing = new[] { BuiltInProfiles.BillingClerk, BuiltInProfiles.BillingAdmin };
        Assert.All(billing, key => Assert.Subset(profiles[key].ToHashSet(), ReviewKeys.ToHashSet()));
        foreach (var (key, permissions) in profiles.Where(p => p.Key != BuiltInProfiles.Partner && !billing.Contains(p.Key)))
        {
            Assert.Empty(permissions.Intersect(ReviewKeys));
        }

        Assert.All(profiles.Values, p => Assert.DoesNotContain(Permissions.TimeEntriesBillingReviewAny, p));

        async Task RunAsync(bool up)
        {
            await using var scope = factory.Services.CreateTenantScope(tenant);
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var builder = new MigrationBuilder(db.Database.ProviderName);
            var oracle = database.Provider == DatabaseProvider.Oracle;
            if (up)
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.TimeReviewSeed.Up(builder, oracle);
            }
            else
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.TimeReviewSeed.Down(builder, oracle);
            }

            foreach (var sql in builder.Operations.OfType<SqlOperation>())
            {
                await db.Database.ExecuteSqlRawAsync(sql.Sql, ct);
            }
        }

        await RunAsync(up: false);
        await RunAsync(up: false);
        var before = await BuiltInAsync();
        Assert.Empty(before[BuiltInProfiles.Partner].Intersect(ReviewKeys));
        Assert.DoesNotContain(Permissions.TimeEntriesViewAll, before[BuiltInProfiles.BillingAdmin]);
        Assert.Contains(Permissions.TimeEntriesViewAll, before[BuiltInProfiles.Partner]); // held before: never touched
        await RunAsync(up: true);
        await RunAsync(up: true);
        var again = await BuiltInAsync();
        Assert.All(profiles, kv => Assert.Equal(kv.Value, again[kv.Key]));
    }
}
