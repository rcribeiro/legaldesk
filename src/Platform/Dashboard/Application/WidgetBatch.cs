using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading.Channels;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Platform.Dashboard.Application;

/// <summary>
/// Runs one batch of Widgets for the session's User (docs/specs/home-dashboard.md §3 and §7): each Widget is checked against
/// the Widget Catalogue, runs in its own DI scope and DbContext, at most <see cref="MaxParallelPerRequest"/> at a time per
/// request and <see cref="MaxParallelPerTenant"/> per Tenant, with a <see cref="WidgetTimeout"/>; results are yielded as each
/// finishes, so one slow Widget never blocks the others. Identity and scope come only from the <see cref="AccessSnapshot"/>.
/// </summary>
internal sealed class WidgetBatch(
    ITenantScopeFactory scopes, WidgetCatalogue catalogue, IMemoryCache cache, TimeProvider time, ILogger<WidgetBatch> logger,
    DashboardOptions options, IEnumerable<DatasetRegistration> registrations)
{
    private readonly Dictionary<string, Type> datasetTypes = registrations.ToDictionary(r => r.Key, r => r.Type, StringComparer.Ordinal);

    public const int MaxKeys = 24;
    public const int MaxParallelPerRequest = 6;
    public const int MaxParallelPerTenant = 12;

    /// <summary>"Atualizar" again within this time returns <c>refresh-too-soon</c> for that Widget.</summary>
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(10);

    /// <summary>How long a result is reused for the same Widget, settings and scope (ADR-0040 §5).</summary>
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

    /// <summary>A Widget computed on the server over this is logged (docs/specs/home-dashboard.md §7, budget).</summary>
    public static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(500);

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> TenantGates = new(StringComparer.Ordinal);
    private static readonly Meter Meter = new("LegalDesk.Dashboard");

    /// <summary>Traces each Widget run (tag <c>dashboard.widget</c>); the query-count tests read its database calls from it.</summary>
    internal static readonly ActivitySource Activities = new("LegalDesk.Dashboard");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("legaldesk.dashboard.widget.duration", "ms");

    public TimeSpan WidgetTimeout => options.WidgetTimeout;

    public async IAsyncEnumerable<BatchLine> RunAsync(
        string tenant, AccessSnapshot access, IReadOnlyList<BatchWidget> widgets, bool refresh,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var offered = await catalogue.OfferedKeysAsync(access, ct);
        var source = new BatchDatasetSource(scopes, datasetTypes, tenant, access, options.WidgetTimeout);
        var channel = Channel.CreateUnbounded<BatchLine>();
        using var batchGate = new SemaphoreSlim(MaxParallelPerRequest);
        var tenantGate = TenantGates.GetOrAdd(tenant, _ => new SemaphoreSlim(MaxParallelPerTenant));

        var tasks = widgets.Select(async w =>
        {
            var line = await RunOneAsync(tenant, access, offered, source, w, refresh, batchGate, tenantGate, ct);
            await channel.Writer.WriteAsync(line, ct);
        }).ToList();
        _ = Task.WhenAll(tasks).ContinueWith(t => channel.Writer.TryComplete(t.Exception), TaskScheduler.Default);

        try
        {
            await foreach (var line in channel.Reader.ReadAllAsync(ct))
            {
                yield return line;
            }
        }
        finally
        {
            // On a client abort the Widgets are cancelled through ct: wait for them before the gates and the source go away.
            try
            {
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException)
            {
            }
            catch (ChannelClosedException)
            {
            }

            await source.DisposeAsync();
        }
    }

    private async Task<BatchLine> RunOneAsync(
        string tenant, AccessSnapshot access, ISet<string> offered, BatchDatasetSource source, BatchWidget request, bool refresh,
        SemaphoreSlim batchGate, SemaphoreSlim tenantGate, CancellationToken ct)
    {
        if (!catalogue.All.TryGetValue(request.Key, out var definition))
        {
            return BatchLine.Failed(request.Key, "unknown-widget");
        }

        if (!offered.Contains(request.Key))
        {
            return BatchLine.Failed(request.Key, "widget-not-available");
        }

        if (WidgetSettings.ForRun(definition, request.Settings) is not { } settings)
        {
            return BatchLine.Failed(request.Key, "invalid-setting");
        }

        var cacheKey = CacheKey(tenant, access, definition, settings);
        if (refresh)
        {
            var refreshKey = $"dashboard-refresh|{tenant}|{access.Login}|{definition.Key}";
            if (cache.TryGetValue(refreshKey, out _))
            {
                return BatchLine.Failed(request.Key, "refresh-too-soon");
            }

            cache.Set(refreshKey, true, RefreshInterval);
        }
        else if (cache.TryGetValue(cacheKey, out WidgetResult? cached) && cached is not null)
        {
            return BatchLine.Ok(request.Key, cached);
        }

        using var activity = Activities.StartActivity("dashboard.widget");
        activity?.SetTag("dashboard.widget", definition.Key);
        activity?.SetTag("dashboard.tenant", tenant);

        // The 3 s are the Widget's own: they start once it has its turn. Waiting for a turn has its own, longer bound.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(options.QueueTimeout);
        var started = Stopwatch.GetTimestamp();
        var gates = 0;
        try
        {
            await batchGate.WaitAsync(timeout.Token);
            gates++;
            await tenantGate.WaitAsync(timeout.Token);
            gates++;
            timeout.CancelAfter(options.WidgetTimeout);
            started = Stopwatch.GetTimestamp();
            await using var scope = scopes.CreateTenantScope(tenant);
            // Only this Widget is built (registered by its type); one registered by a factory is looked up by key.
            var widget = scope.ServiceProvider.GetService(definition.GetType()) as IWidgetDefinition
                ?? scope.ServiceProvider.GetServices<IWidgetDefinition>().Single(w => w.Key == definition.Key);
            var result = await widget.RunAsync(new WidgetRun(access, settings, source), timeout.Token);
            cache.Set(cacheKey, result, CacheFor);
            return BatchLine.Ok(request.Key, result);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Widget {Widget} timed out for Tenant {Tenant} after {Elapsed} ms", definition.Key, tenant, Elapsed(started));
            return BatchLine.Failed(request.Key, "timeout");
        }
        catch (DatasetNotAvailableException)
        {
            return BatchLine.Failed(request.Key, "widget-not-available");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // No parameters in the log: settings never carry personal data, but results might.
            logger.LogError(e, "Widget {Widget} failed for Tenant {Tenant}", definition.Key, tenant);
            return BatchLine.Failed(request.Key, "failed");
        }
        finally
        {
            if (gates > 1)
            {
                tenantGate.Release();
            }

            if (gates > 0)
            {
                batchGate.Release();
            }

            var elapsed = Elapsed(started);
            Duration.Record(elapsed, new KeyValuePair<string, object?>("widget", definition.Key));
            if (elapsed > Budget.TotalMilliseconds)
            {
                logger.LogWarning("Widget {Widget} took {Elapsed} ms for Tenant {Tenant}, over its budget", definition.Key, elapsed, tenant);
            }
        }
    }

    /// <summary>
    /// (Tenant, Widget, settings, scope key, day): the scope key is each Dataset's own (the Professional for own-scoped
    /// Datasets, the Permission set for broader ones), so a cached result never crosses scopes (ADR-0040 §5).
    /// </summary>
    private string CacheKey(string tenant, AccessSnapshot access, IWidgetDefinition widget, IReadOnlyDictionary<string, string> settings)
    {
        var scope = string.Join('+', widget.Datasets.Select(d => catalogue.Dataset(d)?.ScopeKey(access) ?? "?"));
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), TenantZone).DateTime);
        return $"dashboard|{tenant}|{widget.Key}|{WidgetSettings.Canonical(settings)}|{scope}|{widget.ScopeKey(access)}|{today:yyyy-MM-dd}";
    }

    /// <summary>The Tenant's calendar (Brasília until the Tenant Setting exists, ADR-0034): a cached day ends at its midnight.</summary>
    private static readonly TimeZoneInfo TenantZone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private static double Elapsed(long started) => Stopwatch.GetElapsedTime(started).TotalMilliseconds;
}

/// <summary>One Widget asked for in a batch: its key and settings. Nothing else, so nothing can name a User or a scope.</summary>
internal sealed record BatchWidget(string Key, IReadOnlyDictionary<string, string>? Settings);

/// <summary>One line of the streamed response: the Widget's data, or the reason it has none.</summary>
internal sealed record BatchLine(string Key, DateTimeOffset? AsOf, object? Data, string? Link, string? Error)
{
    public static BatchLine Ok(string key, WidgetResult result) => new(key, result.AsOf, result.Data, result.Link, null);

    public static BatchLine Failed(string key, string error) => new(key, null, null, null, error);
}

/// <summary>Settings of the Dashboard module (tests shorten the timeout).</summary>
/// <summary>Settings of the Dashboard module: each Widget's own time, and how long it may wait for its turn.</summary>
internal sealed record DashboardOptions(TimeSpan WidgetTimeout, TimeSpan QueueTimeout)
{
    public static DashboardOptions Default { get; } = new(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(15));
}

/// <summary>
/// The Datasets of one batch: equal queries (same Dataset, query and scope) run once and every Widget that asks shares the
/// result (docs/specs/home-dashboard.md §7.3). Each query runs in its own scope with the Widget timeout, and only for a User
/// whose Active Profile may use the Dataset.
/// </summary>
internal sealed class BatchDatasetSource(
    ITenantScopeFactory scopes, IReadOnlyDictionary<string, Type> types, string tenant, AccessSnapshot access, TimeSpan timeout)
    : IDatasetSource, IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, Lazy<Task<DatasetResult>>> _queries = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _disposed = new();

    public Task<DatasetResult> QueryAsync(string dataset, DatasetQuery query, CancellationToken cancellationToken) =>
        _queries.GetOrAdd($"{dataset}|{query.Canonical()}", _ => new Lazy<Task<DatasetResult>>(() => RunAsync(dataset, query)))
            .Value.WaitAsync(cancellationToken);

    private async Task<DatasetResult> RunAsync(string key, DatasetQuery query)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(_disposed.Token);
        cts.CancelAfter(timeout);
        await using var scope = scopes.CreateTenantScope(tenant);
        var dataset = types.TryGetValue(key, out var type) ? (IDataset)scope.ServiceProvider.GetRequiredService(type) : throw new DatasetNotAvailableException(key);
        if (!WidgetCatalogue.MayUse(dataset, access))
        {
            throw new DatasetNotAvailableException(key);
        }

        return await dataset.QueryAsync(query, access, cts.Token);
    }

    public async ValueTask DisposeAsync()
    {
        await _disposed.CancelAsync();
        _disposed.Dispose();
    }
}
