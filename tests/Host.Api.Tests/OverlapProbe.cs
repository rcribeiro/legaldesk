using System.Collections.Concurrent;
using System.Diagnostics;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Proves that the provisioning of several Tenant schemas really ran at the same time. It wraps the first module's migrator:
/// the first migration of each watched schema waits at a barrier until every watched schema has reached it, and fails after a
/// timeout if they never do (provisioning ran them one after another). Each schema's first migration records when it started
/// and ended, so <see cref="AssertOverlapped"/> can check that all of them were running at one moment.
/// </summary>
internal sealed class OverlapProbe
{
    private readonly HashSet<string> schemas;
    private readonly TimeSpan timeout;
    private readonly TaskCompletionSource allArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentDictionary<string, long> starts = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> ends = new(StringComparer.Ordinal);

    public OverlapProbe(TimeSpan timeout, params string[] schemas)
    {
        this.timeout = timeout;
        this.schemas = new HashSet<string>(schemas, StringComparer.Ordinal);
        // The barrier waits inside a schema's lock: two watched schemas sharing a lock would wait for each other.
        var locks = schemas.Select(TenantProvisioner.SchemaLockOf).ToList();
        if (locks.Distinct().Count() != locks.Count)
        {
            throw new ArgumentException($"{string.Join(", ", schemas)} share a schema lock: pick other Tenant slugs.", nameof(schemas));
        }
    }

    /// <summary>A factory whose first module migrator goes through this probe.</summary>
    public WebApplicationFactory<Program> On(ApiFactory factory) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var registration = services.First(d => d.ServiceType == typeof(ITenantSchemaMigrator));
            services[services.IndexOf(registration)] = ServiceDescriptor.Singleton<ITenantSchemaMigrator>(sp =>
                new Migrator(this, registration.ImplementationFactory is { } create
                    ? (ITenantSchemaMigrator)create(sp)
                    : (ITenantSchemaMigrator)(registration.ImplementationInstance ?? ActivatorUtilities.CreateInstance(sp, registration.ImplementationType!))));
        }));

    public void AssertOverlapped()
    {
        Assert.Equal(schemas.Order(StringComparer.Ordinal), starts.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(schemas.Order(StringComparer.Ordinal), ends.Keys.Order(StringComparer.Ordinal));
        // One moment when every watched schema was migrating: the last start comes before the first end.
        Assert.True(starts.Values.Max() < ends.Values.Min(), "the Tenants' migrations did not run at the same time");
    }

    private async Task AroundAsync(string schemaName, Func<Task> migrate)
    {
        if (!schemas.Contains(schemaName) || !starts.TryAdd(schemaName, Stopwatch.GetTimestamp()))
        {
            await migrate();
            return;
        }

        if (starts.Count == schemas.Count)
        {
            allArrived.TrySetResult();
        }

        try
        {
            await allArrived.Task.WaitAsync(timeout);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException(
                $"{schemaName} waited {timeout.TotalSeconds:F0} s for {string.Join(", ", schemas.Except(starts.Keys))}: the Tenants were not provisioned at the same time.");
        }

        await migrate();
        ends[schemaName] = Stopwatch.GetTimestamp();
    }

    private sealed class Migrator(OverlapProbe probe, ITenantSchemaMigrator inner) : ITenantSchemaMigrator
    {
        public string Module => inner.Module;

        public Type ContextType => inner.ContextType;

        public Task MigrateAsync(string schemaName, CancellationToken cancellationToken) =>
            probe.AroundAsync(schemaName, () => inner.MigrateAsync(schemaName, cancellationToken));

        public Task AfterAllModulesAsync(string schemaName, CancellationToken cancellationToken) =>
            inner.AfterAllModulesAsync(schemaName, cancellationToken);
    }
}
