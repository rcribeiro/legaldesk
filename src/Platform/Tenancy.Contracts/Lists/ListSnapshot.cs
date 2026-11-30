using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace LegalDesk.Platform.Tenancy.Contracts.Lists;

/// <summary>
/// One read-only transaction around an export's reads (ADR-0048 §5), so the file is a consistent snapshot while Users keep saving:
/// PostgreSQL <c>REPEATABLE READ READ ONLY</c>; Oracle <c>SERIALIZABLE</c>, which gives the same transaction-level read consistency
/// (Oracle refuses <c>SET TRANSACTION READ ONLY</c> after the isolation level is set, and an export never writes). A long read on Oracle
/// needs <c>UNDO_RETENTION</c> above the export's timeout (Spec §3, Timeouts).
/// </summary>
public static class ListSnapshot
{
    /// <summary>
    /// The longest an export's statements may wait for the database: the sort of a million rows can take longer than the default
    /// 30 s on a busy server; the worker's Export timeout (30 min) bounds the whole run.
    /// </summary>
    public static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(30);

    /// <summary>Begins the snapshot on <paramref name="database"/>; null when the context is already in a transaction (it reads in that one).</summary>
    public static async Task<IDbContextTransaction?> BeginAsync(DatabaseFacade database, CancellationToken cancellationToken)
    {
        database.SetCommandTimeout(CommandTimeout);
        if (database.CurrentTransaction is not null)
        {
            return null;
        }

        if (database.ProviderName?.Contains("Oracle", StringComparison.Ordinal) == true)
        {
            return await database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        }

        var transaction = await database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        await database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", cancellationToken);
        return transaction;
    }

    /// <summary>The rows of <paramref name="rows"/>, read inside a snapshot on <paramref name="database"/>.</summary>
    public static async IAsyncEnumerable<T> ReadAsync<T>(
        DatabaseFacade database, Func<IAsyncEnumerable<T>> rows, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var snapshot = await BeginAsync(database, cancellationToken);
        await foreach (var row in rows().WithCancellation(cancellationToken))
        {
            yield return row;
        }
    }
}
