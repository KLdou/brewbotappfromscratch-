using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Commands;
using BrewBotApp.Application.Equipment.Queries;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class MeasurementDeviceRegistrationTests
{
    [Fact]
    public async Task Measurement_device_slice_components_are_resolvable_and_scoped()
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

        var queries = Assert.IsType<MeasurementDeviceQueries>(
            first.ServiceProvider.GetRequiredService<IMeasurementDeviceQueries>()
        );
        var commands = Assert.IsType<MeasurementDeviceCommands>(
            first.ServiceProvider.GetRequiredService<IMeasurementDeviceCommands>()
        );
        var readRepo = Assert.IsType<MeasurementDeviceReadRepository>(
            first.ServiceProvider.GetRequiredService<IMeasurementDeviceReadRepository>()
        );
        var writeRepo = Assert.IsType<MeasurementDeviceWriteRepository>(
            first.ServiceProvider.GetRequiredService<IMeasurementDeviceWriteRepository>()
        );

        Assert.Same(queries, first.ServiceProvider.GetRequiredService<IMeasurementDeviceQueries>());
        Assert.Same(
            commands,
            first.ServiceProvider.GetRequiredService<IMeasurementDeviceCommands>()
        );
        Assert.Same(
            readRepo,
            first.ServiceProvider.GetRequiredService<IMeasurementDeviceReadRepository>()
        );
        Assert.Same(
            writeRepo,
            first.ServiceProvider.GetRequiredService<IMeasurementDeviceWriteRepository>()
        );

        Assert.NotSame(
            queries,
            second.ServiceProvider.GetRequiredService<IMeasurementDeviceQueries>()
        );
        Assert.NotSame(
            commands,
            second.ServiceProvider.GetRequiredService<IMeasurementDeviceCommands>()
        );
        Assert.NotSame(
            readRepo,
            second.ServiceProvider.GetRequiredService<IMeasurementDeviceReadRepository>()
        );
        Assert.NotSame(
            writeRepo,
            second.ServiceProvider.GetRequiredService<IMeasurementDeviceWriteRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId => Guid.Parse("11111111-1111-1111-1111-111111111111");

        public bool CanMutateDomain => true;
    }
}
