using System.Linq.Expressions;
using BrewBotApp.Application.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Persistence;

public sealed class Repository<T> : IRepository<T>
    where T : class
{
    private readonly IUnitOfWork unitOfWork;

    public Repository(IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        this.unitOfWork = unitOfWork;
    }

    public async Task<TResult?> FindAsync<TResult>(
        Expression<Func<T, bool>> predicate,
        Expression<Func<T, TResult>> selector,
        CancellationToken cancellationToken = default
    )
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(selector);

        return await this
            .unitOfWork.GetTable<T>()
            .AsNoTracking()
            .Where(predicate)
            .Select(selector)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TResult>> ListAsync<TResult>(
        Expression<Func<T, bool>> predicate,
        Expression<Func<T, TResult>> selector,
        Func<IQueryable<T>, IOrderedQueryable<T>> orderBy,
        int offset,
        int limit,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(orderBy);
        if (offset < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(offset),
                offset,
                "Offset must be nonnegative."
            );
        }
        if (limit < 1 || limit > 200)
        {
            throw new ArgumentOutOfRangeException(
                nameof(limit),
                limit,
                "Limit must be between 1 and 200."
            );
        }

        var query = orderBy(this.unitOfWork.GetTable<T>().AsNoTracking().Where(predicate));
        return await query.Skip(offset).Take(limit).Select(selector).ToListAsync(cancellationToken);
    }

    public async Task<bool> AnyAsync(
        Expression<Func<T, bool>> predicate,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(predicate);

        return await this
            .unitOfWork.GetTable<T>()
            .AsNoTracking()
            .AnyAsync(predicate, cancellationToken);
    }

    public async Task<int> CountAsync(
        Expression<Func<T, bool>> predicate,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(predicate);

        return await this
            .unitOfWork.GetTable<T>()
            .AsNoTracking()
            .CountAsync(predicate, cancellationToken);
    }

    /// <summary>
    /// Retrieves a single matching entity attached for change tracking, rejecting multiple matches.
    /// This method performs change tracking and does not acquire an exclusive database row lock (no SELECT FOR UPDATE).
    /// </summary>
    public async Task<T?> GetForUpdateAsync(
        Expression<Func<T, bool>> predicate,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(predicate);

        return await this
            .unitOfWork.GetTable<T>()
            .SingleOrDefaultAsync(predicate, cancellationToken);
    }

    public void Add(T entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        this.unitOfWork.Add(entity);
    }

    public void AddRange(IEnumerable<T> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        this.unitOfWork.AddRange(entities);
    }

    public void Remove(T entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        this.unitOfWork.Remove(entity);
    }

    public void RemoveRange(IEnumerable<T> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        this.unitOfWork.RemoveRange(entities);
    }
}
