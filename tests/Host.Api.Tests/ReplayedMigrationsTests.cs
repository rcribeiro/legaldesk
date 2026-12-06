using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Oracle.ManagedDataAccess.Client;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Tests provision their Tenants by replaying the statements of every module's migrations (<see cref="ReplayedTenantSchemaMigrator"/>).
/// This proves a replayed schema is the schema the real migrations build: the same tables, columns, defaults, constraints,
/// indexes and sequences, the same migration-history rows, and the same reference data (Localities and every row a migration
/// inserts). Rows whose values differ between two real migrations too (a generated id, a timestamp) are compared by count.
/// </summary>
public sealed partial class ReplayedMigrationsTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_replayed_Tenant_schema_is_the_schema_and_data_the_real_migrations_build()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var realApi = new ApiFactory(database) { RealMigrations = true };
        var probe = new OverlapProbe(TimeSpan.FromMinutes(5), "tenant_rp_real_a", "tenant_rp_real_b");
        await using var realFactory = probe.On(realApi);
        await using var replayedFactory = new ApiFactory(database);
        async Task ProvisionAsync(WebApplicationFactory<Program> factory, string slug, string name)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(slug, name, ct);
        }

        // All three at once: Tenant schemas migrate in parallel (one lock per schema), so the two real ones also show that
        // concurrent provisioning builds the same schema and data.
        await Task.WhenAll(
            Task.Run(() => ProvisionAsync(realFactory, "rp_real_a", "Synthetic Firm A"), ct),
            Task.Run(() => ProvisionAsync(realFactory, "rp_real_b", "Synthetic Firm B"), ct),
            Task.Run(() => ProvisionAsync(replayedFactory, "rp_replayed", "Synthetic Firm C"), ct));
        probe.AssertOverlapped(); // the two real Tenants did migrate at the same time

        var a = await DescribeAsync("tenant_rp_real_a", ct);
        var b = await DescribeAsync("tenant_rp_real_b", ct);
        var c = await DescribeAsync("tenant_rp_replayed", ct);

        Assert.True(a.Catalog.Count > 500, $"only {a.Catalog.Count} catalog entries: the description misses the schema");
        Assert.Equal(a.Catalog, b.Catalog); // two real runs at once agree: the description is stable, the runs independent
        Assert.Equal(a.Catalog, c.Catalog);
        Assert.Equal(a.Data.Keys.Order(StringComparer.Ordinal), c.Data.Keys.Order(StringComparer.Ordinal));
        Assert.Contains(a.Data, t => t.Key.Equals("municipality", StringComparison.OrdinalIgnoreCase) && t.Value.Rows > 5000);
        foreach (var (table, real) in a.Data)
        {
            var replayed = c.Data[table];
            if (real.Hash == b.Data[table].Hash)
            {
                Assert.True(real == replayed, $"{table}: real {real}, replayed {replayed}");
            }
            else
            {
                Assert.True(real.Rows == replayed.Rows, $"{table}: {real.Rows} rows from the real migrations, {replayed.Rows} replayed");
            }
        }
    }

    private sealed record TableData(long Rows, string Hash);

    private sealed record Description(List<string> Catalog, Dictionary<string, TableData> Data);

    private async Task<Description> DescribeAsync(string schema, CancellationToken ct)
    {
        var oracle = database.Provider == DatabaseProvider.Oracle;
        var owner = TenantDbContextExtensions.SchemaName(database.Provider, schema);
        await using DbConnection connection = oracle ? new OracleConnection(database.ConnectionString) : new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(ct);
        var catalog = new List<string>();
        foreach (var (kind, sql) in oracle ? OracleCatalog : PostgresCatalog)
        {
            foreach (var row in await RowsAsync(connection, sql, owner, ct))
            {
                // Names Oracle or PostgreSQL generate (SYS_C…, ISEQ$$_…, SYS_NC…$, recycle-bin BIN$…) and the schema's own name differ between schemas.
                catalog.Add(kind + ": " + Generated().Replace(string.Join(" | ", row).Replace(owner, "<schema>", StringComparison.Ordinal), "<generated>"));
            }
        }

        catalog.Sort(StringComparer.Ordinal);
        var tables = (await RowsAsync(connection, oracle
                ? "SELECT table_name FROM all_tables WHERE owner = :owner"
                : "SELECT table_name FROM information_schema.tables WHERE table_schema = @owner AND table_type = 'BASE TABLE'", owner, ct))
            .Select(r => r[0]).ToList();
        var data = new Dictionary<string, TableData>(StringComparer.Ordinal);
        foreach (var table in tables)
        {
            // Test-only SQL; names come from the catalog.
            var rows = (await RowsAsync(connection, oracle ? $"SELECT * FROM {owner}.\"{table}\"" : $"SELECT * FROM \"{owner}\".\"{table}\"", null, ct))
                .Select(r => string.Join('\u001f', r)).Order(StringComparer.Ordinal).ToList();
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001e', rows))));
            data[table.ToLowerInvariant()] = new TableData(rows.Count, hash);
        }

        return new Description(catalog, data);
    }

    private static readonly (string Kind, string Sql)[] PostgresCatalog =
    [
        ("column", """
            SELECT table_name, column_name, ordinal_position::text, data_type, udt_name, is_nullable, coalesce(column_default, ''),
                   coalesce(character_maximum_length::text, ''), coalesce(numeric_precision::text, ''), coalesce(numeric_scale::text, ''),
                   is_identity, coalesce(identity_generation, ''), coalesce(collation_name, ''), is_generated, coalesce(generation_expression, '')
            FROM information_schema.columns WHERE table_schema = @owner
            """),
        ("index", "SELECT tablename, indexname, indexdef FROM pg_indexes WHERE schemaname = @owner"),
        ("constraint", """
            SELECT rel.relname, con.conname, con.contype::text, pg_get_constraintdef(con.oid), con.convalidated::text, con.condeferrable::text
            FROM pg_constraint con JOIN pg_class rel ON rel.oid = con.conrelid JOIN pg_namespace n ON n.oid = con.connamespace
            WHERE n.nspname = @owner
            """),
        ("sequence", "SELECT sequence_name, data_type, start_value, minimum_value, maximum_value, increment, cycle_option FROM information_schema.sequences WHERE sequence_schema = @owner"),
        ("view", "SELECT table_name, view_definition FROM information_schema.views WHERE table_schema = @owner"),
        ("table", "SELECT c.relname, c.relkind::text, c.relpersistence::text FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = @owner"),
    ];

    private static readonly (string Kind, string Sql)[] OracleCatalog =
    [
        ("column", """
            SELECT table_name, column_name, TO_CHAR(column_id), data_type, TO_CHAR(data_length), TO_CHAR(data_precision), TO_CHAR(data_scale),
                   nullable, identity_column, TO_CHAR(char_length), char_used, default_on_null, data_default
            FROM all_tab_columns WHERE owner = :owner
            """),
        ("index", """
            SELECT i.table_name, i.index_name, i.uniqueness, i.index_type,
                   (SELECT LISTAGG(c.column_name || ' ' || c.descend, ',') WITHIN GROUP (ORDER BY c.column_position)
                    FROM all_ind_columns c WHERE c.index_owner = i.owner AND c.index_name = i.index_name)
            FROM all_indexes i WHERE i.owner = :owner
            """),
        ("index expression", "SELECT table_name, index_name, TO_CHAR(column_position), column_expression FROM all_ind_expressions WHERE index_owner = :owner"),
        ("constraint", """
            SELECT c.table_name, c.constraint_name, c.constraint_type, c.search_condition_vc, c.r_constraint_name, c.delete_rule, c.status,
                   c.deferrable, c.validated,
                   (SELECT LISTAGG(cc.column_name, ',') WITHIN GROUP (ORDER BY cc.position)
                    FROM all_cons_columns cc WHERE cc.owner = c.owner AND cc.constraint_name = c.constraint_name)
            FROM all_constraints c WHERE c.owner = :owner
            """),
        ("sequence", "SELECT sequence_name, TO_CHAR(min_value), TO_CHAR(max_value), TO_CHAR(increment_by), cycle_flag FROM all_sequences WHERE sequence_owner = :owner"),
        ("view", "SELECT view_name, text_vc FROM all_views WHERE owner = :owner"),
        ("object", "SELECT object_type, object_name, status FROM all_objects WHERE owner = :owner AND object_type NOT IN ('LOB', 'INDEX PARTITION', 'TABLE PARTITION')"),
    ];

    // BIN$…$n: an object of a table a migration dropped, kept in Oracle's recycle bin under a name Oracle generates. Dropped
    // tables stay in the comparison (their constraints and objects, by kind and count); only the generated name is masked.
    [GeneratedRegex(@"\b(SYS_C\d+|SYS_IL\d+C\d+\$\$|SYS_LOB\d+C\d+\$\$|SYS_NC\d+\$|ISEQ\$\$_\d+|BIN\$[A-Za-z0-9+/=]+\$\d+)")]
    private static partial Regex Generated();

    private static async Task<List<string[]>> RowsAsync(DbConnection connection, string sql, string? owner, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (command is OracleCommand oracle)
        {
            oracle.InitialLONGFetchSize = -1; // data_default is a LONG
        }

        if (owner is not null)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = "owner";
            parameter.Value = owner;
            command.Parameters.Add(parameter);
        }

        var rows = new List<string[]>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var row = new string[reader.FieldCount];
            for (var i = 0; i < row.Length; i++)
            {
                row[i] = reader.IsDBNull(i) ? "<null>" : Text(reader.GetValue(i));
            }

            rows.Add(row);
        }

        return rows;
    }

    private static string Text(object value) => value switch
    {
        byte[] bytes => Convert.ToHexString(bytes),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };
}
