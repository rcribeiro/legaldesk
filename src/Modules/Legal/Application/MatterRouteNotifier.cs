using LegalDesk.Modules.Legal.Contracts;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// Tells <see cref="IMatterReviewRouteHandler"/>s (Time &amp; Expense's Matter review route, ADR-0053 §3) that Matters' reviewers
/// or codes changed, after Legal's save commits. A failure is logged and never undoes the save: the nightly reconciliation
/// repairs the read model, and authorization never reads it.
/// </summary>
internal sealed partial class MatterRouteNotifier(IMatterDirectory matters, IEnumerable<IMatterReviewRouteHandler> handlers, ILogger<MatterRouteNotifier> logger)
{
    public async Task NotifyAsync(IReadOnlyCollection<Guid> matterIds, CancellationToken ct)
    {
        if (matterIds.Count == 0)
        {
            return;
        }

        try
        {
            var reviewers = await matters.ReviewersAsync(matterIds, ct);
            foreach (var handler in handlers)
            {
                await handler.OnMatterReviewersChangedAsync(reviewers.Values.ToList(), ct);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(logger, matterIds.Count, e);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The Matter review route of {Count} Matter(s) was not updated; the nightly reconciliation repairs it")]
    private static partial void LogFailed(ILogger logger, int count, Exception exception);
}
