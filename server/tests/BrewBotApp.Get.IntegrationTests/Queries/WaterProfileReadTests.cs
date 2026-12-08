using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.BrewingCalculations.Water;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class WaterProfileReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "water_profile.list")]
    public async Task Owner_list_filters_archived_enforces_isolation_wildcards_and_paging()
    {
        var queriesA = this.fixture.WaterProfileQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorderA,
            out var contextA
        );

        var activeA = await queriesA.ListProfilesAsync(new WaterProfileListQuery());
        Assert.True(activeA.IsSuccess, $"Unexpected error: {activeA.Error}");
        Assert.Equal(0, activeA.Value!.TotalRows);
        Assert.Empty(activeA.Value.Items);
        Assert.False(activeA.Value.HasMore);
        Assert.Equal(1, recorderA.SelectCount);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());

        recorderA.Reset();
        var archivedIncludedA = await queriesA.ListProfilesAsync(
            new WaterProfileListQuery(IncludeArchived: true)
        );
        Assert.True(archivedIncludedA.IsSuccess, $"Unexpected error: {archivedIncludedA.Error}");
        Assert.Equal(1, archivedIncludedA.Value!.TotalRows);
        var profile1 = Assert.Single(archivedIncludedA.Value.Items);
        Assert.Equal(BrewPlanResourcesFixtureIds.WaterProfile1, profile1.WaterProfileId);
        Assert.Equal("Current archived source", profile1.Name);
        Assert.Equal(WaterSourceStatus.Known, profile1.ChemistryStatus);
        Assert.True(profile1.IsPhKnown);
        Assert.NotNull(profile1.ArchivedAt);
        Assert.True(
            recorderA.SelectCount <= 2,
            $"Expected <= 2 SELECTs, got {recorderA.SelectCount}"
        );
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());

        recorderA.Reset();
        var byNotesA = await queriesA.ListProfilesAsync(
            new WaterProfileListQuery(Text: "saved water", IncludeArchived: true)
        );
        Assert.True(byNotesA.IsSuccess);
        Assert.Equal(1, byNotesA.Value!.TotalRows);
        Assert.True(recorderA.SelectCount <= 2);

        recorderA.Reset();
        var escapedWildcards = await queriesA.ListProfilesAsync(
            new WaterProfileListQuery(Text: "%_!", IncludeArchived: true)
        );
        Assert.True(escapedWildcards.IsSuccess);
        Assert.Equal(0, escapedWildcards.Value!.TotalRows);
        Assert.Empty(escapedWildcards.Value.Items);
        Assert.Equal(1, recorderA.SelectCount);
        recorderA.AssertZeroMutations();

        var queriesB = this.fixture.WaterProfileQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorderB,
            out var contextB
        );
        var activeB = await queriesB.ListProfilesAsync(new WaterProfileListQuery());
        Assert.True(activeB.IsSuccess, $"Unexpected error: {activeB.Error}");
        Assert.Equal(1, activeB.Value!.TotalRows);
        var profile2 = Assert.Single(activeB.Value.Items);
        Assert.Equal(BrewPlanResourcesFixtureIds.WaterProfile2, profile2.WaterProfileId);
        Assert.Equal("Current Owner B source", profile2.Name);
        Assert.Null(profile2.ArchivedAt);
        Assert.True(recorderB.SelectCount <= 2);
        recorderB.AssertZeroMutations();
        Assert.Empty(contextB.ChangeTracker.Entries());

        recorderB.Reset();
        var beyondEndB = await queriesB.ListProfilesAsync(
            new WaterProfileListQuery(Offset: 50, Limit: 10)
        );
        Assert.True(beyondEndB.IsSuccess);
        Assert.Equal(1, beyondEndB.Value!.TotalRows);
        Assert.Empty(beyondEndB.Value.Items);
        Assert.False(beyondEndB.Value.HasMore);
        Assert.Equal(1, recorderB.SelectCount);
        recorderB.AssertZeroMutations();
    }

    [Fact]
    [Trait("GetScenario", "water_profile.detail")]
    public async Task Owner_detail_enforces_ownership_archive_visibility_and_single_select_budget()
    {
        var queriesA = this.fixture.WaterProfileQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorderA,
            out var contextA
        );

        var hiddenArchived = await queriesA.GetProfileDetailsAsync(
            new WaterProfileDetailsQuery(BrewPlanResourcesFixtureIds.WaterProfile1)
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound, "WaterProfile"),
            hiddenArchived.Error
        );
        Assert.Equal(1, recorderA.SelectCount);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());

        recorderA.Reset();
        var visibleArchived = await queriesA.GetProfileDetailsAsync(
            new WaterProfileDetailsQuery(
                BrewPlanResourcesFixtureIds.WaterProfile1,
                IncludeArchived: true
            )
        );
        Assert.True(visibleArchived.IsSuccess, $"Unexpected error: {visibleArchived.Error}");
        Assert.Equal("Current archived source", visibleArchived.Value!.Name);
        Assert.Equal(90m, visibleArchived.Value.CaPpm);
        Assert.Equal(9m, visibleArchived.Value.MgPpm);
        Assert.Equal(11m, visibleArchived.Value.NaPpm);
        Assert.Equal(12m, visibleArchived.Value.ClPpm);
        Assert.Equal(13m, visibleArchived.Value.So4Ppm);
        Assert.Equal(14m, visibleArchived.Value.Hco3Ppm);
        Assert.Equal(7.8m, visibleArchived.Value.Ph);
        Assert.Equal(WaterSourceStatus.Known, visibleArchived.Value.ChemistryStatus);
        Assert.Equal(6, visibleArchived.Value.KnownIons.Count);
        Assert.Empty(visibleArchived.Value.UnknownIons);
        Assert.True(visibleArchived.Value.IsPhKnown);
        Assert.Equal(1, recorderA.SelectCount);

        recorderA.Reset();
        var foreignDenied = await queriesA.GetProfileDetailsAsync(
            new WaterProfileDetailsQuery(
                BrewPlanResourcesFixtureIds.WaterProfile2,
                IncludeArchived: true
            )
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound, "WaterProfile"),
            foreignDenied.Error
        );
        Assert.Equal(1, recorderA.SelectCount);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());
    }
}
