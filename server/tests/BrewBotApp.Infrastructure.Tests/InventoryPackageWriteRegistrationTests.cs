using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class InventoryPackageWriteRegistrationTests
{
    [Fact]
    public async Task Inventory_package_write_components_are_resolvable_and_scoped()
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

        var commands = Assert.IsType<InventoryPackageCommands>(
            first.ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
        );
        var repository = Assert.IsType<InventoryPackageWriteRepository>(
            first.ServiceProvider.GetRequiredService<IInventoryPackageWriteRepository>()
        );
        Assert.Same(
            commands,
            first.ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
        );
        Assert.Same(
            repository,
            first.ServiceProvider.GetRequiredService<IInventoryPackageWriteRepository>()
        );
        Assert.NotSame(
            commands,
            second.ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
        );
        Assert.NotSame(
            repository,
            second.ServiceProvider.GetRequiredService<IInventoryPackageWriteRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public bool CanMutateDomain => true;
    }
}
