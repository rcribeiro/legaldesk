using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Migration.Domain;
using LegalDesk.Platform.Migration.Infrastructure;
using LegalDesk.Platform.Storage.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Migration.Application;

/// <summary>
/// Copies every row and column of the legacy tables the platform takes over (declared by the steps, ADR-0030) into the
/// Tenant's Legacy Archive (ADR-0029), before any module maps anything.
/// Re-runnable: rows are matched by legacy key, rewritten only when their hash changed, and flagged (never removed) when
/// they disappear from the legacy database. A dry run lists the tables and counts their rows without reading them.
/// </summary>
internal sealed class LegacyArchiveStep(MigrationDbContext db, IFileStore files, TimeProvider clock) : IPreloadStep
{
    private const int BatchSize = 1_000;
    private const int MaxKeyLength = 400;

    public string Name => "platform.legacy-archive";

    public int Order => 0;

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("archive");
        var wanted = context.ArchiveTables.Select(t => t.ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);
        var schemas = wanted.Select(t => t[..t.IndexOf('.', StringComparison.Ordinal)]).Distinct(StringComparer.Ordinal).ToList();
        var tables = wanted.Count == 0
            ? []
            : (await context.Source.ListTablesAsync(schemas, ct)).Where(t => wanted.Contains(t.FullName)).ToList();
        foreach (var missing in wanted.Except(tables.Select(t => t.FullName), StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            report.Warning("table-not-in-this-database", missing); // e.g. back-office tables in a front-office-only install
        }

        var run = new LegacyArchiveRun { Id = Guid.NewGuid(), StartedAt = clock.GetUtcNow() };
        var blobsSeen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var table in tables)
        {
            var stats = context.Report.LegacyTables.GetOrAdd(table.FullName, _ => new LegacyTableReport());
            stats.Columns = table.Columns.Select(c => c.Name).ToList();
            stats.EstimatedBytes = table.EstimatedBytes;
            foreach (var column in table.Unsupported)
            {
                report.Problem("unsupported-column-type", $"{table.FullName}.{column.Name} ({column.DatabaseType})");
            }

            if (context.DryRun)
            {
                stats.Rows = await context.Source.CountAsync(table, ct);
                report.AddRead(stats.Rows);
                report.AddCreated(stats.Rows); // would be archived
                continue;
            }

            await ArchiveTableAsync(context, table, stats, run.Id, blobsSeen, report, ct);
        }

        report.Totals["tables"] = tables.Count;
        if (!context.DryRun)
        {
            run.FinishedAt = clock.GetUtcNow();
            run.Summary = JsonSerializer.Serialize(context.Report.LegacyTables.OrderBy(t => t.Key, StringComparer.Ordinal)
                .ToDictionary(t => t.Key, t => new { t.Value.Rows, t.Value.Archived, t.Value.Updated, t.Value.Unchanged, t.Value.DeletedInSource }));
            db.ArchiveRuns.Add(run);
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task ArchiveTableAsync(
        PreloadContext context, LegacyTable table, LegacyTableReport stats, Guid runId, HashSet<string> blobsSeen, EntityReport report, CancellationToken ct)
    {
        var existing = await db.ArchiveRows.AsNoTracking()
            .Where(r => r.SourceSchema == table.Schema && r.SourceTable == table.Name)
            .Select(r => new { r.Id, r.LegacyKey, r.RowHash, r.DeletedInSourceAt })
            .ToDictionaryAsync(r => r.LegacyKey, r => (r.Id, r.RowHash, Deleted: r.DeletedInSourceAt is not null), StringComparer.Ordinal, ct);
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        var changed = new List<(Guid Id, string Data, string Hash)>();
        var now = clock.GetUtcNow();
        long read = 0;
        var pending = 0;

        await foreach (var row in context.Source.ReadTableAsync(table, ct))
        {
            read++;
            var data = await SerializeAsync(table, row, blobsSeen, ct);
            var hash = Sha256(data);
            var key = KeyOf(table, row, hash, occurrences);

            if (existing.Remove(key, out var known))
            {
                if (known.RowHash == hash && !known.Deleted)
                {
                    stats.Unchanged++;
                }
                else
                {
                    changed.Add((known.Id, data, hash));
                }
            }
            else
            {
                db.ArchiveRows.Add(new LegacyArchiveRow
                {
                    Id = Guid.NewGuid(),
                    SourceSchema = table.Schema,
                    SourceTable = table.Name,
                    LegacyKey = key,
                    Data = data,
                    RowHash = hash,
                    RunId = runId,
                    ArchivedAt = now,
                });
                stats.Archived++;
                pending++;
            }

            if (pending >= BatchSize)
            {
                await FlushAsync(ct);
                pending = 0;
            }

            if (changed.Count >= BatchSize)
            {
                stats.Updated += await UpdateAsync(changed, runId, now, ct);
            }

            if (read % 100_000 == 0)
            {
                context.Progress($"  {table.FullName}: {read:N0} rows");
            }
        }

        await FlushAsync(ct);
        stats.Updated += await UpdateAsync(changed, runId, now, ct);

        // Rows no longer in the legacy database stay in the archive, flagged.
        foreach (var chunk in existing.Values.Where(e => !e.Deleted).Select(e => e.Id).Chunk(BatchSize))
        {
            stats.DeletedInSource += await db.ArchiveRows.Where(r => chunk.Contains(r.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.DeletedInSourceAt, now), ct);
        }

        // Every row read is accounted for, and the archive holds exactly the rows the legacy table has now.
        stats.Rows = read;
        var live = await db.ArchiveRows.LongCountAsync(r => r.SourceSchema == table.Schema && r.SourceTable == table.Name && r.DeletedInSourceAt == null, ct);
        if (stats.Archived + stats.Updated + stats.Unchanged != read || live != read)
        {
            report.Problem("archive-count-mismatch", table.FullName);
        }

        report.AddRead(read);
        report.AddCreated(stats.Archived);
        report.AddUpdated(stats.Updated);
        if (stats.DeletedInSource > 0)
        {
            report.Totals.AddOrUpdate("deleted-in-source", stats.DeletedInSource, (_, n) => n + stats.DeletedInSource);
        }
    }

    private async Task FlushAsync(CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private async Task<long> UpdateAsync(List<(Guid Id, string Data, string Hash)> changed, Guid runId, DateTimeOffset now, CancellationToken ct)
    {
        if (changed.Count == 0)
        {
            return 0;
        }

        var byId = changed.ToDictionary(c => c.Id);
        foreach (var entity in await db.ArchiveRows.Where(r => byId.Keys.Contains(r.Id)).ToListAsync(ct))
        {
            var (_, data, hash) = byId[entity.Id];
            entity.Data = data;
            entity.RowHash = hash;
            entity.RunId = runId;
            entity.ArchivedAt = now;
            entity.DeletedInSourceAt = null;
        }

        await FlushAsync(ct);
        var count = changed.Count;
        changed.Clear();
        return count;
    }

    /// <summary>The row as a JSON object in column order; binaries become content-addressed references in object storage.</summary>
    private async Task<string> SerializeAsync(LegacyTable table, LegacyRow row, HashSet<string> blobsSeen, CancellationToken ct)
    {
        var buffer = new ArrayBufferWriter<byte>();
        // Accented text as it is (not \u escapes): the stored JSON reads the same on PostgreSQL and Oracle.
        await using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All) }))
        {
            json.WriteStartObject();
            foreach (var column in table.Columns)
            {
                if (column.Kind == LegacyColumnKind.Binary && row.Binaries.TryGetValue(column.Name, out var bytes))
                {
                    json.WriteString(column.Name, await StoreBlobAsync(bytes, blobsSeen, ct));
                }
                else if (row.Values.TryGetValue(column.Name, out var value) && value is not null)
                {
                    json.WriteString(column.Name, value);
                }
                else
                {
                    json.WriteNull(column.Name);
                }
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private async Task<string> StoreBlobAsync(byte[] bytes, HashSet<string> blobsSeen, CancellationToken ct)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var key = $"legacy-archive/blobs/{hash}";
        if (blobsSeen.Add(hash) && !await files.ExistsAsync(key, ct))
        {
            await using var stream = new MemoryStream(bytes, writable: false);
            await files.PutAsync(key, stream, "application/octet-stream", ct);
        }

        return $"blob:sha256:{hash}:{bytes.Length}";
    }

    private static string KeyOf(LegacyTable table, LegacyRow row, string hash, Dictionary<string, int> occurrences)
    {
        if (table.PrimaryKey.Count == 0)
        {
            // No primary key: the content is the key; identical rows are told apart by their occurrence.
            var n = occurrences[hash] = occurrences.GetValueOrDefault(hash) + 1;
            return n == 1 ? $"row:{hash}" : $"row:{hash}#{n}";
        }

        var key = string.Join('|', table.PrimaryKey.Select(c => (row.Values.GetValueOrDefault(c) ?? "").Replace("|", "\\|", StringComparison.Ordinal)));
        return key.Length <= MaxKeyLength ? key : $"key:{Sha256(key)}";
    }

    private static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
