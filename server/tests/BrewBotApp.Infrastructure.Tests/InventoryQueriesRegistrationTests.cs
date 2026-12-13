using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class InventoryQueriesRegistrationTests
{
    [Fact]
    public void AddBrewBotApplication_registers_query_but_requires_host_actor()
    {
        var services = new ServiceCollection().AddBrewBotApplication();
        services.AddSingleton<IInventoryRepository>(new ScopeInventoryRepository());
        services.AddSingleton<ICanonicalHierarchyRepository>(new EmptyHierarchyRepository());

        using var provider = services.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() =>
            provider.GetRequiredService<IInventoryQueries>()
        );
    }

    [Fact]
    public async Task Coexisting_scopes_keep_immutable_actors_scoped_handlers_and_repository_results_isolated()
    {
        using var host = CreateHost();
        using var scopeA = host.CreateScope();
        using var scopeB = host.CreateScope();
        var ownerA = scopeA.ServiceProvider.GetRequiredService<IApplicationActorContext>().UserId;
        var ownerB = scopeB.ServiceProvider.GetRequiredService<IApplicationActorContext>().UserId;
        Assert.NotEqual(ownerA, ownerB);

        var queryA = scopeA.ServiceProvider.GetRequiredService<IInventoryQueries>();
        var queryB = scopeB.ServiceProvider.GetRequiredService<IInventoryQueries>();
        Assert.Same(queryA, scopeA.ServiceProvider.GetRequiredService<IInventoryQueries>());
        Assert.Same(queryB, scopeB.ServiceProvider.GetRequiredService<IInventoryQueries>());
        Assert.NotSame(queryA, queryB);
        var repositoryA = scopeA.ServiceProvider.GetRequiredService<IInventoryRepository>();
        var repositoryB = scopeB.ServiceProvider.GetRequiredService<IInventoryRepository>();
        Assert.Same(repositoryA, scopeA.ServiceProvider.GetRequiredService<IInventoryRepository>());
        Assert.Same(repositoryB, scopeB.ServiceProvider.GetRequiredService<IInventoryRepository>());
        Assert.NotSame(repositoryA, repositoryB);

        var aHop = await queryA.GetDetailedAsync(new(Ingredients: [new("Hop", null)]));
        var bMalt = await queryB.GetDetailedAsync(new(Ingredients: [new("Malt", null)]));
        var aMalt = await queryA.GetDetailedAsync(new(Ingredients: [new("Malt", null)]));
        var bHop = await queryB.GetDetailedAsync(new(Ingredients: [new("Hop", null)]));

        Assert.All(
            new[] { aHop, aMalt },
            result => Assert.Equal(ownerA.ToString("N"), Assert.Single(result.Value!.Items).Name)
        );
        Assert.All(
            new[] { bMalt, bHop },
            result => Assert.Equal(ownerB.ToString("N"), Assert.Single(result.Value!.Items).Name)
        );
        Assert.Collection(
            ((ScopeInventoryRepository)repositoryA).Calls,
            call =>
            {
                Assert.Equal(ownerA, call.Owner);
                Assert.Equal("Hop", call.Filter.Ingredients![0].IngredientKind);
            },
            call =>
            {
                Assert.Equal(ownerA, call.Owner);
                Assert.Equal("Malt", call.Filter.Ingredients![0].IngredientKind);
            }
        );
        Assert.Collection(
            ((ScopeInventoryRepository)repositoryB).Calls,
            call =>
            {
                Assert.Equal(ownerB, call.Owner);
                Assert.Equal("Malt", call.Filter.Ingredients![0].IngredientKind);
            },
            call =>
            {
                Assert.Equal(ownerB, call.Owner);
                Assert.Equal("Hop", call.Filter.Ingredients![0].IngredientKind);
            }
        );
    }

    private static ServiceProvider CreateHost()
    {
        var services = new ServiceCollection().AddBrewBotApplication();
        services.AddScoped<IApplicationActorContext>(_ => new ImmutableActor(Guid.NewGuid()));
        services.AddScoped<IInventoryRepository>(_ => new ScopeInventoryRepository());
        services.AddSingleton<ICanonicalHierarchyRepository>(new EmptyHierarchyRepository());
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private sealed class ImmutableActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => true;
    }

    private class ScopeInventoryRepository : IInventoryRepository
    {
        public List<(Guid Owner, InventoryBalanceFilter Filter)> Calls { get; } = [];

        public Task<IReadOnlyList<InventoryIngredientBalance>> ListIngredientBalancesAsync(
            Guid ownerId,
            InventoryBalanceFilter filter,
            CancellationToken cancellationToken = default
        ) => Read(ownerId, filter);

        private Task<IReadOnlyList<InventoryIngredientBalance>> Read(
            Guid ownerId,
            InventoryBalanceFilter filter
        )
        {
            Calls.Add((ownerId, filter));
            return Task.FromResult<IReadOnlyList<InventoryIngredientBalance>>([
                new(
                    new IngredientIdentity(filter.Ingredients?[0].IngredientKind ?? "Other", null),
                    Guid.NewGuid(),
                    ownerId.ToString("N"),
                    "each",
                    1m,
                    1
                ),
            ]);
        }

        public Task<IReadOnlyList<InventoryPackageSummary>> ListPackagesAsync(
            Guid ownerId,
            InventoryPackageFilter filter,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<InventoryPackageDetails?> GetPackageAsync(
            Guid ownerId,
            Guid packageId,
            bool includeArchived = false,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<InventoryPackageHistoryPage?> GetPackageHistoryAsync(
            Guid ownerId,
            InventoryPackageHistoryQuery query,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<IReadOnlyList<InventoryReservationSnapshot>> ListActiveReservationsAsync(
            Guid ownerId,
            InventoryReservationFilter filter,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<int> CountPackagesAsync(
            Guid ownerId,
            InventoryPackageFilter filter,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<int> CountActiveReservationsAsync(
            Guid ownerId,
            InventoryReservationFilter filter,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }

    private sealed class EmptyHierarchyRepository : ICanonicalHierarchyRepository
    {
        public Task<IReadOnlyList<CanonicalHierarchyNode>> ListNodesAsync(
            IReadOnlyCollection<string> ingredientKinds,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IReadOnlyList<CanonicalHierarchyNode>>([]);
    }
}
