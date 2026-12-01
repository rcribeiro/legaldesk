using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// Routing of a unit (docs/specs/prebill-emission.md §3.4 step 2): an arrangement's coverage rows of one Item Kind, intersected with
/// the batch's period, give the days it bills per Matter. Days outside belong to another arrangement or to nobody (the Coverage
/// Check's <c>not-covered</c>). With no "from", a row bills from its own first month: earlier work was another arrangement's.
/// </summary>
public static class PrebillRouting
{
    public static IReadOnlyList<MatterDays> Ranges(IEnumerable<BillingCoverage> coverage, ItemKind kind, DateOnly? from, DateOnly to)
    {
        var ranges = new List<MatterDays>();
        foreach (var row in coverage.Where(c => c.ItemKind == kind).OrderBy(c => c.MatterId).ThenBy(c => c.FromMonth))
        {
            var start = from is { } f && f > row.FromMonth ? f : row.FromMonth;
            var end = row.ToMonth is { } last && last.AddMonths(1).AddDays(-1) < to ? last.AddMonths(1).AddDays(-1) : to;
            if (start <= end)
            {
                ranges.Add(new MatterDays(row.MatterId, start, end));
            }
        }

        return ranges;
    }
}
