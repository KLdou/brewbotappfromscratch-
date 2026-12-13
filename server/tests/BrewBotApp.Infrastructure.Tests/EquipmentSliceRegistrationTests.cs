using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Commands;
using BrewBotApp.Application.Equipment.Queries;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class EquipmentSliceRegistrationTests
{
    [Fact]
    public async Task Equipment_slice_components_are_resolvable_and_scoped()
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

        var commands = Assert.IsType<EquipmentCommands>(
            first.ServiceProvider.GetRequiredService<IEquipmentCommands>()
        );
        var occupancyQueries = Assert.IsType<EquipmentOccupancyQueries>(
            first.ServiceProvider.GetRequiredService<IEquipmentOccupancyQueries>()
        );
        var matchingQueries = Assert.IsType<EquipmentMatchingQueries>(
            first.ServiceProvider.GetRequiredService<IEquipmentMatchingQueries>()
        );
        var writeRepo = Assert.IsType<EquipmentWriteRepository>(
            first.ServiceProvider.GetRequiredService<IEquipmentWriteRepository>()
        );
        var occupancyRepo = Assert.IsType<EquipmentOccupancyRepository>(
            first.ServiceProvider.GetRequiredService<IEquipmentOccupancyRepository>()
        );
        var matchingRepo = Assert.IsType<EquipmentMatchingRepository>(
            first.ServiceProvider.GetRequiredService<IEquipmentMatchingRepository>()
        );

        Assert.Same(commands, first.ServiceProvider.GetRequiredService<IEquipmentCommands>());
        Assert.Same(
            occupancyQueries,
            first.ServiceProvider.GetRequiredService<IEquipmentOccupancyQueries>()
        );
        Assert.Same(
            matchingQueries,
            first.ServiceProvider.GetRequiredService<IEquipmentMatchingQueries>()
        );
        Assert.Same(
            writeRepo,
            first.ServiceProvider.GetRequiredService<IEquipmentWriteRepository>()
        );
        Assert.Same(
            occupancyRepo,
            first.ServiceProvider.GetRequiredService<IEquipmentOccupancyRepository>()
        );
        Assert.Same(
            matchingRepo,
            first.ServiceProvider.GetRequiredService<IEquipmentMatchingRepository>()
        );

        Assert.NotSame(commands, second.ServiceProvider.GetRequiredService<IEquipmentCommands>());
        Assert.NotSame(
            occupancyQueries,
            second.ServiceProvider.GetRequiredService<IEquipmentOccupancyQueries>()
        );
        Assert.NotSame(
            matchingQueries,
            second.ServiceProvider.GetRequiredService<IEquipmentMatchingQueries>()
        );
        Assert.NotSame(
            writeRepo,
            second.ServiceProvider.GetRequiredService<IEquipmentWriteRepository>()
        );
        Assert.NotSame(
            occupancyRepo,
            second.ServiceProvider.GetRequiredService<IEquipmentOccupancyRepository>()
        );
        Assert.NotSame(
            matchingRepo,
            second.ServiceProvider.GetRequiredService<IEquipmentMatchingRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public bool CanMutateDomain => true;
    }
}
