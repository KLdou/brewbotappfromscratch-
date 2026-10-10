using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

public sealed class UnitOfWorkQueryTests
{
    [Fact]
    public async Task Query_uses_the_mapped_set_from_the_same_context_as_saves()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=brewbot_query_identity;Username=test;Password=test")
            .Options;
        await using var context = new BrewBotDbContext(options);
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);

        var query = unitOfWork.GetTable<CanonicalIngredientRow>();

        Assert.Same(
            ((IQueryable<CanonicalIngredientRow>)context.Set<CanonicalIngredientRow>()).Provider,
            query.Provider
        );
        Assert.Same(
            ((IQueryable<CanonicalIngredientRow>)context.Set<CanonicalIngredientRow>()).Expression,
            query.Expression
        );
    }

    [Fact]
    public async Task Query_acquisition_after_disposal_is_rejected()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=brewbot_query_lifecycle;Username=test;Password=test"
            )
            .Options;
        await using var context = new BrewBotDbContext(options);
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        await unitOfWork.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(() => unitOfWork.GetTable<CanonicalIngredientRow>());
    }

    [Fact]
    public async Task Query_acquisition_after_persistence_failure_is_rejected()
    {
        await using var unitOfWork = new EfUnitOfWork(new FaultingSession(), TimeProvider.System);
        await Assert.ThrowsAsync<IOException>(() => unitOfWork.SaveChangesAsync());

        Assert.Throws<InvalidOperationException>(() =>
            unitOfWork.GetTable<CanonicalIngredientRow>()
        );
    }

    private sealed class FaultingSession : IUnitOfWorkSession
    {
        public bool HasQueryFault => false;

        public IQueryable<T> GetTable<T>()
            where T : class => Array.Empty<T>().AsQueryable();

        public void Add<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class => throw new NotSupportedException();

        public void Remove<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class => throw new NotSupportedException();

        public Task BeginAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task FlushAsync(CancellationToken cancellationToken) =>
            Task.FromException(new IOException("flush failure"));

        public Task CommitAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RollbackAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
