using LegalDesk.TestSupport;

[assembly: AssemblyFixture(typeof(LegalDesk.Performance.Tests.PerformanceDatabase))]

namespace LegalDesk.Performance.Tests;

/// <summary>
/// The suite's database, started only when the suite runs (LEGALDESK_TEST_PERFORMANCE=1): on every other
/// <c>make test</c> the tests skip, so a PostgreSQL container would only take memory.
/// </summary>
public sealed class PerformanceDatabase : IAsyncLifetime
{
    private readonly DatabaseFixture? database = Enabled ? new DatabaseFixture() : null;

    public static bool Enabled => Environment.GetEnvironmentVariable("LEGALDESK_TEST_PERFORMANCE") == "1";

    public DatabaseFixture Database => database ?? throw new InvalidOperationException("Set LEGALDESK_TEST_PERFORMANCE=1 to start the performance database.");

    public ValueTask InitializeAsync() => database?.InitializeAsync() ?? ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => database?.DisposeAsync() ?? ValueTask.CompletedTask;
}
