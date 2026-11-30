using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// Legal's <see cref="IMatterCodeRewrite"/>. A batch reads up to 5,000 Matters whose <c>code_format</c> isn't the format in
/// force (two range scans of its index, no sort), applies the format in the application (the one implementation of
/// <see cref="MatterCodeFormat"/>) and saves them, which also rewrites their code search terms. ~1 s per batch at the design
/// limit, so 3 million Matters take about 10 minutes.
/// </summary>
internal sealed class MatterCodeRewrite(LegalDbContext db, ITenantSettings settings) : IMatterCodeRewrite
{
    internal const int BatchSize = 5_000;

    public async Task<MatterCodeStatus> StatusAsync(CancellationToken ct)
    {
        var pattern = (await NumberingPolicy.ReadAsync(settings, ct)).Format.Pattern;
        var total = await db.Matters.LongCountAsync(ct);
        var rewritten = await db.Matters.LongCountAsync(m => m.CodeFormat == pattern, ct);
        return new MatterCodeStatus(pattern, total, rewritten);
    }

    public async Task<int> RunBatchAsync(CancellationToken ct)
    {
        var format = (await NumberingPolicy.ReadAsync(settings, ct)).Format;
        var pattern = format.Pattern;
        var batch = await db.Matters.Include(m => m.Client)
            .Where(m => string.Compare(m.CodeFormat, pattern) < 0 || string.Compare(m.CodeFormat, pattern) > 0)
            .Take(BatchSize).ToListAsync(ct);
        foreach (var matter in batch)
        {
            matter.ApplyCode(format, matter.Client.Code);
        }

        if (batch.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        return batch.Count;
    }
}
