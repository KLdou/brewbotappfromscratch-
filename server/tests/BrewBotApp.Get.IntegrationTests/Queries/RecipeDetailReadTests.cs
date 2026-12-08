using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;
using BrewBotApp.Application.Recipes.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class RecipeDetailReadTests : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture;
    private readonly Xunit.Abstractions.ITestOutputHelper output;

    public RecipeDetailReadTests(
        PersistentGetFixture fixture,
        Xunit.Abstractions.ITestOutputHelper output
    )
    {
        this.fixture = fixture;
        this.output = output;
        this.output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Owner_can_read_current_accepted_version_detail_with_ingredients_and_steps()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var query = new RecipeVersionQuery(ReadFixtureIds.OwnerARecipe);
        var result = await ReadDetailAsync(queries, recorder, query);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        var detail = result.Value!;
        Assert.Equal(ReadFixtureIds.OwnerARecipe, detail.Recipe.RecipeId);
        Assert.Equal("Owner A Bohemian Pilsner", detail.Recipe.Name);
        Assert.Equal("Private", detail.Recipe.Visibility);
        Assert.Equal("Owner A secret internal notes", detail.Recipe.InternalNotes);
        Assert.Equal("Classic Bohemian Pilsner", detail.Recipe.PublicNotes);
        Assert.Null(detail.Recipe.ArchivedAt);
        Assert.True(detail.Recipe.ConcurrencyVersion >= 1L);

        Assert.Equal(ReadFixtureIds.OwnerARecipeVersion, detail.CurrentVersionId);
        Assert.True(detail.IsCurrent);

        Assert.NotNull(detail.Version);
        Assert.Equal(ReadFixtureIds.OwnerARecipeVersion, detail.Version.VersionId);
        Assert.Equal(ReadFixtureIds.OwnerARecipe, detail.Version.RecipeId);
        Assert.Equal(2, detail.Version.RevisionNumber);
        Assert.Equal("Owner A Bohemian Pilsner v2", detail.Version.NameSnapshot);
        Assert.Equal(ReadFixtureIds.OwnerAOlderAcceptedVersion, detail.Version.ParentVersionId);

        Assert.NotNull(detail.Version.BeerStyle);
        Assert.Equal(ReadFixtureIds.BohemianPilsnerStyle, detail.Version.BeerStyle.BeerStyleId);
        Assert.Equal("BJCP", detail.Version.BeerStyle.Standard);
        Assert.Equal("2021", detail.Version.BeerStyle.StandardVersion);
        Assert.Equal("2021-v1", detail.Version.BeerStyle.DatasetRevision);
        Assert.Equal("3B", detail.Version.BeerStyle.Code);
        Assert.Equal("Czech Premium Pale Lager", detail.Version.BeerStyle.Name);

        Assert.NotNull(detail.Version.Targets);
        Assert.Equal(20000.000000m, detail.Version.Targets.TargetVolumeMl);
        Assert.Equal("Packaged", detail.Version.Targets.TargetVolumeBasis);
        Assert.Equal(12.000000m, detail.Version.Targets.TargetOgBrix);
        Assert.Equal(3.000000m, detail.Version.Targets.TargetFgBrix);
        Assert.Equal(4.800000m, detail.Version.Targets.TargetAbvPercent);
        Assert.Equal(38.000000m, detail.Version.Targets.TargetIbu);
        Assert.Equal(8.500000m, detail.Version.Targets.TargetColorEbc);
        Assert.Equal(75.000000m, detail.Version.Targets.EfficiencyPercent);
        Assert.Equal("MashExtraction", detail.Version.Targets.EfficiencyBasis);

        Assert.NotNull(detail.Source);
        Assert.Equal("Manual", detail.Source.SourceKind);
        Assert.Equal("Traditional Czech Recipe", detail.Source.SourceName);
        Assert.Equal("Brewmaster", detail.Source.SourceAuthor);
        Assert.Equal("https://example.com/pils", detail.Source.SourceUrl);
        Assert.Equal("BeerXML", detail.Source.SourceFormat);

        // Assert 4 ingredients ordered by Position ASC, Id ASC
        Assert.Equal(4, detail.Ingredients.Count);

        var ing1 = detail.Ingredients[0];
        Assert.Equal(ReadFixtureIds.OwnerAIngredient1, ing1.IngredientId);
        Assert.Equal("Moravian Pilsner Malt", ing1.OriginalName);
        Assert.Equal("Ячменный солод Pilsner (~3-4 EBC)", ing1.CanonicalName);
        Assert.Equal(4500.000000m, ing1.Amount);
        Assert.Equal("g", ing1.Unit);
        Assert.Equal(1, ing1.Position);
        Assert.Equal("Mash", ing1.Stage);
        Assert.Equal("Floor malted", ing1.Notes);
        Assert.Equal("Malt", ing1.DeclaredIngredientKind);
        Assert.Equal("Malt", ing1.Identity.IngredientKind);
        Assert.Equal(ReadFixtureIds.PilsnerMalt, ing1.Identity.CanonicalIngredientId);
        Assert.Equal("Weyermann", ing1.ManufacturerName);
        Assert.Equal("Czech Republic", ing1.CountryOfOrigin);
        Assert.Equal("Grain", ing1.Form);
        Assert.Equal(2025, ing1.CropYear);
        Assert.Equal(3.123456m, ing1.ColorEbc);
        Assert.Equal(81.000000m, ing1.ExtractPercent);
        Assert.Equal("DryBasis", ing1.ExtractBasis);
        Assert.Equal(4.200000m, ing1.MoisturePercent);
        Assert.Equal("Milled", ing1.GrainState);
        Assert.Null(ing1.AlphaAcidPercent);
        Assert.Null(ing1.ConcentrationPercent);
        Assert.Null(ing1.ConcentrationBasis);
        Assert.Null(ing1.DensityGPerMl);

        var ing2 = detail.Ingredients[1];
        Assert.Equal(ReadFixtureIds.OwnerAIngredient2, ing2.IngredientId);
        Assert.Equal("Saaz Hop Pellets", ing2.OriginalName);
        Assert.Equal("Synthetic Saaz", ing2.CanonicalName);
        Assert.Equal(50.000000m, ing2.Amount);
        Assert.Equal("g", ing2.Unit);
        Assert.Equal(2, ing2.Position); // tied position with ing3
        Assert.Equal("Boil", ing2.Stage);
        Assert.Equal("First wort hop", ing2.Notes);
        Assert.Equal("Adjunct", ing2.DeclaredIngredientKind);
        Assert.Equal("Hop", ing2.Identity.IngredientKind); // CanonicalKind overrides for identity
        Assert.Equal(ReadFixtureIds.SaazHop, ing2.Identity.CanonicalIngredientId);
        Assert.Equal("Bohemian Hops", ing2.ManufacturerName);
        Assert.Equal("Czech Republic", ing2.CountryOfOrigin);
        Assert.Equal("Pellet", ing2.Form);
        Assert.Equal(2025, ing2.CropYear);
        Assert.Equal(3.500000m, ing2.AlphaAcidPercent);
        Assert.Null(ing2.ColorEbc);
        Assert.Null(ing2.ExtractPercent);
        Assert.Null(ing2.ExtractBasis);
        Assert.Null(ing2.MoisturePercent);
        Assert.Null(ing2.GrainState);
        Assert.Null(ing2.ConcentrationPercent);
        Assert.Null(ing2.ConcentrationBasis);
        Assert.Null(ing2.DensityGPerMl);

        var ing3 = detail.Ingredients[2];
        Assert.Equal(ReadFixtureIds.OwnerAIngredient3, ing3.IngredientId);
        Assert.Equal("Czech Sladek Extract", ing3.OriginalName);
        Assert.Null(ing3.CanonicalName); // unmapped
        Assert.Equal(150.123456m, ing3.Amount);
        Assert.Equal("ml", ing3.Unit);
        Assert.Equal(2, ing3.Position); // tied position with ing2, stable GUID suffix 002 precedes 003
        Assert.Equal("Boil", ing3.Stage);
        Assert.Null(ing3.Notes);
        Assert.Equal("Hop", ing3.DeclaredIngredientKind);
        Assert.Equal("Hop", ing3.Identity.IngredientKind);
        Assert.Null(ing3.Identity.CanonicalIngredientId);
        Assert.Equal(1.035789m, ing3.DensityGPerMl);
        Assert.Equal(12.345678m, ing3.ConcentrationPercent);
        Assert.Equal("MassFraction", ing3.ConcentrationBasis);
        Assert.Null(ing3.ManufacturerName);
        Assert.Null(ing3.CountryOfOrigin);
        Assert.Null(ing3.Form);
        Assert.Null(ing3.CropYear);
        Assert.Null(ing3.AlphaAcidPercent);
        Assert.Null(ing3.ColorEbc);
        Assert.Null(ing3.ExtractPercent);
        Assert.Null(ing3.ExtractBasis);
        Assert.Null(ing3.MoisturePercent);
        Assert.Null(ing3.GrainState);

        var ing4 = detail.Ingredients[3];
        Assert.Equal(ReadFixtureIds.OwnerAIngredient4, ing4.IngredientId);
        Assert.Equal("Cascade Aroma Pack", ing4.OriginalName);
        Assert.Equal("Synthetic Cascade", ing4.CanonicalName);
        Assert.Equal(1.000000m, ing4.Amount);
        Assert.Equal("each", ing4.Unit);
        Assert.Equal(4, ing4.Position);
        Assert.Equal("Whirlpool", ing4.Stage);
        Assert.Equal("Whirlpool addition pack", ing4.Notes);
        Assert.Equal("Hop", ing4.DeclaredIngredientKind);
        Assert.Equal("Hop", ing4.Identity.IngredientKind);
        Assert.Equal(ReadFixtureIds.InactiveCascadeHop, ing4.Identity.CanonicalIngredientId);
        Assert.Null(ing4.ManufacturerName);
        Assert.Null(ing4.CountryOfOrigin);
        Assert.Null(ing4.Form);
        Assert.Null(ing4.CropYear);
        Assert.Null(ing4.AlphaAcidPercent);
        Assert.Null(ing4.ColorEbc);
        Assert.Null(ing4.ExtractPercent);
        Assert.Null(ing4.ExtractBasis);
        Assert.Null(ing4.MoisturePercent);
        Assert.Null(ing4.GrainState);
        Assert.Null(ing4.ConcentrationPercent);
        Assert.Null(ing4.ConcentrationBasis);
        Assert.Null(ing4.DensityGPerMl);

        // Assert 4 steps ordered by Parent null first, then parent, position, ID
        Assert.Equal(4, detail.Steps.Count);

        var step1 = detail.Steps[0];
        Assert.Equal(ReadFixtureIds.OwnerAStep1, step1.StepId);
        Assert.Null(step1.ParentStepId);
        Assert.Equal("Heating", step1.Kind);
        Assert.Equal("Mash In", step1.Name);
        Assert.Equal(1, step1.Position);
        Assert.Equal(3600, step1.DurationSeconds);
        Assert.Equal(65.000000m, step1.TemperatureMinC);
        Assert.Equal(67.000000m, step1.TemperatureMaxC);

        var step4 = detail.Steps[1];
        Assert.Equal(ReadFixtureIds.OwnerAStep4, step4.StepId);
        Assert.Null(step4.ParentStepId);
        Assert.Equal(ReadFixtureIds.OwnerAIngredient2, step4.IngredientId);
        Assert.Equal("Heating", step4.Kind);
        Assert.Equal("Boil & Hop Addition", step4.Name);
        Assert.Equal(2, step4.Position);
        Assert.Equal(5400, step4.DurationSeconds);
        Assert.Equal(100.000000m, step4.TemperatureMinC);

        var step2 = detail.Steps[2];
        Assert.Equal(ReadFixtureIds.OwnerAStep2, step2.StepId);
        Assert.Equal(ReadFixtureIds.OwnerAStep1, step2.ParentStepId);
        Assert.Equal("Wait", step2.Kind);
        Assert.Equal("Protein Rest", step2.Name);
        Assert.Equal(1, step2.Position);
        Assert.Equal(900, step2.DurationSeconds);
        Assert.Equal(50.000000m, step2.TemperatureMinC);
        Assert.Equal(52.000000m, step2.TemperatureMaxC);

        var step3 = detail.Steps[3];
        Assert.Equal(ReadFixtureIds.OwnerAStep3, step3.StepId);
        Assert.Equal(ReadFixtureIds.OwnerAStep1, step3.ParentStepId);
        Assert.Equal("Timed", step3.Kind);
        Assert.Equal("Saccharification Rest", step3.Name);
        Assert.Equal(1, step3.Position);
        Assert.Equal(2700, step3.DurationSeconds);
        Assert.Equal(900, step3.RelativeOffsetSeconds);
        Assert.Equal(66.000000m, step3.TemperatureMinC);
        Assert.Equal(68.000000m, step3.TemperatureMaxC);
        Assert.Equal(5.200000m, step3.PhMin);
        Assert.Equal(5.400000m, step3.PhMax);
        Assert.Equal("PH", step3.ExpectedMeasurement);
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Owner_can_read_explicit_older_accepted_version()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var query = new RecipeVersionQuery(
            ReadFixtureIds.OwnerARecipe,
            ReadFixtureIds.OwnerAOlderAcceptedVersion
        );
        var result = await ReadDetailAsync(queries, recorder, query);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        var detail = result.Value!;
        Assert.Equal(ReadFixtureIds.OwnerARecipe, detail.Recipe.RecipeId);
        Assert.Equal(ReadFixtureIds.OwnerARecipeVersion, detail.CurrentVersionId);
        Assert.False(detail.IsCurrent);

        Assert.Equal(ReadFixtureIds.OwnerAOlderAcceptedVersion, detail.Version.VersionId);
        Assert.Equal(1, detail.Version.RevisionNumber);
        Assert.Equal("Owner A Bohemian Pilsner v1", detail.Version.NameSnapshot);

        Assert.Equal("Manual", detail.Source.SourceKind);
        Assert.Equal("Old Notes", detail.Source.SourceName);
        Assert.Null(detail.Source.SourceAuthor);
        Assert.Null(detail.Source.SourceUrl);

        var ing = Assert.Single(detail.Ingredients);
        Assert.Equal(ReadFixtureIds.OwnerAOlderIngredient, ing.IngredientId);
        Assert.Equal("Old Pilsner Malt", ing.OriginalName);
        Assert.Equal(4000.000000m, ing.Amount);

        var step = Assert.Single(detail.Steps);
        Assert.Equal(ReadFixtureIds.OwnerAOlderStep, step.StepId);
        Assert.Equal("Old Single Infusion Mash", step.Name);
        Assert.Equal("Heating", step.Kind);
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Explicit_current_version_selector_matches_default_current()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        // 1. Without explicit version ID
        var defaultResult = await ReadDetailAsync(
            queries,
            recorder,
            new RecipeVersionQuery(ReadFixtureIds.OwnerARecipe)
        );
        Assert.True(defaultResult.IsSuccess);
        var defaultDetail = defaultResult.Value!;

        // 2. With explicit version ID pointing to current version
        var explicitResult = await ReadDetailAsync(
            queries,
            recorder,
            new RecipeVersionQuery(ReadFixtureIds.OwnerARecipe, ReadFixtureIds.OwnerARecipeVersion)
        );
        Assert.True(explicitResult.IsSuccess);
        var explicitDetail = explicitResult.Value!;

        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        Assert.True(explicitDetail.IsCurrent);
        Assert.Equal(defaultDetail.CurrentVersionId, explicitDetail.CurrentVersionId);
        Assert.Equal(ReadFixtureIds.OwnerARecipeVersion, explicitDetail.CurrentVersionId);
        Assert.Equal(defaultDetail.Version.VersionId, explicitDetail.Version.VersionId);
        Assert.Equal(defaultDetail.Version.RevisionNumber, explicitDetail.Version.RevisionNumber);
        Assert.Equal(defaultDetail.Version.NameSnapshot, explicitDetail.Version.NameSnapshot);
        Assert.Equal(defaultDetail.Recipe, explicitDetail.Recipe);
        Assert.Equal(defaultDetail.Version, explicitDetail.Version);
        Assert.Equal(defaultDetail.Source, explicitDetail.Source);
        Assert.Equal(defaultDetail.Ingredients.ToArray(), explicitDetail.Ingredients.ToArray());
        Assert.Equal(defaultDetail.Steps.ToArray(), explicitDetail.Steps.ToArray());
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Candidate_only_version_returns_not_found()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var query = new RecipeVersionQuery(
            ReadFixtureIds.OwnerARecipe,
            ReadFixtureIds.OwnerANewerCandidateVersion
        );
        var result = await ReadDetailAsync(queries, recorder, query);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, result.Error!.Kind);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Missing_nonempty_version_id_on_existing_recipe_returns_not_found()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var query = new RecipeVersionQuery(ReadFixtureIds.OwnerARecipe, Guid.NewGuid());
        var result = await ReadDetailAsync(queries, recorder, query);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, result.Error!.Kind);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Accepted_version_of_another_ownera_recipe_returns_not_found()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var query = new RecipeVersionQuery(
            ReadFixtureIds.OwnerARecipe,
            ReadFixtureIds.OwnerAPunctuationVersion
        );
        var result = await ReadDetailAsync(queries, recorder, query);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, result.Error!.Kind);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Wrong_recipe_version_id_returns_not_found()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        // Passing Owner B's version ID for Owner A's recipe
        var query = new RecipeVersionQuery(
            ReadFixtureIds.OwnerARecipe,
            ReadFixtureIds.OwnerBRecipeVersion
        );
        var result = await ReadDetailAsync(queries, recorder, query);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, result.Error!.Kind);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Foreign_owner_returns_not_found()
    {
        var queriesB = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorderB,
            out var contextB
        );

        var query = new RecipeVersionQuery(ReadFixtureIds.OwnerARecipe);
        var result = await ReadDetailAsync(queriesB, recorderB, query);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, result.Error!.Kind);
        recorderB.AssertZeroMutations();
        Assert.Empty(contextB.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Missing_recipe_id_returns_not_found()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var query = new RecipeVersionQuery(Guid.NewGuid());
        var result = await ReadDetailAsync(queries, recorder, query);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, result.Error!.Kind);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Proposed_recipe_returns_not_found()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var query = new RecipeVersionQuery(ReadFixtureIds.OwnerAProposedRecipe);
        var result = await ReadDetailAsync(queries, recorder, query);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, result.Error!.Kind);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Archived_recipe_requires_include_archived_flag()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        // 1. Without IncludeArchived: returns NotFound
        var queryDefault = new RecipeVersionQuery(
            ReadFixtureIds.OwnerAArchivedRecipe,
            IncludeArchived: false
        );
        var resultDefault = await ReadDetailAsync(queries, recorder, queryDefault);
        Assert.False(resultDefault.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, resultDefault.Error!.Kind);

        // 2. With IncludeArchived = true: returns details successfully
        var queryArchived = new RecipeVersionQuery(
            ReadFixtureIds.OwnerAArchivedRecipe,
            IncludeArchived: true
        );
        var resultArchived = await ReadDetailAsync(queries, recorder, queryArchived);
        Assert.True(resultArchived.IsSuccess);
        Assert.NotNull(resultArchived.Value!.Recipe.ArchivedAt);
        // Archive without children proves empty collections
        Assert.Empty(resultArchived.Value.Ingredients);
        Assert.Empty(resultArchived.Value.Steps);

        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Corrupted_current_pointer_returns_invalid_data_even_with_explicit_version()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        // 1. Without explicit version
        var queryDefault = new RecipeVersionQuery(ReadFixtureIds.OwnerACorruptedCurrentRecipe);
        var resultDefault = await ReadDetailAsync(queries, recorder, queryDefault);
        Assert.False(resultDefault.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidData, resultDefault.Error!.Kind);

        // 2. With explicit accepted version passed, but recipe current pointer is corrupt
        var queryExplicit = new RecipeVersionQuery(
            ReadFixtureIds.OwnerACorruptedCurrentRecipe,
            ReadFixtureIds.OwnerAOlderAcceptedVersion
        );
        var resultExplicit = await ReadDetailAsync(queries, recorder, queryExplicit);
        Assert.False(resultExplicit.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidData, resultExplicit.Error!.Kind);

        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task Nullable_unknown_targets_and_style_are_preserved()
    {
        var queries = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var query = new RecipeVersionQuery(ReadFixtureIds.OwnerAUnknownTargetsRecipe);
        var result = await ReadDetailAsync(queries, recorder, query);

        Assert.True(result.IsSuccess);
        var detail = result.Value!;

        Assert.Null(detail.Version.BeerStyle);
        Assert.Null(detail.Version.Targets.TargetVolumeMl);
        Assert.Null(detail.Version.Targets.TargetVolumeBasis);
        Assert.Null(detail.Version.Targets.TargetOgBrix);
        Assert.Null(detail.Version.Targets.TargetFgBrix);
        Assert.Null(detail.Version.Targets.TargetAbvPercent);
        Assert.Null(detail.Version.Targets.TargetIbu);
        Assert.Null(detail.Version.Targets.TargetColorEbc);
        Assert.Null(detail.Version.Targets.EfficiencyPercent);
        Assert.Null(detail.Version.Targets.EfficiencyBasis);

        // Empty steps collection
        Assert.Empty(detail.Steps);

        // Unmapped unknown-kind ingredient
        var unmapped = Assert.Single(detail.Ingredients);
        Assert.Equal(ReadFixtureIds.OwnerAUnknownTargetsIngredient, unmapped.IngredientId);
        Assert.Equal("Unmapped Synthetic Mineral", unmapped.OriginalName);
        Assert.Null(unmapped.CanonicalName);
        Assert.Null(unmapped.DeclaredIngredientKind);
        Assert.Null(unmapped.Identity.IngredientKind);
        Assert.Null(unmapped.Identity.CanonicalIngredientId);
        Assert.Equal(10.123456m, unmapped.Amount);
        Assert.Equal("g", unmapped.Unit);
        Assert.Equal(1, unmapped.Position);
        Assert.Equal("Other", unmapped.Stage);
        Assert.Null(unmapped.Notes);
        Assert.Null(unmapped.ManufacturerName);
        Assert.Null(unmapped.CountryOfOrigin);
        Assert.Null(unmapped.Form);
        Assert.Null(unmapped.CropYear);
        Assert.Null(unmapped.AlphaAcidPercent);
        Assert.Null(unmapped.ColorEbc);
        Assert.Null(unmapped.ExtractPercent);
        Assert.Null(unmapped.ExtractBasis);
        Assert.Null(unmapped.MoisturePercent);
        Assert.Null(unmapped.ConcentrationPercent);
        Assert.Null(unmapped.ConcentrationBasis);
        Assert.Null(unmapped.DensityGPerMl);
        Assert.Null(unmapped.GrainState);

        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "recipes.detail")]
    public async Task OwnerB_magnum_null_recipe_alpha_acid_is_not_filled_from_stock()
    {
        var queriesB = this.fixture.RecipeQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorderB,
            out var contextB
        );

        var query = new RecipeVersionQuery(ReadFixtureIds.OwnerBRecipe);
        var result = await ReadDetailAsync(queriesB, recorderB, query);

        Assert.True(result.IsSuccess);
        var detail = result.Value!;

        var magnum = Assert.Single(detail.Ingredients);
        Assert.Equal(ReadFixtureIds.OwnerBIngredient, magnum.IngredientId);
        Assert.Equal("Magnum Bittering Hops", magnum.OriginalName);
        Assert.Equal(ReadFixtureIds.MagnumHop, magnum.Identity.CanonicalIngredientId);
        Assert.Null(magnum.AlphaAcidPercent); // Proves null recipe AA is NOT filled from stock

        recorderB.AssertZeroMutations();
        Assert.Empty(contextB.ChangeTracker.Entries());
    }

    private static async Task<QueryResult<RecipeDetails>> ReadDetailAsync(
        IRecipeQueries queries,
        ReadCommandRecorder recorder,
        RecipeVersionQuery query
    )
    {
        var commandsBefore = recorder.Commands.Count;
        var result = await queries.GetVersionAsync(query);
        Assert.InRange(recorder.Commands.Count - commandsBefore, 1, 4);
        recorder.AssertZeroMutations();
        return result;
    }
}
