using System.Buffers.Text;
using System.Linq.Expressions;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LegalDesk.Platform.Tenancy.Contracts.Lists;

/// <summary>
/// Keyset (seek) pages of a list in any order the User picks (ADR-0048: never <c>OFFSET</c>). A page is the rows strictly after the
/// previous page's last row in the list's order: the same keys <see cref="ListCriteria{T}.Order(IQueryable{T}, DatabaseFacade)"/>
/// sorts by, ended by the list's tiebreakers (the id), so the order is total and no row is skipped or repeated when others share
/// its values. The cursor (<see cref="ListKeysetPage{TItem}.Next"/>) holds that row's key values and the sort it was read in; it is
/// opaque to the client. The "after" condition is one portable predicate (ADR-0026): for each key, strictly after it, or equal and
/// after on the next key, with explicit null branches (nulls come last ascending and first descending on both databases).
/// </summary>
public sealed partial class ListCriteria<T>
{
    /// <summary>The query parameter that carries the cursor.</summary>
    public const string CursorParameter = "after";

    private static readonly System.Reflection.MethodInfo StringCompare =
        typeof(string).GetMethod(nameof(string.Compare), [typeof(string), typeof(string)])!;

    private static readonly System.Reflection.MethodInfo GuidCompareTo = typeof(Guid).GetMethod(nameof(Guid.CompareTo), [typeof(Guid)])!;

    /// <summary>A cursor that this list can't read (tampered, or read in another order): a 400 on <c>after</c>.</summary>
    public IReadOnlyList<ListProblem> CursorProblems(string? after) =>
        after is null || ReadCursor(after) is not null
            ? []
            : [new(CursorParameter, "invalid-cursor", "The page position is not valid for this list and order; start from the first page.")];

    /// <summary>
    /// One page of <paramref name="query"/> in this order: at most <paramref name="pageSize"/> rows after the row
    /// <paramref name="after"/> points to (from the first row when null), projected with <paramref name="select"/>, and the cursor
    /// of the next page (null on the last). One query: the keys ride along with the rows. Check the cursor with
    /// <see cref="CursorProblems"/> first; an unreadable one here is an <see cref="ArgumentException"/>.
    /// </summary>
    public async Task<ListKeysetPage<TItem>> PageAsync<TItem>(
        IQueryable<T> query, DatabaseFacade database, Expression<Func<T, TItem>> select, string? after, int pageSize, CancellationToken ct)
    {
        var rows = await PageQuery(query, database, select, after, pageSize).ToListAsync(ct);
        var items = rows.Take(pageSize).Select(r => r.Item).ToList();
        return new ListKeysetPage<TItem>(items, rows.Count > pageSize ? WriteCursor(rows[pageSize - 1].Keys) : null);
    }

    /// <summary>
    /// The query <see cref="PageAsync"/> runs: <paramref name="pageSize"/> + 1 rows (the extra one says a next page exists), each
    /// with its sort keys. Public so a test can read its SQL (the seek must be an index condition, ADR-0048).
    /// </summary>
    public IQueryable<ListKeyed<TItem>> PageQuery<TItem>(
        IQueryable<T> query, DatabaseFacade database, Expression<Func<T, TItem>> select, string? after, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        if (tiebreakers.Count == 0)
        {
            throw new InvalidOperationException($"The {typeof(T).Name} list has no tiebreaker (ThenBy): keyset pages need a unique order.");
        }

        var parameter = select.Parameters[0];
        var keys = Keys(inMemory: false).Select(k => (Body: Lift(Rebind(k.Key, parameter)), k.Descending)).ToList();
        if (after is not null)
        {
            var values = ReadCursor(after) ?? throw new ArgumentException("Unreadable list cursor.", nameof(after));
            var collation = database.ProviderName?.Contains("Npgsql", StringComparison.Ordinal) == true ? "C" : null;
            query = query.Where(Expression.Lambda<Func<T, bool>>(Seek(keys, values, collation), parameter));
        }

        var keyed = Expression.Lambda<Func<T, ListKeyed<TItem>>>(
            Expression.MemberInit(
                Expression.New(typeof(ListKeyed<TItem>)),
                Expression.Bind(typeof(ListKeyed<TItem>).GetProperty(nameof(ListKeyed<TItem>.Item))!, select.Body),
                Expression.Bind(typeof(ListKeyed<TItem>).GetProperty(nameof(ListKeyed<TItem>.Keys))!,
                    Expression.NewArrayInit(typeof(object), keys.Select(k => Expression.Convert(k.Body, typeof(object)))))),
            parameter);
        return Order(query, database).Select(keyed).Take(pageSize + 1);
    }

    /// <summary>
    /// The cursor of the rows after <paramref name="row"/>, a row of <see cref="PageQuery"/>: for a reader that keeps only some of a
    /// page's rows (a match through another module) and must go on from the last one it looked at.
    /// </summary>
    public string CursorAfter<TItem>(ListKeyed<TItem> row) => WriteCursor(row.Keys);

    /// <summary>The sort a cursor was read in ("-workedOn,createdAt"): a cursor of another order is refused.</summary>
    private string Signature => string.Join(',', Sort.Select(k => (k.Descending ? "-" : "") + k.Field.Name)) + (backwards ? "~" : "");

    private string WriteCursor(object?[] values)
    {
        var types = KeyTypes();
        var json = JsonSerializer.SerializeToUtf8Bytes(new Cursor(Signature, values.Select((v, i) => JsonSerializer.SerializeToElement(v, types[i])).ToList()));
        return Base64Url.EncodeToString(json);
    }

    /// <summary>The key values a cursor holds, typed as the keys; null when it isn't one of this list's cursors in this order.</summary>
    private object?[]? ReadCursor(string text)
    {
        try
        {
            if (text.Length > 4_096 || JsonSerializer.Deserialize<Cursor>(Base64Url.DecodeFromChars(text)) is not { } cursor || cursor.S != Signature)
            {
                return null;
            }

            var types = KeyTypes();
            if (cursor.K is null || cursor.K.Count != types.Count)
            {
                return null;
            }

            var values = new object?[types.Count];
            for (var i = 0; i < types.Count; i++)
            {
                values[i] = cursor.K[i].Deserialize(types[i]);
            }

            return values;
        }
        catch (Exception e) when (e is FormatException or JsonException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private sealed record Cursor(string S, List<JsonElement> K);

    private List<Type> KeyTypes() => Keys(inMemory: false).Select(k => Lift(k.Key.Body).Type).ToList();

    /// <summary>
    /// A key as a nullable value: a computed key can be NULL where its type says it can't (on Oracle an empty text is NULL, so the
    /// length of an empty text is NULL), and the page must read it rather than fail.
    /// </summary>
    private static Expression Lift(Expression key) =>
        key.Type.IsValueType && Nullable.GetUnderlyingType(key.Type) is null
            ? Expression.Convert(key, typeof(Nullable<>).MakeGenericType(key.Type))
            : key;

    /// <summary>
    /// After the cursor's row: <c>after(k1) OR (k1 = c1 AND (after(k2) OR (k2 = c2 AND …)))</c>, ANDed with a range on the leading
    /// key alone (<c>k1 &gt;= @c1</c> ascending, <c>k1 &lt;= @c1</c> descending), one parameter and no OR, so the database uses it as
    /// an index condition and seeks instead of filtering (PostgreSQL can't seek on <c>k1 &gt; @a OR k1 = @b</c>). Each key's value is
    /// one query parameter, shared by every comparison of that key.
    /// </summary>
    private static Expression Seek(IReadOnlyList<(Expression Body, bool Descending)> keys, object?[] values, string? collation)
    {
        var bound = values.Select(v => v is null ? null : (Expression)Parameter(v)).ToArray();
        Expression? rest = null;
        for (var i = keys.Count - 1; i >= 0; i--)
        {
            var (key, descending) = keys[i];
            var after = After(key, descending, values[i], bound[i], collation);
            rest = rest is null ? after : Expression.OrElse(after, Expression.AndAlso(Same(key, bound[i]), rest));
        }

        var (lead, leadDescending) = keys[0];
        return Lead(lead, leadDescending, values[0], bound[0], collation) is { } range ? Expression.AndAlso(range, rest!) : rest!;
    }

    /// <summary>The leading key's range, from the cursor's value on (inclusive); null when every row qualifies.</summary>
    private static Expression? Lead(Expression key, bool descending, object? value, Expression? bound, string? collation)
    {
        if (value is null || bound is null)
        {
            // Nulls are the largest: ascending, only nulls are left; descending, every row is.
            return descending ? null : IsNull(key);
        }

        if (value is bool flag)
        {
            // Ascending from true, only true (and nulls); descending from false, only false; from the other end, every row.
            return flag == descending ? null
                : descending ? Expression.Equal(key, Expression.Constant(false, key.Type))
                : Expression.OrElse(Expression.Equal(key, Expression.Constant(true, key.Type)), IsNull(key));
        }

        var range = Compared(key, bound, descending ? ExpressionType.LessThanOrEqual : ExpressionType.GreaterThanOrEqual, collation);
        return !descending && CanBeNull(key.Type) ? Expression.OrElse(range, IsNull(key)) : range;
    }

    /// <summary>Strictly after the value in this key's direction; nulls are the largest value (last ascending, first descending).</summary>
    private static Expression After(Expression key, bool descending, object? value, Expression? bound, string? collation)
    {
        if (value is null || bound is null)
        {
            // Ascending, nothing comes after null; descending, every value does.
            return descending ? Expression.Not(IsNull(key)) : Expression.Constant(false);
        }

        if (value is bool flag)
        {
            // false < true < null: ascending, after false come true and nulls, after true only nulls; descending (nulls first),
            // after true comes false, and nothing after false.
            return descending
                ? flag ? Expression.Equal(key, Expression.Constant(false, key.Type)) : Expression.Constant(false)
                : flag ? IsNull(key) : Expression.OrElse(Expression.Equal(key, Expression.Constant(true, key.Type)), IsNull(key));
        }

        var compared = Compared(key, bound, descending ? ExpressionType.LessThan : ExpressionType.GreaterThan, collation);
        return !descending && CanBeNull(key.Type) ? Expression.OrElse(compared, IsNull(key)) : compared;
    }

    private static Expression IsNull(Expression key) => Expression.Equal(key, Expression.Constant(null, key.Type));

    private static Expression Same(Expression key, Expression? bound) =>
        bound is null ? IsNull(key) : Expression.Equal(key, Typed(bound, key.Type));

    /// <summary>key against the cursor's value (&gt;, &gt;=, &lt;, &lt;=), in the order the databases sort it: text byte by byte, as <c>Order</c> collates it.</summary>
    private static Expression Compared(Expression key, Expression bound, ExpressionType comparison, string? collation)
    {
        var type = Nullable.GetUnderlyingType(key.Type) ?? key.Type;
        if (type == typeof(string))
        {
            var left = collation is null
                ? key
                : Expression.Call(Collate, Expression.Property(null, typeof(EF), nameof(EF.Functions)), key, Expression.Constant(collation));
            return Expression.MakeBinary(comparison, Expression.Call(StringCompare, left, bound), Expression.Constant(0));
        }

        if (type == typeof(Guid))
        {
            var guid = key.Type == type ? key : Expression.Property(key, nameof(Nullable<Guid>.Value));
            return Expression.MakeBinary(comparison, Expression.Call(guid, GuidCompareTo, bound), Expression.Constant(0));
        }

        return Expression.MakeBinary(comparison, key, Typed(bound, key.Type));
    }

    private static Expression Typed(Expression bound, Type type) =>
        bound.Type == type ? bound : Expression.Convert(bound, type);

    private static bool CanBeNull(Type type) => !type.IsValueType || Nullable.GetUnderlyingType(type) is not null;
}

/// <summary>A keyset page: the rows and the cursor of the next page (null on the last page).</summary>
public sealed record ListKeysetPage<TItem>(IReadOnlyList<TItem> Items, string? Next);

/// <summary>A row with its sort keys, as the page query reads them (the next page's cursor is the last row's keys).</summary>
public sealed class ListKeyed<TItem>
{
    public required TItem Item { get; init; }

    public required object?[] Keys { get; init; }
}
