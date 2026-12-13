using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Reservations;
using BrewBotApp.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class InventoryPackageReservationRegistrationTests
{
    [Fact]
    public void AddBrewBotApplication_registers_package_and_reservation_queries_but_requires_host_actor()
    {
        var services = new ServiceCollection().AddBrewBotApplication();
        services.AddSingleton<IInventoryRepository>(new ScopePackageReservationRepository());

        using var provider = services.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() =>
            provider.GetRequiredService<IInventoryPackageQueries>()
        );
        Assert.Throws<InvalidOperationException>(() =>
            provider.GetRequiredService<IInventoryReservationQueries>()
        );
    }

    [Fact]
    public async Task Coexisting_scopes_keep_immutable_actors_scoped_handlers_and_owner_bound_results_isolated()
    {
        using var host = CreateHost();
        using var scopeA = host.CreateScope();
        using var scopeB = host.CreateScope();

        var ownerA = scopeA.ServiceProvider.GetRequiredService<IApplicationActorContext>().UserId;
        var ownerB = scopeB.ServiceProvider.GetRequiredService<IApplicationActorContext>().UserId;
        Assert.NotEqual(ownerA, ownerB);

        var packageQueryA = scopeA.ServiceProvider.GetRequiredService<IInventoryPackageQueries>();
        var packageQueryB = scopeB.ServiceProvider.GetRequiredService<IInventoryPackageQueries>();
        Assert.Same(
            packageQueryA,
            scopeA.ServiceProvider.GetRequiredService<IInventoryPackageQueries>()
        );
        Assert.Same(
            packageQueryB,
            scopeB.ServiceProvider.GetRequiredService<IInventoryPackageQueries>()
        );
        Assert.NotSame(packageQueryA, packageQueryB);

        var reservationQueryA =
            scopeA.ServiceProvider.GetRequiredService<IInventoryReservationQueries>();
        var reservationQueryB =
            scopeB.ServiceProvider.GetRequiredService<IInventoryReservationQueries>();
        Assert.Same(
            reservationQueryA,
            scopeA.ServiceProvider.GetRequiredService<IInventoryReservationQueries>()
        );
        Assert.Same(
            reservationQueryB,
            scopeB.ServiceProvider.GetRequiredService<IInventoryReservationQueries>()
        );
        Assert.NotSame(reservationQueryA, reservationQueryB);

        var repoA = (ScopePackageReservationRepository)
            scopeA.ServiceProvider.GetRequiredService<IInventoryRepository>();
        var repoB = (ScopePackageReservationRepository)
            scopeB.ServiceProvider.GetRequiredService<IInventoryRepository>();
        Assert.Same(repoA, scopeA.ServiceProvider.GetRequiredService<IInventoryRepository>());
        Assert.Same(repoB, scopeB.ServiceProvider.GetRequiredService<IInventoryRepository>());
        Assert.NotSame(repoA, repoB);

        // Package queries in scopeA
        var packageIdA = Guid.NewGuid();
        var packagesA = await packageQueryA.ListPackagesAsync(new InventoryPackageFilter());
        var cardA = await packageQueryA.GetPackageAsync(new InventoryPackageQuery(packageIdA));
        var historyA = await packageQueryA.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(packageIdA)
        );

        // Package queries in scopeB
        var packageIdB = Guid.NewGuid();
        var packagesB = await packageQueryB.ListPackagesAsync(new InventoryPackageFilter());
        var cardB = await packageQueryB.GetPackageAsync(new InventoryPackageQuery(packageIdB));
        var historyB = await packageQueryB.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(packageIdB)
        );

        // Reservation queries in scopeA and scopeB
        var resA = await reservationQueryA.ListActiveReservationsAsync(
            new InventoryReservationFilter()
        );
        var resB = await reservationQueryB.ListActiveReservationsAsync(
            new InventoryReservationFilter()
        );

        Assert.True(packagesA.IsSuccess);
        Assert.Equal(ownerA.ToString("N"), Assert.Single(packagesA.Value!.Items).OriginalName);
        Assert.True(cardA.IsSuccess);
        Assert.Equal(ownerA.ToString("N"), cardA.Value!.Package.OriginalName);
        Assert.True(historyA.IsSuccess);
        Assert.Equal(packageIdA, historyA.Value!.PackageId);
        Assert.Equal(ownerA.ToString("N"), Assert.Single(historyA.Value.Items).Reason);
        Assert.True(resA.IsSuccess);

        Assert.True(packagesB.IsSuccess);
        Assert.Equal(ownerB.ToString("N"), Assert.Single(packagesB.Value!.Items).OriginalName);
        Assert.True(cardB.IsSuccess);
        Assert.Equal(ownerB.ToString("N"), cardB.Value!.Package.OriginalName);
        Assert.True(historyB.IsSuccess);
        Assert.Equal(packageIdB, historyB.Value!.PackageId);
        Assert.Equal(ownerB.ToString("N"), Assert.Single(historyB.Value.Items).Reason);
        Assert.True(resB.IsSuccess);

        // Verify all repository calls from scopeA used ownerA
        Assert.NotEmpty(repoA.Calls);
        Assert.All(repoA.Calls, call => Assert.Equal(ownerA, call.Owner));

        // Verify all repository calls from scopeB used ownerB
        Assert.NotEmpty(repoB.Calls);
        Assert.All(repoB.Calls, call => Assert.Equal(ownerB, call.Owner));
    }

    private static ServiceProvider CreateHost()
    {
        var services = new ServiceCollection().AddBrewBotApplication();
        services.AddScoped<IApplicationActorContext>(_ => new ImmutableActor(Guid.NewGuid()));
        services.AddScoped<IInventoryRepository>(_ => new ScopePackageReservationRepository());
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private sealed class ImmutableActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => true;
    }

    private sealed class ScopePackageReservationRepository : IInventoryRepository
    {
        public List<(string Operation, Guid Owner)> Calls { get; } = [];

        public Task<int> CountPackagesAsync(
            Guid ownerId,
            InventoryPackageFilter filter,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((nameof(CountPackagesAsync), ownerId));
            return Task.FromResult(1);
        }

        public Task<IReadOnlyList<InventoryPackageSummary>> ListPackagesAsync(
            Guid ownerId,
            InventoryPackageFilter filter,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((nameof(ListPackagesAsync), ownerId));
            return Task.FromResult<IReadOnlyList<InventoryPackageSummary>>([
                new(
                    Guid.NewGuid(),
                    new IngredientIdentity("Hop", null),
                    null,
                    ownerId.ToString("N"),
                    10m,
                    "g",
                    "Sealed",
                    null,
                    null,
                    null,
                    DateTimeOffset.UtcNow,
                    null,
                    1
                ),
            ]);
        }

        public Task<InventoryPackageDetails?> GetPackageAsync(
            Guid ownerId,
            Guid packageId,
            bool includeArchived = false,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((nameof(GetPackageAsync), ownerId));
            return Task.FromResult<InventoryPackageDetails?>(
                new(
                    new(
                        packageId,
                        new IngredientIdentity("Hop", null),
                        null,
                        ownerId.ToString("N"),
                        10m,
                        "g",
                        "Sealed",
                        null,
                        null,
                        null,
                        DateTimeOffset.UtcNow,
                        null,
                        1
                    ),
                    10m,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    DateTimeOffset.UtcNow
                )
            );
        }

        public Task<InventoryPackageHistoryPage?> GetPackageHistoryAsync(
            Guid ownerId,
            InventoryPackageHistoryQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((nameof(GetPackageHistoryAsync), ownerId));
            return Task.FromResult<InventoryPackageHistoryPage?>(
                new(
                    query.PackageId,
                    "g",
                    [
                        new InventoryPackageMovement(
                            Guid.NewGuid(),
                            query.PackageId,
                            Guid.NewGuid(),
                            "Receipt",
                            10m,
                            "g",
                            ownerId.ToString("N"),
                            null,
                            DateTimeOffset.UtcNow,
                            null
                        ),
                    ],
                    query,
                    1,
                    false
                )
            );
        }

        public Task<int> CountActiveReservationsAsync(
            Guid ownerId,
            InventoryReservationFilter filter,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((nameof(CountActiveReservationsAsync), ownerId));
            return Task.FromResult(1);
        }

        public Task<IReadOnlyList<InventoryReservationSnapshot>> ListActiveReservationsAsync(
            Guid ownerId,
            InventoryReservationFilter filter,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((nameof(ListActiveReservationsAsync), ownerId));
            return Task.FromResult<IReadOnlyList<InventoryReservationSnapshot>>([
                new(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    new IngredientIdentity("Hop", null),
                    null,
                    10m,
                    "g",
                    0m,
                    10m,
                    null,
                    DateTimeOffset.UtcNow,
                    1
                ),
            ]);
        }

        public Task<IReadOnlyList<InventoryIngredientBalance>> ListIngredientBalancesAsync(
            Guid ownerId,
            InventoryBalanceFilter filter,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }
}
