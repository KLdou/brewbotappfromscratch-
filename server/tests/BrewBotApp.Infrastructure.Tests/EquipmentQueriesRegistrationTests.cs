using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class EquipmentQueriesRegistrationTests
{
    [Fact]
    public async Task Application_and_persistence_resolve_equipment_queries_with_host_actor()
    {
        var services = Services();
        services.AddScoped<IApplicationActorContext>(_ => new Actor(Guid.NewGuid()));
        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var scope = provider.CreateAsyncScope();

        Assert.IsType<EquipmentQueries>(
            scope.ServiceProvider.GetRequiredService<IEquipmentQueries>()
        );
        Assert.IsType<EquipmentRepository>(
            scope.ServiceProvider.GetRequiredService<IEquipmentRepository>()
        );
        Assert.IsType<EfUnitOfWork>(scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
        // Resolving/disposal must not open a database. No query method is executed in this test.
    }

    [Fact]
    public async Task Application_requires_trusted_host_actor()
    {
        var services = Services();
        Assert.Contains(
            services,
            descriptor => descriptor.ServiceType == typeof(IEquipmentQueries)
        );
        Assert.Contains(
            services,
            descriptor => descriptor.ServiceType == typeof(IEquipmentRepository)
        );
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        Assert.Throws<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<IEquipmentQueries>()
        );
    }

    [Fact]
    public async Task Equipment_dependencies_reuse_one_scope_and_are_isolated_between_scopes()
    {
        var services = Services();
        services.AddScoped<IApplicationActorContext>(_ => new Actor(Guid.NewGuid()));
        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();

        var firstQueries = first.ServiceProvider.GetRequiredService<IEquipmentQueries>();
        var firstRepository = first.ServiceProvider.GetRequiredService<IEquipmentRepository>();
        var firstUow = first.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var firstContext = first.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        Assert.Same(firstQueries, first.ServiceProvider.GetRequiredService<IEquipmentQueries>());
        Assert.Same(
            firstRepository,
            first.ServiceProvider.GetRequiredService<IEquipmentRepository>()
        );
        Assert.Same(firstUow, first.ServiceProvider.GetRequiredService<IUnitOfWork>());
        Assert.Same(firstContext, first.ServiceProvider.GetRequiredService<BrewBotDbContext>());
        Assert.NotSame(
            firstQueries,
            second.ServiceProvider.GetRequiredService<IEquipmentQueries>()
        );
        Assert.NotSame(
            firstRepository,
            second.ServiceProvider.GetRequiredService<IEquipmentRepository>()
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
