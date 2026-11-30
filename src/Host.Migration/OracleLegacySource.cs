using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using LegalDesk.Platform.Migration.Contracts;
using Oracle.ManagedDataAccess.Client;

namespace LegalDesk.Host.Migration;

/// <summary>
/// Reads the legacy database on Oracle (any version the customer still runs, including 11g). Read-only by intent: run it
/// with a user that only has SELECT. <paramref name="oracleMaintained"/>: whether ALL_USERS has ORACLE_MAINTAINED (12c+);
/// null detects it. Tests force the older path.
/// </summary>
public sealed partial class OracleLegacySource(string connectionString, string schema, bool? oracleMaintained = null) : ILegacySource
{
    /// <summary>
    /// Oracle's own schemas, for databases older than 12c, which do not flag them (ALL_USERS.ORACLE_MAINTAINED). From the
    /// accounts Oracle 11g and 12c create with their default options; the archive skips them.
    /// </summary>
    public static readonly string[] OracleSchemas =
    [
        "ANONYMOUS", "APPQOSSYS", "AUDSYS", "CTXSYS", "DBSFWUSER", "DBSNMP", "DIP", "DVF", "DVSYS", "EXFSYS", "FLOWS_FILES",
        "GGSYS", "GSMADMIN_INTERNAL", "GSMCATUSER", "GSMUSER", "LBACSYS", "MDDATA", "MDSYS", "MGMT_VIEW", "OJVMSYS", "OLAPSYS",
        "ORACLE_OCM", "ORDDATA", "ORDPLUGINS", "ORDSYS", "OUTLN", "OWBSYS", "OWBSYS_AUDIT", "REMOTE_SCHEDULER_AGENT",
        "SI_INFORMTN_SCHEMA", "SPATIAL_CSW_ADMIN_USR", "SPATIAL_WFS_ADMIN_USR", "SYS", "SYS$UMF", "SYSBACKUP", "SYSDG", "SYSKM",
        "SYSMAN", "SYSRAC", "SYSTEM", "TSMSYS", "WMSYS", "XDB", "XS$NULL",
    ];

    /// <summary>
    /// Oracle's sample schemas (demo data installed with the database, never a customer's), skipped unless listed
    /// explicitly. ORACLE_MAINTAINED does not flag them, so they are named on every version.
    /// </summary>
    public static readonly string[] SampleSchemas = ["BI", "HR", "IX", "OE", "PM", "SCOTT", "SH"];

    public string Schema { get; } = schema.ToUpperInvariant();

    public async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAsync(string sql, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = Command(connection, sql);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var names = Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetName(i).ToUpperInvariant()).ToArray();
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new Dictionary<string, object?>(names.Length, StringComparer.Ordinal);
            for (var i = 0; i < names.Length; i++)
            {
                row[names[i]] = await reader.IsDBNullAsync(i, cancellationToken) ? null : reader.GetValue(i);
            }

            yield return row;
        }
    }

    /// <summary>A query with named bind parameters that reads LONG columns (e.g. ALL_VIEWS.TEXT) whole. Used by
    /// <see cref="LegacyStructure"/>, which only ever passes its dictionary-view queries.</summary>
    public async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAsync(
        string sql, IReadOnlyDictionary<string, object?> parameters, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = Command(connection, sql);
        command.BindByName = true;
        command.InitialLONGFetchSize = -1;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.Add(new OracleParameter(name, value ?? DBNull.Value));
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var names = Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetName(i).ToUpperInvariant()).ToArray();
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new Dictionary<string, object?>(names.Length, StringComparer.Ordinal);
            for (var i = 0; i < names.Length; i++)
            {
                row[names[i]] = await reader.IsDBNullAsync(i, cancellationToken) ? null : reader.GetValue(i);
            }

            yield return row;
        }
    }

    public async Task<IReadOnlyList<LegacyTable>> ListTablesAsync(IReadOnlyCollection<string> schemas, CancellationToken cancellationToken)
    {
        var only = schemas.Select(s => s.Trim().ToUpperInvariant()).Where(s => s.Length > 0).ToList();
        if (only.Any(s => !Identifier().IsMatch(s)))
        {
            throw new ArgumentException("Invalid schema name.", nameof(schemas));
        }

        // Every table the login can read, outside Oracle's own schemas: no temporary, nested, recycle-bin, external,
        // secondary (index) or materialized-view container tables, which hold no data of their own.
        var filter = only.Count == 0 ? "" : $"AND t.owner IN ({string.Join(", ", only.Select(s => $"'{s}'"))})";
        var oracleOwn = (oracleMaintained ?? await HasOracleMaintainedAsync(cancellationToken))
            ? "u.oracle_maintained = 'N'"
            : $@"u.username NOT IN ({string.Join(", ", OracleSchemas.Select(s => $"'{s}'"))}) AND u.username NOT LIKE 'APEX\_%' ESCAPE '\' AND u.username NOT LIKE 'FLOWS\_%' ESCAPE '\'";
        if (only.Count == 0)
        {
            oracleOwn += $" AND u.username NOT IN ({string.Join(", ", SampleSchemas.Select(s => $"'{s}'"))})";
        }

        var tables = new List<(string Owner, string Name, long? Rows, long? Bytes)>();
        await foreach (var r in QueryAsync($"""
            SELECT t.owner, t.table_name, t.num_rows, t.num_rows * t.avg_row_len AS est_bytes
            FROM all_tables t
            JOIN all_users u ON u.username = t.owner
            WHERE {oracleOwn} AND t.temporary = 'N' AND t.nested = 'NO' AND t.secondary = 'N' AND t.dropped = 'NO'
              AND (t.iot_type IS NULL OR t.iot_type = 'IOT')
              AND NOT EXISTS (SELECT 1 FROM all_external_tables x WHERE x.owner = t.owner AND x.table_name = t.table_name)
              AND NOT EXISTS (SELECT 1 FROM all_mviews m WHERE m.owner = t.owner AND m.mview_name = t.table_name)
              {filter}
            ORDER BY t.owner, t.table_name
            """, cancellationToken))
        {
            tables.Add(((string)r["OWNER"]!, (string)r["TABLE_NAME"]!, Long(r["NUM_ROWS"]), Long(r["EST_BYTES"])));
        }

        if (tables.Count == 0)
        {
            return [];
        }

        var owners = string.Join(", ", tables.Select(t => t.Owner).Distinct().Select(o => $"'{o.Replace("'", "''", StringComparison.Ordinal)}'"));
        var columns = new Dictionary<(string, string), List<LegacyColumn>>();
        await foreach (var r in QueryAsync($"""
            SELECT owner, table_name, column_name, data_type FROM all_tab_columns WHERE owner IN ({owners}) ORDER BY owner, table_name, column_id
            """, cancellationToken))
        {
            var key = ((string)r["OWNER"]!, (string)r["TABLE_NAME"]!);
            var type = (string)r["DATA_TYPE"]!;
            (columns.TryGetValue(key, out var list) ? list : columns[key] = []).Add(new LegacyColumn((string)r["COLUMN_NAME"]!, type, KindOf(type)));
        }

        var keys = new Dictionary<(string, string), List<string>>();
        await foreach (var r in QueryAsync($"""
            SELECT cc.owner, cc.table_name, cc.column_name
            FROM all_constraints c
            JOIN all_cons_columns cc ON cc.owner = c.owner AND cc.constraint_name = c.constraint_name AND cc.table_name = c.table_name
            WHERE c.constraint_type = 'P' AND c.owner IN ({owners})
            ORDER BY cc.owner, cc.table_name, cc.position
            """, cancellationToken))
        {
            var key = ((string)r["OWNER"]!, (string)r["TABLE_NAME"]!);
            (keys.TryGetValue(key, out var list) ? list : keys[key] = []).Add((string)r["COLUMN_NAME"]!);
        }

        return tables
            .Select(t => new LegacyTable(t.Owner, t.Name, columns.GetValueOrDefault((t.Owner, t.Name)) ?? [], keys.GetValueOrDefault((t.Owner, t.Name)) ?? [], t.Rows, t.Bytes))
            .ToList();
    }

    /// <summary>ALL_USERS.ORACLE_MAINTAINED exists from Oracle 12c on.</summary>
    private async Task<bool> HasOracleMaintainedAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = Command(connection,
            "SELECT COUNT(*) FROM all_tab_columns WHERE owner = 'SYS' AND table_name = 'ALL_USERS' AND column_name = 'ORACLE_MAINTAINED'");
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
    }

    public async Task<long> CountAsync(LegacyTable table, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = Command(connection, $"SELECT COUNT(*) FROM {Quote(table.Schema)}.{Quote(table.Name)}");
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    public async IAsyncEnumerable<LegacyRow> ReadTableAsync(LegacyTable table, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var readable = table.Columns.Where(c => c.Kind != LegacyColumnKind.Unsupported).ToList();
        if (readable.Count == 0)
        {
            yield break;
        }

        await using var connection = await OpenAsync(cancellationToken);
        await using var command = Command(connection,
            $"SELECT {string.Join(", ", readable.Select(c => Quote(c.Name)))} FROM {Quote(table.Schema)}.{Quote(table.Name)}");
        command.InitialLOBFetchSize = -1;   // whole CLOBs and BLOBs inline
        command.InitialLONGFetchSize = -1;  // whole LONG / LONG RAW
        await using var reader = (OracleDataReader)await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var values = new Dictionary<string, string?>(readable.Count, StringComparer.Ordinal);
            var binaries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            for (var i = 0; i < readable.Count; i++)
            {
                var column = readable[i];
                if (await reader.IsDBNullAsync(i, cancellationToken))
                {
                    values[column.Name] = null;
                }
                else if (column.Kind == LegacyColumnKind.Binary)
                {
                    binaries[column.Name] = (byte[])reader.GetValue(i);
                }
                else
                {
                    values[column.Name] = Text(reader, i, column.DatabaseType);
                }
            }

            yield return new LegacyRow(values, binaries);
        }
    }

    /// <summary>How the archive keeps a column of this Oracle type.</summary>
    internal static LegacyColumnKind KindOf(string type) => type switch
    {
        "BLOB" or "LONG RAW" => LegacyColumnKind.Binary,
        "NUMBER" or "FLOAT" or "INTEGER" or "BINARY_FLOAT" or "BINARY_DOUBLE" or "CHAR" or "NCHAR" or "VARCHAR2" or "NVARCHAR2"
            or "CLOB" or "NCLOB" or "LONG" or "DATE" or "RAW" or "ROWID" or "UROWID" => LegacyColumnKind.Text,
        _ when type.StartsWith("TIMESTAMP", StringComparison.Ordinal) || type.StartsWith("INTERVAL", StringComparison.Ordinal) => LegacyColumnKind.Text,
        _ => LegacyColumnKind.Unsupported, // e.g. BFILE, XMLTYPE, object types: reported, never dropped silently
    };

    /// <summary>The exact text of a value: no rounding, no time-zone conversion.</summary>
    private static string Text(OracleDataReader reader, int i, string type)
    {
        if (type is "NUMBER" or "FLOAT" or "INTEGER")
        {
            return reader.GetOracleDecimal(i).ToString();
        }
        if (type == "BINARY_DOUBLE")
        {
            return reader.GetDouble(i).ToString("R", CultureInfo.InvariantCulture);
        }
        if (type == "BINARY_FLOAT")
        {
            return reader.GetFloat(i).ToString("R", CultureInfo.InvariantCulture);
        }
        if (type == "DATE")
        {
            return reader.GetOracleDate(i).Value.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        }
        if (type == "RAW")
        {
            return Convert.ToHexString(reader.GetOracleBinary(i).Value);
        }
        if (type.StartsWith("TIMESTAMP", StringComparison.Ordinal))
        {
            if (type.EndsWith("WITH TIME ZONE", StringComparison.Ordinal))
            {
                var tz = reader.GetOracleTimeStampTZ(i);
                return Iso(tz.Year, tz.Month, tz.Day, tz.Hour, tz.Minute, tz.Second, tz.Nanosecond) + Offset(tz.GetTimeZoneOffset());
            }
            if (type.EndsWith("WITH LOCAL TIME ZONE", StringComparison.Ordinal))
            {
                var ltz = reader.GetOracleTimeStampLTZ(i);
                return Iso(ltz.Year, ltz.Month, ltz.Day, ltz.Hour, ltz.Minute, ltz.Second, ltz.Nanosecond);
            }

            var ts = reader.GetOracleTimeStamp(i);
            return Iso(ts.Year, ts.Month, ts.Day, ts.Hour, ts.Minute, ts.Second, ts.Nanosecond);
        }
        if (type.StartsWith("INTERVAL YEAR", StringComparison.Ordinal))
        {
            return reader.GetOracleIntervalYM(i).ToString();
        }
        if (type.StartsWith("INTERVAL DAY", StringComparison.Ordinal))
        {
            return reader.GetOracleIntervalDS(i).ToString();
        }

        return reader.GetString(i);
    }

    private static string Iso(int year, int month, int day, int hour, int minute, int second, int nanosecond)
    {
        var text = $"{year:D4}-{month:D2}-{day:D2}T{hour:D2}:{minute:D2}:{second:D2}";
        return nanosecond == 0 ? text : $"{text}.{nanosecond.ToString("D9", CultureInfo.InvariantCulture).TrimEnd('0')}";
    }

    private static string Offset(TimeSpan offset) =>
        (offset < TimeSpan.Zero ? "-" : "+") + offset.Duration().ToString(@"hh\:mm", CultureInfo.InvariantCulture);

    private static long? Long(object? value) => value is null ? null : Convert.ToInt64(value, CultureInfo.InvariantCulture);

    private static string Quote(string identifier) => $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private async Task<OracleConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new OracleConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static OracleCommand Command(OracleConnection connection, string sql)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.FetchSize = 4 * 1024 * 1024;
        return command;
    }

    [GeneratedRegex("^[A-Z][A-Z0-9_$#]*$")]
    private static partial Regex Identifier();
}
