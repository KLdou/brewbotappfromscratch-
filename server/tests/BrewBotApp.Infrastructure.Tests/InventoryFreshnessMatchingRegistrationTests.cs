using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Freshness;
using BrewBotApp.Application.Inventory.Matching;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class InventoryFreshnessMatchingRegistrationTests
{
    [Fact]
    public async Task Inventory_freshness_and_matching_components_are_resolvable_and_scoped()
    {
        var services = new ServiceCollection()
            .AddBrewBotApplication()
            .AddBrewBotPersistence(
                "Host=localhost;Database=unused;Username=unused;Password=synthetic"
            );
        services.AddScoped<IApplicationActorContext, Actor>();
        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }
        );
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();

        var freshnessQueries = Assert.IsType<InventoryFreshnessQueries>(
            first.ServiceProvider.GetRequiredService<IInventoryFreshnessQueries>()
        );
        var matchingQueries = Assert.IsType<InventoryMatchingQueries>(
            first.ServiceProvider.GetRequiredService<IInventoryMatchingQueries>()
        );
        var freshnessRepo = Assert.IsType<InventoryFreshnessRepository>(
            first.ServiceProvider.GetRequiredService<IInventoryFreshnessRepository>()
        );
        var matchingRepo = Assert.IsType<InventoryMatchingRepository>(
            first.ServiceProvider.GetRequiredService<IInventoryMatchingRepository>()
        );

        Assert.Same(
            freshnessQueries,
            first.ServiceProvider.GetRequiredService<IInventoryFreshnessQueries>()
        );
        Assert.Same(
            matchingQueries,
            first.ServiceProvider.GetRequiredService<IInventoryMatchingQueries>()
        );
        Assert.Same(
            freshnessRepo,
            first.ServiceProvider.GetRequiredService<IInventoryFreshnessRepository>()
        );
        Assert.Same(
            matchingRepo,
            first.ServiceProvider.GetRequiredService<IInventoryMatchingRepository>()
        );

        Assert.NotSame(
            freshnessQueries,
            second.ServiceProvider.GetRequiredService<IInventoryFreshnessQueries>()
        );
        Assert.NotSame(
            matchingQueries,
            second.ServiceProvider.GetRequiredService<IInventoryMatchingQueries>()
        );
        Assert.NotSame(
            freshnessRepo,
            second.ServiceProvider.GetRequiredService<IInventoryFreshnessRepository>()
        );
        Assert.NotSame(
            matchingRepo,
            second.ServiceProvider.GetRequiredService<IInventoryMatchingRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public bool CanMutateDomain => true;
    }
}
