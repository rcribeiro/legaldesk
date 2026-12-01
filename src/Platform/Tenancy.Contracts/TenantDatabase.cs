using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>
/// The process's database: one connection pool for every Tenant (ADR-0026, "Schema per Tenant"). A singleton; every module
/// DbContext, the migrators and the catalog take their connections from it, whatever Tenant they act for.
/// <para>
/// PostgreSQL: one <see cref="NpgsqlDataSource"/>. The Tenant's schema is never in the connection string (that would make one
/// pool per Tenant: connections and idle backends growing with the number of Tenants); <see cref="PostgresSearchPath"/> sets
/// <c>search_path</c> each time a context opens a connection and checks the server's answer. A connection opened without it
/// sees only <see cref="NoTenantSearchPath"/>, a schema that never exists, so unqualified tables fail rather than resolve
/// to another Tenant. Npgsql resets session state (<c>RESET ALL</c> among others) whenever a connection goes back to the pool.
/// </para>
/// <para>
/// Oracle: ODP.NET pools by connection string, which already holds no schema, so there is one pool too;
/// <see cref="OracleCurrentSchema"/> sets <c>CURRENT_SCHEMA</c> on open.
/// </para>
/// </summary>
public sealed class TenantDatabase : IAsyncDisposable, IDisposable
{
    /// <summary>The search path of a PostgreSQL connection no Tenant context has claimed: a schema that never exists.</summary>
    public const string NoTenantSearchPath = "legaldesk_no_tenant";

    private readonly NpgsqlDataSource? postgres;

    public TenantDatabase(DatabaseProvider provider, string connectionString)
    {
        Provider = provider;
        ConnectionString = connectionString;
        if (provider == DatabaseProvider.PostgreSql)
        {
            // Whatever the configured string says: no Tenant schema by default, session state always reset on return, pooled
            // physical connections (one session per open, which the per-open search_path relies on), never multiplexed
            // (multiplexing shares a physical connection between concurrent commands of different opens, so session state
            // such as search_path would leak between Tenants).
            var builder = new NpgsqlConnectionStringBuilder(connectionString)
            {
                SearchPath = NoTenantSearchPath,
                NoResetOnClose = false,
                Pooling = true,
                Multiplexing = false,
            };
            postgres = NpgsqlDataSource.Create(builder.ConnectionString);
        }
    }

    public DatabaseProvider Provider { get; }

    /// <summary>The configured connection string (Oracle connects with it; ODP.NET pools by string).</summary>
    public string ConnectionString { get; }

    /// <summary>The PostgreSQL data source: the process's one pool. Only on PostgreSQL.</summary>
    public NpgsqlDataSource Postgres => postgres ?? throw new InvalidOperationException("The database is not PostgreSQL.");

    /// <summary>The database configured by <c>Database:Provider</c> and the <c>LegalDesk</c> connection string.</summary>
    public static TenantDatabase From(IConfiguration configuration) =>
        new(TenantDbContextExtensions.GetDatabaseProvider(configuration), TenantDbContextExtensions.GetConnectionString(configuration));

    public ValueTask DisposeAsync() => postgres?.DisposeAsync() ?? ValueTask.CompletedTask;

    public void Dispose() => postgres?.Dispose();
}

/// <summary>
/// Points every PostgreSQL connection a context opens at the Tenant's schema, and checks the server took it. It runs on every
/// open, so it never relies on what the pooled connection was used for before (one round trip, ~0.1-0.3 ms, instead of a
/// pool per Tenant).
/// </summary>
internal sealed class PostgresSearchPath(string schema) : DbConnectionInterceptor
{
    // set_config takes the value as a parameter (no SQL built from names) and returns the value now in force.
    private const string Sql = "SELECT set_config('search_path', $1, false)";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        try
        {
            using var command = Command(connection);
            Verify(command.ExecuteScalar());
        }
        catch
        {
            // Never leave it open on an unknown schema: EF would see it open and run the next query on it. Closed, the next
            // query opens it again and this hook runs again (or fails again).
            connection.Close();
            throw;
        }
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var command = Command(connection);
            Verify(await command.ExecuteScalarAsync(cancellationToken));
        }
        catch
        {
            await connection.CloseAsync(); // see ConnectionOpened
            throw;
        }
    }

    private NpgsqlCommand Command(DbConnection connection)
    {
        var command = new NpgsqlCommand(Sql, (NpgsqlConnection)connection);
        command.Parameters.Add(new NpgsqlParameter { Value = schema });
        return command;
    }

    private void Verify(object? result)
    {
        if (!string.Equals(result as string, schema, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The connection's search_path is '{result}', not the Tenant schema '{schema}'.");
        }
    }
}
