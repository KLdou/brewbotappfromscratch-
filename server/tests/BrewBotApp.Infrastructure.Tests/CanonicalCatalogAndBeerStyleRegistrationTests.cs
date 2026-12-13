using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class CanonicalCatalogAndBeerStyleRegistrationTests
{
    [Fact]
    public async Task Canonical_catalog_and_beer_style_services_are_resolvable_and_scoped()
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

        var catalogQueries = Assert.IsType<CanonicalIngredientCatalogQueries>(
            first.ServiceProvider.GetRequiredService<ICanonicalIngredientCatalogQueries>()
        );
        var styleQueries = Assert.IsType<BeerStyleQueries>(
            first.ServiceProvider.GetRequiredService<IBeerStyleQueries>()
        );
        var catalogRepo = Assert.IsType<CanonicalIngredientCatalogRepository>(
            first.ServiceProvider.GetRequiredService<ICanonicalIngredientCatalogRepository>()
        );
        var styleRepo = Assert.IsType<BeerStyleReadRepository>(
            first.ServiceProvider.GetRequiredService<IBeerStyleReadRepository>()
        );

        Assert.Same(
            catalogQueries,
            first.ServiceProvider.GetRequiredService<ICanonicalIngredientCatalogQueries>()
        );
        Assert.Same(styleQueries, first.ServiceProvider.GetRequiredService<IBeerStyleQueries>());
        Assert.Same(
            catalogRepo,
            first.ServiceProvider.GetRequiredService<ICanonicalIngredientCatalogRepository>()
        );
        Assert.Same(
            styleRepo,
            first.ServiceProvider.GetRequiredService<IBeerStyleReadRepository>()
        );

        Assert.NotSame(
            catalogQueries,
            second.ServiceProvider.GetRequiredService<ICanonicalIngredientCatalogQueries>()
        );
        Assert.NotSame(
            styleQueries,
            second.ServiceProvider.GetRequiredService<IBeerStyleQueries>()
        );
        Assert.NotSame(
            catalogRepo,
            second.ServiceProvider.GetRequiredService<ICanonicalIngredientCatalogRepository>()
        );
        Assert.NotSame(
            styleRepo,
            second.ServiceProvider.GetRequiredService<IBeerStyleReadRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId => Guid.Parse("11111111-1111-1111-1111-111111111111");

        public bool CanMutateDomain => true;
    }
}
