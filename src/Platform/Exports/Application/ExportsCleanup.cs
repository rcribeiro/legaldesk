using LegalDesk.Platform.Exports.Domain;
using LegalDesk.Platform.Exports.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Storage.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Exports.Application;

/// <summary>
/// Hourly, per Tenant (ADR-0048 §9-10): deletes the files of Ready Exports past their retention (they become Expired; the record
/// stays) and the records older than 5 years with their downloads. Idempotent.
/// </summary>
internal sealed class ExportsCleanup(ExportsDbContext db, IFileStore files, TimeProvider clock) : IPeriodicJob
{
    private const int Batch = 200;

    public string Name => "exports-cleanup";

    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        while (true)
        {
            var due = await db.Exports.Where(e => e.State == ExportState.Ready && e.ExpiresAt < now).OrderBy(e => e.ExpiresAt).Take(Batch).ToListAsync(cancellationToken);
            foreach (var export in due)
            {
                if (export.FileKey is { } key)
                {
                    await files.DeleteAsync(key, cancellationToken);
                }

                export.Expire(now);
            }

            await db.SaveChangesAsync(cancellationToken);
            if (due.Count < Batch)
            {
                break;
            }
        }

        var before = now - Export.RecordsKeptFor;
        await db.Downloads.Where(d => db.Exports.Any(e => e.Id == d.ExportId && e.RequestedAt < before)).ExecuteDeleteAsync(cancellationToken);
        await db.Exports.Where(e => e.RequestedAt < before).ExecuteDeleteAsync(cancellationToken);
    }
}
