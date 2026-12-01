using System.Data.Common;
using LegalDesk.Platform.Audit.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Oracle.ManagedDataAccess.Client;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Every Tenant shares one connection pool per process (TenantDatabase, ADR-0026 "Schema per Tenant"), and a pooled
/// connection never carries one Tenant's schema to another: not when Tenants interleave on the same physical connection,
/// not after an exception or a rolled-back transaction, not after raw SQL switched the schema.
/// </summary>
public sealed class SharedConnectionPoolTests(DatabaseFixture database)
{
    private bool Oracle => database.Provider == DatabaseProvider.Oracle;

    [Fact]
    public async Task Tenants_interleaved_on_one_pooled_connection_never_see_each_others_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        var (a, b) = ("pool_iso_a", "pool_iso_b");
        await CreateMarkedSchemasAsync(a, b, ct);
        await using var factory = Factory(maxPoolSize: 1); // one physical connection: every open reuses it
        var sessions = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < 10; i++)
        {
            foreach (var slug in new[] { a, b })
            {
                await using var scope = factory.Services.CreateTenantScope(slug);
                var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
                Assert.Equal([slug], await MarkersAsync(db, ct));
                sessions.Add(await SessionAsync(db, ct));
            }
        }

        Assert.Single(sessions);
    }

    [Fact]
    public async Task A_failed_transaction_leaves_nothing_for_the_next_Tenant_on_the_connection()
    {
        var ct = TestContext.Current.CancellationToken;
        var (a, b) = ("pool_err_a", "pool_err_b");
        await CreateMarkedSchemasAsync(a, b, ct);
        await using var factory = Factory(maxPoolSize: 1);

        await using (var scope = factory.Services.CreateTenantScope(a))
        {
            var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var insert = $"INSERT INTO pool_marker (tenant) VALUES ('{a}_uncommitted')";
            await db.Database.ExecuteSqlRawAsync(insert, ct);
            await Assert.ThrowsAnyAsync<DbException>(() => db.Database.ExecuteSqlRawAsync("SELECT * FROM no_such_table", ct));
            // Disposed without commit: rolled back, connection back to the pool.
        }

        await using (var scope = factory.Services.CreateTenantScope(b))
        {
            Assert.Equal([b], await MarkersAsync(scope.ServiceProvider.GetRequiredService<AuditDbContext>(), ct));
        }

        await using (var scope = factory.Services.CreateTenantScope(a))
        {
            Assert.Equal([a], await MarkersAsync(scope.ServiceProvider.GetRequiredService<AuditDbContext>(), ct));
        }
    }

    [Fact]
    public async Task Raw_SQL_that_switches_schema_does_not_outlive_its_context()
    {
        var ct = TestContext.Current.CancellationToken;
        var (a, b) = ("pool_raw_a", "pool_raw_b");
        await CreateMarkedSchemasAsync(a, b, ct);
        await using var factory = Factory(maxPoolSize: 1);

        await using (var scope = factory.Services.CreateTenantScope(a))
        {
            var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            // Test-only constant SQL: what a careless raw statement could do to a pooled session.
            var switchSchema = Oracle ? $"ALTER SESSION SET CURRENT_SCHEMA = {TenantSchema.ForSlug(b).ToUpperInvariant()}" : $"SET search_path TO {TenantSchema.ForSlug(b)}";
            await db.Database.ExecuteSqlRawAsync(switchSchema, ct);
            await transaction.CommitAsync(ct);
        }

        await using (var scope = factory.Services.CreateTenantScope(a))
        {
            Assert.Equal([a], await MarkersAsync(scope.ServiceProvider.GetRequiredService<AuditDbContext>(), ct));
        }
    }

    [Fact]
    public async Task A_PostgreSQL_connection_opened_without_a_Tenant_context_sees_no_Tenant_schema()
    {
        Assert.SkipWhen(Oracle, "PostgreSQL only: on Oracle the schema is set per context (CURRENT_SCHEMA).");
        var ct = TestContext.Current.CancellationToken;
        await using var factory = Factory(maxPoolSize: 1);
        var dataSource = factory.Services.GetRequiredService<TenantDatabase>().Postgres;

        await using (var scope = factory.Services.CreateTenantScope("pool_raw_open"))
        {
            var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
            Assert.Equal("tenant_pool_raw_open", await db.Database.SqlQueryRaw<string>("SELECT current_setting('search_path') AS \"Value\"").SingleAsync(ct));
        }

        // The same physical connection, opened outside any context: the Tenant's schema did not stay on it.
        await using var raw = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("SELECT current_setting('search_path')", raw);
        Assert.Equal(TenantDatabase.NoTenantSearchPath, await command.ExecuteScalarAsync(ct));
    }

    [Fact]
    public void The_PostgreSQL_pool_is_never_multiplexed_nor_unpooled_whatever_the_connection_string_says()
    {
        Assert.SkipWhen(Oracle, "PostgreSQL only.");
        using var tenantDatabase = new TenantDatabase(DatabaseProvider.PostgreSql, database.ConnectionString + ";Multiplexing=true;Pooling=false;No Reset On Close=true;Search Path=public");
        var used = new NpgsqlConnectionStringBuilder(tenantDatabase.Postgres.ConnectionString);
        Assert.Equal((true, false, false, TenantDatabase.NoTenantSearchPath), (used.Pooling, used.Multiplexing, used.NoResetOnClose, used.SearchPath));
    }

    [Fact]
    public async Task A_failed_schema_hook_closes_the_connection_so_no_query_runs_on_an_unknown_schema()
    {
        var ct = TestContext.Current.CancellationToken;
        var (a, b) = ("pool_hook_a", "pool_hook_b");
        await CreateMarkedSchemasAsync(a, b, ct);
        await using var factory = Factory(maxPoolSize: 1);
        var tenantDatabase = factory.Services.GetRequiredService<TenantDatabase>();

        // Tenant A uses the one physical connection first, so its schema was the last one set on it.
        await using (var scope = factory.Services.CreateTenantScope(a))
        {
            Assert.Equal([a], await MarkersAsync(scope.ServiceProvider.GetRequiredService<AuditDbContext>(), ct));
        }

        // A schema the hook can't set (simulated failure: neither database accepts the name): every query fails, the
        // connection is closed each time, and nothing is read from whatever schema the session had.
        var options = new DbContextOptionsBuilder<AuditDbContext>().UseTenantSchema(tenantDatabase, "\"unterminated", "audit").Options;
        await using (var broken = new AuditDbContext(options))
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                await Assert.ThrowsAnyAsync<DbException>(() => MarkersAsync(broken, ct));
                Assert.Equal(System.Data.ConnectionState.Closed, broken.Database.GetDbConnection().State);
            }
        }

        // The same physical connection then serves Tenant B with B's schema.
        await using (var scope = factory.Services.CreateTenantScope(b))
        {
            Assert.Equal([b], await MarkersAsync(scope.ServiceProvider.GetRequiredService<AuditDbContext>(), ct));
        }
    }

    /// <summary>
    /// The audit's guard (efficiency audit §1.1): 50 Tenants used one after another need one physical connection, and in
    /// parallel no more than the pool's maximum. With the schema in the connection string it was one pool, and at least
    /// one idle backend, per Tenant: 50.
    /// </summary>
    [Fact]
    public async Task Fifty_Tenants_share_one_pool()
    {
        Assert.SkipWhen(Oracle, "PostgreSQL only: ODP.NET already pooled by the schema-free connection string.");
        var ct = TestContext.Current.CancellationToken;
        const string application = "ld_pool_fifty";
        const int maxPoolSize = 10;
        await using var factory = Factory(maxPoolSize, application);
        var slugs = Enumerable.Range(1, 50).Select(i => $"pool_fifty_{i:00}").ToArray();

        foreach (var slug in slugs)
        {
            await AssertSearchPathAsync(factory, slug, ct);
        }

        Assert.Equal(1, await BackendsAsync(application, ct));

        await Parallel.ForEachAsync(slugs, new ParallelOptions { MaxDegreeOfParallelism = 25, CancellationToken = ct }, (slug, token) => new ValueTask(AssertSearchPathAsync(factory, slug, token)));
        var parallel = await BackendsAsync(application, ct);
        Assert.InRange(parallel, 1, maxPoolSize);
        TestContext.Current.SendDiagnosticMessage($"50 Tenants: 1 backend sequentially, {parallel} in parallel (pool max {maxPoolSize}).");
    }

    private static async Task AssertSearchPathAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, string slug, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateTenantScope(slug);
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        Assert.Equal(TenantSchema.ForSlug(slug), await db.Database.SqlQueryRaw<string>("SELECT current_setting('search_path') AS \"Value\"").SingleAsync(ct));
    }

    private async Task<int> BackendsAsync(string application, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE application_name = $1", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = application });
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>An API host whose one pool holds at most <paramref name="maxPoolSize"/> connections.</summary>
    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory(int maxPoolSize, string? application = null)
    {
        var connectionString = Oracle
            ? new OracleConnectionStringBuilder(database.ConnectionString) { MaxPoolSize = maxPoolSize, MinPoolSize = 0 }.ConnectionString
            : new NpgsqlConnectionStringBuilder(database.ConnectionString) { MaxPoolSize = maxPoolSize, ApplicationName = application ?? "ld_pool_test" }.ConnectionString;
        return new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddSingleton(new TenantDatabase(database.Provider, connectionString))));
    }

    private static async Task<List<string>> MarkersAsync(DbContext db, CancellationToken ct) =>
        await db.Database.SqlQueryRaw<string>("SELECT tenant AS \"Value\" FROM pool_marker").ToListAsync(ct);

    private async Task<string> SessionAsync(DbContext db, CancellationToken ct) =>
        await db.Database.SqlQueryRaw<string>(Oracle
            ? "SELECT SYS_CONTEXT('USERENV', 'SID') AS \"Value\" FROM DUAL"
            : "SELECT pg_backend_pid()::text AS \"Value\"").SingleAsync(ct);

    /// <summary>A schema per slug with a one-row marker table naming its Tenant (test-only constant names).</summary>
    private async Task CreateMarkedSchemasAsync(string first, string second, CancellationToken ct)
    {
        await using DbConnection connection = Oracle ? new OracleConnection(database.ConnectionString) : new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(ct);
        foreach (var slug in new[] { first, second })
        {
            var schema = TenantSchema.ForSlug(slug);
            var statements = Oracle
                ? new[]
                {
                    $"CREATE USER {schema.ToUpperInvariant()} NO AUTHENTICATION QUOTA UNLIMITED ON USERS",
                    $"CREATE TABLE {schema.ToUpperInvariant()}.POOL_MARKER (TENANT VARCHAR2(40))",
                    $"INSERT INTO {schema.ToUpperInvariant()}.POOL_MARKER (TENANT) VALUES ('{slug}')",
                }
                : new[]
                {
                    $"CREATE SCHEMA {schema}",
                    $"CREATE TABLE {schema}.pool_marker (tenant varchar(40))",
                    $"INSERT INTO {schema}.pool_marker (tenant) VALUES ('{slug}')",
                };
            foreach (var sql in statements)
            {
                await using var command = connection.CreateCommand();
                command.CommandText = sql;
                await command.ExecuteNonQueryAsync(ct);
            }
        }
    }
}
