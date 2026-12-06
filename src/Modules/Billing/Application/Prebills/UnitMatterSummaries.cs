using LegalDesk.Modules.Legal.Contracts;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The Matter summaries one scope (a Pre-bill unit, a request) has read, so generation reads each Matter once: the emission reads
/// its Matters' codes and the reviewer flows then name the sections from the same summaries (ux-v2 §11, step 8b2c), no query more.
/// Scoped, so bounded by the scope's own Matters and gone with it; never shared across requests.
/// </summary>
internal sealed class UnitMatterSummaries(IMatterDirectory matters)
{
    private readonly Dictionary<Guid, MatterSummary> known = [];

    public async Task<IReadOnlyDictionary<Guid, MatterSummary>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var missing = ids.Where(id => !known.ContainsKey(id)).Distinct().ToList();
        if (missing.Count > 0)
        {
            foreach (var (id, summary) in await matters.GetAsync(missing, ct))
            {
                known[id] = summary;
            }
        }

        return ids.Distinct().Where(known.ContainsKey).ToDictionary(id => id, id => known[id]);
    }
}
