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
internal sealed class MatterCodeRewrite(LegalDbContext db, ITenantSettings settings, IDataIssues dataIssues) : IMatterCodeRewrite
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
            return 0;
        }

        foreach (var matter in batch)
        {
            matter.ApplyCode(format, matter.Client.Code);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (DbErrors.IsUniqueViolation(e))
        {
            // Some new code is another Matter's: write them one by one; a Matter whose code would collide keeps its code, is
            // marked as done so the rewrite reaches 100%, and gets a Data Issue for the Tenant Admin (flag, don't stop).
            db.ChangeTracker.Clear();
            await OneByOneAsync(batch.Select(m => m.Id).ToList(), format, ct);
        }

        db.ChangeTracker.Clear();
        return batch.Count;
    }

    private async Task OneByOneAsync(IReadOnlyList<Guid> ids, MatterCodeFormat format, CancellationToken ct)
    {
        foreach (var id in ids)
        {
            var matter = await db.Matters.Include(m => m.Client).FirstAsync(m => m.Id == id, ct);
            var intended = format.Format(matter.Client.Code, matter.Number);
            matter.ApplyCode(format, matter.Client.Code);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (DbErrors.IsUniqueViolation(e))
            {
                db.ChangeTracker.Clear();
                matter = await db.Matters.FirstAsync(m => m.Id == id, ct);
                matter.MarkCodeFormat(format.Pattern);
                await db.SaveChangesAsync(ct);
                await dataIssues.RaiseMigrationIssueAsync(new DataIssueInput(LegalDataIssues.Matter, id, LegalDataIssues.CodeCollision, null, intended), ct);
            }

            db.ChangeTracker.Clear();
        }
    }

    /// <summary>The Matters written with another format (code_format &lt; or &gt; the pattern: index range scans, no sort).</summary>
    private IQueryable<Matter> Pending(string pattern, bool tracked = false) =>
        (tracked ? db.Matters : db.Matters.AsNoTracking())
            .Where(m => string.Compare(m.CodeFormat, pattern) < 0 || string.Compare(m.CodeFormat, pattern) > 0);
}
