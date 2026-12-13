using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Mapping;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class InventoryMappingRegistrationTests
{
    [Fact]
    public async Task Inventory_mapping_components_are_resolvable_and_scoped()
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

        var commands = Assert.IsType<InventoryMappingCommands>(
            first.ServiceProvider.GetRequiredService<IInventoryMappingCommands>()
        );
        var repository = Assert.IsType<InventoryMappingRepository>(
            first.ServiceProvider.GetRequiredService<IInventoryMappingRepository>()
        );
        Assert.Same(
            commands,
            first.ServiceProvider.GetRequiredService<IInventoryMappingCommands>()
        );
        Assert.Same(
            repository,
            first.ServiceProvider.GetRequiredService<IInventoryMappingRepository>()
        );
        Assert.NotSame(
            commands,
            second.ServiceProvider.GetRequiredService<IInventoryMappingCommands>()
        );
        Assert.NotSame(
            repository,
            second.ServiceProvider.GetRequiredService<IInventoryMappingRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public bool CanMutateDomain => true;
    }
}
