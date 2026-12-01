using System.Security.Cryptography;
using System.Text.Json;
using LegalDesk.Host.Migration;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Migration.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Oracle.ManagedDataAccess.Client;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Legacy Archive (ADR-0029): every table, row and column of the synthetic legacy database, kept exactly, accounted
/// for, re-runnable, and following changes and deletions. Runs when LEGALDESK_TEST_LEGACY=1.
/// </summary>
// Both change the shared synthetic legacy database while they run: never at the same time (the archive test checks a re-run changes nothing).
[Collection("Legacy writes")]
public sealed class LegacyArchiveTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Archives_every_row_and_column_exactly_and_follows_changes()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        await using var services = PreloadRunner.BuildServices(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build(), s => s.AddScoped<IPreloadStep, EdgeCaseTables>());

        // Dry run: every table listed and counted, nothing archived.
        var dry = await PreloadRunner.RunAsync(services, "archive_dry", "Archive dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
        Assert.Equal(3, dry.LegacyTables["SSJR.LOG_SEM_CHAVE"].Rows);
        Assert.Equal(2, dry.LegacyTables["SSJR.FAT_PARAMETRO"].Rows);
        Assert.Empty(dry.For("archive").Problems);
        Assert.Contains("LDESK.CAD_CLIENTEPART", dry.LegacyTables.Keys); // a Client child table the Legal step declares, not mapped yet
        Assert.DoesNotContain("LDESK.SIS_LOG", dry.LegacyTables.Keys); // a log: not taken over, not archived
        Assert.Contains(dry.For("archive").Warnings, w => w.Code == "table-not-in-this-database" && w.LegacyId == "RCR.CLIENTE");
        await using (var scope = services.CreateTenantScope("archive_dry"))
        {
            var db = scope.ServiceProvider.GetRequiredService<MigrationDbContext>();
            Assert.Equal(0, await db.ArchiveRows.CountAsync(ct));
            Assert.Equal(MigrationRunKind.ReadinessScan, (await db.Runs.SingleAsync(ct)).Kind); // only the Readiness Scan's summary is stored
        }

        // Load: every legacy row of every table is in the archive.
        var first = await PreloadRunner.RunAsync(services, "archive", "Archive", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.Empty(first.For("archive").Problems);
        await using (var scope = services.CreateTenantScope("archive"))
        {
            var db = scope.ServiceProvider.GetRequiredService<MigrationDbContext>();
            foreach (var (table, stats) in first.LegacyTables)
            {
                var (schema, name) = (table[..table.IndexOf('.')], table[(table.IndexOf('.') + 1)..]);
                Assert.Equal(stats.Rows, await db.ArchiveRows.CountAsync(r => r.SourceSchema == schema && r.SourceTable == name, ct));
                Assert.Equal(stats.Rows, stats.Archived);
            }

            Assert.Equal(15, first.LegacyTables["LDESK.CAD_CASO"].Rows);

            // Values are kept exactly: 38 digits, decimals, dates, time zones, nanoseconds, RAW keys, CLOBs; BLOBs go to storage.
            var parametro = await Row(db, "SSJR", "FAT_PARAMETRO", "0A0B0C0D0E0F10111213141516171819", ct);
            Assert.Equal("12345678901234567890123456789012345678", parametro["VALOR_GRANDE"]);
            Assert.Equal("4.65", parametro["PERCENTUAL"]);
            Assert.Equal("2026-01-31T00:00:00", parametro["VIGENCIA"]);
            Assert.Equal("2026-11-28T10:15:30.123456-03:00", parametro["ATUALIZADO"]);
            Assert.Equal("2026-11-28T10:15:30.123456789", parametro["CRIADO"]);
            Assert.Equal("Texto longo fictício", parametro["OBSERVACAO"]);
            byte[] blob = [0x00, 0xFF, 0x10, 0x20, 0x30, 0x40];
            var hash = Convert.ToHexStringLower(SHA256.HashData(blob));
            Assert.Equal($"blob:sha256:{hash}:6", parametro["ANEXO"]);
            using (var s3 = storage.Client())
            {
                using var stored = await s3.GetObjectAsync(StorageFixture.Bucket, $"tenants/archive/legacy-archive/blobs/{hash}", ct);
                using var bytes = new MemoryStream();
                await stored.ResponseStream.CopyToAsync(bytes, ct);
                Assert.Equal(blob, bytes.ToArray());
            }

            var empty = await Row(db, "SSJR", "FAT_PARAMETRO", "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF", ct);
            Assert.Null(empty["VALOR_GRANDE"]);
            Assert.Null(empty["ANEXO"]);

            // A table without a primary key keeps identical rows apart.
            Assert.Equal(3, await db.ArchiveRows.CountAsync(r => r.SourceTable == "LOG_SEM_CHAVE", ct));
            Assert.Single(await db.ArchiveRows.Where(r => r.SourceTable == "LOG_SEM_CHAVE" && r.LegacyKey.EndsWith("#2")).ToListAsync(ct));
        }

        // Coverage: what the Legal step maps, and what is archived only.
        var clients = first.LegacyTables["LDESK.CAD_CLIENTE"];
        Assert.Contains("CODIGO", clients.MappedColumns);
        Assert.Contains("ID_PROFISSIONAL_RESP", clients.MappedColumns); // by the Professional references step (205)
        Assert.Contains("ID_MOEDA", clients.ArchivedOnlyColumns);
        Assert.Empty(first.LegacyTables["SSJR.FAT_PARAMETRO"].MappedColumns);

        // Run again: nothing changes.
        var second = await PreloadRunner.RunAsync(services, "archive", "Archive", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.All(second.LegacyTables.Values, t => Assert.Equal((0L, 0L, t.Rows), (t.Archived, t.Updated, t.Unchanged)));

        // Delta: a changed row is rewritten; a deleted row stays, flagged.
        await Legacy("CREATE TABLE ldesk.arquivo_teste (id NUMBER PRIMARY KEY, valor VARCHAR2(20))", ct);
        await Legacy("INSERT INTO ldesk.arquivo_teste VALUES (1, 'antes')", ct);
        await Legacy("INSERT INTO ldesk.arquivo_teste VALUES (2, 'removido')", ct);
        await PreloadRunner.RunAsync(services, "archive", "Archive", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        await Legacy("UPDATE ldesk.arquivo_teste SET valor = 'depois' WHERE id = 1", ct);
        await Legacy("DELETE FROM ldesk.arquivo_teste WHERE id = 2", ct);
        var delta = await PreloadRunner.RunAsync(services, "archive", "Archive", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        await Legacy("DROP TABLE ldesk.arquivo_teste PURGE", ct);
        var changed = delta.LegacyTables["LDESK.ARQUIVO_TESTE"];
        Assert.Equal((1L, 1L, 0L, 1L), (changed.Rows, changed.Updated, changed.Archived, changed.DeletedInSource));
        Assert.Empty(delta.For("archive").Problems);
        await using (var scope = services.CreateTenantScope("archive"))
        {
            var db = scope.ServiceProvider.GetRequiredService<MigrationDbContext>();
            Assert.Equal("depois", (await Row(db, "LDESK", "ARQUIVO_TESTE", "1", ct))["VALOR"]);
            Assert.NotNull((await db.ArchiveRows.SingleAsync(r => r.SourceTable == "ARQUIVO_TESTE" && r.LegacyKey == "2", ct)).DeletedInSourceAt);
            // One stored run per load (ADR-0028); every archived row points to the run that last wrote it.
            var runs = await db.Runs.Where(r => r.FinishedAt != null).Select(r => r.Id).ToListAsync(ct);
            Assert.Equal(4, runs.Count);
            Assert.True(await db.ArchiveRows.AllAsync(r => runs.Contains(r.RunId), ct));
        }
    }

    [Fact]
    public async Task Lists_the_same_tables_on_databases_older_than_12c()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var modern = await new OracleLegacySource(legacy.ConnectionString, "LDESK").ListTablesAsync([], ct);
        var older = await new OracleLegacySource(legacy.ConnectionString, "LDESK", oracleMaintained: false).ListTablesAsync([], ct);

        Assert.Contains(older, t => t.FullName == "LDESK.CAD_CLIENTE");
        Assert.Contains(older, t => t.FullName == "SSJR.FAT_PARAMETRO");
        Assert.DoesNotContain(older, t => OracleLegacySource.OracleSchemas.Contains(t.Schema));
        Assert.DoesNotContain(modern, t => OracleLegacySource.SampleSchemas.Contains(t.Schema));
        Assert.Subset(older.Select(t => t.FullName).ToHashSet(), modern.Select(t => t.FullName).ToHashSet()); // nothing the 12c+ path finds is missed
    }

    /// <summary>A module that takes over the synthetic edge-case tables (ADR-0030: archived because a step declares them).</summary>
    private sealed class EdgeCaseTables : IPreloadStep
    {
        public string Name => "test.edge-case-tables";

        public int Order => 1_000;

        public IReadOnlyCollection<string> ArchivedTables => ["SSJR.FAT_PARAMETRO", "SSJR.LOG_SEM_CHAVE", "ARQUIVO_TESTE"];

        public Task RunAsync(PreloadContext context, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static async Task<Dictionary<string, string?>> Row(MigrationDbContext db, string schema, string table, string key, CancellationToken ct)
    {
        var row = await db.ArchiveRows.SingleAsync(r => r.SourceSchema == schema && r.SourceTable == table && r.LegacyKey == key, ct);
        return JsonSerializer.Deserialize<Dictionary<string, string?>>(row.Data)!;
    }

    private async Task Legacy(string sql, CancellationToken ct)
    {
        await using var connection = new OracleConnection(legacy.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }
}
