using System.Globalization;
using System.Linq.Expressions;

namespace LegalDesk.Platform.Tenancy.Contracts.Lists;

/// <summary>What a list field holds; it decides the filter operators the field accepts (docs/ux/list-parity.md).</summary>
public enum ListFieldKind
{
    /// <summary>Free text: contains, notContains, startsWith, eq, empty, notEmpty.</summary>
    Text,

    /// <summary>
    /// Long text kept in a LOB on Oracle (NCLOB: more than 2,000 characters), such as a narrative: contains, notContains, empty,
    /// notEmpty; never a sort key (Oracle can't order or compare LOBs, ADR-0026).
    /// </summary>
    LongText,

    /// <summary>
    /// A code or number kept as text ("2", "10", "007"): text operators; sorted by value, ignoring leading zeros, so "2" comes
    /// before "007" and "007" before "10" (then by the text itself, so "0010" comes before "10").
    /// </summary>
    Code,

    /// <summary>A number: eq, ne, gt, gte, lt, lte, between.</summary>
    Number,

    /// <summary>A calendar day (yyyy-MM-dd): eq, ne, gt, gte, lt, lte, between.</summary>
    Date,

    /// <summary>One of a fixed set of values: in, notIn. Sorted by the order the enum declares (its lifecycle), not by name.</summary>
    Enum,

    /// <summary>Yes or no: eq.</summary>
    Boolean,

    /// <summary>The id of another record: in, notIn.</summary>
    Reference,

    /// <summary>A moment (date and time): sorting only.</summary>
    Instant,
}

/// <summary>One field a list may be sorted or filtered by. Only declared fields are accepted (a whitelist).</summary>
/// <remarks><see cref="Key"/> is the field's search key column (<see cref="ListText.SearchKey"/>), compared and sorted on instead of the value.</remarks>
public sealed record ListField(string Name, ListFieldKind Kind, LambdaExpression Value, bool Sortable, bool Filterable, LambdaExpression? Key = null)
{
    /// <summary>Whether the field may be null, which adds the empty and notEmpty operators.</summary>
    public bool Nullable => Kind is ListFieldKind.Text or ListFieldKind.Code or ListFieldKind.LongText
        ? true
        : System.Nullable.GetUnderlyingType(Value.ReturnType) is not null;

    /// <summary>The operators this field accepts.</summary>
    public IReadOnlyList<string> Operators => (Kind switch
    {
        ListFieldKind.Text or ListFieldKind.Code => ListOperators.Text,
        ListFieldKind.LongText => ListOperators.LongText,
        ListFieldKind.Number or ListFieldKind.Date => ListOperators.Range.Concat(Nullable ? ListOperators.Presence : []),
        ListFieldKind.Enum => ListOperators.Set,
        ListFieldKind.Reference => ListOperators.Set.Concat(Nullable ? ListOperators.Presence : []),
        ListFieldKind.Boolean => ["eq"],
        _ => [],
    }).ToList();
}

/// <summary>The operator names used in the <c>f=field:operator:value</c> URL parameter.</summary>
public static class ListOperators
{
    public static readonly string[] Text = ["contains", "notContains", "startsWith", "eq", "empty", "notEmpty"];
    public static readonly string[] LongText = ["contains", "notContains", "empty", "notEmpty"];
    public static readonly string[] Range = ["eq", "ne", "gt", "gte", "lt", "lte", "between"];
    public static readonly string[] Set = ["in", "notIn"];
    public static readonly string[] Presence = ["empty", "notEmpty"];
}

/// <summary>A problem with a list request (an unknown field, operator or value), reported as a 400 on <see cref="Path"/>.</summary>
public sealed record ListProblem(string Path, string Code, string Message);

/// <summary>
/// The fields a list may be sorted and filtered by, declared once per list by the module that owns it. Requests name fields by
/// these names only, so the client never sends SQL or property paths. Sorting is always completed with a unique key (the
/// tiebreakers), so paging is stable. See docs/ux/list-parity.md.
/// </summary>
public sealed class ListFields<T>
{
    /// <summary>At most this many conditions in one request.</summary>
    public const int MaxConditions = 20;

    /// <summary>At most this many sort keys in one request (the column clicked, plus up to two with Shift).</summary>
    public const int MaxSortKeys = 3;

    /// <summary>At most this many values for <c>in</c> and <c>notIn</c>.</summary>
    public const int MaxValues = 50;

    /// <summary>The longest text value accepted.</summary>
    public const int MaxTextLength = 200;

    private readonly Dictionary<string, ListField> fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<LambdaExpression> tiebreakers = [];
    private string defaultSort = "";

    public IReadOnlyCollection<ListField> Fields => fields.Values;

    /// <summary>
    /// Text. With a <paramref name="key"/> (its search key column), matching and sorting ignore case and accents in the database;
    /// without one (codes, tax IDs, e-mails, legacy values), they ignore case only. In memory they always ignore both.
    /// </summary>
    public ListFields<T> Text(string name, Expression<Func<T, string?>> value, Expression<Func<T, string?>>? key = null, bool sortable = true, bool filterable = true) =>
        Add(new(name, ListFieldKind.Text, value, sortable, filterable, key));

    public ListFields<T> LongText(string name, Expression<Func<T, string?>> value, Expression<Func<T, string?>>? key = null) =>
        Add(new(name, ListFieldKind.LongText, value, false, true, key));

    public ListFields<T> Code(string name, Expression<Func<T, string?>> value, bool sortable = true, bool filterable = true) =>
        Add(new(name, ListFieldKind.Code, value, sortable, filterable));

    public ListFields<T> Number(string name, Expression<Func<T, int>> value, bool sortable = true, bool filterable = true) =>
        Add(new(name, ListFieldKind.Number, value, sortable, filterable));

    public ListFields<T> Number(string name, Expression<Func<T, decimal>> value, bool sortable = true, bool filterable = true) =>
        Add(new(name, ListFieldKind.Number, value, sortable, filterable));

    public ListFields<T> Number(string name, Expression<Func<T, decimal?>> value, bool sortable = true, bool filterable = true) =>
        Add(new(name, ListFieldKind.Number, value, sortable, filterable));

    /// <summary>A whole number beyond <see cref="int"/> (an Invoice number, up to 10 digits).</summary>
    public ListFields<T> Number(string name, Expression<Func<T, long>> value, bool sortable = true, bool filterable = true) =>
        Add(new(name, ListFieldKind.Number, value, sortable, filterable));

    public ListFields<T> Date(string name, Expression<Func<T, DateOnly>> value, bool sortable = true, bool filterable = true) =>
        Add(new(name, ListFieldKind.Date, value, sortable, filterable));

    public ListFields<T> Date(string name, Expression<Func<T, DateOnly?>> value, bool sortable = true, bool filterable = true) =>
        Add(new(name, ListFieldKind.Date, value, sortable, filterable));

    public ListFields<T> Enum<TEnum>(string name, Expression<Func<T, TEnum>> value, bool sortable = true, bool filterable = true)
        where TEnum : struct, System.Enum =>
        Add(new(name, ListFieldKind.Enum, value, sortable, filterable));

    public ListFields<T> Boolean(string name, Expression<Func<T, bool>> value, bool sortable = true, bool filterable = true) =>
        Add(new(name, ListFieldKind.Boolean, value, sortable, filterable));

    public ListFields<T> Reference(string name, Expression<Func<T, Guid>> value, bool filterable = true) =>
        Add(new(name, ListFieldKind.Reference, value, false, filterable));

    public ListFields<T> Reference(string name, Expression<Func<T, Guid?>> value, bool filterable = true) =>
        Add(new(name, ListFieldKind.Reference, value, false, filterable));

    /// <summary>
    /// A reference sorted by the referenced record's name: <paramref name="sortKey"/> is that name's search key in the same module
    /// (a join, ADR-0007), e.g. a Matter's Office; a null reference sorts last.
    /// </summary>
    public ListFields<T> Reference(string name, Expression<Func<T, Guid?>> value, Expression<Func<T, string?>> sortKey, bool filterable = true) =>
        Add(new(name, ListFieldKind.Reference, value, true, filterable, sortKey));

    public ListFields<T> Instant(string name, Expression<Func<T, DateTimeOffset>> value) =>
        Add(new(name, ListFieldKind.Instant, value, true, false));

    /// <summary>A key that makes the order unique (usually the id), applied after the requested keys so pages never overlap.</summary>
    public ListFields<T> ThenBy<TKey>(Expression<Func<T, TKey>> key)
    {
        tiebreakers.Add(key);
        return this;
    }

    /// <summary>The order when the request names none, in the request's own syntax (e.g. "name,-openedOn").</summary>
    public ListFields<T> SortByDefault(string sort)
    {
        defaultSort = sort;
        return this;
    }

    /// <summary>The default order and no conditions.</summary>
    public ListCriteria<T> Default => TryParse(null, null, out var criteria, out var problems)
        ? criteria
        : throw new InvalidOperationException(problems[0].Message);

    /// <summary>
    /// Reads <paramref name="sort"/> ("name" ascending, "-name" descending, several separated by commas) and the
    /// <paramref name="filters"/> ("field:operator:value"; lists and ranges separated by commas). All conditions must hold (AND).
    /// </summary>
    public bool TryParse(string? sort, IEnumerable<string>? filters, out ListCriteria<T> criteria, out IReadOnlyList<ListProblem> problems)
    {
        var found = new List<ListProblem>();
        var keys = ParseSort(string.IsNullOrWhiteSpace(sort) ? defaultSort : sort, found);
        var conditions = new List<ListCondition>();
        foreach (var raw in (filters ?? []).Where(f => !string.IsNullOrWhiteSpace(f)))
        {
            if (conditions.Count == MaxConditions)
            {
                found.Add(new("f", "too-many-conditions", $"At most {MaxConditions} conditions."));
                break;
            }

            if (ParseCondition(raw, found) is { } condition)
            {
                conditions.Add(condition);
            }
        }

        problems = found;
        criteria = new ListCriteria<T>(keys, conditions, tiebreakers);
        return found.Count == 0;
    }

    private ListFields<T> Add(ListField field)
    {
        fields.Add(field.Name, field);
        return this;
    }

    private List<ListSortKey> ParseSort(string sort, List<ListProblem> problems)
    {
        var keys = new List<ListSortKey>();
        foreach (var part in sort.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var descending = part.StartsWith('-');
            var name = descending ? part[1..] : part;
            if (!fields.TryGetValue(name, out var field) || !field.Sortable)
            {
                problems.Add(new("sort", "unknown-sort-field", $"The list can't be sorted by '{name}'."));
            }
            else if (keys.Count == MaxSortKeys)
            {
                problems.Add(new("sort", "too-many-sort-keys", $"Sort by at most {MaxSortKeys} columns."));
                break;
            }
            else if (keys.All(k => k.Field.Name != field.Name))
            {
                keys.Add(new(field, descending));
            }
        }

        return keys;
    }

    private ListCondition? ParseCondition(string raw, List<ListProblem> problems)
    {
        var parts = raw.Split(':', 3);
        if (parts.Length < 2 || !fields.TryGetValue(parts[0], out var field) || !field.Filterable)
        {
            problems.Add(new("f", "unknown-filter-field", $"The list can't be filtered by '{parts[0]}'."));
            return null;
        }

        var op = field.Operators.FirstOrDefault(o => string.Equals(o, parts[1], StringComparison.OrdinalIgnoreCase));
        if (op is null)
        {
            problems.Add(new("f", "unknown-filter-operator", $"'{parts[1]}' can't be used with '{field.Name}'."));
            return null;
        }

        var text = parts.Length == 3 ? parts[2] : "";
        if (op is "empty" or "notEmpty")
        {
            return new(field, op, []);
        }

        if (field.Kind is ListFieldKind.Text or ListFieldKind.Code or ListFieldKind.LongText)
        {
            var value = text.Trim();
            if (value.Length is 0 or > MaxTextLength)
            {
                return Bad(field, $"Type between 1 and {MaxTextLength} characters.");
            }

            return new(field, op, [value]);
        }

        var values = text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var expected = op switch { "between" => 2, "in" or "notIn" => -1, _ => 1 };
        if (values.Length == 0 || (expected > 0 && values.Length != expected) || values.Length > MaxValues)
        {
            return Bad(field, op == "between" ? "Give two values: from,to." : "Give a value.");
        }

        var parsed = new List<object>();
        foreach (var value in values)
        {
            if (ParseValue(field, value) is not { } v)
            {
                return Bad(field, $"'{value}' is not a valid value for '{field.Name}'.");
            }

            parsed.Add(v);
        }

        return new(field, op, parsed);

        ListCondition? Bad(ListField f, string message)
        {
            problems.Add(new("f", "bad-filter-value", $"{f.Name}: {message}"));
            return null;
        }
    }

    private static object? ParseValue(ListField field, string value)
    {
        var type = Nullable.GetUnderlyingType(field.Value.ReturnType) ?? field.Value.ReturnType;
        return field.Kind switch
        {
            ListFieldKind.Number when type == typeof(int) =>
                int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var i) ? i : null,
            ListFieldKind.Number when type == typeof(long) =>
                long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l) ? l : null,
            ListFieldKind.Number =>
                decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) ? d : null,
            ListFieldKind.Date =>
                DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null,
            ListFieldKind.Enum =>
                !value.Any(char.IsAsciiDigit) && System.Enum.TryParse(type, value, ignoreCase: true, out var e) && System.Enum.IsDefined(type, e!) ? e : null,
            ListFieldKind.Boolean => bool.TryParse(value, out var b) ? b : null,
            ListFieldKind.Reference => Guid.TryParse(value, out var g) ? g : null,
            _ => null,
        };
    }
}

/// <summary>A requested sort key.</summary>
public sealed record ListSortKey(ListField Field, bool Descending);

/// <summary>A parsed condition: the field, the operator and its typed values (text stays as typed).</summary>
public sealed record ListCondition(ListField Field, string Operator, IReadOnlyList<object> Values);
