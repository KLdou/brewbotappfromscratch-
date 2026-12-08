using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class CanonicalIngredientCatalogRepositoryTests
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Boundary_guards_reject_null_uow_cancelled_empty_id_and_invalid_browse_bounds()
    {
        Assert.Throws<ArgumentNullException>(() => new CanonicalIngredientCatalogRepository(null!));

        var uow = new RepositoryTestUnitOfWork();
        var repo = new CanonicalIngredientCatalogRepository(uow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetDetailsAsync(Guid.NewGuid(), false, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.BrowseAsync(new CanonicalIngredientBrowseQuery(), cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() => repo.GetDetailsAsync(Guid.Empty, false));
        await Assert.ThrowsAsync<ArgumentNullException>(() => repo.BrowseAsync(null!));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.BrowseAsync(new CanonicalIngredientBrowseQuery(Offset: -1))
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.BrowseAsync(new CanonicalIngredientBrowseQuery(Limit: 0))
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.BrowseAsync(new CanonicalIngredientBrowseQuery(Limit: 201))
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.BrowseAsync(new CanonicalIngredientBrowseQuery(ParentId: Guid.Empty))
        );
    }

    [Fact]
    public async Task GetDetailsAsync_builds_hierarchy_preserves_inactive_ancestor_handles_root_cross_kind_cycles_and_aliases()
    {
        var rootId = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var inactiveGroupId = Guid.Parse("10000000-0000-0000-0000-000000000002");
        var leafId = Guid.Parse("10000000-0000-0000-0000-000000000003");
        var activeChildId = Guid.Parse("10000000-0000-0000-0000-000000000004");
        var inactiveChildId = Guid.Parse("10000000-0000-0000-0000-000000000005");
        var cycleAId = Guid.Parse("10000000-0000-0000-0000-000000000006");
        var cycleBId = Guid.Parse("10000000-0000-0000-0000-000000000007");
        var selfCycleId = Guid.Parse("10000000-0000-0000-0000-000000000008");
        var crossKindRootId = Guid.Parse("10000000-0000-0000-0000-000000000009");
        var crossKindChildId = Guid.Parse("10000000-0000-0000-0000-00000000000a");

        var leafRow = Row(leafId, "hop.saaz", "Hop", "Saaz", inactiveGroupId, true);
        leafRow.Aliases = ["Saazer"];
        var nullAliasesRoot = Row(rootId, "hop.root", "Hop", "All Hops", null, true);
        nullAliasesRoot.Aliases = null!;

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            nullAliasesRoot,
            Row(inactiveGroupId, "hop.noble", "Hop", "Noble Hops", rootId, false),
            leafRow,
            Row(activeChildId, "hop.saaz.pellets", "Hop", "Saaz Pellets", leafId, true),
            Row(inactiveChildId, "hop.saaz.old", "Hop", "Saaz Plugs", leafId, false),
            Row(cycleAId, "hop.cycle.a", "Hop", "Cycle A", cycleBId, true),
            Row(cycleBId, "hop.cycle.b", "Hop", "Cycle B", cycleAId, true),
            Row(selfCycleId, "hop.self", "Hop", "Self Cycle", selfCycleId, true),
            Row(crossKindRootId, "malt.parent", "Malt", "Cross-Kind Parent", null, true),
            Row(crossKindChildId, "hop.cross", "Hop", "Cross-Kind Child", crossKindRootId, true),
        ]);

        var repo = new CanonicalIngredientCatalogRepository(uow);

        // Inactive target hidden by default, visible with IncludeInactive = true
        Assert.Null(await repo.GetDetailsAsync(inactiveGroupId, includeInactive: false));
        Assert.NotNull(await repo.GetDetailsAsync(inactiveGroupId, includeInactive: true));

        // Root node (ParentId == null) queries direct children only, handles null Aliases safely
        var rootActive = await repo.GetDetailsAsync(rootId, includeInactive: false);
        Assert.NotNull(rootActive);
        Assert.Null(rootActive.Parent);
        Assert.Empty(rootActive.Ancestors);
        Assert.Empty(rootActive.Children);
        Assert.Empty(rootActive.Aliases);
        Assert.False(rootActive.Aliases is string[]);

        var rootWithInactive = await repo.GetDetailsAsync(rootId, includeInactive: true);
        Assert.Equal(
            new[] { inactiveGroupId },
            rootWithInactive!.Children.Select(x => x.CanonicalIngredientId).ToArray()
        );

        // Active leaf preserves inactive ancestor chain (root -> inactiveGroup) while filtering Children
        var leafActive = await repo.GetDetailsAsync(leafId, includeInactive: false);
        Assert.NotNull(leafActive);
        Assert.Equal(inactiveGroupId, leafActive.Parent!.CanonicalIngredientId);
        Assert.False(leafActive.Parent.IsActive);
        Assert.Equal(["Saazer"], leafActive.Aliases);
        Assert.False(leafActive.Aliases is string[]);
        Assert.Equal(
            new[] { rootId, inactiveGroupId },
            leafActive.Ancestors.Select(x => x.CanonicalIngredientId).ToArray()
        );
        Assert.Equal(
            new[] { activeChildId },
            leafActive.Children.Select(x => x.CanonicalIngredientId).ToArray()
        );

        var leafWithInactive = await repo.GetDetailsAsync(leafId, includeInactive: true);
        Assert.Equal(
            new[] { activeChildId, inactiveChildId },
            leafWithInactive!.Children.Select(x => x.CanonicalIngredientId).ToArray()
        );

        // Cross-kind ancestor fallback resolves parent across kinds
        var crossKind = await repo.GetDetailsAsync(crossKindChildId, includeInactive: false);
        Assert.NotNull(crossKind);
        Assert.Equal(crossKindRootId, crossKind.Parent!.CanonicalIngredientId);
        Assert.Equal("Malt", crossKind.Parent.Kind);
        Assert.Equal(
            new[] { crossKindRootId },
            crossKind.Ancestors.Select(x => x.CanonicalIngredientId).ToArray()
        );

        // Cyclic malformed parent data (2-node cycle & self-cycle) terminates cleanly and excludes self from Children
        var cyclic = await repo.GetDetailsAsync(cycleAId, includeInactive: false);
        Assert.NotNull(cyclic);
        Assert.Equal(new[] { cycleBId }, cyclic.Ancestors.Select(x => x.CanonicalIngredientId));

        var selfCyclic = await repo.GetDetailsAsync(selfCycleId, includeInactive: false);
        Assert.NotNull(selfCyclic);
        Assert.Null(selfCyclic.Parent);
        Assert.Empty(selfCyclic.Ancestors);
        Assert.Empty(selfCyclic.Children);
    }

    [Fact]
    public async Task BrowseAsync_filters_by_kind_parent_multi_tag_or_inactive_and_paginates()
    {
        var baseMaltId = Guid.Parse("20000000-0000-0000-0000-000000000001");
        var viennaId = Guid.Parse("20000000-0000-0000-0000-000000000002");
        var caraId = Guid.Parse("20000000-0000-0000-0000-000000000003");
        var inactiveMaltId = Guid.Parse("20000000-0000-0000-0000-000000000004");
        var hopId = Guid.Parse("20000000-0000-0000-0000-000000000005");
        var tieLowId = Guid.Parse("20000000-0000-0000-0000-000000000006");
        var tieHighId = Guid.Parse("20000000-0000-0000-0000-000000000007");

        var tagBaseId = Guid.Parse("30000000-0000-0000-0000-000000000001");
        var tagCaramelId = Guid.Parse("30000000-0000-0000-0000-000000000002");

        var viennaRow = Row(viennaId, "malt.vienna", "Malt", "Vienna Malt", baseMaltId, true);
        viennaRow.Aliases = ["Венский"];
        var caraRow = Row(caraId, "malt.carapils", "Malt", "CaraPils", baseMaltId, true);
        caraRow.Aliases = null!;

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            Row(baseMaltId, "malt.base", "Malt", "Base Malt", null, true),
            viennaRow,
            caraRow,
            Row(inactiveMaltId, "malt.old", "Malt", "Archived Malt", baseMaltId, false),
            Row(hopId, "hop.citra", "Hop", "Citra", null, true),
            Row(tieHighId, "hop.tie.high", "Hop", "Tie Hop", null, true),
            Row(tieLowId, "hop.tie.low", "Hop", "Tie Hop", null, true),
        ]);
        uow.RegisterTable([
            new IngredientTagRow
            {
                Id = tagBaseId,
                Key = "base",
                Name = "Base",
                CreatedAt = baseTime,
                UpdatedAt = baseTime,
                ConcurrencyVersion = 1L,
            },
            new IngredientTagRow
            {
                Id = tagCaramelId,
                Key = "caramel",
                Name = "Caramel",
                CreatedAt = baseTime,
                UpdatedAt = baseTime,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new CanonicalIngredientTagRow
            {
                CanonicalIngredientId = viennaId,
                TagId = tagBaseId,
                CreatedAt = baseTime,
            },
            new CanonicalIngredientTagRow
            {
                CanonicalIngredientId = caraId,
                TagId = tagBaseId,
                CreatedAt = baseTime,
            },
            new CanonicalIngredientTagRow
            {
                CanonicalIngredientId = caraId,
                TagId = tagCaramelId,
                CreatedAt = baseTime,
            },
        ]);

        var repo = new CanonicalIngredientCatalogRepository(uow);

        var malts = await repo.BrowseAsync(new CanonicalIngredientBrowseQuery(Kind: "Malt"));
        Assert.Equal(3, malts.TotalRows);
        Assert.False(malts.HasMore);
        Assert.Equal(
            new[] { baseMaltId, caraId, viennaId },
            malts.Items.Select(x => x.CanonicalIngredientId).ToArray()
        );
        Assert.Equal("Base Malt", malts.Items[1].ParentName);
        Assert.Empty(malts.Items[1].Aliases);
        Assert.False(malts.Items[1].Aliases is string[]);
        Assert.Equal(["Венский"], malts.Items[2].Aliases);
        Assert.False(malts.Items[2].Aliases is string[]);

        // Tied names ordered deterministically by Id ASC
        var hops = await repo.BrowseAsync(new CanonicalIngredientBrowseQuery(Kind: "Hop"));
        Assert.Equal(
            new[] { hopId, tieLowId, tieHighId },
            hops.Items.Select(x => x.CanonicalIngredientId).ToArray()
        );

        // Pagination: first page HasMore=true, exact final page HasMore=false, Offset>=TotalRows empty, int.MaxValue overflow safe
        var byParentPage1 = await repo.BrowseAsync(
            new CanonicalIngredientBrowseQuery(
                ParentId: baseMaltId,
                IncludeInactive: true,
                Offset: 0,
                Limit: 2
            )
        );
        Assert.Equal(3, byParentPage1.TotalRows);
        Assert.True(byParentPage1.HasMore);
        Assert.Equal(
            new[] { inactiveMaltId, caraId },
            byParentPage1.Items.Select(x => x.CanonicalIngredientId).ToArray()
        );

        var byParentPage2 = await repo.BrowseAsync(
            new CanonicalIngredientBrowseQuery(
                ParentId: baseMaltId,
                IncludeInactive: true,
                Offset: 2,
                Limit: 1
            )
        );
        Assert.Equal(3, byParentPage2.TotalRows);
        Assert.False(byParentPage2.HasMore);
        Assert.Equal(viennaId, Assert.Single(byParentPage2.Items).CanonicalIngredientId);

        var beyondEnd = await repo.BrowseAsync(
            new CanonicalIngredientBrowseQuery(ParentId: baseMaltId, Offset: 10, Limit: 5)
        );
        Assert.Equal(2, beyondEnd.TotalRows);
        Assert.Empty(beyondEnd.Items);
        Assert.False(beyondEnd.HasMore);

        var hugeOffset = await repo.BrowseAsync(
            new CanonicalIngredientBrowseQuery(
                ParentId: baseMaltId,
                Offset: int.MaxValue,
                Limit: 50
            )
        );
        Assert.Equal(2, hugeOffset.TotalRows);
        Assert.Empty(hugeOffset.Items);
        Assert.False(hugeOffset.HasMore);

        // Multi-tag OR semantics: caraId has BOTH tags and must appear once (TotalRows=2)
        var byTwoTags = await repo.BrowseAsync(
            new CanonicalIngredientBrowseQuery(TagKeys: ["caramel", "base"])
        );
        Assert.Equal(2, byTwoTags.TotalRows);
        Assert.Equal(
            new[] { caraId, viennaId },
            byTwoTags.Items.Select(x => x.CanonicalIngredientId).ToArray()
        );

        // Case-sensitive tag key and unknown tag key return empty page
        var wrongCaseTag = await repo.BrowseAsync(
            new CanonicalIngredientBrowseQuery(TagKeys: ["Caramel"])
        );
        Assert.Equal(0, wrongCaseTag.TotalRows);
        Assert.Empty(wrongCaseTag.Items);

        var unknownTag = await repo.BrowseAsync(
            new CanonicalIngredientBrowseQuery(TagKeys: ["does-not-exist"])
        );
        Assert.Equal(0, unknownTag.TotalRows);
        Assert.Empty(unknownTag.Items);
    }

    [Fact]
    public void EfCore_npgsql_translates_browse_with_and_without_tag_keys()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
            .Options;
        using var dbContext = new BrewBotDbContext(options);

        var sqlWithoutTags = CanonicalIngredientCatalogRepository
            .BuildBrowsePageQueryable(
                dbContext,
                new CanonicalIngredientBrowseQuery(
                    Kind: "Malt",
                    Text: "%_!",
                    ParentId: Guid.NewGuid(),
                    Offset: 5,
                    Limit: 25
                )
            )
            .ToQueryString();

        Assert.Contains("canonical_ingredient", sqlWithoutTags, StringComparison.Ordinal);
        Assert.Contains("ILIKE", sqlWithoutTags, StringComparison.Ordinal);
        Assert.Contains("ESCAPE '!'", sqlWithoutTags, StringComparison.Ordinal);
        Assert.Contains("!%!_!!", sqlWithoutTags, StringComparison.Ordinal);
        Assert.Contains("ORDER BY", sqlWithoutTags, StringComparison.Ordinal);
        Assert.Contains("OFFSET", sqlWithoutTags, StringComparison.Ordinal);
        Assert.Contains("LIMIT", sqlWithoutTags, StringComparison.Ordinal);
        Assert.DoesNotContain("ingredient_tag", sqlWithoutTags, StringComparison.Ordinal);

        var sqlWithEmptyTags = CanonicalIngredientCatalogRepository
            .BuildBrowsePageQueryable(
                dbContext,
                new CanonicalIngredientBrowseQuery(TagKeys: [], Limit: 10)
            )
            .ToQueryString();
        Assert.DoesNotContain("ingredient_tag", sqlWithEmptyTags, StringComparison.Ordinal);

        var sqlWithTags = CanonicalIngredientCatalogRepository
            .BuildBrowsePageQueryable(
                dbContext,
                new CanonicalIngredientBrowseQuery(TagKeys: ["caramel", "base"], Limit: 10)
            )
            .ToQueryString();

        Assert.Contains("EXISTS", sqlWithTags, StringComparison.Ordinal);
        Assert.Contains("canonical_ingredient_tag", sqlWithTags, StringComparison.Ordinal);
        Assert.Contains("ingredient_tag", sqlWithTags, StringComparison.Ordinal);
    }

    private static CanonicalIngredientRow Row(
        Guid id,
        string key,
        string kind,
        string name,
        Guid? parentId,
        bool isActive
    ) =>
        new()
        {
            Id = id,
            CanonicalKey = key,
            Kind = kind,
            Name = name,
            Aliases = [],
            ParentId = parentId,
            IsActive = isActive,
            DefaultStockMode = "Tracked",
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            ConcurrencyVersion = 1L,
        };
}
