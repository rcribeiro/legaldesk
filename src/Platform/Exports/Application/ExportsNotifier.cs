using LegalDesk.Platform.Exports.Domain;
using LegalDesk.Platform.Exports.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Exports.Application;

/// <summary>
/// Every minute, per Tenant: announces the Exports that ended more than a minute ago and whose notification failed (ADR-0048 §7).
/// Each is claimed before it is announced, so several workers never announce one twice. It also queues the job of a background
/// Export saved without one (its request died in between) after <see cref="JoblessAfter"/>.
/// </summary>
internal sealed class ExportsNotifier(ExportsDbContext db, ExportService exports, IJobQueue jobs, TimeProvider clock) : IPeriodicJob
{
    public static readonly TimeSpan JoblessAfter = TimeSpan.FromMinutes(5);

    public string Name => "exports-notifier";

    public TimeSpan Interval => TimeSpan.FromMinutes(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var joblessBefore = clock.GetUtcNow() - JoblessAfter;
        var jobless = await db.Exports.AsNoTracking()
            .Where(e => e.Mode == ExportMode.Background && e.State == ExportState.Queued && e.JobId == null && e.RequestedAt < joblessBefore)
            .Select(e => new { e.Id, e.RequestedBy }).Take(200).ToListAsync(cancellationToken);
        foreach (var e in jobless)
        {
            try
            {
                // Claimed with a placeholder first, so two workers never queue it twice; then the real job id.
                var claim = Guid.NewGuid();
                if (await db.Exports.Where(x => x.Id == e.Id && x.JobId == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.JobId, claim), cancellationToken) == 1)
                {
                    try
                    {
                        var jobId = await jobs.EnqueueAsync(ExportJob.Kind, e.Id, e.RequestedBy, cancellationToken);
                        await db.Exports.Where(x => x.Id == e.Id && x.JobId == claim).ExecuteUpdateAsync(s => s.SetProperty(x => x.JobId, jobId), CancellationToken.None);
                    }
                    catch (Exception)
                    {
                        await db.Exports.Where(x => x.Id == e.Id && x.JobId == claim)
                            .ExecuteUpdateAsync(s => s.SetProperty(x => x.JobId, (Guid?)null), CancellationToken.None); // give the claim back
                        throw;
                    }
                }
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Tried again next minute.
            }
        }

        var before = clock.GetUtcNow().AddMinutes(-1);
        var pending = await db.Exports.AsNoTracking()
            .Where(e => e.NotifiedAt == null && e.FinishedAt < before
                && ((e.Mode == ExportMode.Background && (e.State == ExportState.Ready || e.State == ExportState.Failed))
                    || (e.State == ExportState.Canceled && e.CanceledBy != null && e.CanceledBy != e.RequestedBy)))
            .OrderBy(e => e.FinishedAt).Select(e => e.Id).Take(200).ToListAsync(cancellationToken);
        foreach (var id in pending)
        {
            try
            {
                await exports.NotifyEndedAsync(id);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Tried again next minute.
            }
        }
    }
}
