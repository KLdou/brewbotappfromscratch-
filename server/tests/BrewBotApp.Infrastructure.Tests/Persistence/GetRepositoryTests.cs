using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

public sealed class GetRepositoryTests
{
    [Fact]
    public async Task LegacyConstructor_WithoutProvider_ThrowsInvalidOperationException()
    {
        await using var uow = new EfUnitOfWork(new TestSession(), TimeProvider.System);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            uow.GetRepository<CanonicalIngredientRow>()
        );
        Assert.Contains("IServiceProvider", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetRepository_DisposedUoW_ThrowsObjectDisposedException()
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        await using var provider = services.BuildServiceProvider();

        var uow = new EfUnitOfWork(new TestSession(), TimeProvider.System, provider);
        await uow.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(() => uow.GetRepository<CanonicalIngredientRow>());
    }

    [Fact]
    public async Task GetRepository_PoisonedUoW_ThrowsInvalidOperationException()
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        await using var provider = services.BuildServiceProvider();

        var session = new TestSession { FlushException = new InvalidOperationException("boom") };
        await using var uow = new EfUnitOfWork(session, TimeProvider.System, provider);

        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());

        var ex = Assert.Throws<InvalidOperationException>(() =>
            uow.GetRepository<CanonicalIngredientRow>()
        );
        Assert.Contains("failed", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetRepository_QueryFaultedSession_ThrowsInvalidOperationException()
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        await using var provider = services.BuildServiceProvider();

        var session = new TestSession { HasQueryFault = true };
        await using var uow = new EfUnitOfWork(session, TimeProvider.System, provider);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            uow.GetRepository<CanonicalIngredientRow>()
        );
        Assert.Contains("failed", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetRepository_InsideExecuteAsyncCallback_ThrowsInvalidOperationException()
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        await using var provider = services.BuildServiceProvider();

        await using var uow = new EfUnitOfWork(new TestSession(), TimeProvider.System, provider);

        await uow.ExecuteAsync(
            (scope, ct) =>
            {
                var ex = Assert.Throws<InvalidOperationException>(() =>
                    uow.GetRepository<CanonicalIngredientRow>()
                );
                Assert.Contains("active", ex.Message, StringComparison.OrdinalIgnoreCase);
                return Task.FromResult(42);
            }
        );
    }

    [Fact]
    public async Task GetRepository_WhileSaveChangesActive_ThrowsInvalidOperationException()
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        await using var provider = services.BuildServiceProvider();

        var flushStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseFlush = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        var session = new TestSession
        {
            OnFlushAsync = async ct =>
            {
                flushStarted.TrySetResult();
                await releaseFlush.Task.WaitAsync(ct);
            },
        };

        await using var uow = new EfUnitOfWork(session, TimeProvider.System, provider);

        var saveTask = uow.SaveChangesAsync();
        try
        {
            await flushStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var ex = Assert.Throws<InvalidOperationException>(() =>
                uow.GetRepository<CanonicalIngredientRow>()
            );
            Assert.Contains("active", ex.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            releaseFlush.TrySetResult();
            await saveTask;
        }
    }

    [Fact]
    public async Task GetRepository_InsideIdleTransaction_Succeeds()
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IUnitOfWork>(sp => new EfUnitOfWork(
            new TestSession(),
            TimeProvider.System,
            sp
        ));
        await using var provider = services.BuildServiceProvider();

        await using var scope = provider.CreateAsyncScope();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await using var tx = await uow.BeginTransactionAsync();
        var repo = uow.GetRepository<CanonicalIngredientRow>();

        Assert.NotNull(repo);
    }

    [Fact]
    public async Task GetRepository_UnregisteredType_ThrowsInvalidOperationException()
    {
        var services = new ServiceCollection();
        await using var provider = services.BuildServiceProvider();

        await using var uow = new EfUnitOfWork(new TestSession(), TimeProvider.System, provider);

        Assert.Throws<InvalidOperationException>(() => uow.GetRepository<UnregisteredEntity>());
    }

    [Fact]
    public async Task GetRepository_RepeatedCalls_ReturnsSameScopedInstance()
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IUnitOfWork>(sp => new EfUnitOfWork(
            new TestSession(),
            TimeProvider.System,
            sp
        ));
        await using var provider = services.BuildServiceProvider(validateScopes: true);

        await using var scope = provider.CreateAsyncScope();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var first = uow.GetRepository<CanonicalIngredientRow>();
        var second = uow.GetRepository<CanonicalIngredientRow>();
        var fromDi = scope.ServiceProvider.GetRequiredService<
            IRepository<CanonicalIngredientRow>
        >();

        Assert.Same(first, second);
        Assert.Same(first, fromDi);
    }

    [Fact]
    public async Task GetRepository_DifferentScopes_ReturnDifferentInstances()
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IUnitOfWork>(sp => new EfUnitOfWork(
            new TestSession(),
            TimeProvider.System,
            sp
        ));
        await using var provider = services.BuildServiceProvider(validateScopes: true);

        await using var scopeA = provider.CreateAsyncScope();
        await using var scopeB = provider.CreateAsyncScope();

        var uowA = scopeA.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var uowB = scopeB.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var repoA = uowA.GetRepository<CanonicalIngredientRow>();
        var repoB = uowB.GetRepository<CanonicalIngredientRow>();

        Assert.NotSame(repoA, repoB);
    }

    [Fact]
    public async Task PublicConstructor_NullArguments_ThrowArgumentNullException()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=fake;Username=fake;Password=fake")
            .Options;
        await using var context = new BrewBotDbContext(options);
        await using var provider = new ServiceCollection().BuildServiceProvider();

        Assert.Throws<ArgumentNullException>(() =>
            new EfUnitOfWork((BrewBotDbContext)null!, TimeProvider.System, provider)
        );
        Assert.Throws<ArgumentNullException>(() => new EfUnitOfWork(context, null!, provider));
        Assert.Throws<ArgumentNullException>(() =>
            new EfUnitOfWork(context, TimeProvider.System, null!)
        );
    }

    private sealed class UnregisteredEntity { }

    private sealed class TestSession : IUnitOfWorkSession
    {
        public bool HasQueryFault { get; set; }
        public Exception? FlushException { get; set; }
        public Func<CancellationToken, Task>? OnFlushAsync { get; set; }

        public IQueryable<T> GetTable<T>()
            where T : class => Array.Empty<T>().AsQueryable();

        public void Add<T>(T entity)
            where T : class { }

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class { }

        public void Remove<T>(T entity)
            where T : class { }

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class { }

        public Task BeginAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task FlushAsync(CancellationToken cancellationToken)
        {
            if (OnFlushAsync is not null)
            {
                await OnFlushAsync(cancellationToken);
            }
            if (FlushException is not null)
            {
                throw FlushException;
            }
        }

        public Task CommitAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RollbackAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
