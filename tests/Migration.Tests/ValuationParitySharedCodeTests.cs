using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Preload;
using LegalDesk.TestSupport;
using Microsoft.Extensions.Configuration;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// Two LegalDesk 12 entries with one CODIGO (another licence, or a damaged copy) read in different chunks: both are
/// <c>valuation-legacy-code-shared</c>, never compared against SISJURI's one row (docs/specs/rates-and-valuation.md, Valuation Parity
/// Run). Runs when LEGALDESK_TEST_LEGACY=1.
/// </summary>
[Collection(nameof(LegacyMutations))] // adds a row to the shared synthetic legacy database and lowers a static setting: runs alone
public sealed class ValuationParitySharedCodeTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task A_code_two_entries_share_is_explained_even_when_they_are_read_apart()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        // ts-dup: a copy of ts-bulk-0010 in licence 2, with its CODIGO (100010). One entry per chunk: the pair is always read apart.
        await LegacyAsync("""
            INSERT INTO ldesk.fat_timesheet (id_timesheet, id_licenca, id_caso, data, id_profissional_trab, id_profissional_rev, id_tipoatividade,
              hora_trabalhada, hora_revisada, descricao, cobravel, situacao, codigo, id_grupojuridico, valor_hora, id_moedatabh)
            SELECT 'ts-dup', 2, id_caso, data, id_profissional_trab, id_profissional_rev, id_tipoatividade, hora_trabalhada, hora_revisada,
              descricao, cobravel, situacao, codigo, id_grupojuridico, valor_hora, id_moedatabh
            FROM ldesk.fat_timesheet WHERE id_timesheet = 'ts-bulk-0010'
            """, ct);
        ValuationParityPreload.LegacyChunk = 1;
        try
        {
            var report = await PreloadRunner.RunAsync(services, "vp_shared", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            var parity = report.For("valuation-parity");
            var shared = parity.Warnings.Where(w => w.Code == ParityOutcome.LegacyCodeShared).Select(w => w.LegacyId).Order(StringComparer.Ordinal).ToArray();
            Assert.Contains("ts-bulk-0010", shared);
            Assert.Equal(shared.Length, parity.Totals.GetValueOrDefault($"outcome:{ParityOutcome.LegacyCodeShared}"));
            // ts-dup is migrated only if its licence is: either way, ts-bulk-0010 alone in its chunk still sees the code is shared.
            Assert.DoesNotContain(parity.Issues, i => i.LegacyId is "ts-bulk-0010" or "ts-dup");
        }
        finally
        {
            ValuationParityPreload.LegacyChunk = 500;
            await LegacyAsync("DELETE FROM ldesk.fat_timesheet WHERE id_timesheet = 'ts-dup'", ct);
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
