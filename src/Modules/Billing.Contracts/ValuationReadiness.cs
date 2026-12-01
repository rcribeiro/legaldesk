namespace LegalDesk.Modules.Billing.Contracts;

/// <summary>
/// Before a Pre-bill reads valuations (ADR-0041 §6): makes the stored valuations of its Matters' Unbilled entries current. It first
/// runs the settings check (a new engine version or rounding mode is applied before any value is read), snapshots the pending
/// valuation changes that touch the Matters, claims them all or none, revalues the entries they touch itself (bounded by the Pre-bill), and
/// releases the claims (the worker still does their work for other Matters). Changes another worker holds are awaited up to
/// <c>timeout</c>; if any remain, each Matter gets the Billing Issue <c>valuation-pending</c> and the result says not ready: the
/// Pre-bill must not be built from these values. A ready run resolves that issue.
/// </summary>
public interface IValuationReadiness
{
    /// <param name="raiseIssues">
    /// False when the caller records <c>valuation-pending</c> itself (a Pre-bill unit, which links it to its batch, arrangement and
    /// period): then this neither raises nor resolves it.
    /// </param>
    Task<ValuationReadinessResult> EnsureCurrentAsync(
        IReadOnlyCollection<Guid> matterIds, TimeSpan timeout, string user, CancellationToken cancellationToken, bool raiseIssues = true);
}

/// <param name="Ready">True when every stored valuation of these Matters is current.</param>
/// <param name="Revalued">How many valuations it rewrote.</param>
/// <param name="StillHeld">Pending changes another worker held past the timeout.</param>
public sealed record ValuationReadinessResult(bool Ready, int Revalued, int StillHeld);
