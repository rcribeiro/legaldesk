using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;

namespace LegalDesk.Platform.Tenancy.Contracts.Caching;

/// <summary>
/// The platform's standard in-process cache (efficiency rule "every cache is bounded"): one named instance per purpose, a
/// size limit in approximate bytes, a size and an expiry on every entry, and one load per key at a time (concurrent misses
/// share it, so an expiry never sends every request of a Tenant to the database at once).
/// <para>
/// Register one per purpose as a singleton (<see cref="BoundedCacheServiceCollectionExtensions.AddBoundedCache{TMarker}"/>)
/// and key entries by Tenant schema first. Put whatever decides freshness in the key (a version stamp read from the
/// database), so a change never has to reach every process to take effect; the expiry only bounds memory and missed stamps.
/// </para>
/// </summary>
public sealed class BoundedCache : IDisposable
{
    private readonly MemoryCache entries;
    private readonly ConcurrentDictionary<object, Lazy<Task<object?>>> loading = new();

    public BoundedCache(string name, long sizeLimitBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeLimitBytes);
        Name = name;
        SizeLimitBytes = sizeLimitBytes;
        entries = new MemoryCache(new MemoryCacheOptions { SizeLimit = sizeLimitBytes, CompactionPercentage = 0.25 });
    }

    public string Name { get; }

    public long SizeLimitBytes { get; }

    /// <summary>Entries now held (for tests and metrics).</summary>
    public int Count => entries.Count;

    /// <summary>
    /// The cached value for <paramref name="key"/>, or the one <paramref name="load"/> returns, stored for
    /// <paramref name="expiry"/> with the size <paramref name="size"/> computes (approximate bytes). Concurrent callers of a
    /// missing key wait for one load. The load runs to completion even if the caller that started it gives up (its work is
    /// bounded and the others want it); each caller's own token still stops its wait.
    /// </summary>
    public async Task<T> GetOrLoadAsync<T>(object key, Func<Task<T>> load, TimeSpan expiry, Func<T, long> size, CancellationToken cancellationToken)
    {
        if (entries.TryGetValue(key, out var hit))
        {
            return (T)hit!;
        }

        // Lazy: GetOrAdd may run its factory more than once under contention, but only the stored Lazy ever starts a load,
        // and only after it is in the dictionary, so the load's own removal always finds it.
        var shared = loading.GetOrAdd(key, k => new Lazy<Task<object?>>(() => LoadAsync(k, load, expiry, size)));
        return (T)(await shared.Value.WaitAsync(cancellationToken))!;
    }

    public void Remove(object key) => entries.Remove(key);

    public void Dispose() => entries.Dispose();

    private async Task<object?> LoadAsync<T>(object key, Func<Task<T>> load, TimeSpan expiry, Func<T, long> size)
    {
        try
        {
            var value = await load();
            entries.Set(key, (object?)value, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = expiry, Size = Math.Max(1, size(value)) });
            return value;
        }
        finally
        {
            loading.TryRemove(key, out _);
        }
    }
}

public static class BoundedCacheServiceCollectionExtensions
{
    /// <summary>
    /// Registers a <see cref="BoundedCache"/> for one purpose; <typeparamref name="TMarker"/> (the class that owns it) tells
    /// instances apart: inject <c>BoundedCache&lt;TMarker&gt;</c>.
    /// </summary>
    public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddBoundedCache<TMarker>(
        this Microsoft.Extensions.DependencyInjection.IServiceCollection services, string name, long sizeLimitBytes)
    {
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAdd(
            services,
            Microsoft.Extensions.DependencyInjection.ServiceDescriptor.Singleton(_ => new BoundedCache<TMarker>(name, sizeLimitBytes)));
        return services;
    }
}

/// <summary>A <see cref="BoundedCache"/> owned by <typeparamref name="TMarker"/>, so each purpose gets its own instance and limit.</summary>
public sealed class BoundedCache<TMarker>(string name, long sizeLimitBytes)
{
    public BoundedCache Cache { get; } = new(name, sizeLimitBytes);
}
