using System.Data.Common;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Oracle.ManagedDataAccess.Client;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Each Tenant gets its own schema, and every module's migrations are applied to it (ADR-0002).</summary>
public sealed class TenantProvisioningTests(DatabaseFixture database)
{
    private static readonly string[] Modules =
    [
        "accounting_export", "audit", "automation", "billing", "calendar", "configuration", "dashboard", "data_issues", "exports", "identity", "indicators", "jobs",
        "legal", "localities", "messaging", "migration", "notifications", "receivables_payables", "time_expense",
    ];

    /// <summary>
    /// Provisioning holds one lock for the catalog step and one per Tenant schema, so different Tenants migrate at the same time.
    /// One provisioner is called at once for two Tenants, for one of them a second time, and to migrate every Tenant: the
    /// catalog context they share is only used under the catalog lock. <see cref="OverlapProbe"/> fails the test unless alpha
    /// and beta really migrate at the same time. Every module is migrated once in each schema, there is one row per Tenant,
    /// and no call fails (a second migration of the same schema would, on DDL or the history's primary key).
    /// <c>ReplayedMigrationsTests</c> provisions two Tenants at once and finds the same schema and data in both.
    /// </summary>
    [Fact]
    public async Task Provisioning_two_Tenants_at_once_creates_two_schemas_with_every_module_migrated()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var api = new ApiFactory(database) { RealMigrations = true };
        var probe = new OverlapProbe(TimeSpan.FromMinutes(5), "tenant_alpha", "tenant_beta");
        await using var factory = probe.On(api);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var provisioner = scope.ServiceProvider.GetRequiredService<TenantProvisioner>();
            await Task.WhenAll(
                Task.Run(() => provisioner.ProvisionAsync("alpha", "Synthetic Firm Alpha", ct), ct),
                Task.Run(() => provisioner.ProvisionAsync("beta", "Synthetic Firm Beta", ct), ct),
                Task.Run(() => provisioner.ProvisionAsync("alpha", "Synthetic Firm Alpha", ct), ct), // the same Tenant at once
                Task.Run(() => provisioner.MigrateAllAsync(ct), ct));
        }

        probe.AssertOverlapped();
        var oracle = database.Provider == DatabaseProvider.Oracle;
        await using DbConnection connection = oracle
            ? new OracleConnection(database.ConnectionString)
            : new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(ct);

        foreach (var schema in new[] { "tenant_alpha", "tenant_beta" })
        {
            var tables = await QueryAsync(
                connection,
                oracle
                    ? $"SELECT table_name FROM all_tables WHERE owner = '{schema.ToUpperInvariant()}' AND table_name LIKE '\\_\\_EF\\_MIGRATIONS\\_%' ESCAPE '\\' ORDER BY table_name"
                    : $"SELECT table_name FROM information_schema.tables WHERE table_schema = '{schema}' AND table_name LIKE '\\_\\_ef\\_migrations\\_%' ORDER BY table_name",
                ct);
            Assert.Equal(Modules.Select(m => "__ef_migrations_" + m), tables.Select(t => t.ToLowerInvariant()));
        }

        // Unquoted names work on both databases: platform.tenant on PostgreSQL, PLATFORM.TENANT on Oracle.
        var tenants = await QueryAsync(connection, "SELECT slug FROM platform.tenant WHERE slug IN ('alpha', 'beta') ORDER BY slug", ct);
        Assert.Equal(["alpha", "beta"], tenants); // one row each: alpha's second caller found the first one's
    }

    // Test-only SQL with constant schema names (no user input).
    private static async Task<List<string>> QueryAsync(DbConnection connection, string sql, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var result = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }
}
