using LegalDesk.Platform.Tenancy.Application;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Each Tenant gets its own schema, and every module's migrations are applied to it (ADR-0002).</summary>
public sealed class TenantProvisioningTests(PostgresFixture postgres)
{
    private static readonly string[] Modules =
    [
        "accounting_export", "audit", "automation", "billing", "configuration",
        "legal", "receivables_payables", "time_expense",
    ];

    [Fact]
    public async Task Provisioning_two_Tenants_creates_two_schemas_with_every_module_migrated()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(postgres.ConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var provisioner = scope.ServiceProvider.GetRequiredService<TenantProvisioner>();
            await provisioner.ProvisionAsync("alpha", "Synthetic Firm Alpha", ct);
            await provisioner.ProvisionAsync("beta", "Synthetic Firm Beta", ct);
            await provisioner.ProvisionAsync("alpha", "Synthetic Firm Alpha", ct); // idempotent
            await provisioner.MigrateAllAsync(ct);
        }

        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync(ct);

        foreach (var schema in new[] { "tenant_alpha", "tenant_beta" })
        {
            var tables = await QueryAsync(
                connection,
                "SELECT table_name FROM information_schema.tables WHERE table_schema = @schema AND table_name LIKE '\\_\\_ef\\_migrations\\_%' ORDER BY table_name",
                schema,
                ct);
            Assert.Equal(Modules.Select(m => "__ef_migrations_" + m), tables);
        }

        var tenants = await QueryAsync(connection, "SELECT slug FROM platform.tenant WHERE slug IN ('alpha', 'beta') ORDER BY slug", schema: null, ct);
        Assert.Equal(["alpha", "beta"], tenants);
    }

    private static async Task<List<string>> QueryAsync(NpgsqlConnection connection, string sql, string? schema, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        if (schema is not null)
        {
            command.Parameters.AddWithValue("schema", schema);
        }

        var result = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }
}
