using LegalDesk.Platform.Tenancy.Contracts;
using Testcontainers.Oracle;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(LegalDesk.Host.Api.Tests.DatabaseFixture))]

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// One throwaway database per test run (ADR-0026): PostgreSQL by default, Oracle Database Free (23ai, run in 19c
/// compatibility) when LEGALDESK_TEST_DATABASE=oracle. Same images as compose.yaml.
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private const string OraclePassword = "test-only";

    private readonly PostgreSqlContainer? postgres;
    private readonly OracleContainer? oracle;

    public DatabaseFixture()
    {
        Provider = string.Equals(Environment.GetEnvironmentVariable("LEGALDESK_TEST_DATABASE"), "oracle", StringComparison.OrdinalIgnoreCase)
            ? DatabaseProvider.Oracle
            : DatabaseProvider.PostgreSql;
        if (Provider == DatabaseProvider.Oracle)
        {
            oracle = new OracleBuilder("gvenzl/oracle-free:23.26.4-slim-faststart").WithPassword(OraclePassword).Build();
        }
        else
        {
            postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        }
    }

    public DatabaseProvider Provider { get; }

    /// <summary>
    /// PostgreSQL: the container's database. Oracle: SYSTEM on the FREEPDB1 pluggable database, because provisioning
    /// creates one schema (user) per Tenant, which needs CREATE USER.
    /// </summary>
    public string ConnectionString => Provider == DatabaseProvider.Oracle
        ? $"User Id=SYSTEM;Password={OraclePassword};Data Source={oracle!.Hostname}:{oracle.GetMappedPublicPort(1521)}/FREEPDB1"
        : postgres!.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        if (oracle is not null)
        {
            await oracle.StartAsync();
        }

        if (postgres is not null)
        {
            await postgres.StartAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (oracle is not null)
        {
            await oracle.DisposeAsync();
        }

        if (postgres is not null)
        {
            await postgres.DisposeAsync();
        }
    }
}
