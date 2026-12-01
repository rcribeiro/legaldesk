using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// A child Matter (one with a Parent Matter) is billed by its parent's arrangements, never one of its own (billing-arrangements §2
/// rule 16, decided by the product owner 2026-12-01): each Item Kind of the child, in a month, is covered by the arrangement that
/// covers the parent's same kind that month. A kind the parent has no coverage for is not constrained (the Coverage Check reports it).
/// </summary>
internal static class ChildCoverage
{
    public const string Code = "child-matter-rides-parent";

    /// <summary>The arrangement covering each kind of the parent in <paramref name="month"/> (one query over the parent's rows).</summary>
    public static async Task<Dictionary<ItemKind, (Guid Id, string Code, string Name)>> ParentArrangementsAsync(BillingDbContext db, Guid parentId, DateOnly month, CancellationToken ct)
    {
        var start = Months.Start(month);
        return (await db.Coverage.AsNoTracking()
                .Where(c => c.MatterId == parentId && c.FromMonth <= start && (c.ToMonth == null || c.ToMonth >= start))
                .Join(db.Arrangements, c => c.ArrangementId, a => a.Id, (c, a) => new { c.ItemKind, a.Id, a.Code, a.Name })
                .ToListAsync(ct))
            .GroupBy(r => r.ItemKind).ToDictionary(g => g.Key, g => (g.First().Id, g.First().Code, g.First().Name));
    }

    public static string Message(string parentCode, string arrangementCode, string arrangementName) =>
        $"This Matter is a child of {parentCode}: it is billed by its parent's arrangement {arrangementCode} · {arrangementName}.";
}
