using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The issue part of <c>make seed</c> (<see cref="DemoIssue"/>, eyeball test of 2026-12-05): every office numbering Drafts gets an Invoice
/// series, and a Pre-bill with two Payors billed from two offices ends forwarded for Drafts, each office with its own Draft series; a re-run
/// changes nothing. The worker is played by job-runner passes.
/// </summary>
public sealed class DemoIssueTests(DatabaseFixture database)
{
    [Fact]
    public async Task The_seed_forwards_a_two_office_Pre_bill_for_Drafts_and_gives_every_Draft_office_an_Invoice_series()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "demo_issue";
        await using var baseFactory = new ApiFactory(database);
        await using var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton(TestJob.Options)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm demo_issue", ct);
        }

        await DemoTenant.SeedAsync(factory.Services, ct, tenant);
        var first = await SeedWithWorkerAsync(factory.Services, tenant, ct);
        Assert.NotNull(first);
        Assert.Equal(PrebillState.ForwardedDraft, first.State);

        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var offices = await billing.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == first.Id).Select(t => t.BillingOfficeId).Distinct().ToListAsync(ct);
            Assert.Equal(2, offices.Count);
            foreach (var office in offices)
            {
                Assert.True(await billing.InvoiceSeries.AnyAsync(s => s.OfficeId == office && s.Document == SeriesDocument.Draft && s.Active, ct));
                Assert.True(await billing.InvoiceSeries.AnyAsync(s => s.OfficeId == office && s.Document == SeriesDocument.Invoice && s.Active, ct));
            }

            // Every office with a Draft series has an Invoice series.
            Assert.False(await billing.InvoiceSeries.AnyAsync(s => s.Document == SeriesDocument.Draft && s.Active
                && !billing.InvoiceSeries.Any(i => i.OfficeId == s.OfficeId && i.Document == SeriesDocument.Invoice), ct));
        }

        // A re-run keeps the same Pre-bill.
        var again = await SeedWithWorkerAsync(factory.Services, tenant, ct);
        Assert.Equal(first.Id, again?.Id);
    }

    private static async Task<Modules.Billing.Demo.DemoPrebill?> SeedWithWorkerAsync(IServiceProvider services, string tenant, CancellationToken ct)
    {
        var seed = DemoIssue.SeedAsync(services, ct, tenant, _ => { });
        var runner = services.GetRequiredService<JobRunner>();
        while (!seed.IsCompleted)
        {
            await runner.StartDueAsync([tenant], ct);
            await runner.DrainAsync();
            await Task.WhenAny(seed, Task.Delay(200, ct));
        }

        return await seed;
    }
}
