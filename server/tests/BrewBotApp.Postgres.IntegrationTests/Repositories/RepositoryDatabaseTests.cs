using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using BrewBotApp.TestSupport.Fixtures;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BrewBotApp.Postgres.IntegrationTests.Repositories;

public sealed class RepositoryDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static CanonicalIngredientRow CreateIngredient(Guid id, string key, string name)
    {
        var now = DateTimeOffset.UtcNow;
        return new CanonicalIngredientRow
        {
            Id = id,
            CanonicalKey = key,
            Kind = "Malt",
            Name = name,
            Aliases = [],
            DefaultStockMode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    private static AppUserRow CreateUser(Guid id, string name) => new()
    {
        Id = id,
        DisplayName = name,
        IsAdmin = false,
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow,
        ConcurrencyVersion = 1
    };

    [Fact]
    public async Task ListAsync_and_FindAsync_ordered_projected_pagination_translates_and_leaves_no_entities_tracked()
    {
        var runPrefix = $"rep02.list.{Guid.NewGuid():N}";
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var id3 = Guid.NewGuid();
        var id4 = Guid.NewGuid();
        var ids = new[] { id1, id2, id3, id4 };

        var row1 = CreateIngredient(id1, $"{runPrefix}.alpha", "Alpha Malt");
        var row2 = CreateIngredient(id2, $"{runPrefix}.beta", "Beta Malt");
        var row3 = CreateIngredient(id3, $"{runPrefix}.delta", "Delta Malt");
        var row4 = CreateIngredient(id4, $"{runPrefix}.gamma", "Gamma Malt");

        // Seed rows to PostgreSQL
        await using (var seedContext = fixture.CreateRuntimeContext())
        {
            seedContext.CanonicalIngredients.AddRange(row1, row2, row3, row4);
            await seedContext.SaveChangesAsync();
        }

        await using var context = fixture.CreateRuntimeContext();
        await using var uow = new EfUnitOfWork(context, TimeProvider.System);
        IRepository<CanonicalIngredientRow> repository = new Repository<CanonicalIngredientRow>(uow);

        // 1. ListAsync with filter, projection, order, pagination
        // Alphabetical: Alpha Malt (id1), Beta Malt (id2), Delta Malt (id3), Gamma Malt (id4)
        // Skip 1, Take 2 -> Beta Malt (id2), Delta Malt (id3)
        var pagedResults = await repository.ListAsync(
            x => ids.Contains(x.Id) && x.Kind == "Malt",
            x => new { x.Id, x.Name },
            q => q.OrderBy(x => x.Name).ThenBy(x => x.Id),
            offset: 1, limit: 2);

        Assert.Equal(2, pagedResults.Count);
        Assert.Equal(id2, pagedResults[0].Id);
        Assert.Equal("Beta Malt", pagedResults[0].Name);
        Assert.Equal(id3, pagedResults[1].Id);
        Assert.Equal("Delta Malt", pagedResults[1].Name);

        // 2. Empty results when predicate matches nothing
        var emptyResults = await repository.ListAsync(
            x => ids.Contains(x.Id) && x.Kind == "NonExistentKind",
            x => new { x.Id, x.Name },
            q => q.OrderBy(x => x.Name).ThenBy(x => x.Id),
            offset: 0, limit: 10);

        Assert.Empty(emptyResults);

        // 3. FindAsync projected match
        var found = await repository.FindAsync(
            x => x.Id == id1,
            x => new { x.Id, x.Name });

        Assert.NotNull(found);
        Assert.Equal(id1, found.Id);
        Assert.Equal("Alpha Malt", found.Name);

        // 4. FindAsync no match returns null
        var notFound = await repository.FindAsync(
            x => x.Id == Guid.NewGuid(),
            x => new { x.Id, x.Name });

        Assert.Null(notFound);

        // 5. AnyAsync
        Assert.True(await repository.AnyAsync(x => x.Id == id1));
        Assert.False(await repository.AnyAsync(x => x.Id == Guid.NewGuid()));

        // 6. CountAsync
        Assert.Equal(4, await repository.CountAsync(x => ids.Contains(x.Id)));
        Assert.Equal(0, await repository.CountAsync(x => ids.Contains(x.Id) && x.Kind == "NonExistentKind"));

        // 7. Verify no entities are tracked in DbContext change tracker by read queries
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task GetForUpdateAsync_tracks_entity_and_property_edit_persists_only_through_shared_uow()
    {
        var runPrefix = $"rep02.update.{Guid.NewGuid():N}";
        var id = Guid.NewGuid();
        var row = CreateIngredient(id, $"{runPrefix}.item", "Original Malt");

        await using (var seedContext = fixture.CreateRuntimeContext())
        {
            seedContext.CanonicalIngredients.Add(row);
            await seedContext.SaveChangesAsync();
        }

        await using var context = fixture.CreateRuntimeContext();
        await using var uow = new EfUnitOfWork(context, TimeProvider.System);
        IRepository<CanonicalIngredientRow> repository = new Repository<CanonicalIngredientRow>(uow);

        // GetForUpdateAsync retrieves entity and attaches it for tracking
        var trackedEntity = await repository.GetForUpdateAsync(x => x.Id == id);

        Assert.NotNull(trackedEntity);
        Assert.Equal("Original Malt", trackedEntity.Name);
        Assert.Equal(EntityState.Unchanged, context.Entry(trackedEntity).State);

        // Modify property
        trackedEntity.Name = "Modified Malt";
        Assert.Equal(EntityState.Modified, context.Entry(trackedEntity).State);

        // Verify fresh context still sees original name before save
        await using (var freshBeforeSave = fixture.CreateRuntimeContext())
        {
            var currentName = await freshBeforeSave.CanonicalIngredients
                .Where(x => x.Id == id)
                .Select(x => x.Name)
                .SingleAsync();
            Assert.Equal("Original Malt", currentName);
        }

        // Save changes via shared UoW
        await uow.SaveChangesAsync();

        // Fresh context now sees modified name
        await using (var freshAfterSave = fixture.CreateRuntimeContext())
        {
            var updatedName = await freshAfterSave.CanonicalIngredients
                .Where(x => x.Id == id)
                .Select(x => x.Name)
                .SingleAsync();
            Assert.Equal("Modified Malt", updatedName);
        }
    }

    [Fact]
    public async Task Scoped_DI_resolves_generic_repositories_and_shared_uow_persisting_both()
    {
        await using var connection = fixture.Lease.RuntimeDataSource.CreateConnection();
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(connection.ConnectionString);
        Assert.Equal(fixture.Lease.RoleName, builder.Username);

        var services = new ServiceCollection();
        services.AddBrewBotPersistence(connection.ConnectionString);
        // Reuse the fixture-owned data source; its public connection string omits the password.
        services.AddDbContext<BrewBotDbContext>(options => options.UseNpgsql(fixture.Lease.RuntimeDataSource));
        await using var provider = services.BuildServiceProvider();

        var runPrefix = $"rep02.di.{Guid.NewGuid():N}";
        var ingredientId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var ingredient = CreateIngredient(ingredientId, $"{runPrefix}.ing", "DI Ingredient");
        var user = CreateUser(userId, "DI User");

        await using (var scope = provider.CreateAsyncScope())
        {
            var ingredientRepo = scope.ServiceProvider.GetRequiredService<IRepository<CanonicalIngredientRow>>();
            var userRepo = scope.ServiceProvider.GetRequiredService<IRepository<AppUserRow>>();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            // Assert repeated interface resolution returns the same scoped instance
            Assert.Same(ingredientRepo, scope.ServiceProvider.GetRequiredService<IRepository<CanonicalIngredientRow>>());
            Assert.Same(userRepo, scope.ServiceProvider.GetRequiredService<IRepository<AppUserRow>>());
            Assert.Same(uow, scope.ServiceProvider.GetRequiredService<IUnitOfWork>());

            ingredientRepo.Add(ingredient);
            userRepo.Add(user);

            // Fresh context sees neither before SaveChanges
            await using (var beforeSave = fixture.CreateRuntimeContext())
            {
                Assert.False(await beforeSave.CanonicalIngredients.AnyAsync(x => x.Id == ingredientId));
                Assert.False(await beforeSave.AppUsers.AnyAsync(x => x.Id == userId));
            }

            // Save via shared UoW
            await uow.SaveChangesAsync();
        }

        // Fresh context sees both after save
        await using (var afterSave = fixture.CreateRuntimeContext())
        {
            Assert.True(await afterSave.CanonicalIngredients.AnyAsync(x => x.Id == ingredientId));
            Assert.True(await afterSave.AppUsers.AnyAsync(x => x.Id == userId));
        }
    }
}
