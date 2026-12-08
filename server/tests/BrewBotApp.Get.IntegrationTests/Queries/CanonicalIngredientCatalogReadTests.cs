using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class CanonicalIngredientCatalogReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "canonical.detail")]
    public async Task Detail_returns_hierarchy_preserves_inactive_ancestor_and_enforces_active_visibility()
    {
        var queries = this.fixture.CanonicalCatalogQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var vienna = await queries.GetDetailsAsync(
            new CanonicalIngredientDetailsQuery(ReadFixtureIds.ViennaMalt)
        );
        Assert.True(vienna.IsSuccess, $"Unexpected error: {vienna.Error}");
        Assert.Equal("Synthetic Vienna", vienna.Value!.Name);
        Assert.Equal("Malt", vienna.Value.Kind);
        Assert.Equal(ReadFixtureIds.RootMalt, vienna.Value.Parent!.CanonicalIngredientId);
        Assert.Equal(
            new[] { ReadFixtureIds.RootMalt },
            vienna.Value.Ancestors.Select(x => x.CanonicalIngredientId).ToArray()
        );
        Assert.True(
            recorder.SelectCount <= 2,
            $"Expected <= 2 SELECTs, got {recorder.SelectCount}"
        );
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        // Active child with inactive parent preserves inactive ancestor provenance
        recorder.Reset();
        var saaz = await queries.GetDetailsAsync(
            new CanonicalIngredientDetailsQuery(ReadFixtureIds.SaazHop)
        );
        Assert.True(saaz.IsSuccess, $"Unexpected error: {saaz.Error}");
        Assert.Equal(ReadFixtureIds.InactiveNobleHops, saaz.Value!.Parent!.CanonicalIngredientId);
        Assert.False(saaz.Value.Parent.IsActive);
        Assert.Single(saaz.Value.Ancestors);
        Assert.True(recorder.SelectCount <= 2);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        // Root node (ParentId == null) queries direct children cleanly without ancestors
        recorder.Reset();
        var rootMalt = await queries.GetDetailsAsync(
            new CanonicalIngredientDetailsQuery(ReadFixtureIds.RootMalt)
        );
        Assert.True(rootMalt.IsSuccess, $"Unexpected error: {rootMalt.Error}");
        Assert.Null(rootMalt.Value!.Parent);
        Assert.Empty(rootMalt.Value.Ancestors);
        Assert.Contains(
            rootMalt.Value.Children,
            x => x.CanonicalIngredientId == ReadFixtureIds.ViennaMalt
        );
        Assert.True(recorder.SelectCount <= 2);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        // Inactive parent queried with IncludeInactive = true exposes active children
        recorder.Reset();
        var inactiveGroup = await queries.GetDetailsAsync(
            new CanonicalIngredientDetailsQuery(
                ReadFixtureIds.InactiveNobleHops,
                IncludeInactive: true
            )
        );
        Assert.True(inactiveGroup.IsSuccess, $"Unexpected error: {inactiveGroup.Error}");
        Assert.False(inactiveGroup.Value!.IsActive);
        Assert.Contains(
            inactiveGroup.Value.Children,
            x => x.CanonicalIngredientId == ReadFixtureIds.SaazHop
        );
        Assert.True(recorder.SelectCount <= 2);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        // Inactive root hidden by default, visible when IncludeInactive = true
        recorder.Reset();
        var hiddenInactive = await queries.GetDetailsAsync(
            new CanonicalIngredientDetailsQuery(ReadFixtureIds.InactiveCascadeHop)
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound, "CanonicalIngredient"),
            hiddenInactive.Error
        );
        Assert.Equal(1, recorder.SelectCount);

        recorder.Reset();
        var visibleInactive = await queries.GetDetailsAsync(
            new CanonicalIngredientDetailsQuery(
                ReadFixtureIds.InactiveCascadeHop,
                IncludeInactive: true
            )
        );
        Assert.True(visibleInactive.IsSuccess);
        Assert.False(visibleInactive.Value!.IsActive);
        Assert.True(recorder.SelectCount <= 2);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "canonical.browse")]
    public async Task Browse_filters_by_parent_kind_inactive_and_escaped_text_within_select_budget()
    {
        var queries = this.fixture.CanonicalCatalogQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var byParent = await queries.BrowseAsync(
            new CanonicalIngredientBrowseQuery(Kind: "Malt", ParentId: ReadFixtureIds.RootMalt)
        );
        Assert.True(byParent.IsSuccess, $"Unexpected error: {byParent.Error}");
        Assert.Contains(
            byParent.Value!.Items,
            x =>
                x.CanonicalIngredientId == ReadFixtureIds.ViennaMalt
                && x.ParentName == "Synthetic Base Malt"
        );
        Assert.True(recorder.SelectCount <= 2);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        // Non-tautological wildcard escaping: "%_!" matches ONLY PunctuationMalt (not arbitrary rows)
        recorder.Reset();
        var literalPunctuation = await queries.BrowseAsync(
            new CanonicalIngredientBrowseQuery(Text: "%_!")
        );
        Assert.True(literalPunctuation.IsSuccess, $"Unexpected error: {literalPunctuation.Error}");
        Assert.Equal(1, literalPunctuation.Value!.TotalRows);
        Assert.Equal(
            ReadFixtureIds.PunctuationMalt,
            Assert.Single(literalPunctuation.Value.Items).CanonicalIngredientId
        );
        Assert.True(recorder.SelectCount <= 2);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        // Escaped '%' and '_' must not match "Synthetic Vienna"
        recorder.Reset();
        var escapedPercent = await queries.BrowseAsync(
            new CanonicalIngredientBrowseQuery(Text: "Synthetic%Vienna")
        );
        Assert.True(escapedPercent.IsSuccess);
        Assert.Equal(0, escapedPercent.Value!.TotalRows);
        Assert.Empty(escapedPercent.Value.Items);
        Assert.Equal(1, recorder.SelectCount);

        recorder.Reset();
        var escapedUnderscore = await queries.BrowseAsync(
            new CanonicalIngredientBrowseQuery(Text: "Synthetic_Vienna")
        );
        Assert.True(escapedUnderscore.IsSuccess);
        Assert.Equal(0, escapedUnderscore.Value!.TotalRows);
        Assert.Empty(escapedUnderscore.Value.Items);
        Assert.Equal(1, recorder.SelectCount);

        // Text matches CanonicalKey case-insensitively
        recorder.Reset();
        var byCanonicalKey = await queries.BrowseAsync(
            new CanonicalIngredientBrowseQuery(Text: "SYNTHETIC.MALT.VIENNA")
        );
        Assert.True(byCanonicalKey.IsSuccess);
        Assert.Equal(
            ReadFixtureIds.ViennaMalt,
            Assert.Single(byCanonicalKey.Value!.Items).CanonicalIngredientId
        );
        Assert.True(recorder.SelectCount <= 2);

        // Text matches Aliases case-insensitively and preserves inactive ParentName via unfiltered LEFT JOIN
        recorder.Reset();
        var byAlias = await queries.BrowseAsync(
            new CanonicalIngredientBrowseQuery(Text: "синтетический жатецкий")
        );
        Assert.True(byAlias.IsSuccess);
        var saazItem = Assert.Single(byAlias.Value!.Items);
        Assert.Equal(ReadFixtureIds.SaazHop, saazItem.CanonicalIngredientId);
        Assert.Equal(ReadFixtureIds.InactiveNobleHops, saazItem.ParentId);
        Assert.Equal("Synthetic Noble Hops", saazItem.ParentName);
        Assert.True(recorder.SelectCount <= 2);

        // Deterministic Id ASC tie-breaking for identical names
        recorder.Reset();
        var siblings = await queries.BrowseAsync(
            new CanonicalIngredientBrowseQuery(Text: "Sibling Malt")
        );
        Assert.True(siblings.IsSuccess);
        Assert.Equal(
            new[]
            {
                ReadFixtureIds.SiblingMalt1,
                ReadFixtureIds.SiblingMalt2,
                ReadFixtureIds.SiblingMalt3,
            },
            siblings.Value!.Items.Select(x => x.CanonicalIngredientId).ToArray()
        );
        Assert.True(recorder.SelectCount <= 2);

        // Offset >= TotalRows short-circuits page query (1 SELECT)
        recorder.Reset();
        var pastEnd = await queries.BrowseAsync(
            new CanonicalIngredientBrowseQuery(
                Kind: "Malt",
                ParentId: ReadFixtureIds.RootMalt,
                Offset: 100
            )
        );
        Assert.True(pastEnd.IsSuccess);
        Assert.True(pastEnd.Value!.TotalRows >= 1);
        Assert.Empty(pastEnd.Value.Items);
        Assert.False(pastEnd.Value.HasMore);
        Assert.Equal(1, recorder.SelectCount);

        recorder.Reset();
        var hiddenCascade = await queries.BrowseAsync(
            new CanonicalIngredientBrowseQuery(Text: "Synthetic Cascade")
        );
        Assert.True(hiddenCascade.IsSuccess);
        Assert.DoesNotContain(
            hiddenCascade.Value!.Items,
            x => x.CanonicalIngredientId == ReadFixtureIds.InactiveCascadeHop
        );

        recorder.Reset();
        var shownCascade = await queries.BrowseAsync(
            new CanonicalIngredientBrowseQuery(Text: "Synthetic Cascade", IncludeInactive: true)
        );
        Assert.True(shownCascade.IsSuccess);
        Assert.Contains(
            shownCascade.Value!.Items,
            x => x.CanonicalIngredientId == ReadFixtureIds.InactiveCascadeHop && !x.IsActive
        );
        Assert.True(recorder.SelectCount <= 2);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
