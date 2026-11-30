using System.Linq.Expressions;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// <c>WHERE key IN (...)</c> for any number of ids, as OR-ed IN lists of 500: Oracle allows at most 1,000 values per list
/// (ORA-01795), PostgreSQL has no limit (ADR-0026: one portable query).
/// </summary>
internal static class QueryableIn
{
    public const int ChunkSize = 500;

    public static IQueryable<T> WhereIn<T>(this IQueryable<T> query, Expression<Func<T, Guid>> key, IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count == 0)
        {
            return query.Where(_ => false);
        }

        var contains = typeof(Enumerable).GetMethods().Single(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2).MakeGenericMethod(typeof(Guid));
        Expression? body = null;
        foreach (var chunk in ids.Distinct().Chunk(ChunkSize))
        {
            Expression test = Expression.Call(contains, Expression.Constant(chunk.ToList()), key.Body);
            body = body is null ? test : Expression.OrElse(body, test);
        }

        return query.Where(Expression.Lambda<Func<T, bool>>(body!, key.Parameters));
    }
}
