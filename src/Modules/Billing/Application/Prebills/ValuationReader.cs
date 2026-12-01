using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>The stored valuations of a page of entries (emission, the Parity Run): projected without the trace, by id in IN lists of 500.</summary>
internal interface IValuationReader
{
    Task<IReadOnlyDictionary<Guid, ValuedEntry>> ReadAsync(IReadOnlyCollection<Guid> entryIds, CancellationToken ct);
}

internal sealed class ValuationReader(BillingDbContext db) : IValuationReader
{
    public const int Chunk = 500;

    public async Task<IReadOnlyDictionary<Guid, ValuedEntry>> ReadAsync(IReadOnlyCollection<Guid> entryIds, CancellationToken ct)
    {
        var found = new Dictionary<Guid, ValuedEntry>(entryIds.Count);
        foreach (var chunk in entryIds.Chunk(Chunk))
        {
            var ids = chunk.ToList();
            foreach (var v in await db.Valuations.AsNoTracking().Where(v => ids.Contains(v.TimeEntryId))
                .Select(v => new ValuedEntry(v.TimeEntryId, v.Rate, v.Currency, v.Value, v.CategoryId, v.InvoiceCategoryId, v.Fingerprint, v.Problem)).ToListAsync(ct))
            {
                found[v.TimeEntryId] = v;
            }
        }

        return found;
    }
}
