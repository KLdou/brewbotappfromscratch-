using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

public sealed class UnitOfWorkDependencyInjectionTests
{
    [Fact]
    public async Task Consumers_share_unit_of_work_and_context_within_scope_but_not_across_scopes()
    {
        var services = new ServiceCollection();
        services.AddBrewBotPersistence(
            "Host=localhost;Database=brewbot_di_identity;Username=test;Password=test"
        );
        services.AddScoped<FirstConsumer>();
        services.AddScoped<SecondConsumer>();
        await using var provider = services.BuildServiceProvider(validateScopes: true);

        IUnitOfWork firstUnitOfWork;
        BrewBotDbContext firstContext;
        await using (var scope = provider.CreateAsyncScope())
        {
            var first = scope.ServiceProvider.GetRequiredService<FirstConsumer>();
            var second = scope.ServiceProvider.GetRequiredService<SecondConsumer>();
            firstUnitOfWork = first.UnitOfWork;
            firstContext = first.Context;
            Assert.Same(first.UnitOfWork, second.UnitOfWork);
            Assert.Same(first.Context, second.Context);
            Assert.Same(firstUnitOfWork, scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
        }

        await using (var nextScope = provider.CreateAsyncScope())
        {
            var next = nextScope.ServiceProvider.GetRequiredService<FirstConsumer>();
            Assert.NotSame(firstUnitOfWork, next.UnitOfWork);
            Assert.NotSame(firstContext, next.Context);
        }
    }

    private sealed class FirstConsumer(IUnitOfWork unitOfWork, BrewBotDbContext context)
    {
        public IUnitOfWork UnitOfWork { get; } = unitOfWork;
        public BrewBotDbContext Context { get; } = context;
    }

    private sealed class SecondConsumer(IUnitOfWork unitOfWork, BrewBotDbContext context)
    {
        public IUnitOfWork UnitOfWork { get; } = unitOfWork;
        public BrewBotDbContext Context { get; } = context;
    }
}
