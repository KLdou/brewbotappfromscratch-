using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public static class TestAsyncQuery
{
    public static IQueryable<T> AsTestAsyncQueryable<T>(this IEnumerable<T> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new TestAsyncEnumerable<T>(source);
    }

    public static IQueryable<T> AsTestAsyncQueryable<T>(
        this IEnumerable<T> source,
        Action? onExecute
    )
    {
        ArgumentNullException.ThrowIfNull(source);
        return new TestAsyncEnumerable<T>(source, onExecute);
    }
}

internal class TestAsyncEnumerable<T> : EnumerableQuery<T>, IAsyncEnumerable<T>, IQueryable<T>
{
    private readonly Action? onExecute;

    public TestAsyncEnumerable(IEnumerable<T> enumerable)
        : this(enumerable, onExecute: null) { }

    public TestAsyncEnumerable(IEnumerable<T> enumerable, Action? onExecute)
        : base(enumerable)
    {
        this.onExecute = onExecute;
    }

    public TestAsyncEnumerable(Expression expression)
        : this(expression, onExecute: null) { }

    public TestAsyncEnumerable(Expression expression, Action? onExecute)
        : base(expression)
    {
        this.onExecute = onExecute;
    }

    IQueryProvider IQueryable.Provider => new TestAsyncQueryProvider<T>(this, this.onExecute);

    public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.onExecute?.Invoke();
        return new TestAsyncEnumerator<T>(this.AsEnumerable().GetEnumerator(), cancellationToken);
    }
}

internal class TestAsyncEnumerator<T> : IAsyncEnumerator<T>
{
    private readonly IEnumerator<T> inner;
    private readonly CancellationToken cancellationToken;

    public TestAsyncEnumerator(IEnumerator<T> inner, CancellationToken cancellationToken)
    {
        this.inner = inner;
        this.cancellationToken = cancellationToken;
    }

    public T Current => this.inner.Current;

    public ValueTask<bool> MoveNextAsync()
    {
        this.cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(this.inner.MoveNext());
    }

    public ValueTask DisposeAsync()
    {
        this.inner.Dispose();
        return ValueTask.CompletedTask;
    }
}

internal class TestAsyncQueryProvider<TEntity> : IAsyncQueryProvider
{
    private readonly IQueryProvider inner;
    private readonly Action? onExecute;

    public TestAsyncQueryProvider(IQueryProvider inner)
        : this(inner, onExecute: null) { }

    public TestAsyncQueryProvider(IQueryProvider inner, Action? onExecute)
    {
        this.inner = inner;
        this.onExecute = onExecute;
    }

    public IQueryable CreateQuery(Expression expression)
    {
        Type elementType =
            expression.Type.GetGenericArguments().FirstOrDefault() ?? typeof(TEntity);
        return (IQueryable)
            Activator.CreateInstance(
                typeof(TestAsyncEnumerable<>).MakeGenericType(elementType),
                expression,
                this.onExecute
            )!;
    }

    public IQueryable<TElement> CreateQuery<TElement>(Expression expression)
    {
        return new TestAsyncEnumerable<TElement>(expression, this.onExecute);
    }

    public object? Execute(Expression expression)
    {
        return this.inner.Execute(expression);
    }

    public TResult Execute<TResult>(Expression expression)
    {
        return this.inner.Execute<TResult>(expression);
    }

    public TResult ExecuteAsync<TResult>(
        Expression expression,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.onExecute?.Invoke();

        Type resultType = typeof(TResult);
        if (resultType.IsGenericType && resultType.GetGenericTypeDefinition() == typeof(Task<>))
        {
            Type innerType = resultType.GetGenericArguments()[0];
            try
            {
                object? result = typeof(IQueryProvider)
                    .GetMethods()
                    .First(m => m.Name == nameof(IQueryProvider.Execute) && m.IsGenericMethod)
                    .MakeGenericMethod(innerType)
                    .Invoke(this.inner, [expression]);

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

        return Execute<TResult>(expression);
    }
}
