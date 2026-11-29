using System.Globalization;
using LegalDesk.Platform.Migration.Contracts;

namespace LegalDesk.Host.Migration;

/// <summary>Prints and serializes a Pre-load report. Only counts, codes and legacy IDs (ADR-0025).</summary>
internal static class PreloadSummary
{
    public static void Print(PreloadReport report, bool dryRun)
    {
        Console.WriteLine();
        Console.WriteLine(dryRun ? "Readiness Scan (dry run: only this summary is stored in the Tenant)" : "Pre-load");
        foreach (var (entity, r) in report.Entities.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            Console.WriteLine($"  {entity,-8} read {r.Read,6}  created {r.Created,6}  updated {r.Updated,6}  merged {r.Merged,5}  problems {r.Problems.Count,5}  issues {r.Issues.Count,6}  warnings {r.Warnings.Count,5}");
            foreach (var g in r.Problems.GroupBy(p => p.Code).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                Console.WriteLine($"           problem  {g.Key,-28} {g.Count(),5}");
            }

            foreach (var g in r.Issues.GroupBy(i => i.Code).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                Console.WriteLine($"           issue    {g.Key,-28} {g.Count(),5}");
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
        PrintArchive(report, dryRun);
        Console.WriteLine();
        Console.WriteLine("problem = blocks the Cutover (fix it in the legacy system); issue = migrated, becomes a Data Issue (Pendência de");
        Console.WriteLine("cadastro) the firm fixes in LegalDesk before or after the Cutover; warning = an approved difference (Intentional Divergence).");
        Console.WriteLine((report.Ready, dryRun) switch
        {
            (true, true) => "Ready: every row can be migrated. Run the Pre-load next.",
            (true, false) => "Done: every row was migrated.",
            (false, true) => "Not ready: the rows with problems would be left behind and block the Cutover. Fix them in the legacy system and run again.",
            (false, false) => "Done, except the rows with problems: they were left behind and block the Cutover. Fix them in the legacy system and run again; it is safe to repeat.",
        });
        Console.WriteLine("The firm's Tenant Admins see this run in LegalDesk, Administração › Relatório de migração (the Migration Report).");
    }

    /// <summary>Volume, the largest tables and column coverage of the Legacy Archive (ADR-0029). Names and counts only.</summary>
    private static void PrintArchive(PreloadReport report, bool dryRun)
    {
        var tables = report.LegacyTables;
        if (tables.IsEmpty)
        {
            return;
        }

        var schemas = tables.Keys.Select(k => k[..k.IndexOf('.', StringComparison.Ordinal)]).Distinct().Count();
        var columns = tables.Values.Sum(t => t.Columns.Count);
        var mapped = tables.Values.Sum(t => t.MappedColumns.Count);
        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Legacy Archive{(dryRun ? " (would copy)" : "")}: {tables.Count:N0} tables in {schemas} schema(s), {tables.Values.Sum(t => t.Rows):N0} rows, {Size(tables.Values.Sum(t => t.EstimatedBytes ?? 0))}"));
        foreach (var (name, t) in tables.OrderByDescending(t => t.Value.Rows).Take(10))
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {name,-48} {t.Rows,14:N0} rows  {Size(t.EstimatedBytes ?? 0)}"));
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  Mapped into the new model: {mapped:N0} of {columns:N0} columns ({(columns == 0 ? 0 : 100.0 * mapped / columns):0.0}%); every other column is archived only."));
    }

    /// <summary>From Oracle's optimizer statistics, so an estimate; "size unknown" when the tables have none.</summary>
    private static string Size(long bytes) => bytes switch
    {
        0 => "size unknown",
        >= 1L << 30 => string.Create(CultureInfo.InvariantCulture, $"~{bytes / (double)(1L << 30):0.0} GB"),
        >= 1L << 20 => string.Create(CultureInfo.InvariantCulture, $"~{bytes / (double)(1L << 20):0.0} MB"),
        _ => string.Create(CultureInfo.InvariantCulture, $"~{Math.Max(1, bytes / 1024):0} KB"),
    };

    public static object ToJson(PreloadReport report) => new
    {
        entities = Entities(report),
        legacyTables = report.LegacyTables.OrderBy(t => t.Key, StringComparer.Ordinal).ToDictionary(t => t.Key, t => new
        {
            t.Value.Rows,
            t.Value.EstimatedBytes,
            t.Value.Archived,
            t.Value.Updated,
            t.Value.Unchanged,
            t.Value.DeletedInSource,
            columns = t.Value.Columns.Count,
            mapped = t.Value.MappedColumns,
            archivedOnly = t.Value.ArchivedOnlyColumns,
        }),
    };

    private static object Entities(PreloadReport report) => report.Entities.OrderBy(e => e.Key, StringComparer.Ordinal).ToDictionary(
        e => e.Key,
        e => new
        {
            e.Value.Read,
            e.Value.Created,
            e.Value.Updated,
            e.Value.Merged,
            problems = e.Value.Problems.OrderBy(p => p.Code, StringComparer.Ordinal).ThenBy(p => p.LegacyId, StringComparer.Ordinal),
            issues = e.Value.Issues.OrderBy(i => i.Code, StringComparer.Ordinal).ThenBy(i => i.LegacyId, StringComparer.Ordinal),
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
