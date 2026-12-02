using LegalDesk.Platform.Indicators.Domain;
using LegalDesk.Platform.Indicators.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Indicators.Application;

/// <summary>
/// Saves a change to rates, index values or currencies with its history rows and bumps the Tenant's stamp in the same transaction
/// (the freshness key of every cache built on <c>IExchangeRates</c> / <c>ICorrectionIndexes</c>; CLAUDE.md "every cache is bounded").
/// </summary>
internal static class IndicatorChanges
{
    public static async Task SaveAsync(IndicatorsDbContext db, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await db.Stamps.Where(s => s.Id == IndicatorStamp.SingleId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Value, x => x.Value + 1), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    public static Task<long> VersionAsync(IndicatorsDbContext db, CancellationToken cancellationToken) =>
        db.Stamps.AsNoTracking().Where(s => s.Id == IndicatorStamp.SingleId).Select(s => s.Value).SingleAsync(cancellationToken);
}
