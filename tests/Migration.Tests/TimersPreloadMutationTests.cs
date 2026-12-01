using LegalDesk.Host.Migration;
using LegalDesk.TestSupport;
using Microsoft.Extensions.Configuration;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// A LegalDesk 12 timer whose Professional isn't brought over follows that Professional's problem (docs/specs/timesheet-productivity.md
/// §6). Adds its own synthetic row to the legacy database for the test only, so the shared fixture stays free of problems.
/// </summary>
[Collection(nameof(LegacyMutations))] // changes the shared synthetic legacy database: runs alone
public sealed class TimersPreloadMutationTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task A_timer_whose_Professional_was_not_brought_over_is_a_problem_and_the_reconciliation_balances()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        await LegacyAsync("INSERT INTO ldesk.sis_cronometro (id_cronometro, id_profissional, titulo, tempo_inicial, tempo_transcorrido, ativo, campos) " +
            "VALUES ('tm-x', 'prof-x', 'Sem profissional', TIMESTAMP '2025-02-04 10:00:00 -03:00', 0, 'N', '{}')", ct);
        try
        {
            var report = (await PreloadRunner.RunAsync(services, "timer_orphan", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct)).For("timer");
            Assert.Equal(["timer-professional-not-migrated:tm-x"], report.Problems.Select(p => $"{p.Code}:{p.LegacyId}"));
            Assert.Equal((4L, 3L), (report.Read, report.Created)); // read = created + not migrated
        }
        finally
        {
            await LegacyAsync("DELETE FROM ldesk.sis_cronometro WHERE id_cronometro = 'tm-x'", ct);
        }
    }

    private async Task LegacyAsync(string sql, CancellationToken ct)
    {
        await using var connection = new Oracle.ManagedDataAccess.Client.OracleConnection(legacy.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }
}
