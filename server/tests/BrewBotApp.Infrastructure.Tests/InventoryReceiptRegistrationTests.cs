using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Receipts;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class InventoryReceiptRegistrationTests
{
    [Fact]
    public async Task Inventory_receipt_components_are_resolvable_and_scoped()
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

        var commands = Assert.IsType<InventoryReceiptCommands>(
            first.ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
        );
        var repository = Assert.IsType<InventoryReceiptRepository>(
            first.ServiceProvider.GetRequiredService<IInventoryReceiptRepository>()
        );
        Assert.Same(
            commands,
            first.ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
        );
        Assert.Same(
            repository,
            first.ServiceProvider.GetRequiredService<IInventoryReceiptRepository>()
        );
        Assert.NotSame(
            commands,
            second.ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
        );
        Assert.NotSame(
            repository,
            second.ServiceProvider.GetRequiredService<IInventoryReceiptRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public bool CanMutateDomain => true;
    }
}
