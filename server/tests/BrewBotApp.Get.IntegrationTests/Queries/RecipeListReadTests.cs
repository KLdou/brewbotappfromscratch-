using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;
using BrewBotApp.Application.Recipes.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class RecipeListReadTests : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture;
    private readonly Xunit.Abstractions.ITestOutputHelper output;

    public RecipeListReadTests(
        PersistentGetFixture fixture,
        Xunit.Abstractions.ITestOutputHelper output
    )
    {
        this.fixture = fixture;
        this.output = output;
        this.output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");
    }

    [Fact]
    [Trait("GetScenario", "recipes.list")]
    public async Task Owner_can_list_bohemian_recipe_with_summary_and_targets()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var query = new RecipeListQuery(Text: "Bohemian", IncludeArchived: false, Limit: 10);
        var result = await ReadListAsync(queries, recorder, query);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        var page = result.Value!;
        Assert.Equal(1, page.TotalRows);
        Assert.False(page.HasMore);

        var pilsner = Assert.Single(page.Items);
        Assert.Equal(ReadFixtureIds.OwnerARecipe, pilsner.RecipeId);
        Assert.Equal("Owner A Bohemian Pilsner", pilsner.Name);
        Assert.Equal("Private", pilsner.Visibility);
        Assert.Null(pilsner.ArchivedAt);

        Assert.NotNull(pilsner.CurrentVersion);
        Assert.Equal(ReadFixtureIds.OwnerARecipeVersion, pilsner.CurrentVersion.VersionId);
        Assert.Equal(ReadFixtureIds.OwnerARecipe, pilsner.CurrentVersion.RecipeId);
        Assert.Equal(2, pilsner.CurrentVersion.RevisionNumber);
        Assert.Equal("Owner A Bohemian Pilsner v2", pilsner.CurrentVersion.NameSnapshot);
        Assert.Equal(
            ReadFixtureIds.OwnerAOlderAcceptedVersion,
            pilsner.CurrentVersion.ParentVersionId
        );

        Assert.NotNull(pilsner.CurrentVersion.BeerStyle);
        Assert.Equal(
            ReadFixtureIds.BohemianPilsnerStyle,
            pilsner.CurrentVersion.BeerStyle.BeerStyleId
        );
        Assert.Equal("BJCP", pilsner.CurrentVersion.BeerStyle.Standard);
        Assert.Equal("2021", pilsner.CurrentVersion.BeerStyle.StandardVersion);
        Assert.Equal("2021-v1", pilsner.CurrentVersion.BeerStyle.DatasetRevision);
        Assert.Equal("3B", pilsner.CurrentVersion.BeerStyle.Code);
        Assert.Equal("Czech Premium Pale Lager", pilsner.CurrentVersion.BeerStyle.Name);

        Assert.NotNull(pilsner.CurrentVersion.Targets);
        Assert.Equal(20000.000000m, pilsner.CurrentVersion.Targets.TargetVolumeMl);
        Assert.Equal("Packaged", pilsner.CurrentVersion.Targets.TargetVolumeBasis);
        Assert.Equal(12.000000m, pilsner.CurrentVersion.Targets.TargetOgBrix);
        Assert.Equal(3.000000m, pilsner.CurrentVersion.Targets.TargetFgBrix);
        Assert.Equal(4.800000m, pilsner.CurrentVersion.Targets.TargetAbvPercent);
        Assert.Equal(38.000000m, pilsner.CurrentVersion.Targets.TargetIbu);
        Assert.Equal(8.500000m, pilsner.CurrentVersion.Targets.TargetColorEbc);
        Assert.Equal(75.000000m, pilsner.CurrentVersion.Targets.EfficiencyPercent);
        Assert.Equal("MashExtraction", pilsner.CurrentVersion.Targets.EfficiencyBasis);
    }

    [Fact]
    [Trait("GetScenario", "recipes.list")]
    public async Task Unfiltered_list_with_corrupt_recipe_returns_invalid_data()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        // Unfiltered list matches the most recent row OwnerACorruptedCurrentRecipe
        var query = new RecipeListQuery(IncludeArchived: true, Limit: 50);
        var result = await ReadListAsync(queries, recorder, query);

        Assert.False(result.IsSuccess);
        Assert.NotNull(result.Error);
        Assert.Equal(QueryFailureKind.InvalidData, result.Error!.Kind);
        Assert.Equal("CurrentVersion", result.Error.Field);

        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "recipes.list")]
    public async Task Archived_inclusion_and_exclusion_filters_correctly()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        // 1. Without IncludeArchived: searching "Archived" returns zero rows
        var excludedResult = await ReadListAsync(
            queries,
            recorder,
            new RecipeListQuery(Text: "Archived", IncludeArchived: false)
        );
        Assert.True(excludedResult.IsSuccess);
        Assert.Equal(0, excludedResult.Value!.TotalRows);
        Assert.Empty(excludedResult.Value.Items);
        Assert.False(excludedResult.Value.HasMore);

        // 2. With IncludeArchived = true: searching "Archived" returns OwnerAArchivedRecipe
        var includedResult = await ReadListAsync(
            queries,
            recorder,
            new RecipeListQuery(Text: "Archived", IncludeArchived: true)
        );
        Assert.True(includedResult.IsSuccess);
        Assert.Equal(1, includedResult.Value!.TotalRows);
        var archivedItem = Assert.Single(includedResult.Value.Items);
        Assert.Equal(ReadFixtureIds.OwnerAArchivedRecipe, archivedItem.RecipeId);
        Assert.NotNull(archivedItem.ArchivedAt);

        // 3. Proposed recipe (State = "Proposed") is never returned even with IncludeArchived = true
        var proposedResult = await ReadListAsync(
            queries,
            recorder,
            new RecipeListQuery(Text: "Proposed", IncludeArchived: true)
        );
        Assert.True(proposedResult.IsSuccess);
        Assert.Equal(0, proposedResult.Value!.TotalRows);
        Assert.Empty(proposedResult.Value.Items);

        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "recipes.list")]
    public async Task Tied_time_paging_and_beyond_end_enforce_exact_boundaries()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        // Matches exactly OwnerATiedTimeRecipe1 and OwnerATiedTimeRecipe2 (same UpdatedAt, tie-broken by ID ASC)
        var queryPage1 = new RecipeListQuery(Text: "Tied Time", Limit: 1, Offset: 0);
        var page1 = await ReadListAsync(queries, recorder, queryPage1);

        var queryPage2 = new RecipeListQuery(Text: "Tied Time", Limit: 1, Offset: 1);
        var page2 = await ReadListAsync(queries, recorder, queryPage2);

        var queryBoth = new RecipeListQuery(Text: "Tied Time", Limit: 2, Offset: 0);
        var pageBoth = await ReadListAsync(queries, recorder, queryBoth);

        var queryBeyond = new RecipeListQuery(Text: "Tied Time", Limit: 1, Offset: 2);
        var pageBeyond = await ReadListAsync(queries, recorder, queryBeyond);

        Assert.True(page1.IsSuccess);
        Assert.True(page2.IsSuccess);
        Assert.True(pageBoth.IsSuccess);
        Assert.True(pageBeyond.IsSuccess);

        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        // Page 1 has exactly OwnerATiedTimeRecipe1
        Assert.Equal(2, page1.Value!.TotalRows);
        Assert.True(page1.Value.HasMore);
        var item1 = Assert.Single(page1.Value.Items);
        Assert.Equal(ReadFixtureIds.OwnerATiedTimeRecipe1, item1.RecipeId);

        // Page 2 has exactly OwnerATiedTimeRecipe2
        Assert.Equal(2, page2.Value!.TotalRows);
        Assert.False(page2.Value.HasMore);
        var item2 = Assert.Single(page2.Value.Items);
        Assert.Equal(ReadFixtureIds.OwnerATiedTimeRecipe2, item2.RecipeId);

        // Limit = 2 page has both items in exact tie-breaker order
        Assert.Equal(2, pageBoth.Value!.TotalRows);
        Assert.False(pageBoth.Value.HasMore);
        Assert.Equal(2, pageBoth.Value.Items.Count);
        Assert.Equal(ReadFixtureIds.OwnerATiedTimeRecipe1, pageBoth.Value.Items[0].RecipeId);
        Assert.Equal(ReadFixtureIds.OwnerATiedTimeRecipe2, pageBoth.Value.Items[1].RecipeId);

        // Beyond end page has items empty, TotalRows=2, HasMore=false
        Assert.Equal(2, pageBeyond.Value!.TotalRows);
        Assert.False(pageBeyond.Value.HasMore);
        Assert.Empty(pageBeyond.Value.Items);
    }

    [Fact]
    [Trait("GetScenario", "recipes.list")]
    public async Task OwnerB_list_success_and_owner_isolation()
    {
        var queriesA = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorderA,
            out var contextA
        );
        var queriesB = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorderB,
            out var contextB
        );

        // Default query uses default constructor (Text=null, IncludeArchived=false, Offset=0, Limit=50)
        var resultB = await ReadListAsync(queriesB, recorderB, new RecipeListQuery());
        Assert.True(resultB.IsSuccess);
        recorderB.AssertZeroMutations();
        Assert.Empty(contextB.ChangeTracker.Entries());

        Assert.Equal(1, resultB.Value!.TotalRows);
        Assert.False(resultB.Value.HasMore);
        Assert.Null(resultB.Value.Query.Text);
        Assert.False(resultB.Value.Query.IncludeArchived);
        Assert.Equal(0, resultB.Value.Query.Offset);
        Assert.Equal(50, resultB.Value.Query.Limit);

        var singleB = Assert.Single(resultB.Value.Items);
        Assert.Equal(ReadFixtureIds.OwnerBRecipe, singleB.RecipeId);
        Assert.Equal("Owner B House Ale", singleB.Name);
        Assert.Equal("Public", singleB.Visibility);

        // Owner A cannot see Owner B's recipe even though it is Public
        var resultA = await ReadListAsync(
            queriesA,
            recorderA,
            new RecipeListQuery(Text: "House Ale")
        );
        Assert.True(resultA.IsSuccess);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());
        Assert.Empty(resultA.Value!.Items);
        Assert.Equal(0, resultA.Value.TotalRows);
        Assert.False(resultA.Value.HasMore);
    }

    [Fact]
    [Trait("GetScenario", "recipes.list")]
    public async Task Search_filters_distinguish_case_insensitive_and_sql_like_literals()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        // 1. Trimmed mixed-case match: "  hEmIaN  " normalizes Query.Text and matches "Owner A Bohemian Pilsner"
        var caseResult = await ReadListAsync(
            queries,
            recorder,
            new RecipeListQuery(Text: "  hEmIaN  ")
        );
        Assert.True(caseResult.IsSuccess);
        Assert.Equal("hEmIaN", caseResult.Value!.Query.Text);
        Assert.Equal(1, caseResult.Value.TotalRows);
        var caseItem = Assert.Single(caseResult.Value.Items);
        Assert.Equal(ReadFixtureIds.OwnerARecipe, caseItem.RecipeId);

        // 2. Literal % match: querying "%" matches only OwnerAPunctuationRecipe (not every recipe like unescaped ILike)
        var percentResult = await ReadListAsync(queries, recorder, new RecipeListQuery(Text: "%"));
        Assert.True(percentResult.IsSuccess);
        Assert.Equal(1, percentResult.Value!.TotalRows);
        var percentItem = Assert.Single(percentResult.Value.Items);
        Assert.Equal(ReadFixtureIds.OwnerAPunctuationRecipe, percentItem.RecipeId);

        // 3. Literal _ match: querying "_" matches only OwnerAPunctuationRecipe (not single character wildcards)
        var underResult = await ReadListAsync(queries, recorder, new RecipeListQuery(Text: "_"));
        Assert.True(underResult.IsSuccess);
        Assert.Equal(1, underResult.Value!.TotalRows);
        var underItem = Assert.Single(underResult.Value.Items);
        Assert.Equal(ReadFixtureIds.OwnerAPunctuationRecipe, underItem.RecipeId);

        // 4. Literal ! match: "Brewed!" matches OwnerAPunctuationRecipe
        var exclaimResult = await ReadListAsync(
            queries,
            recorder,
            new RecipeListQuery(Text: "Brewed!")
        );
        Assert.True(exclaimResult.IsSuccess);
        Assert.Equal(1, exclaimResult.Value!.TotalRows);
        var exclaimItem = Assert.Single(exclaimResult.Value.Items);
        Assert.Equal(ReadFixtureIds.OwnerAPunctuationRecipe, exclaimItem.RecipeId);

        // 5. Literal backslash match: "\" matches OwnerAPunctuationRecipe
        var slashResult = await ReadListAsync(queries, recorder, new RecipeListQuery(Text: "\\"));
        Assert.True(slashResult.IsSuccess);
        Assert.Equal(1, slashResult.Value!.TotalRows);
        var slashItem = Assert.Single(slashResult.Value.Items);
        Assert.Equal(ReadFixtureIds.OwnerAPunctuationRecipe, slashItem.RecipeId);

        // 6. SQL-like injection probe: "%' OR TRUE --" is safely escaped and selects nothing
        var sqlProbeResult = await ReadListAsync(
            queries,
            recorder,
            new RecipeListQuery(Text: "%' OR TRUE --")
        );
        Assert.True(sqlProbeResult.IsSuccess);
        Assert.Equal(0, sqlProbeResult.Value!.TotalRows);
        Assert.Empty(sqlProbeResult.Value.Items);
        Assert.False(sqlProbeResult.Value.HasMore);

        // 7. Nonexistent text returns clean empty page
        var emptyResult = await ReadListAsync(
            queries,
            recorder,
            new RecipeListQuery(Text: "NonexistentRecipeText_XYZ")
        );
        Assert.True(emptyResult.IsSuccess);
        Assert.Equal(0, emptyResult.Value!.TotalRows);
        Assert.Empty(emptyResult.Value.Items);
        Assert.False(emptyResult.Value.HasMore);

        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    private static async Task<QueryResult<RecipePage>> ReadListAsync(
        IRecipeQueries queries,
        ReadCommandRecorder recorder,
        RecipeListQuery query
    )
    {
        var commandsBefore = recorder.Commands.Count;
        var result = await queries.ListRecipesAsync(query);
        Assert.InRange(recorder.Commands.Count - commandsBefore, 1, 2);
        recorder.AssertZeroMutations();
        return result;
    }
}
