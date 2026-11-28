using System.Globalization;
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
        Console.WriteLine((report.Ready, dryRun) switch
        {
            (true, true) => "Ready: every row can be migrated. Run the Pre-load next.",
            (true, false) => "Done: every row was migrated.",
            (false, true) => "Not ready: the rows with problems would be left behind. Fix them in the source (or decide them) and run again.",
            (false, false) => "Done, except the rows with problems: they were left behind. Fix them in the source (or decide them) and run again; it is safe to repeat.",
        });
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

    /// <summary>
    /// One line per problem with its local detail (name, tax ID), for fixing rows in the source. Semicolon-separated with a
    /// BOM so Excel in pt-BR opens it directly. Contains personal data: local only (ADR-0025).
    /// </summary>
    public static string ToDetailsCsv(PreloadReport report)
    {
        var csv = new System.Text.StringBuilder("entity;problem;legacy_id;detail\r\n");
        foreach (var (entity, r) in report.Entities.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            foreach (var p in r.Problems.OrderBy(p => p.Code, StringComparer.Ordinal).ThenBy(p => p.LegacyId, StringComparer.Ordinal))
            {
                var detail = r.LocalDetails.GetValueOrDefault(p)?.Replace("\"", "\"\"", StringComparison.Ordinal);
                csv.Append(CultureInfo.InvariantCulture, $"{entity};{p.Code};{p.LegacyId};\"{detail}\"\r\n");
            }
        }
        return csv.ToString();
    }
}
