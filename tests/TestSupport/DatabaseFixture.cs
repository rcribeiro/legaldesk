using LegalDesk.Platform.Tenancy.Contracts;
using Testcontainers.Oracle;
using Testcontainers.PostgreSql;

namespace LegalDesk.TestSupport;

/// <summary>
/// One throwaway database per test run (ADR-0026): PostgreSQL by default, Oracle Database Free (23ai, run in 19c
/// compatibility) when LEGALDESK_TEST_DATABASE=oracle. Same images as compose.yaml. LEGALDESK_TEST_DATABASE=none starts
/// no database and needs no Docker: only for runs filtered to pure tests (mutation testing, docs/testing/mutation.md),
/// where a test that asks for <see cref="ConnectionString"/> fails at once.
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private const string OraclePassword = "test-only";

    private readonly PostgreSqlContainer? postgres;
    private readonly OracleContainer? oracle;

    public DatabaseFixture()
    {
        ProvisioningTimings.Start();
        var database = Environment.GetEnvironmentVariable("LEGALDESK_TEST_DATABASE");
        Provider = string.Equals(database, "oracle", StringComparison.OrdinalIgnoreCase)
            ? DatabaseProvider.Oracle
            : DatabaseProvider.PostgreSql;
        if (string.Equals(database, "none", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (Provider == DatabaseProvider.Oracle)
        {
            oracle = new OracleBuilder("gvenzl/oracle-free:23.26.4-slim-faststart").WithPassword(OraclePassword).Build();
        }
        else
        {
            // Each test host (ApiFactory) has its own pool (TenantDatabase), tests run in parallel, and Home Dashboard Widgets
            // run in parallel within a request: the default 100 connections are not enough.
            // Shared memory: Docker's default 64 MB /dev/shm runs out when every module's migrations run on a CI runner
            // ("could not resize shared memory segment ... No space left on device").
            postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").WithCommand("-c", "max_connections=400")
                .WithCreateParameterModifier(p => p.HostConfig!.ShmSize = 512L * 1024 * 1024)
                .Build();
        }
    }

    public DatabaseProvider Provider { get; }

    /// <summary>
    /// PostgreSQL: the container's database. Oracle: SYSTEM on the FREEPDB1 pluggable database, because provisioning
    /// creates one schema (user) per Tenant, which needs CREATE USER.
    /// </summary>
    public string ConnectionString => oracle is null && postgres is null
        ? throw new InvalidOperationException("LEGALDESK_TEST_DATABASE=none: this run has no database; filter it to pure tests.")
        : Provider == DatabaseProvider.Oracle
        ? $"User Id=SYSTEM;Password={OraclePassword};Data Source={oracle!.Hostname}:{oracle.GetMappedPublicPort(1521)}/FREEPDB1"
        : postgres!.GetConnectionString() + IdlePoolPruning;

    /// <summary>
    /// Each Tenant schema has its own pool and every test creates a Tenant, so with Npgsql's default (idle connections
    /// live 300 s) a run kept hundreds of idle backends open and the test PostgreSQL grew past 2 GB. Closing idle
    /// connections after a few seconds keeps only the busy ones; pooling itself is unchanged.
    /// </summary>
    private const string IdlePoolPruning = ";Connection Idle Lifetime=5;Connection Pruning Interval=1";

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
        ProvisioningTimings.Report(Provider.ToString());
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
