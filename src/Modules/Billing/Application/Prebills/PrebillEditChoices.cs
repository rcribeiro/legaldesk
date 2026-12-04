using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Caching;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The review grid's combobox choices for one Pre-bill (docs/specs/prebill-review-ux-v2.md §4.1, §11 "Browser memory"): the active
/// Activity Types and the Professionals a line may be billed as, with their Category in the month the Pre-bill's fees end. They depend
/// only on that month and on the Activity Types and Professionals, so they are kept in a <see cref="BoundedCache"/> keyed by Tenant
/// schema, month and <see cref="IReviewEditChoices.StampAsync"/> (Time &amp; Expense's choices generation), shared by every Pre-bill of the month:
/// a change to an Activity Type or a Professional shows at once on every instance, a Person rename within the outbox's few seconds,
/// and the expiry only bounds memory. A review edit still checks the
/// type and the Professional again under its lock.
/// </summary>
internal sealed class PrebillEditChoices(BillingDbContext db, IReviewEditChoices choices, BoundedCache<PrebillEditChoices> cache, ITenantContext tenant)
{
    /// <summary>≤ 2,000 Professionals and 200 types are about 150 KB; 16 MB holds a hundred months at once.</summary>
    public const long SizeLimitBytes = 16L * 1024 * 1024;

    public static readonly TimeSpan Expiry = TimeSpan.FromMinutes(5);

    public async Task<ReviewEditChoices?> GetAsync(Guid prebillId, CancellationToken ct)
    {
        var schema = tenant.SchemaName;
        var feesTo = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => (DateOnly?)p.FeesTo).FirstOrDefaultAsync(ct);
        if (feesTo is not { } month)
        {
            return null;
        }

        var stamp = await choices.StampAsync(ct);
        return await cache.Cache.GetOrLoadAsync(
            new Key(schema, month, stamp),
            () => choices.ListAsync(month, CancellationToken.None),
            Expiry,
            SizeOf,
            ct);
    }

    /// <summary>Approximate bytes: about 80 B per entry plus its text (UTF-16).</summary>
    private static long SizeOf(ReviewEditChoices c) =>
        c.ActivityTypes.Sum(t => 80L + (t.Name.Length * 2)) + c.Professionals.Sum(p => 96L + ((p.Initials.Length + p.Name.Length) * 2));

    private sealed record Key(string Schema, DateOnly Month, string Stamp);
}
