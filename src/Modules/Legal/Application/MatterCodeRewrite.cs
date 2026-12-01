using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// Legal's <see cref="IMatterCodeRewrite"/>. A batch reads up to 5,000 Matters whose <c>code_format</c> isn't the format in
/// force (two range scans of its index, no sort), applies the format in the application (the one implementation of
/// <see cref="MatterCodeFormat"/>) and saves them, which also rewrites their code search terms. ~1 s per batch at the design
/// limit, so 3 million Matters take about 10 minutes.
/// </summary>
internal sealed class MatterCodeRewrite(LegalDbContext db, ITenantSettings settings, IDataIssues dataIssues, MatterRouteNotifier routes) : IMatterCodeRewrite
{
    internal const int BatchSize = 5_000;

    public async Task<MatterCodeStatus> StatusAsync(CancellationToken ct)
    {
        var pattern = (await NumberingPolicy.ReadAsync(settings, ct)).Format.Pattern;
        // The Matters not yet in the format: two range scans of the code_format index, none when the rewrite is over.
        var pending = await Pending(pattern).LongCountAsync(ct);
        var total = pending == 0 ? 0 : await db.Matters.LongCountAsync(ct);
        return new MatterCodeStatus(pattern, total, total - pending);
    }

    public async Task<int> RunBatchAsync(CancellationToken ct)
    {
        var format = (await NumberingPolicy.ReadAsync(settings, ct)).Format;
        var batch = await Pending(format.Pattern, tracked: true).Include(m => m.Client).Take(BatchSize).ToListAsync(ct);
        if (batch.Count == 0)
        {
            // Nothing left in another format: try the Matters set apart again (another Matter's code may have moved since).
            await RetrySetApartAsync(format, ct);
            return 0;
        }

        await WriteAsync(batch, format, ct);
        return batch.Count;
    }

    /// <summary>
    /// Writes a batch; when a new code is another Matter's, writes them one by one: one whose code would collide keeps its code,
    /// is set apart (<see cref="SetApart"/>, so the rewrite still reaches 100%) and gets the Data Issue
    /// <c>matter-code-collision</c> (flag, don't stop); one that is written at last has that Data Issue resolved.
    /// </summary>
    private async Task WriteAsync(List<Matter> batch, MatterCodeFormat format, CancellationToken ct)
    {
        var wasApart = batch.Where(m => m.CodeFormat == SetApart(format.Pattern) || m.CodeFormat == MatterCodesBackfill.CollisionMarker)
            .Select(m => m.Id).ToList();
        foreach (var matter in batch)
        {
            matter.ApplyCode(format, matter.Client.Code);
        }

        try
        {
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            foreach (var id in wasApart)
            {
                await dataIssues.ResolveAsync(LegalDataIssues.Matter, id, [LegalDataIssues.CodeCollision], "system", ct);
            }
        }
        catch (DbUpdateException e) when (DbErrors.IsUniqueViolation(e))
        {
            db.ChangeTracker.Clear();
            await OneByOneAsync(batch.Select(m => m.Id).ToList(), wasApart.ToHashSet(), format, ct);
        }

        db.ChangeTracker.Clear();
        await routes.NotifyAsync(batch.Select(m => m.Id).ToList(), ct); // the Matter review route carries the code (ADR-0053)
    }

    private async Task RetrySetApartAsync(MatterCodeFormat format, CancellationToken ct)
    {
        var apart = SetApart(format.Pattern);
        var batch = await db.Matters.Include(m => m.Client).Where(m => m.CodeFormat == apart).Take(BatchSize).ToListAsync(ct);
        if (batch.Count > 0)
        {
            await WriteAsync(batch, format, ct);
        }
    }

    private async Task OneByOneAsync(IReadOnlyList<Guid> ids, IReadOnlySet<Guid> wasApart, MatterCodeFormat format, CancellationToken ct)
    {
        foreach (var id in ids)
        {
            var matter = await db.Matters.Include(m => m.Client).FirstAsync(m => m.Id == id, ct);
            var intended = format.Format(matter.Client.Code, matter.Number);
            matter.ApplyCode(format, matter.Client.Code);
            try
            {
                await db.SaveChangesAsync(ct);
                if (wasApart.Contains(id))
                {
                    await dataIssues.ResolveAsync(LegalDataIssues.Matter, id, [LegalDataIssues.CodeCollision], "system", ct);
                }
            }
            catch (DbUpdateException e) when (DbErrors.IsUniqueViolation(e))
            {
                db.ChangeTracker.Clear();
                matter = await db.Matters.FirstAsync(m => m.Id == id, ct);
                if (matter.CodeFormat != SetApart(format.Pattern))
                {
                    matter.MarkCodeFormat(SetApart(format.Pattern));
                    await db.SaveChangesAsync(ct);
                    await dataIssues.RaiseMigrationIssueAsync(new DataIssueInput(LegalDataIssues.Matter, id, LegalDataIssues.CodeCollision, null, intended), ct);
                }
            }

            db.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// The format marker of a Matter the rewrite set apart: the pattern and "*". It sorts right after the pattern, so the
    /// pending range (&lt; pattern, &gt; pattern*) leaves it out and the progress reaches 100%; the retry reads it by equality.
    /// </summary>
    internal static string SetApart(string pattern) => pattern + "*";

    /// <summary>The Matters written with another format (code_format outside [pattern, pattern*]: index range scans, no sort).</summary>
    private IQueryable<Matter> Pending(string pattern, bool tracked = false)
    {
        var apart = SetApart(pattern);
        return (tracked ? db.Matters : db.Matters.AsNoTracking())
            .Where(m => string.Compare(m.CodeFormat, pattern) < 0 || string.Compare(m.CodeFormat, apart) > 0);
    }
}
