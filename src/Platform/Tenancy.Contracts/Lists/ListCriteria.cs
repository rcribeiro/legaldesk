using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Tenancy.Contracts.Lists;

/// <summary>
/// A list request's sort keys and conditions, checked against the list's <see cref="ListFields{T}"/>. Applies them to a database
/// query (portable on PostgreSQL and Oracle, ADR-0026: upper-case LIKE with an escape character, values sent as parameters) or to
/// rows already in memory (text compared ignoring case and accents).
/// </summary>
public sealed class ListCriteria<T>
{
    private static readonly CompareInfo Compare = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
    private const CompareOptions IgnoreCaseAndAccents = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private static readonly MethodInfo Like = typeof(DbFunctionsExtensions).GetMethod(
        nameof(DbFunctionsExtensions.Like), [typeof(DbFunctions), typeof(string), typeof(string), typeof(string)])!;

    private static readonly MethodInfo ToUpper = typeof(string).GetMethod(nameof(string.ToUpper), Type.EmptyTypes)!;

    private readonly IReadOnlyList<LambdaExpression> tiebreakers;

    internal ListCriteria(IReadOnlyList<ListSortKey> sort, IReadOnlyList<ListCondition> conditions, IReadOnlyList<LambdaExpression> tiebreakers)
    {
        Sort = sort;
        Conditions = conditions;
        this.tiebreakers = tiebreakers;
    }

    public IReadOnlyList<ListSortKey> Sort { get; }

    public IReadOnlyList<ListCondition> Conditions { get; }

    /// <summary>Keeps the rows that meet every condition, in the database.</summary>
    public IQueryable<T> Filter(IQueryable<T> query) =>
        Conditions.Aggregate(query, (q, c) => q.Where(Predicate(c, inMemory: false)));

    /// <summary>Keeps the rows that meet every condition, in memory.</summary>
    public IEnumerable<T> Filter(IEnumerable<T> rows)
    {
        var predicates = Conditions.Select(c => Predicate(c, inMemory: true).Compile()).ToList();
        return rows.Where(r => predicates.All(p => p(r)));
    }

    /// <summary>Orders by the requested keys, then by the tiebreakers, in the database.</summary>
    public IOrderedQueryable<T> Order(IQueryable<T> query)
    {
        IOrderedQueryable<T>? ordered = null;
        foreach (var (key, descending) in Keys())
        {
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

    /// <summary>Orders by the requested keys, then by the tiebreakers, in memory; text with <paramref name="text"/>.</summary>
    public IEnumerable<T> Order(IEnumerable<T> rows, IComparer<string> text)
    {
        var comparer = new ValueComparer(text);
        IOrderedEnumerable<T>? ordered = null;
        foreach (var (key, descending) in Keys())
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

    private IEnumerable<(LambdaExpression Key, bool Descending)> Keys()
    {
        foreach (var key in Sort)
        {
            if (key.Field.Kind == ListFieldKind.Code)
            {
                // "2" before "10": shorter first, then by value (codes and numbers kept as text).
                var value = key.Field.Value;
                yield return (Expression.Lambda(Expression.Property(Coalesce(value.Body), nameof(string.Length)), value.Parameters), key.Descending);
            }

            yield return (key.Field.Value, key.Descending);
        }

        foreach (var key in tiebreakers)
        {
            yield return (key, false);
        }
    }

    private static Expression<Func<T, bool>> Predicate(ListCondition condition, bool inMemory)
    {
        var field = condition.Field;
        var parameter = field.Value.Parameters[0];
        var value = field.Value.Body;
        var body = field.Kind switch
        {
            ListFieldKind.Text or ListFieldKind.Code => TextPredicate(value, condition.Operator, (string)condition.Values.FirstOrDefault()!, inMemory),
            ListFieldKind.LongText => LongTextPredicate(value, condition.Operator, (string)condition.Values.FirstOrDefault()!, inMemory),
            _ => ValuePredicate(value, condition),
        };
        return Expression.Lambda<Func<T, bool>>(body, parameter);
    }

    private static Expression TextPredicate(Expression value, string op, string text, bool inMemory)
    {
        var isNull = Expression.Equal(value, Expression.Constant(null, typeof(string)));
        var isEmpty = Expression.OrElse(isNull, Expression.Equal(value, Expression.Constant("")));
        if (op == "empty")
        {
            return isEmpty;
        }

        if (op == "notEmpty")
        {
            return Expression.Not(isEmpty);
        }

        Expression matches;
        if (inMemory)
        {
            var method = typeof(ListCriteria<T>).GetMethod(nameof(MatchesInMemory), BindingFlags.NonPublic | BindingFlags.Static)!;
            matches = Expression.Call(method, value, Expression.Constant(op), Expression.Constant(text));
        }
        else
        {
            var upper = Expression.Call(value, ToUpper);
            var typed = text.ToUpperInvariant();
            matches = op == "eq"
                ? Expression.Equal(upper, Parameter(typed))
                : Expression.Call(Like, Expression.Property(null, typeof(EF), nameof(EF.Functions)), upper,
                    Parameter(op == "startsWith" ? $"{Escape(typed)}%" : $"%{Escape(typed)}%"), Expression.Constant(EscapeCharacter));
            matches = Expression.AndAlso(Expression.Not(isNull), matches);
        }

        return op == "notContains" ? Expression.Not(matches) : matches;
    }

    /// <summary>
    /// Long text (a LOB on Oracle): LIKE with ESCAPE and equality don't work on LOBs, so the text is found with string.Contains
    /// (INSTR on Oracle, strpos on PostgreSQL), which matches it literally; empty means null or zero length.
    /// </summary>
    private static Expression LongTextPredicate(Expression value, string op, string text, bool inMemory)
    {
        if (inMemory)
        {
            return TextPredicate(value, op, text, inMemory);
        }

        var isNull = Expression.Equal(value, Expression.Constant(null, typeof(string)));
        var isEmpty = Expression.OrElse(isNull, Expression.Equal(Expression.Property(value, nameof(string.Length)), Expression.Constant(0)));
        if (op is "empty" or "notEmpty")
        {
            return op == "empty" ? isEmpty : Expression.Not(isEmpty);
        }

        var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
        var matches = Expression.AndAlso(Expression.Not(isNull),
            Expression.Call(Expression.Call(value, ToUpper), contains, Parameter(text.ToUpperInvariant())));
        return op == "notContains" ? Expression.Not(matches) : matches;
    }

    private static bool MatchesInMemory(string? value, string op, string text) => value is not null && op switch
    {
        "eq" => Compare.Compare(value.Trim(), text, IgnoreCaseAndAccents) == 0,
        "startsWith" => Compare.IsPrefix(value, text, IgnoreCaseAndAccents),
        _ => Compare.IndexOf(value, text, IgnoreCaseAndAccents) >= 0,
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

    // "!" rather than a backslash: Oracle rejects the backslash literal the provider sends as ESCAPE (ORA-01425).
    private const string EscapeCharacter = "!";

    private static string Escape(string text) => text.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");

    /// <summary>Text with the given comparer, everything else by its natural order; nulls first.</summary>
    private sealed class ValueComparer(IComparer<string> text) : IComparer<object?>
    {
        public int Compare(object? x, object? y) => (x, y) switch
        {
            (null, null) => 0,
            (null, _) => -1,
            (_, null) => 1,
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
