using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Caching;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The review grid's combobox choices for one Pre-bill (docs/specs/prebill-review-ux-v2.md §4.1, §11 "Browser memory"): the active
/// Activity Types and the Professionals a line may be billed as, with their Category in the month the Pre-bill's fees end. They depend
/// only on that month, so they are kept in a <see cref="BoundedCache"/> keyed by Tenant schema and month, shared by every Pre-bill of
/// the month. They are hints, not rules: a review edit
/// checks the type and the Professional again under its lock and refuses an inactive one in the cell, so an entry a few minutes old
/// is harmless; the expiry bounds both memory and that age.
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

        return await cache.Cache.GetOrLoadAsync(
            new Key(schema, month),
            () => choices.ListAsync(month, CancellationToken.None),
            Expiry,
            SizeOf,
            ct);
    }

    /// <summary>Approximate bytes: about 80 B per entry plus its text (UTF-16).</summary>
    private static long SizeOf(ReviewEditChoices c) =>
        c.ActivityTypes.Sum(t => 80L + (t.Name.Length * 2)) + c.Professionals.Sum(p => 96L + ((p.Initials.Length + p.Name.Length) * 2));

    private sealed record Key(string Schema, DateOnly Month);
}
