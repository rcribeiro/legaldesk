using System.Text.Json.Serialization;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Platform.Dashboard.Contracts;

/// <summary>
/// A read model a module publishes for Widgets (glossary: Dataset; ADR-0040 §1). Widgets read Datasets, never tables, and the
/// Dashboard module never reads another module's tables (ADR-0007).
/// <para>
/// <b>Row scope:</b> the module applies the User's <see cref="AccessSnapshot"/> with the same code as its own list endpoint, so a
/// Widget never shows a row the User couldn't find in that list. Each Dataset has a scope-parity test
/// (<c>DatasetScopeParityCoverageTests</c> fails otherwise).
/// </para>
/// <para>
/// <b>Portable:</b> queries are EF Core LINQ that run on PostgreSQL and Oracle (ADR-0026); minutes stay integers and money
/// decimals until the response.
/// </para>
/// </summary>
public interface IDataset
{
    /// <summary>A stable key, e.g. <c>time-entries</c>. Published Custom Widgets name it, so it is never renamed.</summary>
    string Key { get; }

    /// <summary>The User's Active Profile must grant at least one of these (ADR-0036).</summary>
    IReadOnlyList<string> PermissionsAnyOf { get; }

    DatasetFreshness Freshness { get; }

    /// <summary>The fields Widgets may filter, group or measure. Removing one needs a configuration migration (ADR-0040).</summary>
    IReadOnlyList<DatasetField> Fields { get; }

    /// <summary>
    /// What decides the rows this User sees, as a cache key (ADR-0040 §5): their own Professional for own-scoped Datasets,
    /// the Permissions that widen the scope for broader ones. Two Users with the same key see the same rows.
    /// </summary>
    string ScopeKey(AccessSnapshot access);

    /// <summary>Runs <paramref name="query"/> over the rows <paramref name="access"/> may see. Never takes a User or scope from elsewhere.</summary>
    Task<DatasetResult> QueryAsync(DatasetQuery query, AccessSnapshot access, CancellationToken cancellationToken);
}

/// <summary>How fresh a Dataset's results are (ADR-0040 §5): live, or summarised by the worker with a maximum delay.</summary>
public sealed record DatasetFreshness(TimeSpan? MaxDelay)
{
    public static DatasetFreshness Live { get; } = new((TimeSpan?)null);

    public static DatasetFreshness Summarised(TimeSpan maxDelay) => new(maxDelay);
}

[JsonConverter(typeof(JsonStringEnumConverter<FieldType>))]
public enum FieldType
{
    Date,
    Reference,
    Text,
    Boolean,
    Enum,
    Minutes,
    Count,
    Number,
}

[JsonConverter(typeof(JsonStringEnumConverter<MeasureKind>))]
public enum MeasureKind
{
    Count,
    Sum,
    Average,
}

[JsonConverter(typeof(JsonStringEnumConverter<DateGrain>))]
public enum DateGrain
{
    Day,
    Week,
    Month,
}

/// <summary>
/// One field of a Dataset: whether it can filter or group (a dimension; dates by day, week or month) and how it can be
/// measured (none for a pure dimension).
/// </summary>
public sealed record DatasetField(string Name, FieldType Type, bool CanFilter, bool CanGroup, IReadOnlyList<MeasureKind> Measures)
{
    public static DatasetField Dimension(string name, FieldType type) => new(name, type, CanFilter: true, CanGroup: true, []);

    public static DatasetField Measure(string name, FieldType type, params MeasureKind[] kinds) => new(name, type, CanFilter: false, CanGroup: false, kinds);
}

/// <summary>
/// A query over a Dataset: up to two groupings, the measures, equality filters, a date period on the Dataset's date field and
/// a top N (the rest folded into one "others" row). Custom Widgets add a Condition filter in slice 2 (ADR-0040 §2).
/// </summary>
public sealed record DatasetQuery(
    IReadOnlyList<DatasetGroup> GroupBy,
    IReadOnlyList<DatasetMeasure> Measures,
    IReadOnlyList<DatasetFilter>? Filters = null,
    DateRange? Period = null,
    int? TopN = null)
{
    public IReadOnlyList<DatasetFilter> AllFilters => Filters ?? [];

    /// <summary>A stable text form, so equal queries in one batch run once and share a cache entry.</summary>
    public string Canonical() =>
        string.Join('|',
            string.Join(',', GroupBy.Select(g => $"{g.Field}:{g.Grain}")),
            string.Join(',', Measures.Select(m => $"{m.Kind}:{m.Field}")),
            string.Join(',', AllFilters.OrderBy(f => f.Field, StringComparer.Ordinal).Select(f => $"{f.Field}={string.Join(';', f.AnyOf.Order(StringComparer.Ordinal))}")),
            Period is { } p ? $"{p.From:yyyy-MM-dd}..{p.To:yyyy-MM-dd}" : "",
            TopN?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "");
}

public sealed record DatasetGroup(string Field, DateGrain? Grain = null);

/// <summary>A measure: <see cref="MeasureKind.Count"/> of rows (no field), or the sum or average of a measurable field.</summary>
public sealed record DatasetMeasure(MeasureKind Kind, string? Field = null)
{
    public static DatasetMeasure Count { get; } = new(MeasureKind.Count);

    public static DatasetMeasure Sum(string field) => new(MeasureKind.Sum, field);
}

/// <summary>Keeps the rows whose <see cref="Field"/> equals one of <see cref="AnyOf"/> (values as the Dataset writes keys).</summary>
public sealed record DatasetFilter(string Field, IReadOnlyList<string> AnyOf);

/// <summary>Both days included.</summary>
public sealed record DateRange(DateOnly From, DateOnly To)
{
    public bool Contains(DateOnly day) => day >= From && day <= To;
}

/// <summary>
/// The rows of a query: one value per grouping (key and display label) and one number per measure, in the query's order.
/// <see cref="Truncated"/>: rows beyond the top N were folded into <see cref="DimensionValue.Others"/>.
/// </summary>
public sealed record DatasetResult(IReadOnlyList<DatasetRow> Rows, DateTimeOffset AsOf, bool Truncated = false);

public sealed record DatasetRow(IReadOnlyList<DimensionValue> Dimensions, IReadOnlyList<decimal> Measures);

/// <summary>A grouping value: its key (an id, a date as yyyy-MM-dd, an enum name) and a label to show, when it has one.</summary>
public sealed record DimensionValue(string Key, string? Label = null)
{
    /// <summary>The key of the row that carries the rest after the top N; the browser labels it "Outros" / "Other" / "Otros".</summary>
    public const string OthersKey = "__others__";

    public static DimensionValue Others { get; } = new(OthersKey);
}

/// <summary>Thrown by a Dataset for a query it doesn't support (an unknown field, or a field in a role it can't take).</summary>
public sealed class DatasetQueryException(string message) : Exception(message);
