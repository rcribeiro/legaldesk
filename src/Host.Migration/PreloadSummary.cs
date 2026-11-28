using LegalDesk.Platform.Migration.Contracts;

namespace LegalDesk.Host.Migration;

/// <summary>Prints and serializes a Pre-load report. Only counts, codes and legacy IDs (ADR-0025).</summary>
internal static class PreloadSummary
{
    public static void Print(PreloadReport report, bool dryRun)
    {
        Console.WriteLine();
        Console.WriteLine(dryRun ? "Readiness Scan (dry run, nothing written)" : "Pre-load");
        foreach (var (entity, r) in report.Entities.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            Console.WriteLine($"  {entity,-8} read {r.Read,6}  created {r.Created,6}  updated {r.Updated,6}  problems {r.Problems.Count,5}  warnings {r.Warnings.Count,5}");
            foreach (var g in r.Problems.GroupBy(p => p.Code).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                Console.WriteLine($"           problem  {g.Key,-28} {g.Count(),5}");
            }

            foreach (var g in r.Warnings.GroupBy(w => w.Code).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                Console.WriteLine($"           warning  {g.Key,-28} {g.Count(),5}");
            }

            foreach (var (key, value) in r.Totals.OrderBy(t => t.Key, StringComparer.Ordinal))
            {
                Console.WriteLine($"           total    {key,-28} {value,5}");
            }
        }
        Console.WriteLine(report.Ready ? "Ready: no row was left behind." : "Not ready: fix the problems in the source (or decide them) and run again.");
    }

    public static object ToJson(PreloadReport report) => report.Entities.OrderBy(e => e.Key, StringComparer.Ordinal).ToDictionary(
        e => e.Key,
        e => new
        {
            e.Value.Read,
            e.Value.Created,
            e.Value.Updated,
            problems = e.Value.Problems.OrderBy(p => p.Code, StringComparer.Ordinal).ThenBy(p => p.LegacyId, StringComparer.Ordinal),
            warnings = e.Value.Warnings.OrderBy(w => w.Code, StringComparer.Ordinal).ThenBy(w => w.LegacyId, StringComparer.Ordinal),
            totals = e.Value.Totals.OrderBy(t => t.Key, StringComparer.Ordinal).ToDictionary(t => t.Key, t => t.Value),
        });
}
