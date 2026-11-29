using System.Globalization;
using System.Text;
using LegalDesk.Platform.Localities.Contracts;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Platform.Localities.Infrastructure;

/// <summary>
/// Loads one release of the reference data (Data/*-{release}.csv, see Data/README.md) from a migration, on PostgreSQL or
/// Oracle. Idempotent: rows are upserted by key. Municipalities missing from the release are marked inactive, never
/// deleted (ADR-0032), so a later release is just another migration calling <see cref="Load"/> with its date.
/// </summary>
public static class LocalitiesRelease
{
    // PostgreSQL takes a thousand rows per statement easily; Oracle's MERGE ... USING (SELECT ... UNION ALL ...) is kept
    // smaller so each statement parses quickly.
    private const int PostgreSqlBatch = 1000;
    private const int OracleBatch = 200;

    public static void Load(MigrationBuilder migrationBuilder, string release)
    {
        var oracle = migrationBuilder.ActiveProvider?.Contains("Oracle", StringComparison.Ordinal) == true;

        foreach (var sql in Upserts(oracle, "country", ["iso_code"], ["name"],
            Read($"countries-{release}.csv").Select(r => new object[] { r["iso_code"], r["name"] })))
        {
            migrationBuilder.Sql(sql);
        }

        foreach (var sql in Upserts(oracle, "state", ["uf"], ["ibge_code", "name"],
            Read($"states-{release}.csv").Select(r => new object[] { r["uf"], r["ibge_code"], r["name"] })))
        {
            migrationBuilder.Sql(sql);
        }

        migrationBuilder.Sql(oracle ? "UPDATE MUNICIPALITY SET ACTIVE = 0" : "UPDATE municipality SET active = FALSE");
        foreach (var sql in Upserts(oracle, "municipality", ["ibge_code"], ["name", "search_name", "uf", "active"],
            Read($"municipalities-{release}.csv").Select(r => new object[] { r["ibge_code"], r["name"], LocalityNames.Normalize(r["name"]), r["uf"], true })))
        {
            migrationBuilder.Sql(sql);
        }
    }

    /// <summary>The rows of one embedded CSV file, by column name (header row, RFC 4180 quoting, no line breaks in fields).</summary>
    internal static List<Dictionary<string, string>> Read(string file)
    {
        var name = $"Localities.{file}";
        using var stream = typeof(LocalitiesRelease).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Reference data file {file} is not embedded in the Localities module.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var header = Fields(reader.ReadLine() ?? "");
        var rows = new List<Dictionary<string, string>>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0)
            {
                continue;
            }

            var fields = Fields(line);
            if (fields.Count != header.Count)
            {
                throw new InvalidDataException($"{file}: expected {header.Count} fields, found {fields.Count}.");
            }

            rows.Add(header.Zip(fields).ToDictionary(p => p.First, p => p.Second, StringComparer.Ordinal));
        }

        return rows;
    }

    private static List<string> Fields(string line)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else
            {
                field.Append(c);
            }
        }

        fields.Add(field.ToString());
        return fields;
    }

    /// <summary>Upserts in batches. Values are constants from the embedded files, written as escaped literals.</summary>
    private static IEnumerable<string> Upserts(bool oracle, string table, string[] keys, string[] columns, IEnumerable<object[]> rows)
    {
        var all = keys.Concat(columns).ToArray();
        foreach (var batch in rows.Chunk(oracle ? OracleBatch : PostgreSqlBatch))
        {
            if (oracle)
            {
                var select = string.Join(" UNION ALL ", batch.Select(row =>
                    "SELECT " + string.Join(", ", row.Select((v, i) => $"{Literal(v, oracle)} AS {all[i].ToUpperInvariant()}")) + " FROM DUAL"));
                yield return $"MERGE INTO {table.ToUpperInvariant()} t USING ({select}) s ON ("
                    + string.Join(" AND ", keys.Select(k => $"t.{k.ToUpperInvariant()} = s.{k.ToUpperInvariant()}")) + ") "
                    + "WHEN MATCHED THEN UPDATE SET " + string.Join(", ", columns.Select(c => $"t.{c.ToUpperInvariant()} = s.{c.ToUpperInvariant()}")) + " "
                    + $"WHEN NOT MATCHED THEN INSERT ({string.Join(", ", all.Select(c => c.ToUpperInvariant()))}) "
                    + $"VALUES ({string.Join(", ", all.Select(c => $"s.{c.ToUpperInvariant()}"))})";
            }
            else
            {
                yield return $"INSERT INTO {table} ({string.Join(", ", all)}) VALUES "
                    + string.Join(", ", batch.Select(row => "(" + string.Join(", ", row.Select(v => Literal(v, oracle))) + ")"))
                    + $" ON CONFLICT ({string.Join(", ", keys)}) DO UPDATE SET "
                    + string.Join(", ", columns.Select(c => $"{c} = EXCLUDED.{c}"));
            }
        }
    }

    private static string Literal(object value, bool oracle) => value switch
    {
        bool b when oracle => b ? "1" : "0",
        bool b => b ? "TRUE" : "FALSE",
        // On Oracle, CAST keeps UNION ALL from typing equal-length literals as blank-padded NCHAR.
        string s when oracle => $"CAST(N'{s.Replace("'", "''", StringComparison.Ordinal)}' AS NVARCHAR2(200))",
        string s => $"'{s.Replace("'", "''", StringComparison.Ordinal)}'",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
    };
}
