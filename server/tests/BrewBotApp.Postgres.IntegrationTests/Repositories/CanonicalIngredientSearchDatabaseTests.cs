using System.Data.Common;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace BrewBotApp.Postgres.IntegrationTests.Repositories;

public sealed class CanonicalIngredientSearchDatabaseTests(
    OwnedPersistenceFixture fixture,
    ITestOutputHelper output
) : IClassFixture<OwnedPersistenceFixture>
{
    private sealed class CommandRecorder : DbCommandInterceptor
    {
        private readonly List<string> commands = [];
        private int writeCount;
        private int selectCount;

        public IReadOnlyList<string> Commands => this.commands;
        public int WriteCount => this.writeCount;
        public int SelectCount => this.selectCount;

        public void Reset()
        {
            this.commands.Clear();
            this.writeCount = 0;
            this.selectCount = 0;
        }

        private void Record(DbCommand command)
        {
            this.commands.Add(command.CommandText);
            if (
                command
                    .CommandText.TrimStart()
                    .StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
            )
            {
                Interlocked.Increment(ref this.selectCount);
            }
            else
            {
                Interlocked.Increment(ref this.writeCount);
            }
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result
        )
        {
            this.Record(command);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            this.Record(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result
        )
        {
            this.Record(command);
            return base.ScalarExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default
        )
        {
            this.Record(command);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result
        )
        {
            this.Record(command);
            return base.NonQueryExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            this.Record(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class TestActor(Guid userId, bool canonicalRead = true)
        : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool HasPermission(ApplicationPermission permission) =>
            permission switch
            {
                ApplicationPermission.CanonicalRead => canonicalRead,
                ApplicationPermission.InventoryRead => true,
                _ => false,
            };
    }

    private static void AssertSearchMetrics(CommandRecorder recorder, BrewBotDbContext context)
    {
        Assert.Equal(2, recorder.Commands.Count);
        Assert.Equal(2, recorder.SelectCount);
        Assert.Equal(0, recorder.WriteCount);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task Canonical_ingredient_search_executes_on_real_postgresql()
    {
        output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");

        var userRowA = new AppUserRow
        {
            Id = Guid.NewGuid(),
            DisplayName = "User A",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
        };
        var userRowB = new AppUserRow
        {
            Id = Guid.NewGuid(),
            DisplayName = "User B",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
        };

        var userA = userRowA.Id;
        var userB = userRowB.Id;

        // 1. Seed Canonical Ingredients
        var parentMalt = CreateNode("Malt", "Base Malt", null, ["Базовый солод"]);
        var childPilsner = CreateNode(
            "Malt",
            "Pilsner",
            parentMalt.Id,
            ["Пилснер", "Пильзнер", "Pilsen Malt"]
        );
        var childVienna = CreateNode("Malt", "Vienna", parentMalt.Id, ["Венский", "Vienna Malt"]);

        var inactiveParentHop = CreateNode(
            "Hop",
            "Noble Hops",
            null,
            ["Благородные хмели"],
            isActive: false
        );
        var activeSaaz = CreateNode(
            "Hop",
            "Saaz",
            inactiveParentHop.Id,
            ["Жатецкий", "Saazer", "SharedCollisionAlias"]
        );
        var inactiveHopCascade = CreateNode("Hop", "Cascade", null, ["Каскад"], isActive: false);

        var sharedAliasRow = CreateNode("Other", "SharedAliasRow", null, ["SharedCollisionAlias"]);

        var collisionNameTarget = CreateNode(
            "Adjunct",
            "CollisionNameTarget",
            null,
            ["SomeUniqueAlias"]
        );
        var aliasMatchesNameRow = CreateNode("Adjunct", "OtherRow", null, ["CollisionNameTarget"]);

        var duplicateAliasRow = CreateNode(
            "Yeast",
            "DuplicateAliasRow",
            null,
            ["DuplicateAliasRow", "SameAliasTwice", "SameAliasTwice"]
        );

        var specialCharRow = CreateNode(
            "WaterAddition",
            "Special_Char%Name!Test\\Quote'Drop;--",
            null,
            ["Special_%!_Alias'Literal"]
        );

        // Same-name siblings deterministically ordered by Id
        var siblingIdA = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var siblingIdB = Guid.Parse("20000000-0000-0000-0000-000000000002");
        var siblingA = CreateNode(
            "Malt",
            "SameNameSibling",
            null,
            ["SiblingAlias"],
            id: siblingIdA
        );
        var siblingB = CreateNode(
            "Malt",
            "SameNameSibling",
            null,
            ["SiblingAlias"],
            id: siblingIdB
        );

        // Inventory Packages for User A and User B
        var pkgStoredAdjunct = CreatePackage(
            userA,
            childPilsner.Id,
            100m,
            "Adjunct",
            "Stored Adjunct Pilsner"
        );
        var pkgSaazUserA = CreatePackage(userA, activeSaaz.Id, 50m, "Hop", "User A Saaz");
        var pkgForeignPilsnerUserB = CreatePackage(
            userB,
            childPilsner.Id,
            5000m,
            "Malt",
            "Foreign Pilsner"
        );

        await using (var seed = fixture.CreateRuntimeContext())
        {
            seed.AppUsers.AddRange(userRowA, userRowB);
            seed.CanonicalIngredients.AddRange(
                parentMalt,
                childPilsner,
                childVienna,
                inactiveParentHop,
                activeSaaz,
                inactiveHopCascade,
                sharedAliasRow,
                collisionNameTarget,
                aliasMatchesNameRow,
                duplicateAliasRow,
                specialCharRow,
                siblingA,
                siblingB
            );
            seed.InventoryItems.AddRange(pkgStoredAdjunct, pkgSaazUserA, pkgForeignPilsnerUserB);
            await seed.SaveChangesAsync();
        }

        var recorder = new CommandRecorder();
        await using var context = this.CreateContext(recorder);
        using var provider = CreateProvider(context);
        await using var scope = provider.CreateAsyncScope();
        var searchRepo =
            scope.ServiceProvider.GetRequiredService<ICanonicalIngredientSearchRepository>();
        var inventoryRepo = scope.ServiceProvider.GetRequiredService<IInventoryRepository>();

        var actorA = new TestActor(userA);
        var queries = new CanonicalIngredientQueries(searchRepo, actorA);
        var packageQueries = new InventoryPackageQueries(inventoryRepo, actorA);

        // 1. Direct Name and Cyrillic/Latin Case-Insensitive Matching
        recorder.Reset();
        var resDirectName = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Pilsner")
        );
        Assert.True(resDirectName.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, resDirectName.Value!.MatchStatus);
        Assert.Equal(1, resDirectName.Value.TotalRows);
        Assert.Equal(
            childPilsner.Id,
            Assert.Single(resDirectName.Value.Items).Ingredient.CanonicalIngredientId
        );

        // Cyrillic alias matching with mixed cases
        foreach (var text in new[] { "Пилснер", "пилснер", "ПИЛСНЕР", "ПиЛсНеР" })
        {
            recorder.Reset();
            var resCyrillic = await queries.SearchAsync(new CanonicalIngredientSearchQuery(text));
            Assert.True(resCyrillic.IsSuccess);
            AssertSearchMetrics(recorder, context);
            Assert.Equal(CanonicalIngredientMatchStatus.Unique, resCyrillic.Value!.MatchStatus);
            Assert.Equal(
                childPilsner.Id,
                Assert.Single(resCyrillic.Value.Items).Ingredient.CanonicalIngredientId
            );
        }

        // Latin alias matching with upper/lowercase
        foreach (var text in new[] { "pilsen malt", "PILSEN MALT", "Pilsen Malt" })
        {
            recorder.Reset();
            var resLatinAlias = await queries.SearchAsync(new CanonicalIngredientSearchQuery(text));
            Assert.True(resLatinAlias.IsSuccess);
            AssertSearchMetrics(recorder, context);
            Assert.Equal(CanonicalIngredientMatchStatus.Unique, resLatinAlias.Value!.MatchStatus);
            Assert.Equal(
                childPilsner.Id,
                Assert.Single(resLatinAlias.Value.Items).Ingredient.CanonicalIngredientId
            );
        }

        // Exact-not-prefix matching: "Pils" does not match "Pilsner"
        recorder.Reset();
        var resPrefix = await queries.SearchAsync(new CanonicalIngredientSearchQuery("Pils"));
        Assert.True(resPrefix.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.NoMatch, resPrefix.Value!.MatchStatus);
        Assert.Equal(0, resPrefix.Value.TotalRows);
        Assert.Empty(resPrefix.Value.Items);

        // 2. Collisions and Ambiguity (No arbitrary winner)
        // Two rows sharing an alias: activeSaaz (Hop) and sharedAliasRow (Other)
        recorder.Reset();
        var resSharedAlias = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("SharedCollisionAlias", Limit: 1)
        );
        Assert.True(resSharedAlias.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.Ambiguous, resSharedAlias.Value!.MatchStatus);
        Assert.Equal(2, resSharedAlias.Value.TotalRows);
        Assert.Single(resSharedAlias.Value.Items);
        Assert.True(resSharedAlias.Value.HasMore);

        // Name collision with another row's alias
        recorder.Reset();
        var resNameAliasCollision = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("CollisionNameTarget")
        );
        Assert.True(resNameAliasCollision.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(
            CanonicalIngredientMatchStatus.Ambiguous,
            resNameAliasCollision.Value!.MatchStatus
        );
        Assert.Equal(2, resNameAliasCollision.Value.TotalRows);
        Assert.Equal(2, resNameAliasCollision.Value.Items.Count);
        Assert.Contains(
            resNameAliasCollision.Value.Items,
            x => x.Ingredient.CanonicalIngredientId == collisionNameTarget.Id
        );
        Assert.Contains(
            resNameAliasCollision.Value.Items,
            x => x.Ingredient.CanonicalIngredientId == aliasMatchesNameRow.Id
        );

        // Duplicate name/aliases on the same row does not produce duplicate candidates
        recorder.Reset();
        var resDuplicateAlias = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("DuplicateAliasRow")
        );
        Assert.True(resDuplicateAlias.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, resDuplicateAlias.Value!.MatchStatus);
        Assert.Equal(1, resDuplicateAlias.Value.TotalRows);
        Assert.Equal(
            duplicateAliasRow.Id,
            Assert.Single(resDuplicateAlias.Value.Items).Ingredient.CanonicalIngredientId
        );

        recorder.Reset();
        var resDuplicateAliasText = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("SameAliasTwice")
        );
        Assert.True(resDuplicateAliasText.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(
            CanonicalIngredientMatchStatus.Unique,
            resDuplicateAliasText.Value!.MatchStatus
        );
        Assert.Equal(1, resDuplicateAliasText.Value.TotalRows);
        Assert.Equal(
            duplicateAliasRow.Id,
            Assert.Single(resDuplicateAliasText.Value.Items).Ingredient.CanonicalIngredientId
        );

        // 3. Inactive Matching
        recorder.Reset();
        var resInactiveDefault = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Cascade", IncludeInactive: false)
        );
        Assert.True(resInactiveDefault.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.NoMatch, resInactiveDefault.Value!.MatchStatus);
        Assert.Equal(0, resInactiveDefault.Value.TotalRows);
        Assert.Empty(resInactiveDefault.Value.Items);

        recorder.Reset();
        var resInactiveIncluded = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Cascade", IncludeInactive: true)
        );
        Assert.True(resInactiveIncluded.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, resInactiveIncluded.Value!.MatchStatus);
        Assert.Equal(1, resInactiveIncluded.Value.TotalRows);
        var inactiveCandidate = Assert.Single(resInactiveIncluded.Value.Items);
        Assert.Equal(inactiveHopCascade.Id, inactiveCandidate.Ingredient.CanonicalIngredientId);
        Assert.False(inactiveCandidate.IsActive);

        // 4. Selections Filtering (OR-of-AND, text matching enclosing)
        // Text Pilsner with wrong kind Hop -> 0
        recorder.Reset();
        var resWrongKind = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Pilsner", Ingredients: [new("Hop", null)])
        );
        Assert.True(resWrongKind.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.NoMatch, resWrongKind.Value!.MatchStatus);
        Assert.Equal(0, resWrongKind.Value.TotalRows);

        // Text Pilsner with correct kind Malt -> 1
        recorder.Reset();
        var resCorrectKind = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Pilsner", Ingredients: [new("Malt", null)])
        );
        Assert.True(resCorrectKind.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, resCorrectKind.Value!.MatchStatus);
        Assert.Equal(1, resCorrectKind.Value.TotalRows);

        // Text Pilsner with OR [Hop, Malt] -> only Pilsner is returned (Hop cannot bypass text match)
        recorder.Reset();
        var resOrBranches = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery(
                "Pilsner",
                Ingredients: [new("Hop", null), new("Malt", null)]
            )
        );
        Assert.True(resOrBranches.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, resOrBranches.Value!.MatchStatus);
        Assert.Equal(
            childPilsner.Id,
            Assert.Single(resOrBranches.Value.Items).Ingredient.CanonicalIngredientId
        );

        // Within-pair mismatch (Hop with pilsnerId)
        recorder.Reset();
        var resPairMismatch = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery(
                "Pilsner",
                Ingredients: [new("Hop", childPilsner.Id)]
            )
        );
        Assert.True(resPairMismatch.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.NoMatch, resPairMismatch.Value!.MatchStatus);

        // Duplicate and overlapping selections
        recorder.Reset();
        var resOverlap = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery(
                "Pilsner",
                Ingredients:
                [
                    new("Malt", null),
                    new(null, childPilsner.Id),
                    new("Malt", childPilsner.Id),
                ]
            )
        );
        Assert.True(resOverlap.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, resOverlap.Value!.MatchStatus);
        Assert.Equal(1, resOverlap.Value.TotalRows);
        Assert.Equal(
            childPilsner.Id,
            Assert.Single(resOverlap.Value.Items).Ingredient.CanonicalIngredientId
        );

        // Exact ID without descendants: querying parentId does not match child
        recorder.Reset();
        var resParentIdOnly = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Pilsner", Ingredients: [new(null, parentMalt.Id)])
        );
        Assert.True(resParentIdOnly.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.NoMatch, resParentIdOnly.Value!.MatchStatus);
        Assert.Equal(0, resParentIdOnly.Value.TotalRows);

        // 5. Punctuation and Literal Escaping
        recorder.Reset();
        var resSpecialName = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Special_Char%Name!Test\\Quote'Drop;--")
        );
        Assert.True(resSpecialName.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, resSpecialName.Value!.MatchStatus);
        Assert.Equal(
            specialCharRow.Id,
            Assert.Single(resSpecialName.Value.Items).Ingredient.CanonicalIngredientId
        );

        recorder.Reset();
        var resSpecialAlias = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Special_%!_Alias'Literal")
        );
        Assert.True(resSpecialAlias.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, resSpecialAlias.Value!.MatchStatus);
        Assert.Equal(
            specialCharRow.Id,
            Assert.Single(resSpecialAlias.Value.Items).Ingredient.CanonicalIngredientId
        );

        // Partial wildcard like "Special_%" does NOT match because % and _ are escaped literals
        recorder.Reset();
        var resWildcard = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Special_%")
        );
        Assert.True(resWildcard.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(CanonicalIngredientMatchStatus.NoMatch, resWildcard.Value!.MatchStatus);
        Assert.Equal(0, resWildcard.Value.TotalRows);

        // 6. Paging with Same-Name Siblings
        recorder.Reset();
        var page1 = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("SameNameSibling", Offset: 0, Limit: 1)
        );
        Assert.True(page1.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(2, page1.Value!.TotalRows);
        Assert.True(page1.Value.HasMore);
        Assert.Equal(siblingIdA, Assert.Single(page1.Value.Items).Ingredient.CanonicalIngredientId);

        recorder.Reset();
        var page2 = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("SameNameSibling", Offset: 1, Limit: 1)
        );
        Assert.True(page2.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(2, page2.Value!.TotalRows);
        Assert.False(page2.Value.HasMore);
        Assert.Equal(siblingIdB, Assert.Single(page2.Value.Items).Ingredient.CanonicalIngredientId);

        // Assert no overlap
        Assert.Empty(
            page1
                .Value.Items.Select(x => x.Ingredient.CanonicalIngredientId)
                .Intersect(page2.Value.Items.Select(x => x.Ingredient.CanonicalIngredientId))
        );

        // Beyond-end paging
        recorder.Reset();
        var pageBeyond = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("SameNameSibling", Offset: 2, Limit: 1)
        );
        Assert.True(pageBeyond.IsSuccess);
        AssertSearchMetrics(recorder, context);
        Assert.Equal(2, pageBeyond.Value!.TotalRows);
        Assert.False(pageBeyond.Value.HasMore);
        Assert.Empty(pageBeyond.Value.Items);

        // 7. Parent Context
        // Root ingredient has null parent
        var rootCandidate = Assert.Single(
            (await queries.SearchAsync(new CanonicalIngredientSearchQuery("Base Malt")))
                .Value!
                .Items
        );
        Assert.Null(rootCandidate.ParentIngredient);
        Assert.Null(rootCandidate.ParentName);

        // Child ingredient has parent context projected
        var pilsnerCandidate = Assert.Single(
            (await queries.SearchAsync(new CanonicalIngredientSearchQuery("Pilsner"))).Value!.Items
        );
        Assert.NotNull(pilsnerCandidate.ParentIngredient);
        Assert.Equal(parentMalt.Id, pilsnerCandidate.ParentIngredient.CanonicalIngredientId);
        Assert.Equal("Malt", pilsnerCandidate.ParentIngredient.IngredientKind);
        Assert.Equal("Base Malt", pilsnerCandidate.ParentName);

        // Active child with inactive parent has parent context projected
        var saazCandidate = Assert.Single(
            (await queries.SearchAsync(new CanonicalIngredientSearchQuery("Saaz"))).Value!.Items
        );
        Assert.NotNull(saazCandidate.ParentIngredient);
        Assert.Equal(inactiveParentHop.Id, saazCandidate.ParentIngredient.CanonicalIngredientId);
        Assert.Equal("Hop", saazCandidate.ParentIngredient.IngredientKind);
        Assert.Equal("Noble Hops", saazCandidate.ParentName);

        // 8. Application-to-Stock Scenario (Integration with Package Queries)
        // User A resolves alias "Пилснер"
        var resolvedPilsner = (
            await queries.SearchAsync(new CanonicalIngredientSearchQuery("Пилснер"))
        ).Value!;
        var candidateIdentity = Assert.Single(resolvedPilsner.Items).Ingredient;
        Assert.Equal(childPilsner.Id, candidateIdentity.CanonicalIngredientId);

        // User A queries packages with ID-only selection (IngredientKind = null):
        // includes pkgStoredAdjunct (stored kind Adjunct), excludes foreign User B stock!
        var idOnlySelection = candidateIdentity with
        {
            IngredientKind = null,
        };
        var packagesIdOnly = await packageQueries.ListPackagesAsync(
            new InventoryPackageFilter(Ingredients: [idOnlySelection])
        );
        Assert.True(packagesIdOnly.IsSuccess);
        Assert.Equal(1, packagesIdOnly.Value!.TotalRows);
        var pkgResult = Assert.Single(packagesIdOnly.Value.Items);
        Assert.Equal(pkgStoredAdjunct.Id, pkgResult.Id);
        Assert.Equal("Stored Adjunct Pilsner", pkgResult.OriginalName);
        Assert.Equal("Adjunct", pkgResult.Ingredient.IngredientKind);
        Assert.DoesNotContain(packagesIdOnly.Value.Items, x => x.Id == pkgForeignPilsnerUserB.Id);

        // User A queries packages with explicit kind Malt:
        // filters out pkgStoredAdjunct because stored package kind is Adjunct!
        var packagesKindConstrained = await packageQueries.ListPackagesAsync(
            new InventoryPackageFilter(Ingredients: [candidateIdentity])
        );
        Assert.True(packagesKindConstrained.IsSuccess);
        Assert.Equal(0, packagesKindConstrained.Value!.TotalRows);
        Assert.Empty(packagesKindConstrained.Value.Items);

        // 9. Direct Repository Input Validation and Pre-cancellation
        await Assert.ThrowsAsync<ArgumentNullException>(() => searchRepo.CountMatchesAsync(null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() => searchRepo.ListMatchesAsync(null!));

        // Untrimmed text
        await Assert.ThrowsAsync<ArgumentException>(() =>
            searchRepo.CountMatchesAsync(new CanonicalIngredientSearchQuery(" Pilsner "))
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            searchRepo.ListMatchesAsync(new CanonicalIngredientSearchQuery(" Pilsner "))
        );

        // Empty text
        await Assert.ThrowsAsync<ArgumentException>(() =>
            searchRepo.CountMatchesAsync(new CanonicalIngredientSearchQuery(""))
        );

        // Negative offset / invalid limit
        await Assert.ThrowsAsync<ArgumentException>(() =>
            searchRepo.CountMatchesAsync(new CanonicalIngredientSearchQuery("Pilsner", Offset: -1))
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            searchRepo.CountMatchesAsync(new CanonicalIngredientSearchQuery("Pilsner", Limit: 0))
        );

        // Invalid ingredients
        await Assert.ThrowsAsync<ArgumentException>(() =>
            searchRepo.CountMatchesAsync(
                new CanonicalIngredientSearchQuery("Pilsner", Ingredients: [new(null, null)])
            )
        );

        // Pre-cancellation throws before SQL
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            searchRepo.CountMatchesAsync(new CanonicalIngredientSearchQuery("Pilsner"), cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            searchRepo.ListMatchesAsync(new CanonicalIngredientSearchQuery("Pilsner"), cts.Token)
        );
    }

    private BrewBotDbContext CreateContext(CommandRecorder recorder) =>
        new(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql(fixture.Lease.RuntimeDataSource)
                .AddInterceptors(recorder)
                .Options
        );

    private static ServiceProvider CreateProvider(BrewBotDbContext context)
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IUnitOfWork>(sp => new EfUnitOfWork(context, TimeProvider.System, sp));
        services.AddScoped<
            ICanonicalIngredientSearchRepository,
            CanonicalIngredientSearchRepository
        >();
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    private static CanonicalIngredientRow CreateNode(
        string kind,
        string name,
        Guid? parentId,
        string[] aliases,
        bool isActive = true,
        Guid? id = null
    ) =>
        new()
        {
            Id = id ?? Guid.NewGuid(),
            ParentId = parentId,
            Kind = kind,
            Name = name,
            CanonicalKey = $"canonical.search.{Guid.NewGuid():N}",
            Aliases = aliases,
            IsActive = isActive,
            DefaultStockMode = "Tracked",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
        };

    private static InventoryItemRow CreatePackage(
        Guid ownerId,
        Guid? canonicalId,
        decimal amount,
        string rawKind,
        string name
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            CanonicalIngredientId = canonicalId,
            OriginalName = name,
            InitialAmount = amount > 0m ? amount : 1m,
            InitialUnit = "g",
            CurrentAmount = amount,
            IngredientKind = rawKind,
            PackageState = "Sealed",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
        };
}
