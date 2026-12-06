using LegalDesk.Modules.Billing;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Host.Api;

/// <summary>
/// <c>Host.Api -- integrity-check [slug]</c> (<c>make integrity-check</c>): runs the nightly billing integrity check now, for one Tenant
/// or every Tenant (docs/specs/billing-integrity-check.md §3). Read-only over billing data; prints counts only.
/// </summary>
internal static class IntegrityCheckCommand
{
    public static async Task<int> RunAsync(IServiceProvider services, string? slug, CancellationToken ct)
    {
        List<string> slugs;
        await using (var scope = services.CreateAsyncScope())
        {
            slugs = await scope.ServiceProvider.GetRequiredService<TenancyDbContext>().Tenants.AsNoTracking()
                .Where(t => slug == null || t.Slug == slug).OrderBy(t => t.Slug).Select(t => t.Slug).ToListAsync(ct);
        }

        if (slugs.Count == 0)
        {
            Console.Error.WriteLine(slug is null ? "No Tenants." : $"No Tenant '{slug}'.");
            return 1;
        }

        foreach (var s in slugs)
        {
            await using var scope = services.CreateTenantScope(s);
            var (@checked, found, resolved, dropped, skipped) = await BillingModule.RunIntegrityCheckAsync(scope.ServiceProvider, ct);
            Console.WriteLine($"{s}: {@checked} subjects read, {found} findings seen, {resolved} resolved, {dropped} over the caps, {skipped} Pre-bills left for the next run.");
        }

        return 0;
    }
}
