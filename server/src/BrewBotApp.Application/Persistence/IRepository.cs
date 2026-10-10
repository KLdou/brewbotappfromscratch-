using System.Linq.Expressions;

namespace BrewBotApp.Application.Persistence;

public interface IRepository<T>
    where T : class
{
    Task<TResult?> FindAsync<TResult>(
        Expression<Func<T, bool>> predicate,
        Expression<Func<T, TResult>> selector,
        CancellationToken cancellationToken = default
    )
        where TResult : class;

    Task<IReadOnlyList<TResult>> ListAsync<TResult>(
        Expression<Func<T, bool>> predicate,
        Expression<Func<T, TResult>> selector,
        Func<IQueryable<T>, IOrderedQueryable<T>> orderBy,
        int offset,
        int limit,
        CancellationToken cancellationToken = default
    );

    Task<bool> AnyAsync(
        Expression<Func<T, bool>> predicate,
        CancellationToken cancellationToken = default
    );

    Task<int> CountAsync(
        Expression<Func<T, bool>> predicate,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Retrieves a single matching entity attached for change tracking, rejecting multiple matches.
    /// This method performs change tracking and does not acquire an exclusive database row lock (no SELECT FOR UPDATE).
    /// </summary>
    Task<T?> GetForUpdateAsync(
        Expression<Func<T, bool>> predicate,
        CancellationToken cancellationToken = default
    );

    void Add(T entity);

    void AddRange(IEnumerable<T> entities);

    void Remove(T entity);

    void RemoveRange(IEnumerable<T> entities);
}
