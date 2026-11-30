using LegalDesk.Platform.Exports.Domain;
using LegalDesk.Platform.Exports.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Storage.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Platform.Exports.Application;

/// <summary>
/// Hourly, per Tenant (ADR-0048 §9-10): deletes the files of Ready Exports past their retention (they become Expired; the record
/// stays), fails inline Exports whose request died before it could record them, deletes any part left by Failed or Canceled
/// Exports, and deletes the records older than 5 years with their downloads. Each Export is handled on its own (one that fails is
/// logged and tried again next hour) with conditional updates, so several workers running it at once do no harm.
/// </summary>
internal sealed partial class ExportsCleanup(
    ExportsDbContext db, ExportService exports, IFileStore files, TimeProvider clock, ILogger<ExportsCleanup> logger)
    : IPeriodicJob
{
    private const int Batch = 200;

    /// <summary>An inline Export writes at most 10,000 rows within its request: one still running after this was cut off.</summary>
    public static readonly TimeSpan InlineStaleAfter = TimeSpan.FromMinutes(15);

    public string Name => "exports-cleanup";

    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();

        var expired = await db.Exports.AsNoTracking().Where(e => e.State == ExportState.Ready && e.ExpiresAt < now)
            .OrderBy(e => e.ExpiresAt).Select(e => new { e.Id, e.FileKey }).Take(Batch).ToListAsync(cancellationToken);
        foreach (var e in expired)
        {
            await EachAsync(e.Id, async () =>
            {
                if (e.FileKey is { } key)
                {
                    await files.DeleteAsync(key, cancellationToken);
                }

                await db.Exports.Where(x => x.Id == e.Id && x.State == ExportState.Ready).ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.State, ExportState.Expired).SetProperty(x => x.FileKey, (string?)null).SetProperty(x => x.ExpiresAt, now)
                    .SetProperty(x => x.DownloadTokenHash, (string?)null).SetProperty(x => x.DownloadTokenExpiresAt, (DateTimeOffset?)null)
                    .SetProperty(x => x.DownloadTokenFor, (string?)null), cancellationToken);
            });
        }

        var staleBefore = now - InlineStaleAfter;
        var stale = await db.Exports.AsNoTracking()
            .Where(e => e.Mode == ExportMode.Inline && (e.State == ExportState.Queued || e.State == ExportState.Running) && e.RequestedAt < staleBefore)
            .Select(e => e.Id).Take(Batch).ToListAsync(cancellationToken);
        foreach (var id in stale)
        {
            await EachAsync(id, () => exports.FailAsync(id, "interrupted"));
        }

        var leftovers = await db.Exports.AsNoTracking()
            .Where(e => (e.State == ExportState.Failed || e.State == ExportState.Canceled) && !e.FilesCleared)
            .Select(e => e.Id).Take(Batch).ToListAsync(cancellationToken);
        foreach (var id in leftovers)
        {
            await EachAsync(id, () => exports.ClearFilesAsync(id));
        }

        var before = now - Export.RecordsKeptFor;
        await db.Downloads.Where(d => db.Exports.Any(e => e.Id == d.ExportId && e.RequestedAt < before)).ExecuteDeleteAsync(cancellationToken);
        await db.Exports.Where(e => e.RequestedAt < before).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task EachAsync(Guid id, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(e, id);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Exports clean-up could not handle Export {ExportId}; it tries again next hour")]
    private partial void LogFailed(Exception error, Guid exportId);
}
