using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Exports.Domain;
using LegalDesk.Platform.Exports.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Notifications.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Exports.Application;

/// <summary>
/// Writes a background Export in the worker (ADR-0048 §5, §8). It runs as the requester with the Active Profile stored on the
/// Export, checked again when it starts (<c>permission-lost</c>); the rows are the ones that match then. A run that starts again
/// (the worker died, a technical failure) writes from the first row into a new upload: no partial file is ever offered.
/// </summary>
internal sealed class ExportJob(
    ExportsDbContext db, IEnumerable<IListExportSource> sources, IAccess access, ExportWriter writer, INotifications notifications,
    ExportService exports, ExportsOptions options, TimeProvider clock) : IJobHandler
{
    public const string Kind = "export";

    string IJobHandler.Kind => Kind;

    public JobLimits Limits => new(options.PerTenant, options.Timeout);

    public async Task RunAsync(JobRun run, CancellationToken cancellationToken)
    {
        var export = await db.Exports.FirstOrDefaultAsync(e => e.Id == run.SubjectId, cancellationToken);
        if (export is null || export.State is not (ExportState.Queued or ExportState.Running))
        {
            return;
        }

        var source = sources.FirstOrDefault(s => s.Key == export.ListKey) ?? throw new JobFailedException("unknown-list");
        var snapshot = await access.AsProfileAsync(export.RequestedBy, export.ProfileId, cancellationToken);
        if (snapshot is null || !ExportService.MaySee(source, snapshot) || (export.FullTaxIds && !snapshot.Has(Permissions.ClientsExportTaxIds)))
        {
            throw new JobFailedException("permission-lost");
        }

        // Never more than was asked for: a masked request stays masked even if the Profile now shows full CPFs.
        var permissions = export.FullTaxIds ? snapshot.Permissions : snapshot.Permissions.Where(p => p != Permissions.ClientsExportTaxIds).ToHashSet();
        var plan = await source.PrepareAsync(export.Query ?? "", new ExportActor(export.RequestedBy, permissions), cancellationToken);
        if (plan.Export is not { } rows)
        {
            throw new JobFailedException("invalid-query");
        }

        if (rows.Rows > options.SafetyLimit)
        {
            throw new JobFailedException(Tenancy.Contracts.Lists.ListCsv.TooLargeCode);
        }

        await writer.WriteAsync(export, rows, cancellationToken);
        await notifications.NotifyAsync(ExportNotifications.Of(export.RequestedBy, export.Id, export.ListKey, source.Names, "ready", export.RowsWritten), CancellationToken.None);
    }

    public async Task EndedAsync(JobEnd end, CancellationToken cancellationToken)
    {
        var export = await db.Exports.FirstOrDefaultAsync(e => e.Id == end.SubjectId, cancellationToken);
        if (export is null || export.State is not (ExportState.Queued or ExportState.Running))
        {
            return;
        }

        var names = sources.FirstOrDefault(s => s.Key == export.ListKey)?.Names ?? new Dictionary<string, string>();
        if (end.Outcome == JobOutcome.Canceled)
        {
            export.Cancel(export.CanceledBy ?? export.RequestedBy, clock.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
            await exports.ClearFilesAsync(export.Id);
            await exports.NotifyCanceledAsync(export, cancellationToken);
            return;
        }

        export.Fail(end.Outcome == JobOutcome.TimedOut ? "export-timeout" : end.ErrorCode, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        await exports.ClearFilesAsync(export.Id);
        await notifications.NotifyAsync(ExportNotifications.Of(export.RequestedBy, export.Id, export.ListKey, names, "failed", 0), cancellationToken);
    }
}
