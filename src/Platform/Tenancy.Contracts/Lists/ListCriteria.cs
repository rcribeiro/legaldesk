using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LegalDesk.Platform.Tenancy.Contracts.Lists;

/// <summary>
/// A list request's sort keys and conditions, checked against the list's <see cref="ListFields{T}"/>. Applies them to a database
/// query (portable on PostgreSQL and Oracle, ADR-0026: upper-case LIKE with an escape character, values sent as parameters) or to
/// rows already in memory (text compared ignoring case and accents).
/// </summary>
public sealed partial class ListCriteria<T>
{
    private static readonly CompareInfo Compare = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
    private const CompareOptions IgnoreCaseAndAccents = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private static readonly MethodInfo Like = typeof(DbFunctionsExtensions).GetMethod(
        nameof(DbFunctionsExtensions.Like), [typeof(DbFunctions), typeof(string), typeof(string), typeof(string)])!;

    private static readonly MethodInfo Collate = typeof(RelationalDbFunctionsExtensions).GetMethod(nameof(RelationalDbFunctionsExtensions.Collate))!
        .MakeGenericMethod(typeof(string));

    private static readonly MethodInfo ToUpper = typeof(string).GetMethod(nameof(string.ToUpper), Type.EmptyTypes)!;
    private static readonly MethodInfo Trim = typeof(string).GetMethod(nameof(string.Trim), Type.EmptyTypes)!;
    private static readonly MethodInfo TrimStart = typeof(string).GetMethod(nameof(string.TrimStart), [typeof(char)])!;
    private static readonly MethodInfo Concat = typeof(string).GetMethod(nameof(string.Concat), [typeof(string), typeof(string)])!;

    /// <summary>Ends a trimmed code in SQL order keys (see <see cref="Keys"/>): any character, since every code gets it.</summary>
    private const string CodeMark = "~";

    private readonly IReadOnlyList<LambdaExpression> tiebreakers;

    /// <summary>The tiebreakers run descending: a <see cref="Reversed"/> order.</summary>
    private readonly bool backwards;

    internal ListCriteria(IReadOnlyList<ListSortKey> sort, IReadOnlyList<ListCondition> conditions, IReadOnlyList<LambdaExpression> tiebreakers, bool backwards = false)
    {
        Sort = sort;
        Conditions = conditions;
        this.tiebreakers = tiebreakers;
        this.backwards = backwards;
    }

    /// <summary>
    /// The same conditions in exactly the opposite order: every key and tiebreaker reversed, nulls first where they came last. A keyset
    /// page of it after a row reads the rows before that row, nearest first (a list's last page, read from its end, and the pages
    /// before it). Its cursors are its own; a row's keys are the same in both orders, so <see cref="CursorAfter"/> of the forward
    /// criteria turns a row read backwards into a forward cursor.
    /// </summary>
    public ListCriteria<T> Reversed() =>
        new([.. Sort.Select(k => k with { Descending = !k.Descending })], Conditions, tiebreakers, !backwards);

    public IReadOnlyList<ListSortKey> Sort { get; }

    public IReadOnlyList<ListCondition> Conditions { get; }

    /// <summary>Keeps the rows that meet every condition, in the database.</summary>
    public IQueryable<T> Filter(IQueryable<T> query) =>
        Conditions.Aggregate(query, (q, c) => q.Where(Predicate(c, inMemory: false)));

    /// <summary>
    /// Keeps the rows that meet at least one condition (an advanced filter's "OU", one level), in the database; with no condition,
    /// every row.
    /// </summary>
    public IQueryable<T> FilterAny(IQueryable<T> query) => FilterAny(query, []);

    /// <summary>
    /// <see cref="FilterAny(IQueryable{T})"/> with more conditions of the caller's own (<paramref name="also"/>: a condition the
    /// whitelist can't express as one field, e.g. a bit mask), each one more term of the same OU.
    /// </summary>
    public IQueryable<T> FilterAny(IQueryable<T> query, IReadOnlyList<Expression<Func<T, bool>>> also)
    {
        if (Conditions.Count == 0 && also.Count == 0)
        {
            return query;
        }

        var row = Expression.Parameter(typeof(T), "row");
        Expression? any = null;
        foreach (var predicate in Conditions.Select(c => Predicate(c, inMemory: false)).Concat(also))
        {
            var body = new ParameterSwap(predicate.Parameters[0], row).Visit(predicate.Body);
            any = any is null ? body : Expression.OrElse(any, body);
        }

        return query.Where(Expression.Lambda<Func<T, bool>>(any!, row));
    }

    /// <summary>Keeps the rows that meet every condition, in memory.</summary>
    public IEnumerable<T> Filter(IEnumerable<T> rows)
    {
        var predicates = Conditions.Select(c => Predicate(c, inMemory: true).Compile()).ToList();
        return rows.Where(r => predicates.All(p => p(r)));
    }

    /// <summary>
    /// Orders by the requested keys, then by the tiebreakers, in the database. Nulls come last when ascending. Text is ordered
    /// byte by byte on both databases (PostgreSQL's "C" collation, Oracle's default BINARY sort), so the order is the same
    /// whichever database a Tenant runs on; search keys make that order ignore case and accents.
    /// </summary>
    public IOrderedQueryable<T> Order(IQueryable<T> query, DatabaseFacade database)
    {
        var collation = database.ProviderName?.Contains("Npgsql", StringComparison.Ordinal) == true ? "C" : null;
        IOrderedQueryable<T>? ordered = null;
        foreach (var (raw, descending) in Keys(inMemory: false))
        {
            var key = collation is not null && raw.ReturnType == typeof(string)
                ? Expression.Lambda(Expression.Call(Collate, Expression.Property(null, typeof(EF), nameof(EF.Functions)), raw.Body, Expression.Constant(collation)), raw.Parameters)
                : raw;
            var method = (ordered is null, descending) switch
            {
                (true, false) => nameof(Queryable.OrderBy),
                (true, true) => nameof(Queryable.OrderByDescending),
                (false, false) => nameof(Queryable.ThenBy),
                (false, true) => nameof(Queryable.ThenByDescending),
            };
            ordered = (IOrderedQueryable<T>)typeof(Queryable).GetMethods()
                .Single(m => m.Name == method && m.GetParameters().Length == 2)
                .MakeGenericMethod(typeof(T), key.ReturnType)
                .Invoke(null, [ordered ?? query, key])!;
        }

        return ordered ?? query.OrderBy(_ => 0);
    }

    /// <summary>
    /// Orders by the requested keys, then by the tiebreakers, in memory; text with <paramref name="text"/>. Nulls come last when
    /// ascending, as PostgreSQL and Oracle order them by default.
    /// </summary>
    public IEnumerable<T> Order(IEnumerable<T> rows, IComparer<string> text)
    {
        var comparer = new ValueComparer(text);
        IOrderedEnumerable<T>? ordered = null;
        foreach (var (key, descending) in Keys(inMemory: true))
        {
            var compiled = Expression.Lambda<Func<T, object?>>(Expression.Convert(key.Body, typeof(object)), key.Parameters).Compile();
            ordered = (ordered, descending) switch
            {
                (null, false) => rows.OrderBy(compiled, comparer),
                (null, true) => rows.OrderByDescending(compiled, comparer),
                (_, false) => ordered.ThenBy(compiled, comparer),
                (_, true) => ordered.ThenByDescending(compiled, comparer),
            };
        }

        return ordered ?? rows;
    }

    /// <summary>
    /// The expressions a sort key orders by, the same on both databases:
    /// - a code: by its value ignoring leading zeros (shorter first, then the digits), then by the text ("0010" before "10");
    /// - text with a search key: by the key (case and accents ignored), then by the text; without one: by the upper-cased text;
    /// - an enum: by its declared order (its lifecycle), never by the stored name;
    /// - anything else: by the value.
    /// </summary>
    private IEnumerable<(LambdaExpression Key, bool Descending)> Keys(bool inMemory)
    {
        foreach (var (field, descending) in Sort)
        {
            var value = field.Value;
            LambdaExpression Of(Expression body) => Expression.Lambda(body, value.Parameters);
            switch (field.Kind)
            {
                case ListFieldKind.Code:
                    // In SQL the trimmed code ends with a mark, so it is never empty: Oracle reads '' as NULL, which would put a code
                    // of zeros (or none) last there and first on PostgreSQL, and EF, taking COALESCE(code, '') for never NULL, would
                    // drop a keyset page's IS NULL test. Every code gains the same mark, so the order is unchanged.
                    Expression trimmed = Expression.Call(Coalesce(value.Body), TrimStart, Expression.Constant('0'));
                    if (!inMemory)
                    {
                        trimmed = Expression.Call(Concat, trimmed, Expression.Constant(CodeMark));
                    }

                    yield return (Of(Expression.Property(trimmed, nameof(string.Length))), descending);
                    yield return (Of(trimmed), descending);
                    break;
                case ListFieldKind.Text when !inMemory && field.Key is { } key:
                    yield return (Expression.Lambda(Rebind(key, value.Parameters[0]), value.Parameters), descending);
                    break;
                case ListFieldKind.Text when !inMemory:
                    yield return (Of(Expression.Call(value.Body, ToUpper)), descending);
                    break;
                case ListFieldKind.Enum:
                    yield return (Of(EnumRank(value.Body)), descending);
                    continue;
                case ListFieldKind.Reference when field.Key is { } name:
                    yield return (Expression.Lambda(Rebind(name, value.Parameters[0]), value.Parameters), descending); // by the name
                    break;
            }

            yield return (value, descending);
        }

        foreach (var key in tiebreakers)
        {
            yield return (key, backwards);
        }
    }

    /// <summary>The position of the enum value in its declaration (a CASE in SQL), so both databases sort it the same.</summary>
    private static Expression EnumRank(Expression value)
    {
        var values = Enum.GetValues(value.Type);
        Expression rank = Expression.Constant(values.Length);
        for (var i = values.Length - 1; i >= 0; i--)
        {
            rank = Expression.Condition(Expression.Equal(value, Expression.Constant(values.GetValue(i), value.Type)), Expression.Constant(i), rank);
        }

        return rank;
    }

    /// <summary>A search key lambda written against the field's own parameter.</summary>
    private static Expression Rebind(LambdaExpression key, ParameterExpression parameter) =>
        new ParameterSwap(key.Parameters[0], parameter).Visit(key.Body);

    private sealed class ParameterSwap(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }

    private static Expression<Func<T, bool>> Predicate(ListCondition condition, bool inMemory)
    {
        var field = condition.Field;
        var parameter = field.Value.Parameters[0];
        var value = field.Value.Body;
        var key = inMemory || field.Key is null ? null : Rebind(field.Key, parameter);
        var text = condition.Values.FirstOrDefault() as string ?? "";
        var body = field.Kind switch
        {
            ListFieldKind.Text or ListFieldKind.Code => TextPredicate(value, key, condition.Operator, text, inMemory),
            ListFieldKind.LongText => LongTextPredicate(value, key, condition.Operator, text, inMemory),
            _ => ValuePredicate(value, condition),
        };
        return Expression.Lambda<Func<T, bool>>(body, parameter);
    }

    /// <summary>
    /// Text matching. With a search key, the key is compared with the condition's search key (case and accents ignored); without
    /// one, the upper-cased, trimmed text (case ignored). In memory, case and accents are always ignored. "eq" compares trimmed text
    /// everywhere. LIKE escapes % and _ so that they match literally.
    /// </summary>
    private static Expression TextPredicate(Expression value, Expression? key, string op, string text, bool inMemory)
    {
        var isNull = Expression.Equal(value, Expression.Constant(null, typeof(string)));
        var isEmpty = Expression.OrElse(isNull, Expression.Equal(Expression.Call(value, Trim), Expression.Constant("")));
        if (op is "empty" or "notEmpty")
        {
            return op == "empty" ? isEmpty : Expression.Not(isEmpty);
        }

        Expression matches;
        if (inMemory)
        {
            var method = typeof(ListCriteria<T>).GetMethod(nameof(MatchesInMemory), BindingFlags.NonPublic | BindingFlags.Static)!;
            matches = Expression.Call(method, value, Expression.Constant(op), Expression.Constant(text));
        }
        else
        {
            var compared = key ?? Expression.Call(Expression.Call(value, Trim), ToUpper);
            var typed = key is null ? text.Trim().ToUpperInvariant() : ListText.SearchKey(text) ?? "";
            matches = op == "eq"
                ? Expression.Equal(compared, Parameter(typed))
                : Expression.Call(Like, Expression.Property(null, typeof(EF), nameof(EF.Functions)), compared,
                    Parameter(op == "startsWith" ? $"{Escape(typed)}%" : $"%{Escape(typed)}%"), Expression.Constant(EscapeCharacter));
            matches = Expression.AndAlso(Expression.Not(isNull), matches);
        }

        return op == "notContains" ? Expression.Not(matches) : matches;
    }

    /// <summary>
    /// Long text (a LOB on Oracle): LIKE with ESCAPE, TRIM comparisons and equality don't work on LOBs, so the text is found with
    /// string.Contains (INSTR on Oracle, strpos on PostgreSQL), which matches it literally; empty means null or zero length.
    /// </summary>
    private static Expression LongTextPredicate(Expression value, Expression? key, string op, string text, bool inMemory)
    {
        if (inMemory)
        {
            return TextPredicate(value, null, op, text, inMemory);
        }

        var isNull = Expression.Equal(value, Expression.Constant(null, typeof(string)));
        var isEmpty = Expression.OrElse(isNull, Expression.Equal(Expression.Property(value, nameof(string.Length)), Expression.Constant(0)));
        if (op is "empty" or "notEmpty")
        {
            return op == "empty" ? isEmpty : Expression.Not(isEmpty);
        }

        var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
        var searched = key ?? Expression.Call(value, ToUpper);
        var typed = key is null ? text.Trim().ToUpperInvariant() : ListText.SearchKey(text) ?? "";
        var matches = Expression.AndAlso(Expression.Not(isNull), Expression.Call(searched, contains, Parameter(typed)));
        return op == "notContains" ? Expression.Not(matches) : matches;
    }

    private static bool MatchesInMemory(string? value, string op, string text) => value is not null && op switch
    {
        "eq" => Compare.Compare(value.Trim(), text.Trim(), IgnoreCaseAndAccents) == 0,
        "startsWith" => Compare.IsPrefix(value.Trim(), text.Trim(), IgnoreCaseAndAccents),
        _ => Compare.IndexOf(value, text.Trim(), IgnoreCaseAndAccents) >= 0,
    };

    private static Expression ValuePredicate(Expression value, ListCondition condition)
    {
        var type = value.Type;
        Expression Typed(object v) => Expression.Convert(Parameter(v), type);
        var values = condition.Values;
        switch (condition.Operator)
        {
            case "empty":
                return Expression.Equal(value, Expression.Constant(null, type));
            case "notEmpty":
                return Expression.NotEqual(value, Expression.Constant(null, type));
            case "in":
                return values.Select(v => (Expression)Expression.Equal(value, Typed(v))).Aggregate(Expression.OrElse);
            case "notIn":
                return values.Select(v => (Expression)Expression.NotEqual(value, Typed(v))).Aggregate(Expression.AndAlso);
            case "between":
                return Expression.AndAlso(
                    Expression.GreaterThanOrEqual(value, Typed(values[0])), Expression.LessThanOrEqual(value, Typed(values[1])));
            default:
                var kind = condition.Operator switch
                {
                    "eq" => ExpressionType.Equal,
                    "ne" => ExpressionType.NotEqual,
                    "gt" => ExpressionType.GreaterThan,
                    "gte" => ExpressionType.GreaterThanOrEqual,
                    "lt" => ExpressionType.LessThan,
                    _ => ExpressionType.LessThanOrEqual,
                };
                return Expression.MakeBinary(kind, value, Typed(values[0]));
        }
    }

    /// <summary>A value EF Core sends as a query parameter rather than inlining it in the SQL.</summary>
    private static MemberExpression Parameter(object value)
    {
        var holder = Activator.CreateInstance(typeof(ListParameter<>).MakeGenericType(value.GetType()), value)!;
        return Expression.Property(Expression.Constant(holder), "Value");
    }

    private static Expression Coalesce(Expression text) =>
        Expression.Coalesce(text, Expression.Constant(""));

    // A character with no special meaning in SQL string literals on either database.
    private const string EscapeCharacter = "!";

    private static string Escape(string text) => text.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");

    /// <summary>Text with the given comparer, everything else by its natural order; nulls after everything (as the databases do).</summary>
    private sealed class ValueComparer(IComparer<string> text) : IComparer<object?>
    {
        public int Compare(object? x, object? y) => (x, y) switch
        {
            (null, null) => 0,
            (null, _) => 1,
            (_, null) => -1,
            (string a, string b) => text.Compare(a, b),
            _ => Comparer<object>.Default.Compare(x, y),
        };
    }
}

/// <summary>Holds a condition's value so that EF Core sends it as a query parameter.</summary>
internal sealed class ListParameter<TValue>(TValue value)
{
    public TValue Value { get; } = value;
}
