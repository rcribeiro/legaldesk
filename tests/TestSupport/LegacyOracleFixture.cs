using Testcontainers.Oracle;

namespace LegalDesk.TestSupport;

/// <summary>
/// The synthetic LegalDesk 12 database (infra/legacy-oracle/init) in Oracle Database Free, for Pre-load tests.
/// Starts only when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job), because the image is large.
/// </summary>
public sealed class LegacyOracleFixture : IAsyncLifetime
{
    private OracleContainer? container;

    public static bool Enabled => Environment.GetEnvironmentVariable("LEGALDESK_TEST_LEGACY") == "1";

    /// <summary>The read-only legacy user that owns the LDESK tables.</summary>
    public string ConnectionString =>
        $"User Id=ldesk;Password=local-dev-only;Data Source={container!.Hostname}:{container.GetMappedPublicPort(1521)}/FREEPDB1";

    public async ValueTask InitializeAsync()
    {
        if (!Enabled)
        {
            return;
        }

        // Every init script, run by the image in name order (01 LegalDesk 12 and SISJURI rates, then the SISJURI arrangements and pre-bills).
        var scripts = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "legacy-oracle-init"), "*.sql").Order(StringComparer.Ordinal);
        // The FileInfo overload is marked obsolete in Testcontainers 4.17 in favour of FilePath/DirectoryPath types that the
        // package does not document; it still works. Revisit when upgrading Testcontainers.
#pragma warning disable CS0618
        var builder = new OracleBuilder("gvenzl/oracle-free:23.26.4-slim-faststart").WithPassword("test-only");
        foreach (var script in scripts)
        {
            builder = builder.WithResourceMapping(new FileInfo(script), "/container-entrypoint-initdb.d/");
        }

        container = builder.Build();
#pragma warning restore CS0618
        await container.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (container is not null)
        {
            await container.DisposeAsync();
        }
    }
}
