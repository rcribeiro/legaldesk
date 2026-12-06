using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Oracle.ManagedDataAccess.Client;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// How <see cref="ReplayedTenantSchemaMigrator"/> replays a module on Oracle, where every statement is a round trip and a
/// large literal statement (Localities' reference data) costs most of its time in parsing:
/// <list type="bullet">
/// <item>The recorded statements run in order, a few hundred per round trip, each through <c>EXECUTE IMMEDIATE</c> inside one
/// PL/SQL block (<see cref="Blocks"/>). Oracle commits each DDL by itself; replay ran them one call at a time before, without
/// a transaction, so the effect is the same.</item>
/// <item>A table the module creates and then fills with data statements gets its rows from the template instead: right after
/// the module is recorded its rows are read from the template (<see cref="SnapshotsAsync"/>), its data statements are left
/// out of the replay, and the rows are inserted with array binding after the module's other statements
/// (<see cref="InsertAsync"/>). Only where that is the same schema and data: nothing but those data statements writes or reads
/// the table once its first one ran (no later DDL, PL/SQL block or other statement names it), and it has no identity column, no
/// sequence default and only plain column types. All or none per module: any doubt keeps every statement of the module in the
/// replay.</item>
/// </list>
/// <c>ReplayedMigrationsTests</c> compares the result with the real migrations (catalog and every table's rows).
/// </summary>
internal static partial class OracleReplay
{
    private const int StatementsPerBlock = 300;
    private const int CharactersPerBlock = 512 * 1024;
    private const int RowsPerInsert = 5000;

    /// <summary>PL/SQL error number replay raises with the failing statement's position in its block.</summary>
    private const int FailedStatementError = 20999;

    internal sealed record Snapshot(string Table, string[] Columns, OracleDbType[] Types, object[][] Values, int Rows);

    /// <summary>The statements whose table is loaded from a snapshot instead (indexes into the recording), and the snapshots.</summary>
    internal sealed record DataPlan(HashSet<int> Left, IReadOnlyList<Snapshot> Snapshots, string Note);

    public static async Task<DataPlan> SnapshotsAsync(OracleConnection template, string owner, IReadOnlyList<string> statements, CancellationToken ct)
    {
        var (tables, targets, kept) = Eligible(statements);
        if (tables.Count == 0 || kept.Count > 0)
        {
            return new DataPlan([], [], string.Join("; ", kept));
        }

        var snapshots = new List<Snapshot>();
        foreach (var table in tables)
        {
            if (await ReadAsync(template, owner, table, ct) is not { } snapshot)
            {
                return new DataPlan([], [], $"{table} kept (identity, sequence or column type), so every table of the module is");
            }

            snapshots.Add(snapshot);
        }

        var left = new HashSet<int>();
        for (var i = 0; i < statements.Count; i++)
        {
            if (targets[i] is { } target && tables.Contains(target, StringComparer.OrdinalIgnoreCase))
            {
                left.Add(i);
            }
        }

        return new DataPlan(left, snapshots, "");
    }

    /// <summary>
    /// The tables this module creates and then fills with data statements, in the order of their first data statement (parents
    /// first, as the migrations loaded them), with each statement's data target. All or none: when one such table is named by
    /// another statement (<paramref name="statements"/> stay as they are for the whole module), <c>Kept</c> says which.
    /// </summary>
    internal static (List<string> Tables, string?[] Targets, List<string> Kept) Eligible(IReadOnlyList<string> statements)
    {
        // Each table this module creates, by name as the data dictionary has it, with the position of its CREATE TABLE.
        var created = new Dictionary<string, (string Name, int At)>(StringComparer.OrdinalIgnoreCase);
        var targets = new string?[statements.Count];
        for (var i = 0; i < statements.Count; i++)
        {
            if (CreateTable().Match(statements[i]) is { Success: true } c)
            {
                var name = c.Groups[1].Success ? c.Groups[1].Value : c.Groups[2].Value.ToUpperInvariant();
                created[name] = (name, i);
            }

            if (DataTarget().Match(statements[i]) is { Success: true } d)
            {
                targets[i] = d.Groups[1].Success ? d.Groups[1].Value : d.Groups[2].Value.ToUpperInvariant();
            }
        }

        var tables = new List<string>();
        var kept = new List<string>();
        foreach (var target in targets.Where(t => t is not null && created.ContainsKey(t)).Select(t => t!).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var (table, createdAt) = created[target];
            var first = Array.FindIndex(targets, t => string.Equals(t, table, StringComparison.OrdinalIgnoreCase));
            var name = Mention(table);
            // From its CREATE TABLE on, a statement naming the table is one of its own data statements, or DDL before the first
            // of them (an index, a constraint): nothing else may write, read or change it while its rows come from the snapshot.
            var touched = Enumerable.Range(createdAt + 1, statements.Count - createdAt - 1).Any(i =>
                !string.Equals(targets[i], table, StringComparison.OrdinalIgnoreCase)
                && name.IsMatch(statements[i])
                && (i > first || !Ddl().IsMatch(statements[i])));
            (touched ? kept : tables).Add(touched ? $"{table} kept (named by another statement)" : table);
        }

        return (tables, targets, kept);
    }

    private static async Task<Snapshot?> ReadAsync(OracleConnection template, string owner, string table, CancellationToken ct)
    {
        var columns = new List<string>();
        var types = new List<OracleDbType>();
        await using (var command = template.CreateCommand())
        {
            command.BindByName = true;
            command.InitialLONGFetchSize = -1; // DATA_DEFAULT is a LONG
            command.CommandText = """
                SELECT column_name, data_type, identity_column, data_default FROM all_tab_cols
                WHERE owner = :owner AND table_name = :name AND hidden_column = 'NO' AND virtual_column = 'NO' ORDER BY column_id
                """;
            command.Parameters.Add("owner", owner);
            command.Parameters.Add("name", table);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var type = Type(reader.GetString(1));
                var defaultValue = reader.IsDBNull(3) ? "" : reader.GetString(3);
                if (type is null || reader.GetString(2) == "YES" || defaultValue.Contains("NEXTVAL", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                columns.Add(reader.GetString(0));
                types.Add(type.Value);
            }
        }

        if (columns.Count == 0)
        {
            return null;
        }

        var rows = new List<object[]>();
        await using (var command = template.CreateCommand())
        {
            // Names from the data dictionary of the test's own template schema.
            command.CommandText = $"SELECT {string.Join(", ", columns.Select(Quote))} FROM {Quote(owner)}.{Quote(table)}";
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var row = new object[columns.Count];
                for (var i = 0; i < row.Length; i++)
                {
                    try
                    {
                        row[i] = reader.IsDBNull(i) ? DBNull.Value : reader.GetValue(i);
                    }
                    catch (OverflowException)
                    {
                        return null; // a NUMBER beyond decimal: keep the table's statements
                    }
                }

                rows.Add(row);
            }
        }

        var values = new object[columns.Count][];
        for (var c = 0; c < values.Length; c++)
        {
            values[c] = rows.Select(r => r[c]).ToArray();
        }

        return new Snapshot(table, [.. columns], [.. types], values, rows.Count);
    }

    private static OracleDbType? Type(string dataType) => dataType switch
    {
        "VARCHAR2" => OracleDbType.Varchar2,
        "NVARCHAR2" => OracleDbType.NVarchar2,
        "CHAR" => OracleDbType.Char,
        "NCHAR" => OracleDbType.NChar,
        "NUMBER" or "FLOAT" => OracleDbType.Decimal,
        "DATE" => OracleDbType.Date,
        "RAW" => OracleDbType.Raw,
        _ when dataType.StartsWith("TIMESTAMP(", StringComparison.Ordinal) && !dataType.Contains("ZONE", StringComparison.Ordinal) => OracleDbType.TimeStamp,
        _ => null,
    };

    /// <summary>Inserts a snapshot's rows into the session's current schema, a few thousand per round trip.</summary>
    public static async Task InsertAsync(OracleConnection connection, Snapshot snapshot, int timeoutSeconds, CancellationToken ct)
    {
        var sql = $"INSERT INTO {Quote(snapshot.Table)} ({string.Join(", ", snapshot.Columns.Select(Quote))}) VALUES ("
            + string.Join(", ", snapshot.Columns.Select((_, i) => $":p{i}")) + ")";
        for (var start = 0; start < snapshot.Rows; start += RowsPerInsert)
        {
            var count = Math.Min(RowsPerInsert, snapshot.Rows - start);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = timeoutSeconds;
            command.ArrayBindCount = count;
            for (var c = 0; c < snapshot.Columns.Length; c++)
            {
                var values = new object[count];
                Array.Copy(snapshot.Values[c], start, values, 0, count);
                command.Parameters.Add(new OracleParameter($"p{c}", snapshot.Types[c]) { Value = values });
            }

            await command.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>PL/SQL blocks that run the statements in order, each block one round trip.</summary>
    public static IEnumerable<(string Block, int First, int Count)> Blocks(IReadOnlyList<string> statements)
    {
        var block = new StringBuilder();
        var first = 0;
        var count = 0;
        for (var i = 0; i < statements.Count; i++)
        {
            if (count > 0 && (count == StatementsPerBlock || block.Length + statements[i].Length > CharactersPerBlock))
            {
                yield return (Close(block), first, count);
                block.Clear();
                count = 0;
            }

            if (count == 0)
            {
                first = i;
                block.Append("DECLARE n PLS_INTEGER := 0;\nBEGIN\n");
            }

            count++;
            block.Append("n := ").Append(count.ToString(CultureInfo.InvariantCulture)).Append(";\nEXECUTE IMMEDIATE ")
                .Append(Literal(statements[i])).Append(";\n");
        }

        if (count > 0)
        {
            yield return (Close(block), first, count);
        }

        static string Close(StringBuilder block) => block
            .Append("EXCEPTION WHEN OTHERS THEN RAISE_APPLICATION_ERROR(-").Append(FailedStatementError.ToString(CultureInfo.InvariantCulture))
            .Append(", 'replayed statement ' || n || ': ' || SQLERRM);\nEND;").ToString();
    }

    /// <summary>The position in its block (from 1) of the statement a block failed on, if the failure is one replay raised.</summary>
    public static int? FailedStatement(OracleException e) =>
        e.Number == FailedStatementError && FailedAt().Match(e.Message) is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    /// <summary>
    /// The statement as a PL/SQL string expression: alternative-quoted literals (no escaping), in pieces short enough for a
    /// PL/SQL literal (32,767 bytes) and joined as a CLOB when there is more than one.
    /// </summary>
    internal static string Literal(string sql)
    {
        const int piece = 4000; // characters: at most 16,000 bytes in AL32UTF8
        var pieces = new List<string>();
        for (var start = 0; start < sql.Length;)
        {
            var length = Math.Min(piece, sql.Length - start);
            if (start + length < sql.Length && char.IsHighSurrogate(sql[start + length - 1]))
            {
                length--; // never split a surrogate pair
            }

            pieces.Add(Quoted(sql.Substring(start, length)));
            start += length;
        }

        return pieces.Count switch
        {
            0 => "''",
            1 => pieces[0],
            _ => "TO_CLOB(" + pieces[0] + ") || " + string.Join(" || ", pieces.Skip(1)),
        };
    }

    private static string Quoted(string text)
    {
        foreach (var (open, close) in Delimiters)
        {
            if (!text.Contains(close + "'", StringComparison.Ordinal))
            {
                return $"q'{open}{text}{close}'";
            }
        }

        return "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";
    }

    private static readonly (char Open, char Close)[] Delimiters = [('~', '~'), ('[', ']'), ('{', '}'), ('<', '>'), ('^', '^'), ('|', '|'), ('!', '!'), ('#', '#')];

    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static Regex Mention(string table) =>
        new($@"(?<![A-Za-z0-9_$#]){Regex.Escape(table)}(?![A-Za-z0-9_$#])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // A quoted name (group 1) is the dictionary's name as written; an unquoted one (group 2) is upper-cased by Oracle.
    [GeneratedRegex(@"^\s*CREATE\s+TABLE\s+(?:""([^""]+)""|([A-Za-z][A-Za-z0-9_$#]*))\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateTable();

    [GeneratedRegex(@"^\s*(?:MERGE\s+INTO|INSERT\s+INTO|UPDATE|DELETE\s+FROM)\s+(?:""([^""]+)""|([A-Za-z][A-Za-z0-9_$#]*))(?=[\s(]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DataTarget();

    [GeneratedRegex(@"^\s*(?:CREATE|ALTER|COMMENT)\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ddl();

    [GeneratedRegex(@"replayed statement (\d+):")]
    private static partial Regex FailedAt();
}
