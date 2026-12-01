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
    /// <remarks>
    /// Runs after Legal committed: the request's cancellation is not passed on (a User closing the page must not leave the read
    /// model half written nor turn a saved Matter into an error), and any failure, a cancellation included, is only logged.
    /// </remarks>
    public async Task NotifyAsync(IReadOnlyCollection<Guid> matterIds, CancellationToken ct)
    {
        _ = ct;
        if (matterIds.Count == 0)
        {
            return;
        }

        try
        {
            var reviewers = await matters.ReviewersAsync(matterIds, CancellationToken.None);
            foreach (var handler in handlers)
            {
                await handler.OnMatterReviewersChangedAsync(reviewers.Values.ToList(), CancellationToken.None);
            }
        }
        catch (Exception e)
        {
            LogFailed(logger, matterIds.Count, e);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The Matter review route of {Count} Matter(s) was not updated; the nightly reconciliation repairs it")]
    private static partial void LogFailed(ILogger logger, int count, Exception exception);
}
