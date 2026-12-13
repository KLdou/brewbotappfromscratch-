using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class BrewPlanResourcesRegistrationTests
{
    [Fact]
    public async Task Resource_service_and_repository_are_scoped_and_resolve_with_the_other_plan_query()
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

        var queries = Assert.IsType<BrewPlanResourcesQueries>(
            first.ServiceProvider.GetRequiredService<IBrewPlanResourcesQueries>()
        );
        var repository = Assert.IsType<BrewPlanResourcesRepository>(
            first.ServiceProvider.GetRequiredService<IBrewPlanResourcesRepository>()
        );
        Assert.Same(queries, first.ServiceProvider.GetRequiredService<IBrewPlanResourcesQueries>());
        Assert.Same(
            repository,
            first.ServiceProvider.GetRequiredService<IBrewPlanResourcesRepository>()
        );
        Assert.NotSame(
            queries,
            second.ServiceProvider.GetRequiredService<IBrewPlanResourcesQueries>()
        );
        Assert.NotSame(
            repository,
            second.ServiceProvider.GetRequiredService<IBrewPlanResourcesRepository>()
        );
        Assert.IsType<BrewPlanQueries>(
            first.ServiceProvider.GetRequiredService<IBrewPlanQueries>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public bool CanMutateDomain => true;
    }
}
