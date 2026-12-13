using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Waste;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class InventoryWasteRegistrationTests
{
    [Fact]
    public async Task Inventory_waste_components_are_resolvable_and_scoped()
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

        var commands = Assert.IsType<InventoryWasteCommands>(
            first.ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
        );
        var repository = Assert.IsType<InventoryWasteRepository>(
            first.ServiceProvider.GetRequiredService<IInventoryWasteRepository>()
        );
        Assert.Same(commands, first.ServiceProvider.GetRequiredService<IInventoryWasteCommands>());
        Assert.Same(
            repository,
            first.ServiceProvider.GetRequiredService<IInventoryWasteRepository>()
        );
        Assert.NotSame(
            commands,
            second.ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
        );
        Assert.NotSame(
            repository,
            second.ServiceProvider.GetRequiredService<IInventoryWasteRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public bool CanMutateDomain => true;
    }
}
