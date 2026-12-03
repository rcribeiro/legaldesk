using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Jobs.Domain;
using LegalDesk.Platform.Jobs.Infrastructure;
using Microsoft.EntityFrameworkCore;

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
