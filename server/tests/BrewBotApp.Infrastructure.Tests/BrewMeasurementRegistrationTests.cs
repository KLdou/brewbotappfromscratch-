using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class BrewMeasurementRegistrationTests
{
    [Fact]
    public async Task Measurement_query_components_are_resolvable_and_scoped()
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

        var queries = Assert.IsType<BrewMeasurementQueries>(
            first.ServiceProvider.GetRequiredService<IBrewMeasurementQueries>()
        );
        var repository = Assert.IsType<BrewMeasurementRepository>(
            first.ServiceProvider.GetRequiredService<IBrewMeasurementRepository>()
        );
        Assert.Same(queries, first.ServiceProvider.GetRequiredService<IBrewMeasurementQueries>());
        Assert.Same(
            repository,
            first.ServiceProvider.GetRequiredService<IBrewMeasurementRepository>()
        );
        Assert.NotSame(
            queries,
            second.ServiceProvider.GetRequiredService<IBrewMeasurementQueries>()
        );
        Assert.NotSame(
            repository,
            second.ServiceProvider.GetRequiredService<IBrewMeasurementRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public bool CanMutateDomain => true;
    }
}
