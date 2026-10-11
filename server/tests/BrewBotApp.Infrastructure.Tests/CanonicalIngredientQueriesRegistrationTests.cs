using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class CanonicalIngredientQueriesRegistrationTests
{
    [Fact]
    public void AddBrewBotApplication_registers_query_but_requires_host_actor()
    {
        var services = new ServiceCollection().AddBrewBotApplication();
        services.AddScoped<ICanonicalIngredientSearchRepository, FakeScopeSearchRepository>();

        using var provider = services.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() =>
            provider.GetRequiredService<ICanonicalIngredientQueries>()
        );
    }

    [Fact]
    public async Task AddBrewBotPersistence_registers_search_repository()
    {
        var services = new ServiceCollection();
        services.AddBrewBotPersistence("Host=localhost;Database=test;Username=test;Password=test");

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var repo = scope.ServiceProvider.GetRequiredService<ICanonicalIngredientSearchRepository>();
        Assert.IsType<CanonicalIngredientSearchRepository>(repo);
    }

    [Fact]
    public async Task Coexisting_scopes_keep_immutable_actors_scoped_handlers_and_instances_isolated()
    {
        var services = new ServiceCollection().AddBrewBotApplication();
        services.AddScoped<IApplicationActorContext>(_ => new RegistrationActor(
            Guid.NewGuid(),
            canRead: true
        ));
        services.AddScoped<ICanonicalIngredientSearchRepository, FakeScopeSearchRepository>();

        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true }
        );

        using var scopeA = provider.CreateScope();
        using var scopeB = provider.CreateScope();

        var actorA = scopeA.ServiceProvider.GetRequiredService<IApplicationActorContext>();
        var actorB = scopeB.ServiceProvider.GetRequiredService<IApplicationActorContext>();
        Assert.NotEqual(actorA.UserId, actorB.UserId);

        var queryA = scopeA.ServiceProvider.GetRequiredService<ICanonicalIngredientQueries>();
        var queryB = scopeB.ServiceProvider.GetRequiredService<ICanonicalIngredientQueries>();

        Assert.Same(
            queryA,
            scopeA.ServiceProvider.GetRequiredService<ICanonicalIngredientQueries>()
        );
        Assert.Same(
            queryB,
            scopeB.ServiceProvider.GetRequiredService<ICanonicalIngredientQueries>()
        );
        Assert.NotSame(queryA, queryB);

        var repoA =
            scopeA.ServiceProvider.GetRequiredService<ICanonicalIngredientSearchRepository>();
        var repoB =
            scopeB.ServiceProvider.GetRequiredService<ICanonicalIngredientSearchRepository>();
        Assert.Same(
            repoA,
            scopeA.ServiceProvider.GetRequiredService<ICanonicalIngredientSearchRepository>()
        );
        Assert.Same(
            repoB,
            scopeB.ServiceProvider.GetRequiredService<ICanonicalIngredientSearchRepository>()
        );
        Assert.NotSame(repoA, repoB);

        var resultA = await queryA.SearchAsync(new CanonicalIngredientSearchQuery("Pilsner"));
        Assert.True(resultA.IsSuccess);
    }

    [Fact]
    public async Task Registration_does_not_grant_unintended_permission()
    {
        var services = new ServiceCollection().AddBrewBotApplication();
        services.AddScoped<IApplicationActorContext>(_ => new RegistrationActor(
            Guid.NewGuid(),
            canRead: false
        ));
        services.AddScoped<ICanonicalIngredientSearchRepository, FakeScopeSearchRepository>();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var query = scope.ServiceProvider.GetRequiredService<ICanonicalIngredientQueries>();
        var result = await query.SearchAsync(new CanonicalIngredientSearchQuery("Pilsner"));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.PermissionDenied, result.Error!.Kind);
    }

    private sealed class RegistrationActor(Guid userId, bool canRead) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool HasPermission(ApplicationPermission permission) =>
            canRead && permission == ApplicationPermission.CanonicalRead;
    }

    private sealed class FakeScopeSearchRepository : ICanonicalIngredientSearchRepository
    {
        public Task<int> CountMatchesAsync(
            CanonicalIngredientSearchQuery query,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(0);

        public Task<
            IReadOnlyList<Application.Canonical.Models.Results.CanonicalIngredientCandidate>
        > ListMatchesAsync(
            CanonicalIngredientSearchQuery query,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult<
                IReadOnlyList<Application.Canonical.Models.Results.CanonicalIngredientCandidate>
            >([]);
    }
}
