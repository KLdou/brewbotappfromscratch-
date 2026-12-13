using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Application.WaterChemistry.Commands;
using BrewBotApp.Application.WaterChemistry.Queries;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class WaterChemistryRegistrationTests
{
    [Fact]
    public async Task Water_chemistry_services_and_repositories_are_resolvable_and_scoped()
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

        var profileQueries = Assert.IsType<WaterProfileQueries>(
            first.ServiceProvider.GetRequiredService<IWaterProfileQueries>()
        );
        var profileCommands = Assert.IsType<WaterProfileCommands>(
            first.ServiceProvider.GetRequiredService<IWaterProfileCommands>()
        );
        var calcQueries = Assert.IsType<WaterCalculationQueries>(
            first.ServiceProvider.GetRequiredService<IWaterCalculationQueries>()
        );
        var readRepo = Assert.IsType<WaterProfileReadRepository>(
            first.ServiceProvider.GetRequiredService<IWaterProfileReadRepository>()
        );
        var writeRepo = Assert.IsType<WaterProfileWriteRepository>(
            first.ServiceProvider.GetRequiredService<IWaterProfileWriteRepository>()
        );
        var calcRepo = Assert.IsType<WaterCalculationReadRepository>(
            first.ServiceProvider.GetRequiredService<IWaterCalculationReadRepository>()
        );

        Assert.Same(
            profileQueries,
            first.ServiceProvider.GetRequiredService<IWaterProfileQueries>()
        );
        Assert.Same(
            profileCommands,
            first.ServiceProvider.GetRequiredService<IWaterProfileCommands>()
        );
        Assert.Same(
            calcQueries,
            first.ServiceProvider.GetRequiredService<IWaterCalculationQueries>()
        );
        Assert.Same(
            readRepo,
            first.ServiceProvider.GetRequiredService<IWaterProfileReadRepository>()
        );
        Assert.Same(
            writeRepo,
            first.ServiceProvider.GetRequiredService<IWaterProfileWriteRepository>()
        );
        Assert.Same(
            calcRepo,
            first.ServiceProvider.GetRequiredService<IWaterCalculationReadRepository>()
        );

        Assert.NotSame(
            profileQueries,
            second.ServiceProvider.GetRequiredService<IWaterProfileQueries>()
        );
        Assert.NotSame(
            profileCommands,
            second.ServiceProvider.GetRequiredService<IWaterProfileCommands>()
        );
        Assert.NotSame(
            calcQueries,
            second.ServiceProvider.GetRequiredService<IWaterCalculationQueries>()
        );
        Assert.NotSame(
            readRepo,
            second.ServiceProvider.GetRequiredService<IWaterProfileReadRepository>()
        );
        Assert.NotSame(
            writeRepo,
            second.ServiceProvider.GetRequiredService<IWaterProfileWriteRepository>()
        );
        Assert.NotSame(
            calcRepo,
            second.ServiceProvider.GetRequiredService<IWaterCalculationReadRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId => Guid.Parse("11111111-1111-1111-1111-111111111111");

        public bool CanMutateDomain => true;
    }
}
