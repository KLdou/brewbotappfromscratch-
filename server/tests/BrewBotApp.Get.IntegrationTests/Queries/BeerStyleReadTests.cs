using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BeerStyleReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "beer_style.search")]
    public async Task Search_filters_by_standard_code_text_inactive_and_escaped_wildcards()
    {
        var queries = this.fixture.BeerStyleQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var pilsner = await queries.SearchStylesAsync(
            new BeerStyleSearchQuery(Standard: "bjcp", Code: "3b", Text: "Czech")
        );
        Assert.True(pilsner.IsSuccess, $"Unexpected error: {pilsner.Error}");
        Assert.Equal(1, pilsner.Value!.TotalRows);
        var item = Assert.Single(pilsner.Value.Items);
        Assert.Equal(ReadFixtureIds.BohemianPilsnerStyle, item.BeerStyleId);
        Assert.Equal("3B", item.Code);
        Assert.Equal(11.3m, item.OgBrix.Min);
        Assert.True(
            recorder.SelectCount <= 2,
            $"Expected <= 2 SELECTs, got {recorder.SelectCount}"
        );
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        recorder.Reset();
        var inactiveHidden = await queries.SearchStylesAsync(new BeerStyleSearchQuery(Code: "21A"));
        Assert.True(inactiveHidden.IsSuccess);
        Assert.Equal(0, inactiveHidden.Value!.TotalRows);
        Assert.Equal(1, recorder.SelectCount);

        recorder.Reset();
        var inactiveShown = await queries.SearchStylesAsync(
            new BeerStyleSearchQuery(Code: "21A", IncludeInactive: true)
        );
        Assert.True(inactiveShown.IsSuccess);
        Assert.Equal(
            ReadFixtureIds.AmericanIpaStyle,
            Assert.Single(inactiveShown.Value!.Items).BeerStyleId
        );
        Assert.True(recorder.SelectCount <= 2);

        // StandardVersion filtering (matching vs non-matching)
        recorder.Reset();
        var byVersion = await queries.SearchStylesAsync(
            new BeerStyleSearchQuery(Standard: "BJCP", StandardVersion: "2021")
        );
        Assert.True(byVersion.IsSuccess);
        Assert.Equal(
            ReadFixtureIds.BohemianPilsnerStyle,
            Assert.Single(byVersion.Value!.Items).BeerStyleId
        );

        recorder.Reset();
        var wrongVersion = await queries.SearchStylesAsync(
            new BeerStyleSearchQuery(Standard: "BJCP", StandardVersion: "2015")
        );
        Assert.True(wrongVersion.IsSuccess);
        Assert.Equal(0, wrongVersion.Value!.TotalRows);
        Assert.Equal(1, recorder.SelectCount);

        // Text matches Description alone and Code alone (case-insensitive)
        recorder.Reset();
        var byDescription = await queries.SearchStylesAsync(
            new BeerStyleSearchQuery(Text: "characterful")
        );
        Assert.True(byDescription.IsSuccess);
        Assert.Equal(
            ReadFixtureIds.BohemianPilsnerStyle,
            Assert.Single(byDescription.Value!.Items).BeerStyleId
        );

        recorder.Reset();
        var byCodeText = await queries.SearchStylesAsync(new BeerStyleSearchQuery(Text: "3b"));
        Assert.True(byCodeText.IsSuccess);
        Assert.Equal(
            ReadFixtureIds.BohemianPilsnerStyle,
            Assert.Single(byCodeText.Value!.Items).BeerStyleId
        );

        // Non-tautological wildcard escaping: "%", "Czech%Pale", "Czech_Premium" must NOT match "Czech Premium Pale Lager"
        recorder.Reset();
        var purePercent = await queries.SearchStylesAsync(new BeerStyleSearchQuery(Text: "%"));
        Assert.True(purePercent.IsSuccess);
        Assert.Equal(0, purePercent.Value!.TotalRows);
        Assert.Empty(purePercent.Value.Items);
        Assert.Equal(1, recorder.SelectCount);

        recorder.Reset();
        var escapedPercent = await queries.SearchStylesAsync(
            new BeerStyleSearchQuery(Text: "Czech%Pale")
        );
        Assert.True(escapedPercent.IsSuccess);
        Assert.Equal(0, escapedPercent.Value!.TotalRows);
        Assert.Equal(1, recorder.SelectCount);

        recorder.Reset();
        var escapedUnderscore = await queries.SearchStylesAsync(
            new BeerStyleSearchQuery(Text: "Czech_Premium")
        );
        Assert.True(escapedUnderscore.IsSuccess);
        Assert.Equal(0, escapedUnderscore.Value!.TotalRows);
        Assert.Equal(1, recorder.SelectCount);

        // Offset >= TotalRows short-circuits page query (1 SELECT)
        recorder.Reset();
        var pastEnd = await queries.SearchStylesAsync(new BeerStyleSearchQuery(Offset: 100));
        Assert.True(pastEnd.IsSuccess);
        Assert.True(pastEnd.Value!.TotalRows >= 1);
        Assert.Empty(pastEnd.Value.Items);
        Assert.False(pastEnd.Value.HasMore);
        Assert.Equal(1, recorder.SelectCount);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "beer_style.detail")]
    public async Task Detail_enforces_active_visibility_and_single_select_budget()
    {
        var queries = this.fixture.BeerStyleQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var pilsner = await queries.GetStyleDetailsAsync(
            new BeerStyleDetailsQuery(ReadFixtureIds.BohemianPilsnerStyle)
        );
        Assert.True(pilsner.IsSuccess, $"Unexpected error: {pilsner.Error}");
        Assert.Equal("Czech Premium Pale Lager", pilsner.Value!.Name);
        Assert.Equal("2021-v1", pilsner.Value.DatasetRevision);
        Assert.Equal("Rich, characterful, pale Czech lager.", pilsner.Value.Description);
        Assert.Equal(11.3m, pilsner.Value.OgBrix.Min);
        Assert.Equal(14.1m, pilsner.Value.OgBrix.Max);
        Assert.Equal(3.2m, pilsner.Value.FgBrix.Min);
        Assert.Equal(4.8m, pilsner.Value.FgBrix.Max);
        Assert.Equal(4.2m, pilsner.Value.AbvPercent.Min);
        Assert.Equal(5.8m, pilsner.Value.AbvPercent.Max);
        Assert.Equal(30m, pilsner.Value.Ibu.Min);
        Assert.Equal(45m, pilsner.Value.Ibu.Max);
        Assert.Equal(6.9m, pilsner.Value.ColorEbc.Min);
        Assert.Equal(11.8m, pilsner.Value.ColorEbc.Max);
        Assert.Null(pilsner.Value.WaterTargets.CalciumPpm.Min);
        Assert.Null(pilsner.Value.WaterTargets.CalciumPpm.Max);
        Assert.Null(pilsner.Value.WaterTargets.MagnesiumPpm.Min);
        Assert.Null(pilsner.Value.WaterTargets.SodiumPpm.Min);
        Assert.Null(pilsner.Value.WaterTargets.ChloridePpm.Min);
        Assert.Null(pilsner.Value.WaterTargets.SulfatePpm.Min);
        Assert.Null(pilsner.Value.WaterTargets.BicarbonatePpm.Min);
        Assert.Null(pilsner.Value.WaterTargets.ChlorideSulfatePreference);
        Assert.Null(pilsner.Value.SourceDocumentVersionId);
        Assert.Equal(1, recorder.SelectCount);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        recorder.Reset();
        var hidden = await queries.GetStyleDetailsAsync(
            new BeerStyleDetailsQuery(ReadFixtureIds.AmericanIpaStyle)
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound, "BeerStyle"), hidden.Error);
        Assert.Equal(1, recorder.SelectCount);

        recorder.Reset();
        var shown = await queries.GetStyleDetailsAsync(
            new BeerStyleDetailsQuery(ReadFixtureIds.AmericanIpaStyle, IncludeInactive: true)
        );
        Assert.True(shown.IsSuccess);
        Assert.Equal("American IPA", shown.Value!.Name);
        Assert.False(shown.Value.IsActive);
        Assert.Equal(1, recorder.SelectCount);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
