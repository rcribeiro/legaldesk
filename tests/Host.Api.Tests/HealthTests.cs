using System.Net;
using System.Net.Http.Json;

namespace LegalDesk.Host.Api.Tests;

public sealed class HealthTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Health_returns_200_and_healthy_when_the_database_is_reachable()
    {
        await using var factory = new ApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadFromJsonAsync<HealthBody>(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("healthy", body?.Status);
    }

    [Fact]
    public async Task Api_requires_a_signed_in_User()
    {
        await using var factory = new ApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/me", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private sealed record HealthBody(string Status);
}
