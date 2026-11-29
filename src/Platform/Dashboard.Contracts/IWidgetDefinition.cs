using System.Text.Json.Serialization;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Dashboard.Contracts;

/// <summary>
/// A built-in Widget, written by a module (glossary: Widget; ADR-0040 §2). Its title, description and help are in the
/// browser's <c>defineMessages</c>, keyed by <see cref="Key"/>. Register it with <see cref="DashboardRegistration.AddWidget{T}"/>.
/// <para>
/// It is offered to a User only when their Active Profile satisfies every Dataset it reads (<see cref="Datasets"/>), holds
/// every <see cref="ExtraPermissions"/>, and <see cref="IsOfferedAsync"/> agrees (for example: the User has a Professional).
/// The Dashboard checks this on every data request (ADR-0040 §3).
/// </para>
/// </summary>
public interface IWidgetDefinition
{
    /// <summary>A stable key, e.g. <c>time.my-hours-target</c>. Stored in Users' layouts, so it is never renamed.</summary>
    string Key { get; }

    WidgetArea Area { get; }

    WidgetVisual Visual { get; }

    /// <summary>The sizes it allows, smallest first.</summary>
    IReadOnlyList<WidgetSize> Sizes { get; }

    WidgetSize DefaultSize { get; }

    /// <summary>Its settings, each a closed list of values (no free text, so nothing can name a User or a scope).</summary>
    IReadOnlyList<WidgetSetting> Settings { get; }

    /// <summary>The Datasets it reads, by key; the User needs each one's Permission.</summary>
    IReadOnlyList<string> Datasets { get; }

    /// <summary>Permissions it needs on top of its Datasets' (all of them).</summary>
    IReadOnlyList<string> ExtraPermissions { get; }

    /// <summary>
    /// What makes this Widget's result particular to the User beyond its Datasets' scope keys, for the cache (ADR-0040 §5).
    /// A Widget about "my" data (a Dataset filter on the session's own Professional) returns the User's sign-in, so two
    /// Users who both see everyone's rows never share it. Default: nothing more.
    /// </summary>
    string ScopeKey(AccessSnapshot access) => "";

    /// <summary>A last condition the module checks, e.g. "the User has a Professional". Default: offered.</summary>
    Task<bool> IsOfferedAsync(AccessSnapshot access, CancellationToken cancellationToken) => Task.FromResult(true);

    /// <summary>
    /// Computes the Widget's data. It reads Datasets only through <see cref="WidgetRun.Data"/> (shared within a batch, checked
    /// against the User's Permissions) and must honour <paramref name="cancellationToken"/>: it is cancelled after 3 seconds.
    /// </summary>
    Task<WidgetResult> RunAsync(WidgetRun run, CancellationToken cancellationToken);
}

[JsonConverter(typeof(JsonStringEnumConverter<WidgetArea>))]
public enum WidgetArea
{
    Time,
    Legal,
    Administration,
}

/// <summary>How a Widget draws its data (docs/specs/home-dashboard.md §1).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WidgetVisual>))]
public enum WidgetVisual
{
    [JsonStringEnumMemberName("kpi")]
    Kpi,

    [JsonStringEnumMemberName("progress")]
    Progress,

    [JsonStringEnumMemberName("bar")]
    Bar,

    [JsonStringEnumMemberName("line")]
    Line,

    [JsonStringEnumMemberName("stacked-bar")]
    StackedBar,

    [JsonStringEnumMemberName("list")]
    List,
}

/// <summary>S: a quarter of the width on desktop; M: a half; L: the full width.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WidgetSize>))]
public enum WidgetSize
{
    S,
    M,
    L,
}

/// <summary>A Widget setting: its name, the values it accepts and the one used when the layout doesn't say.</summary>
public sealed record WidgetSetting(string Name, IReadOnlyList<string> Values, string Default);

/// <summary>What a Widget runs with: the session's access, its validated settings, and the Datasets it may read.</summary>
public sealed record WidgetRun(AccessSnapshot Access, IReadOnlyDictionary<string, string> Settings, IDatasetSource Data)
{
    public string Setting(string name) => Settings[name];
}

/// <summary>Datasets as a Widget reads them. Equal queries within one batch run once (docs/specs/home-dashboard.md §7.3).</summary>
public interface IDatasetSource
{
    /// <summary>Runs the query for the batch's User. Throws <see cref="DatasetNotAvailableException"/> if they lack its Permission.</summary>
    Task<DatasetResult> QueryAsync(string dataset, DatasetQuery query, CancellationToken cancellationToken);
}

public sealed class DatasetNotAvailableException(string dataset) : Exception($"Dataset '{dataset}' is not available to this User.");

/// <summary>
/// A Widget's data, its own JSON shape for its visual (see <c>web/src/features/home-dashboard/widget-data.ts</c>), when it was
/// computed, and the list screen behind it with the same filter.
/// </summary>
public sealed record WidgetResult(object Data, DateTimeOffset AsOf, string? Link);

public static class DashboardRegistration
{
    /// <summary>Publishes a Dataset (scoped: it reads the Tenant's DbContext), under its <see cref="IDatasetKey.DatasetKey"/>.</summary>
    public static IServiceCollection AddDataset<T>(this IServiceCollection services)
        where T : class, IDataset, IDatasetKey
    {
        services.AddScoped<T>();
        services.AddScoped<IDataset>(sp => sp.GetRequiredService<T>());
        services.AddSingleton(new DatasetRegistration(T.DatasetKey, typeof(T)));
        return services;
    }

    /// <summary>Adds a built-in Widget to the Widget Catalogue (scoped, like the Datasets it reads).</summary>
    public static IServiceCollection AddWidget<T>(this IServiceCollection services)
        where T : class, IWidgetDefinition
    {
        services.AddScoped<T>();
        services.AddScoped<IWidgetDefinition>(sp => sp.GetRequiredService<T>());
        return services;
    }
}

/// <summary>A Dataset's key, known from its type, so it is registered and found without building every Dataset.</summary>
public interface IDatasetKey
{
    static abstract string DatasetKey { get; }
}

/// <summary>A Dataset's key and type, known without a Tenant (the batch resolves only the Datasets it needs).</summary>
public sealed record DatasetRegistration(string Key, Type Type);
