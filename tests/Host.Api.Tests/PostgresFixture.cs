using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(LegalDesk.Host.Api.Tests.PostgresFixture))]

namespace LegalDesk.Host.Api.Tests;

/// <summary>One throwaway PostgreSQL per test run, same version as compose.yaml.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();

    public string ConnectionString => container.GetConnectionString();

    public async ValueTask InitializeAsync() => await container.StartAsync();

    public async ValueTask DisposeAsync() => await container.DisposeAsync();
}
