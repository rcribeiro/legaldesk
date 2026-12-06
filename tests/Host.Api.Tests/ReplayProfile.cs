using System.Globalization;
using System.Text.RegularExpressions;
using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// One line per module and test process, when <see cref="ReplayedTenantSchemaMigrator"/> records it: how many statements the
/// real migrations sent and what they cost by kind, and what replay will do instead. On stdout and, on CI, in the step summary,
/// which <c>scripts/test-oracle-shard.sh</c> repeats in the shard's log: it says where a Tenant's provisioning time goes.
/// </summary>
internal static partial class ReplayProfile
{
    private static readonly Lock Gate = new();

    public static void Write(DatabaseProvider provider, string module, IEnumerable<(string Sql, TimeSpan Took)> statements, TimeSpan recorded, OracleReplay.DataPlan data)
    {
        var c = CultureInfo.InvariantCulture;
        var all = statements.ToList();
        var kinds = all.GroupBy(s => Kind(s.Sql))
            .Select(g => (Kind: g.Key, Count: g.Count(), Seconds: g.Sum(s => s.Took.TotalSeconds)))
            .OrderByDescending(k => k.Seconds)
            .Take(6)
            .Select(k => string.Create(c, $"{k.Kind} {k.Count} / {k.Seconds:F2} s"));
        var line = string.Create(c, $"Replay recording on {provider}, {module}: {all.Count} statements recorded in {recorded.TotalSeconds:F2} s ({string.Join(", ", kinds)})");
        if (provider == DatabaseProvider.Oracle)
        {
            var kept = all.Where((_, i) => !data.Left.Contains(i)).Select(s => s.Sql).ToList();
            line += string.Create(c, $"; replays {kept.Count} in {OracleReplay.Blocks(kept).Count()} PL/SQL blocks");
            if (data.Snapshots.Count > 0)
            {
                line += "; from the template " + string.Join(", ", data.Snapshots.Select(s => string.Create(c, $"{s.Table} {s.Rows} rows")))
                    + string.Create(c, $" instead of {data.Left.Count} statements");
            }

            if (data.Note.Length > 0)
            {
                line += "; " + data.Note;
            }
        }

        lock (Gate)
        {
            Console.Out.WriteLine(line);
            if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary)
            {
                File.AppendAllText(summary, "\n" + line + "\n");
            }
        }
    }

    /// <summary>The statement's leading keywords: CREATE TABLE, ALTER TABLE, INSERT, MERGE, BEGIN (a PL/SQL block)…</summary>
    private static string Kind(string sql)
    {
        var m = Leading().Match(sql);
        if (!m.Success)
        {
            return "other";
        }

        var first = m.Groups[1].Value.ToUpperInvariant();
        return first is "CREATE" or "ALTER" or "DROP" or "COMMENT" && m.Groups[2].Success
            ? first + " " + m.Groups[2].Value.ToUpperInvariant()
            : first;
    }

    [GeneratedRegex(@"^\s*([A-Za-z]+)(?:\s+(?:UNIQUE\s+)?([A-Za-z]+))?")]
    private static partial Regex Leading();
}
