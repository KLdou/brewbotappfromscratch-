using System.Collections;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal sealed class StepRecalculationIdentityQuery<TEntity, TElement>
    : IOrderedQueryable<TElement>,
        IAsyncEnumerable<TElement>
    where TEntity : class
{
    private readonly IEnumerable<TEntity> backing;
    private readonly Func<TEntity, TEntity> resolveTracked;
    private readonly Expression expression;
    private readonly StepRecalculationIdentityQueryProvider<TEntity> provider;

    public StepRecalculationIdentityQuery(
        IEnumerable<TEntity> backing,
        Func<TEntity, TEntity> resolveTracked
    )
    {
        this.backing = backing;
        this.resolveTracked = resolveTracked;
        this.provider = new StepRecalculationIdentityQueryProvider<TEntity>(
            backing,
            resolveTracked
        );
        this.expression = Expression.Constant(this);
    }

    internal StepRecalculationIdentityQuery(
        IEnumerable<TEntity> backing,
        Func<TEntity, TEntity> resolveTracked,
        Expression expression,
        StepRecalculationIdentityQueryProvider<TEntity> provider
    )
    {
        this.backing = backing;
        this.resolveTracked = resolveTracked;
        this.expression = expression;
        this.provider = provider;
    }

    public Type ElementType => typeof(TElement);
    public Expression Expression => this.expression;
    public IQueryProvider Provider => this.provider;

    public IEnumerator<TElement> GetEnumerator() =>
        this.provider.ExecuteEnumerable<TElement>(this.expression).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();

    public IAsyncEnumerator<TElement> GetAsyncEnumerator(
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new TestAsyncEnumerator<TElement>(this.GetEnumerator(), cancellationToken);
    }
}

internal sealed class StepRecalculationIdentityQueryProvider<TEntity>(
    IEnumerable<TEntity> backing,
    Func<TEntity, TEntity> resolveTracked
) : IAsyncQueryProvider
    where TEntity : class
{
    public IQueryable CreateQuery(Expression expression)
    {
        var elementType = expression.Type.GetGenericArguments().FirstOrDefault() ?? typeof(TEntity);
        return (IQueryable)
            Activator.CreateInstance(
                typeof(StepRecalculationIdentityQuery<,>).MakeGenericType(
                    typeof(TEntity),
                    elementType
                ),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                binder: null,
                args: [backing, resolveTracked, expression, this],
                culture: null
            )!;
    }

    public IQueryable<TElement> CreateQuery<TElement>(Expression expression) =>
        new StepRecalculationIdentityQuery<TEntity, TElement>(
            backing,
            resolveTracked,
            expression,
            this
        );

    public object? Execute(Expression expression)
    {
        var rewritten = RewriteRoot(expression);
        var inner = backing.AsQueryable().Provider;
        var result = inner.Execute(rewritten);
        return ResolveIfEntity(result);
    }

    public TResult Execute<TResult>(Expression expression)
    {
        var rewritten = RewriteRoot(expression);
        var inner = backing.AsQueryable().Provider;
        var result = inner.Execute<TResult>(rewritten);
        return (TResult)ResolveIfEntity(result)!;
    }

    public IEnumerable<TElement> ExecuteEnumerable<TElement>(Expression expression)
    {
        var rewritten = RewriteRoot(expression);
        var query = backing.AsQueryable().Provider.CreateQuery<TElement>(rewritten);
        if (typeof(TElement) == typeof(TEntity))
        {
            return query
                .AsEnumerable()
                .Select(e => (TElement)(object)resolveTracked((TEntity)(object)e!));
        }

        return query.AsEnumerable();
    }

    public TResult ExecuteAsync<TResult>(
        Expression expression,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var resultType = typeof(TResult);
        if (resultType.IsGenericType && resultType.GetGenericTypeDefinition() == typeof(Task<>))
        {
            var innerType = resultType.GetGenericArguments()[0];
            try
            {
                var result = typeof(StepRecalculationIdentityQueryProvider<TEntity>)
                    .GetMethod(nameof(Execute), 1, [typeof(Expression)])!
                    .MakeGenericMethod(innerType)
                    .Invoke(this, [expression]);

                return (TResult)
                    typeof(Task)
                        .GetMethod(nameof(Task.FromResult))!
                        .MakeGenericMethod(innerType)
                        .Invoke(null, [result])!;
            }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException != null)
            {
                System
                    .Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException)
                    .Throw();
                throw;
            }
        }

        return this.Execute<TResult>(expression);
    }

    private Expression RewriteRoot(Expression expression) =>
        new RootReplacingVisitor(backing.AsQueryable()).Visit(expression);

    private object? ResolveIfEntity(object? result) =>
        result is TEntity entity ? resolveTracked(entity) : result;

    private sealed class RootReplacingVisitor(IQueryable<TEntity> replacement) : ExpressionVisitor
    {
        protected override Expression VisitConstant(ConstantExpression node)
        {
            if (
                node.Value is IQueryable<TEntity>
                && node.Type.IsGenericType
                && node.Type.GetGenericTypeDefinition() == typeof(StepRecalculationIdentityQuery<,>)
            )
            {
                return Expression.Constant(replacement);
            }

            return base.VisitConstant(node);
        }
    }
}
