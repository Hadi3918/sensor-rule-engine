using System.Linq.Expressions;

namespace SensorRules.Infrastructure.Persistence;

internal static class QueryableExtensions
{
    /// <summary>Applies <paramref name="predicate"/> only when <paramref name="condition"/> holds (an optional filter).</summary>
    public static IQueryable<T> WhereIf<T>(this IQueryable<T> query, bool condition, Expression<Func<T, bool>> predicate) =>
        condition ? query.Where(predicate) : query;
}
