using System.Data.Common;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Jobs.Domain;
using LegalDesk.Platform.Jobs.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LegalDesk.Platform.Jobs.Application;

internal sealed class JobQueue(JobsDbContext db) : IJobQueue
{
    public Task<Guid> EnqueueAsync(string kind, Guid subjectId, string requestedBy, CancellationToken cancellationToken) =>
        EnqueueAsync(kind, subjectId, requestedBy, TimeSpan.Zero, cancellationToken);

    public async Task<Guid> EnqueueAsync(string kind, Guid subjectId, string requestedBy, TimeSpan delay, CancellationToken cancellationToken)
    {
        var now = await DatabaseTime.NowAsync(db, cancellationToken);
        var job = Job.Queue(kind, subjectId, requestedBy, now, now + delay);
        db.Jobs.Add(job);
        await db.SaveChangesAsync(cancellationToken);
        return job.Id;
    }

    public async Task<IReadOnlyList<Guid>> EnqueueManyAsync(
        string kind, IReadOnlyList<Guid> subjectIds, string requestedBy, DbTransaction transaction, CancellationToken cancellationToken)
    {
        // A context of this module on the caller's connection and transaction (the scoped one may hold a connection of its own).
        var connection = transaction.Connection ?? throw new ArgumentException("The transaction has no connection.", nameof(transaction));
        await using var context = (JobsDbContext)Activator.CreateInstance(db.GetType(), db.GetService<IDbContextOptions>())!;
        context.Database.SetDbConnection(connection, contextOwnsConnection: false);
        await context.Database.UseTransactionAsync(transaction, cancellationToken);
        try
        {
            var now = await DatabaseTime.NowAsync(context, cancellationToken);
            var queued = subjectIds.Select(id => Job.Queue(kind, id, requestedBy, now, now)).ToList();
            context.Jobs.AddRange(queued);
            await context.SaveChangesAsync(cancellationToken);
            return queued.Select(j => j.Id).ToList();
        }
        finally
        {
            await context.Database.UseTransactionAsync(null, CancellationToken.None);
        }
    }

    public async Task<JobCancel> CancelAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var now = await DatabaseTime.NowAsync(db, cancellationToken);
        if (await db.Jobs.Where(j => j.Id == jobId && j.State == JobState.Queued)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.State, JobState.Canceled)
                .SetProperty(j => j.FinishedAt, now)
                .SetProperty(j => j.ErrorCode, "canceled"), cancellationToken) == 1)
        {
            return JobCancel.Canceled;
        }

        return await db.Jobs.Where(j => j.Id == jobId && j.State == JobState.Running)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.CancelRequested, true), cancellationToken) == 1
            ? JobCancel.Requested
            : JobCancel.Ended;
    }

    public Task<bool> ActiveForSubjectAsync(string kind, Guid subjectId, CancellationToken cancellationToken) =>
        db.Jobs.AnyAsync(j => j.Kind == kind && j.SubjectId == subjectId && (j.State == JobState.Queued || j.State == JobState.Running), cancellationToken);

    public Task<int> ActiveCountAsync(string kind, string requestedBy, CancellationToken cancellationToken) =>
        db.Jobs.CountAsync(j => j.Kind == kind && j.RequestedBy == requestedBy && (j.State == JobState.Queued || j.State == JobState.Running), cancellationToken);
}
