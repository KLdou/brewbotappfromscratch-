using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class BrewPlanQueriesRegistrationTests
{
    [Fact]
    public async Task Application_and_persistence_resolve_brew_plan_queries_with_host_actor()
    {
        var services = Services();
        services.AddScoped<IApplicationActorContext>(_ => new Actor(Guid.NewGuid()));
        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var scope = provider.CreateAsyncScope();

        Assert.IsType<BrewPlanQueries>(
            scope.ServiceProvider.GetRequiredService<IBrewPlanQueries>()
        );
        Assert.IsType<BrewPlanRepository>(
            scope.ServiceProvider.GetRequiredService<IBrewPlanRepository>()
        );
        Assert.IsType<EfUnitOfWork>(scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
        // Resolving/disposal must not open a database. No query method is executed in this test.
    }

    [Fact]
    public async Task Application_requires_trusted_host_actor()
    {
        var services = Services();
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IBrewPlanQueries));
        Assert.Contains(
            services,
            descriptor => descriptor.ServiceType == typeof(IBrewPlanRepository)
        );
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        Assert.Throws<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<IBrewPlanQueries>()
        );
    }

    [Fact]
    public async Task BrewPlan_dependencies_reuse_one_scope_and_are_isolated_between_scopes()
    {
        var services = Services();
        services.AddScoped<IApplicationActorContext>(_ => new Actor(Guid.NewGuid()));
        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();

        var firstQueries = first.ServiceProvider.GetRequiredService<IBrewPlanQueries>();
        var firstRepository = first.ServiceProvider.GetRequiredService<IBrewPlanRepository>();
        var firstUow = first.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var firstContext = first.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        Assert.Same(firstQueries, first.ServiceProvider.GetRequiredService<IBrewPlanQueries>());
        Assert.Same(
            firstRepository,
            first.ServiceProvider.GetRequiredService<IBrewPlanRepository>()
        );
        Assert.Same(firstUow, first.ServiceProvider.GetRequiredService<IUnitOfWork>());
        Assert.Same(firstContext, first.ServiceProvider.GetRequiredService<BrewBotDbContext>());
        Assert.NotSame(firstQueries, second.ServiceProvider.GetRequiredService<IBrewPlanQueries>());
        Assert.NotSame(
            firstRepository,
            second.ServiceProvider.GetRequiredService<IBrewPlanRepository>()
        );
        Assert.NotSame(firstUow, second.ServiceProvider.GetRequiredService<IUnitOfWork>());
        Assert.NotSame(firstContext, second.ServiceProvider.GetRequiredService<BrewBotDbContext>());
    }

    private static IServiceCollection Services() =>
        new ServiceCollection()
            .AddBrewBotApplication()
            .AddBrewBotPersistence(
                "Host=localhost;Database=unused;Username=unused;Password=synthetic"
            );

    private sealed class Actor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => true;
    }
}
