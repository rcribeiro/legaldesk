using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LegalDesk.Host.Migration;

/// <summary>
/// Reads the STRUCTURE of named legacy objects, never their rows: the source of functions, procedures, packages,
/// triggers and types (ALL_SOURCE), the query of views (ALL_VIEWS), and the columns, constraints and indexes of tables.
/// Every query reads only Oracle's dictionary views in <see cref="DictionaryViews"/>, and is checked against that list
/// before it runs; a test checks it too. Text that looks like a CPF, CNPJ or e-mail address is masked.
/// </summary>
public sealed partial class LegacyStructure(LegacyStructure.Query query)
{
    /// <summary>Runs one dictionary query with named bind parameters (production: <see cref="OracleLegacySource"/>).</summary>
    public delegate IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(
        string sql, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken);

    /// <summary>The only things a query may read. Dictionary views describe objects; none holds a table's rows.</summary>
    public static readonly IReadOnlySet<string> DictionaryViews = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "ALL_OBJECTS", "ALL_SYNONYMS", "ALL_SOURCE", "ALL_VIEWS", "ALL_MVIEWS", "ALL_TRIGGERS", "ALL_TAB_COLUMNS",
        "ALL_TAB_COMMENTS", "ALL_COL_COMMENTS", "ALL_CONSTRAINTS", "ALL_CONS_COLUMNS", "ALL_INDEXES", "ALL_IND_COLUMNS",
        "ALL_IND_EXPRESSIONS",
    };

    public const string ObjectsSql = """
        SELECT owner, object_name, object_type, status, last_ddl_time
        FROM all_objects
        WHERE object_name = :name AND owner = NVL(:owner, owner)
          AND object_type IN ('FUNCTION', 'PROCEDURE', 'PACKAGE', 'PACKAGE BODY', 'TRIGGER', 'TYPE', 'TYPE BODY', 'VIEW', 'TABLE', 'MATERIALIZED VIEW', 'SYNONYM')
        ORDER BY owner, object_type
        """;

    public const string SynonymSql = """
        SELECT table_owner, table_name, db_link FROM all_synonyms WHERE owner = :owner AND synonym_name = :name
        """;

    public const string SourceSql = """
        SELECT line, text FROM all_source WHERE owner = :owner AND name = :name AND type = :type ORDER BY line
        """;

    public const string ViewSql = "SELECT text FROM all_views WHERE owner = :owner AND view_name = :name";

    public const string MaterializedViewSql = "SELECT query FROM all_mviews WHERE owner = :owner AND mview_name = :name";

    public const string TriggerSql = """
        SELECT trigger_type, triggering_event, table_owner, table_name, status
        FROM all_triggers WHERE owner = :owner AND trigger_name = :name
        """;

    public const string TableCommentSql = "SELECT comments FROM all_tab_comments WHERE owner = :owner AND table_name = :name";

    public const string ColumnsSql = """
        SELECT c.column_name, c.data_type, c.data_length, c.data_precision, c.data_scale, c.char_length, c.char_used,
               c.nullable, c.data_default, m.comments
        FROM all_tab_columns c
        LEFT JOIN all_col_comments m ON m.owner = c.owner AND m.table_name = c.table_name AND m.column_name = c.column_name
        WHERE c.owner = :owner AND c.table_name = :name
        ORDER BY c.column_id
        """;

    public const string ConstraintsSql = """
        SELECT c.constraint_name, c.constraint_type, c.search_condition, c.status, c.delete_rule, cc.column_name,
               r.owner AS r_owner, r.table_name AS r_table_name, r.constraint_name AS r_constraint_name
        FROM all_constraints c
        LEFT JOIN all_cons_columns cc ON cc.owner = c.owner AND cc.constraint_name = c.constraint_name AND cc.table_name = c.table_name
        LEFT JOIN all_constraints r ON r.owner = c.r_owner AND r.constraint_name = c.r_constraint_name
        WHERE c.owner = :owner AND c.table_name = :name
        ORDER BY c.constraint_type, c.constraint_name, cc.position
        """;

    public const string IndexesSql = """
        SELECT i.owner, i.index_name, i.index_type, i.uniqueness, ic.column_name, ic.descend, ie.column_expression
        FROM all_indexes i
        JOIN all_ind_columns ic ON ic.index_owner = i.owner AND ic.index_name = i.index_name
        LEFT JOIN all_ind_expressions ie ON ie.index_owner = ic.index_owner AND ie.index_name = ic.index_name AND ie.column_position = ic.column_position
        WHERE i.table_owner = :owner AND i.table_name = :name
        ORDER BY i.index_name, ic.column_position
        """;

    public const string TableTriggersSql = """
        SELECT owner, trigger_name, trigger_type, triggering_event, status
        FROM all_triggers WHERE table_owner = :owner AND table_name = :name ORDER BY trigger_name
        """;

    /// <summary>Every query this class can run.</summary>
    public static readonly IReadOnlyList<string> Queries =
    [
        ObjectsSql, SynonymSql, SourceSql, ViewSql, MaterializedViewSql, TriggerSql, TableCommentSql, ColumnsSql,
        ConstraintsSql, IndexesSql, TableTriggersSql,
    ];

    private static readonly string[] SourceTypes = ["FUNCTION", "PROCEDURE", "PACKAGE", "PACKAGE BODY", "TRIGGER", "TYPE", "TYPE BODY"];

    /// <summary>The names a query reads from (every FROM and JOIN target).</summary>
    public static IReadOnlyList<string> SourcesOf(string sql) =>
        FromOrJoin().Matches(sql).Select(m => m.Groups[1].Value).ToList();

    /// <summary>Throws unless the query reads only <see cref="DictionaryViews"/>, with no sub-query or comma join that could hide another source.</summary>
    public static void EnsureDictionaryOnly(string sql)
    {
        var sources = SourcesOf(sql);
        if (sources.Count == 0 || sources.Any(s => !DictionaryViews.Contains(s)) || CommaJoin().IsMatch(sql)
            || SubQuery().IsMatch(sql) || sql.Contains(';', StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Only Oracle dictionary views may be read by the structure command.");
        }
    }

    /// <summary>Writes the structure of each object (NAME or OWNER.NAME) to <paramref name="output"/>.</summary>
    public async Task WriteAsync(IEnumerable<string> objects, TextWriter output, IReadOnlySet<string> skipOwners, CancellationToken cancellationToken)
    {
        foreach (var raw in objects.Select(o => o.Trim().ToUpperInvariant()).Where(o => o.Length > 0))
        {
            var parts = raw.Split('.');
            if (parts.Length > 2 || parts.Any(p => !Identifier().IsMatch(p)))
            {
                await output.WriteLineAsync($"== {Mask(raw)}: not a valid object name (use NAME or OWNER.NAME)");
                continue;
            }

            var (owner, name) = parts.Length == 2 ? (parts[0], parts[1]) : ((string?)null, parts[0]);
            await WriteObjectAsync(owner, name, output, skipOwners, followSynonyms: true, cancellationToken);
        }
    }

    private async Task WriteObjectAsync(string? owner, string name, TextWriter output, IReadOnlySet<string> skipOwners, bool followSynonyms, CancellationToken ct)
    {
        var found = (await RowsAsync(ObjectsSql, new() { ["name"] = name, ["owner"] = owner }, ct))
            .Where(r => owner is not null || !skipOwners.Contains(Str(r["OWNER"])))
            .ToList();
        if (found.Count == 0)
        {
            await output.WriteLineAsync($"== {(owner is null ? name : $"{owner}.{name}")}: not found (or this login cannot see it)");
            await output.WriteLineAsync();
            return;
        }

        // A synonym (e.g. PUBLIC.X) only matters when the name has no object of its own.
        if (found.Any(r => Str(r["OBJECT_TYPE"]) != "SYNONYM"))
        {
            found = found.Where(r => Str(r["OBJECT_TYPE"]) != "SYNONYM").ToList();
        }

        // A materialized view also lists its container TABLE: describe it once.
        var mviews = found.Where(r => Str(r["OBJECT_TYPE"]) == "MATERIALIZED VIEW").Select(r => Str(r["OWNER"])).ToHashSet();
        foreach (var o in found.Where(r => !(Str(r["OBJECT_TYPE"]) == "TABLE" && mviews.Contains(Str(r["OWNER"])))))
        {
            var (objOwner, type) = (Str(o["OWNER"]), Str(o["OBJECT_TYPE"]));
            var ddl = o["LAST_DDL_TIME"] is DateTime d ? d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "?";
            await output.WriteLineAsync($"== {type} {objOwner}.{name} ({Str(o["STATUS"])}, last DDL {ddl})");
            var p = new Dictionary<string, object?> { ["owner"] = objOwner, ["name"] = name };
            switch (type)
            {
                case "SYNONYM":
                    foreach (var s in await RowsAsync(SynonymSql, p, ct))
                    {
                        var target = $"{Str(s["TABLE_OWNER"])}.{Str(s["TABLE_NAME"])}";
                        await output.WriteLineAsync($"-> {target}{(s["DB_LINK"] is { } link ? $"@{link}" : "")}");
                        await output.WriteLineAsync();
                        if (followSynonyms && s["DB_LINK"] is null && Identifier().IsMatch(Str(s["TABLE_OWNER"])) && Identifier().IsMatch(Str(s["TABLE_NAME"])))
                        {
                            await WriteObjectAsync(Str(s["TABLE_OWNER"]), Str(s["TABLE_NAME"]), output, skipOwners, followSynonyms: false, ct);
                        }
                    }

                    continue;
                case "VIEW":
                    await WriteTextAsync(output, (await RowsAsync(ViewSql, p, ct)).Select(r => Str(r["TEXT"])), "view text");
                    await WriteColumnsAsync(p, output, ct);
                    break;
                case "MATERIALIZED VIEW":
                    await WriteTextAsync(output, (await RowsAsync(MaterializedViewSql, p, ct)).Select(r => Str(r["QUERY"])), "query");
                    await WriteTableAsync(p, output, ct);
                    break;
                case "TABLE":
                    await WriteTableAsync(p, output, ct);
                    break;
                default:
                    if (type == "TRIGGER")
                    {
                        foreach (var t in await RowsAsync(TriggerSql, p, ct))
                        {
                            await output.WriteLineAsync($"-- {Str(t["TRIGGER_TYPE"])} {Str(t["TRIGGERING_EVENT"])} ON {Str(t["TABLE_OWNER"])}.{Str(t["TABLE_NAME"])} ({Str(t["STATUS"])})");
                        }
                    }

                    if (SourceTypes.Contains(type))
                    {
                        p["type"] = type;
                        await WriteTextAsync(output, (await RowsAsync(SourceSql, p, ct)).Select(r => Str(r["TEXT"])),
                            "source (this login needs EXECUTE on it, or SELECT ANY DICTIONARY)");
                    }

                    break;
            }

            await output.WriteLineAsync();
        }
    }

    private async Task WriteTableAsync(Dictionary<string, object?> p, TextWriter output, CancellationToken ct)
    {
        foreach (var c in await RowsAsync(TableCommentSql, p, ct))
        {
            if (c["COMMENTS"] is not null)
            {
                await output.WriteLineAsync($"-- {Mask(Str(c["COMMENTS"]))}");
            }
        }

        await WriteColumnsAsync(p, output, ct);

        var constraints = await RowsAsync(ConstraintsSql, p, ct);
        if (constraints.Count > 0)
        {
            await output.WriteLineAsync("Constraints:");
            foreach (var g in constraints.GroupBy(r => Str(r["CONSTRAINT_NAME"])))
            {
                var first = g.First();
                var columns = string.Join(", ", g.Select(r => Str(r["COLUMN_NAME"])).Where(s => s.Length > 0));
                var text = Str(first["CONSTRAINT_TYPE"]) switch
                {
                    "P" => $"PRIMARY KEY ({columns})",
                    "U" => $"UNIQUE ({columns})",
                    "R" => $"FOREIGN KEY ({columns}) REFERENCES {Str(first["R_OWNER"])}.{Str(first["R_TABLE_NAME"])} ({Str(first["R_CONSTRAINT_NAME"])}) ON DELETE {Str(first["DELETE_RULE"])}",
                    "C" => $"CHECK ({OneLine(Str(first["SEARCH_CONDITION"]))})",
                    var t => $"{t} ({columns})",
                };
                await output.WriteLineAsync($"  {g.Key}  {Mask(text)}{(Str(first["STATUS"]) == "DISABLED" ? "  DISABLED" : "")}");
            }
        }

        var indexes = await RowsAsync(IndexesSql, p, ct);
        if (indexes.Count > 0)
        {
            await output.WriteLineAsync("Indexes:");
            foreach (var g in indexes.GroupBy(r => $"{Str(r["OWNER"])}.{Str(r["INDEX_NAME"])}"))
            {
                var columns = string.Join(", ", g.Select(r =>
                    (r["COLUMN_EXPRESSION"] is { } e ? OneLine(Str(e)) : Str(r["COLUMN_NAME"])) + (Str(r["DESCEND"]) == "DESC" ? " DESC" : "")));
                await output.WriteLineAsync($"  {g.Key}  {Str(g.First()["UNIQUENESS"])} {Str(g.First()["INDEX_TYPE"])} ({Mask(columns)})");
            }
        }

        var triggers = await RowsAsync(TableTriggersSql, p, ct);
        if (triggers.Count > 0)
        {
            await output.WriteLineAsync("Triggers (read each by name for its source):");
            foreach (var t in triggers)
            {
                await output.WriteLineAsync($"  {Str(t["OWNER"])}.{Str(t["TRIGGER_NAME"])}  {Str(t["TRIGGER_TYPE"])} {Str(t["TRIGGERING_EVENT"])} ({Str(t["STATUS"])})");
            }
        }
    }

    private async Task WriteColumnsAsync(Dictionary<string, object?> p, TextWriter output, CancellationToken ct)
    {
        var columns = await RowsAsync(ColumnsSql, p, ct);
        if (columns.Count == 0)
        {
            return;
        }

        await output.WriteLineAsync("Columns:");
        var width = columns.Max(c => Str(c["COLUMN_NAME"]).Length);
        foreach (var c in columns)
        {
            var line = new StringBuilder($"  {Str(c["COLUMN_NAME"]).PadRight(width)}  {TypeOf(c)}");
            if (Str(c["NULLABLE"]) == "N")
            {
                line.Append(" NOT NULL");
            }
            if (c["DATA_DEFAULT"] is { } def && Str(def).Trim().Length > 0)
            {
                line.Append(" DEFAULT ").Append(OneLine(Str(def)));
            }
            if (c["COMMENTS"] is { } comment)
            {
                line.Append("  -- ").Append(OneLine(Str(comment)));
            }

            await output.WriteLineAsync(Mask(line.ToString()));
        }
    }

    private static string TypeOf(IReadOnlyDictionary<string, object?> c)
    {
        var type = Str(c["DATA_TYPE"]);
        return type switch
        {
            "NUMBER" when c["DATA_PRECISION"] is not null => c["DATA_SCALE"] is { } s && Str(s) != "0"
                ? $"NUMBER({Str(c["DATA_PRECISION"])},{Str(s)})" : $"NUMBER({Str(c["DATA_PRECISION"])})",
            "VARCHAR2" or "NVARCHAR2" or "CHAR" or "NCHAR" =>
                $"{type}({Str(c["CHAR_LENGTH"])}{(Str(c["CHAR_USED"]) == "C" && type is "VARCHAR2" or "CHAR" ? " CHAR" : "")})",
            "RAW" => $"RAW({Str(c["DATA_LENGTH"])})",
            _ => type,
        };
    }

    private static async Task WriteTextAsync(TextWriter output, IEnumerable<string> lines, string what)
    {
        var any = false;
        foreach (var line in lines)
        {
            any = true;
            await output.WriteAsync(Mask(line.Replace("\r\n", "\n", StringComparison.Ordinal)));
            if (!line.EndsWith('\n'))
            {
                await output.WriteLineAsync();
            }
        }

        if (!any)
        {
            await output.WriteLineAsync($"-- no {what} visible");
        }
    }

    private async Task<List<IReadOnlyDictionary<string, object?>>> RowsAsync(string sql, Dictionary<string, object?> parameters, CancellationToken ct)
    {
        EnsureDictionaryOnly(sql);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in query(sql, parameters, ct))
        {
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Masks anything that looks like a CPF, CNPJ or e-mail address (e.g. a literal in a comment).</summary>
    public static string Mask(string text) => PersonalData().Replace(text, "[masked]");

    private static string OneLine(string text) => Whitespace().Replace(text, " ").Trim();

    private static string Str(object? value) => value switch
    {
        null => "",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    [GeneratedRegex(@"\b(?:FROM|JOIN)\s+([A-Za-z_][A-Za-z0-9_$#.""]*)", RegexOptions.IgnoreCase)]
    private static partial Regex FromOrJoin();

    [GeneratedRegex(@"\bFROM\s+\S+(\s+\w+)?\s*,", RegexOptions.IgnoreCase)]
    private static partial Regex CommaJoin();

    [GeneratedRegex(@"\(\s*SELECT\b", RegexOptions.IgnoreCase)]
    private static partial Regex SubQuery();

    [GeneratedRegex("^[A-Z][A-Z0-9_$#]*$")]
    private static partial Regex Identifier();

    [GeneratedRegex(@"\b\d{3}\.?\d{3}\.?\d{3}-\d{2}\b|\b[0-9A-Z]{2}\.?[0-9A-Z]{3}\.?[0-9A-Z]{3}/[0-9A-Z]{4}-\d{2}\b|[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")]
    private static partial Regex PersonalData();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
