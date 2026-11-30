using System.Linq.Expressions;
using LegalDesk.Modules.Legal.Domain;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// <c>WHERE id [NOT] IN (...)</c> for any number of Matter ids, as OR-ed IN lists of 500: Oracle allows at most 1,000 values per
/// list (ORA-01795), PostgreSQL has no limit (ADR-0026: one portable query). As TimeExpense's <c>QueryableIn</c>.
/// </summary>
internal static class QueryableIn
{
    private const int ChunkSize = 500;

    public static IQueryable<Matter> WhereIdIn(this IQueryable<Matter> query, IReadOnlyCollection<Guid> ids, bool exclude)
    {
        if (ids.Count == 0)
        {
            return exclude ? query : query.Where(_ => false);
        }

        var m = Expression.Parameter(typeof(Matter), "m");
        var id = Expression.Property(m, nameof(Matter.Id));
        var contains = typeof(Enumerable).GetMethods().Single(x => x.Name == nameof(Enumerable.Contains) && x.GetParameters().Length == 2).MakeGenericMethod(typeof(Guid));
        Expression? body = null;
        foreach (var chunk in ids.Distinct().Chunk(ChunkSize))
        {
            Expression test = Expression.Call(contains, Expression.Constant(chunk.ToList()), id);
            body = body is null ? test : Expression.OrElse(body, test);
        }

        return query.Where(Expression.Lambda<Func<Matter, bool>>(exclude ? Expression.Not(body!) : body!, m));
    }
}
