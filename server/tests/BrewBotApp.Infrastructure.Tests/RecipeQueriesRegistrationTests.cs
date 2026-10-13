using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.Recipes.Queries;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class RecipeQueriesRegistrationTests
{
    [Fact]
    public void AddBrewBotApplication_registers_query_but_requires_host_actor()
    {
        var services = new ServiceCollection().AddBrewBotApplication();
        services.AddScoped<IRecipeRepository, FakeRecipeRepository>();

        using var provider = services.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() =>
            provider.GetRequiredService<IRecipeQueries>()
        );
    }

    [Fact]
    public async Task AddBrewBotPersistence_registers_recipe_repository()
    {
        var services = new ServiceCollection();
        services.AddBrewBotPersistence("Host=localhost;Database=test;Username=test;Password=test");

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var repo = scope.ServiceProvider.GetRequiredService<IRecipeRepository>();
        Assert.IsType<RecipeRepository>(repo);
    }

    [Fact]
    public async Task Scoped_resolution_shares_uow_and_scoped_instances_across_services()
    {
        var services = new ServiceCollection()
            .AddBrewBotApplication()
            .AddBrewBotPersistence("Host=localhost;Database=test;Username=test;Password=test");

        services.AddScoped<IApplicationActorContext>(_ => new RegistrationActor(
            Guid.NewGuid(),
            canRead: true
        ));

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true }
        );

        await using var scopeA = provider.CreateAsyncScope();
        await using var scopeB = provider.CreateAsyncScope();

        var queriesA = scopeA.ServiceProvider.GetRequiredService<IRecipeQueries>();
        var repoA = scopeA.ServiceProvider.GetRequiredService<IRecipeRepository>();
        var uowA = scopeA.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var queriesA2 = scopeA.ServiceProvider.GetRequiredService<IRecipeQueries>();
        var repoA2 = scopeA.ServiceProvider.GetRequiredService<IRecipeRepository>();

        Assert.Same(queriesA, queriesA2);
        Assert.Same(repoA, repoA2);

        var queriesB = scopeB.ServiceProvider.GetRequiredService<IRecipeQueries>();
        var repoB = scopeB.ServiceProvider.GetRequiredService<IRecipeRepository>();
        var uowB = scopeB.ServiceProvider.GetRequiredService<IUnitOfWork>();

        Assert.NotSame(queriesA, queriesB);
        Assert.NotSame(repoA, repoB);
        Assert.NotSame(uowA, uowB);
    }

    private sealed class RegistrationActor(Guid userId, bool canRead) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool HasPermission(ApplicationPermission permission) =>
            permission == ApplicationPermission.RecipesRead && canRead;
    }

    private sealed class FakeRecipeRepository : IRecipeRepository
    {
        public Task<BrewBotApp.Application.Common.Queries.QueryResult<BrewBotApp.Application.Recipes.Models.Results.RecipePage>> ListRecipesAsync(
            Guid ownerId,
            BrewBotApp.Application.Recipes.Models.Queries.RecipeListQuery query,
            CancellationToken cancellationToken = default
        ) => throw new NotImplementedException();

        public Task<BrewBotApp.Application.Common.Queries.QueryResult<BrewBotApp.Application.Recipes.Models.Results.RecipeDetails>> GetVersionAsync(
            Guid ownerId,
            BrewBotApp.Application.Recipes.Models.Queries.RecipeVersionQuery query,
            CancellationToken cancellationToken = default
        ) => throw new NotImplementedException();
    }
}
