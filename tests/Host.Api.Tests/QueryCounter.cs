using System.Collections.Concurrent;
using System.Diagnostics;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Counts the database commands each Home Dashboard Widget runs (docs/specs/home-dashboard.md §7: at most 2 per Widget, no
/// N+1), and those of each request a test measures against its query budget (<see cref="QueryBudgetAttribute"/>). EF Core
/// reports every command on its DiagnosticListener; the Widget is the <c>dashboard.widget</c> Activity the batch starts
/// around each run, keyed with its Tenant so parallel tests don't mix; a measured request is the <c>query.budget</c>
/// Activity <see cref="QueryBudgets.Middleware"/> starts around it.
/// </summary>
internal static class QueryCounter
{
    private const string CommandExecuting = "Microsoft.EntityFrameworkCore.Database.Command.CommandExecuting";
    private static readonly ConcurrentDictionary<string, int> Counts = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, int> Requests = new(StringComparer.Ordinal);
    private static int _started;

    public static void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            return;
        }

        ActivitySource.AddActivityListener(new ActivityListener
        {
            ShouldListenTo = s => s.Name == "LegalDesk.Dashboard",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        });
        DiagnosticListener.AllListeners.Subscribe(new Observer<DiagnosticListener>(listener =>
        {
            if (listener.Name == "Microsoft.EntityFrameworkCore")
            {
                listener.Subscribe(new Observer<KeyValuePair<string, object?>>(e =>
                {
                    if (e.Key != CommandExecuting)
                    {
                        return;
                    }

                    for (var activity = Activity.Current; activity is not null; activity = activity.Parent)
                    {
                        if (activity.GetTagItem(QueryBudgets.RequestTag) is string request)
                        {
                            Requests.AddOrUpdate(request, 1, (_, n) => n + 1);
                            return;
                        }

                        if (activity.GetTagItem("dashboard.widget") is string widget)
                        {
                            Counts.AddOrUpdate($"{activity.GetTagItem("dashboard.tenant")}|{widget}", 1, (_, n) => n + 1);
                            return;
                        }
                    }
                }), name => name == CommandExecuting);
            }
        }));
    }

    public static int Of(string tenant, string widget) => Counts.GetValueOrDefault($"{tenant}|{widget}");

    /// <summary>The commands one measured request ran (and forgets it).</summary>
    public static int OfRequest(string requestId) => Requests.TryRemove(requestId, out var count) ? count : 0;

    private sealed class Observer<T>(Action<T> next) : IObserver<T>
    {
        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void OnNext(T value) => next(value);
    }
}
