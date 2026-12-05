using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The items a platform Pre-bill holds, for Time &amp; Expense's Pre-load (<see cref="IPlatformPrebillItems"/>): lines by the
/// <c>prebill_line.source_id</c> index, 500 ids a statement, on a Pre-bill in any state but Canceled (a canceled one released its items).
/// </summary>
internal sealed class PlatformPrebillItems(BillingDbContext db) : IPlatformPrebillItems
{
    private const int Chunk = 500;

    public async Task<IReadOnlySet<Guid>> HeldAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        var held = new HashSet<Guid>();
        foreach (var chunk in itemIds.Distinct().Chunk(Chunk))
        {
            held.UnionWith(await db.PrebillLines.AsNoTracking()
                .Where(l => chunk.Contains(l.SourceId) && db.Prebills.Any(p => p.Id == l.PrebillId && p.State != PrebillState.Canceled))
                .Select(l => l.SourceId).Distinct().ToListAsync(cancellationToken));
        }

        return held;
    }
}
