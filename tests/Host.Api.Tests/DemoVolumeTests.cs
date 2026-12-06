using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Demo;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// <c>make seed-volume</c> (docs/specs/prebill-review.md §8 step 12) at its small profile: set-based entries whose valuations a full
/// revaluation leaves unchanged, a real Pre-bill Batch emitting six Pre-bills (volume, deep, USD, per-invoice cap, Valor mínimo, deferred), and a re-run that
/// adds nothing. The seed waits for the worker, played here by job-runner passes. PostgreSQL only (the seed uses generate_series).
/// </summary>
public sealed class DemoVolumeTests(DatabaseFixture database)
{
    [Fact]
    public async Task The_small_volume_seed_makes_six_Pre_bills_through_a_real_batch_and_a_re_run_adds_nothing()
    {
        Assert.SkipWhen(database.Provider == DatabaseProvider.Oracle, "The volume seed is PostgreSQL-only (generate_series), as the local stack.");
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "demo_volume";
        await using var baseFactory = new ApiFactory(database);
        await using var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton(TestJob.Options)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm demo_volume", ct);
        }

        await DemoTenant.SeedAsync(factory.Services, ct, tenant);
        await SeedWithWorkerAsync(factory.Services, tenant, ct);

        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var time = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var prebills = await billing.Prebills.AsNoTracking().Where(p => p.State == PrebillState.InReview).ToListAsync(ct);
            Assert.Equal(6, prebills.Count);
            var profile = DemoVolume.Profiles["small"];
            var volume = prebills.Single(p => p.MatterCount == profile.Matters);
            Assert.Equal(profile.Entries, volume.LineCount);
            Assert.Contains(prebills, p => p.MatterCount == 1 && p.LineCount == profile.DeepPrebill);
            Assert.Contains(prebills, p => p.Currency == "USD" && p.LineCount == 150);
            Assert.Contains(prebills, p => p.Total == 20_000m); // the per-invoice cap binds
            Assert.Contains(prebills, p => p.Total == 80_000m); // the Valor mínimo tops the month up
            Assert.Contains(prebills, p => p.LineCount == 520); // 400 of the month and 120 deferred into it; 40 still deferred

            // Section Reviewers from the Matters: Carla, Marina and Lucas each review sections of the volume Pre-bill; one in ten has nobody
            // on its route and goes to the Default Pre-bill Reviewer, Carla (ADR-0060), so none is Sem revisor.
            // Bruno (Advogado) is on routes too but no longer reviews: no Profile of his grants prebills.review-own (owner decision 2026-12-04).
            var reviewers = await billing.PrebillMatters.AsNoTracking().Where(m => m.PrebillId == volume.Id).GroupBy(m => m.ReviewerProfessionalId)
                .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            Assert.Equal(3, reviewers.Count);
            Assert.DoesNotContain(reviewers, r => r.Key == null);
            Assert.Equal(profile.Matters / 10, await billing.PrebillMatters.AsNoTracking()
                .CountAsync(m => m.PrebillId == volume.Id && m.ReviewerOrigin == ReviewerOrigin.FirmDefault, ct));

            // The seeded valuations are the engine's own: a full revaluation (the nightly check) changes none and flags no Pre-bill.
            var bulk = await time.TimeEntries.AsNoTracking().Where(e => e.CreatedBy == TimeExpenseDemoData.VolumeAuthor).Select(e => e.Id).ToListAsync(ct);
            Assert.Equal(bulk.Count, await billing.Valuations.AsNoTracking().CountAsync(v => bulk.Contains(v.TimeEntryId), ct));
            var entries = bulk.Count;
            Assert.NotNull(await scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.Billing.Application.ValuationChecks>().NightlyAsync(ct));
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Messaging.Contracts.IOutboxDrain>().DrainAsync("valuation", ct);
            Assert.Equal(0, await billing.ValuationChanges.AsNoTracking().CountAsync(ct));
            Assert.False(await billing.Prebills.AsNoTracking().AnyAsync(p => p.ValuesChanged || p.ValuesChangedBy != null, ct));

            // A re-run keeps everything.
            await SeedWithWorkerAsync(factory.Services, tenant, ct);
            Assert.Equal(entries, await time.TimeEntries.AsNoTracking().CountAsync(e => e.CreatedBy == TimeExpenseDemoData.VolumeAuthor, ct));
            Assert.Equal(6, await billing.Prebills.AsNoTracking().CountAsync(p => p.State == PrebillState.InReview, ct));
        }
    }

    /// <summary>Runs the seed while job-runner passes play the worker, until the seed returns.</summary>
    private static async Task SeedWithWorkerAsync(IServiceProvider services, string tenant, CancellationToken ct)
    {
        var seed = DemoVolume.SeedAsync(services, "small", reset: false, ct, tenant);
        var runner = services.GetRequiredService<JobRunner>();
        while (!seed.IsCompleted)
        {
            await runner.StartDueAsync([tenant], ct);
            await runner.DrainAsync();
            await Task.WhenAny(seed, Task.Delay(200, ct));
        }

        await seed;
    }
}
