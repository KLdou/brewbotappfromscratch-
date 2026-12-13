using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class InventoryBalanceRegistrationTests
{
    [Fact]
    public async Task Inventory_balance_components_are_resolvable_and_scoped()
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

        var commands = Assert.IsType<InventoryBalanceCommands>(
            first.ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
        );
        var repository = Assert.IsType<InventoryBalanceRepository>(
            first.ServiceProvider.GetRequiredService<IInventoryBalanceRepository>()
        );
        Assert.Same(
            commands,
            first.ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
        );
        Assert.Same(
            repository,
            first.ServiceProvider.GetRequiredService<IInventoryBalanceRepository>()
        );
        Assert.NotSame(
            commands,
            second.ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
        );
        Assert.NotSame(
            repository,
            second.ServiceProvider.GetRequiredService<IInventoryBalanceRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public bool CanMutateDomain => true;
    }
}
