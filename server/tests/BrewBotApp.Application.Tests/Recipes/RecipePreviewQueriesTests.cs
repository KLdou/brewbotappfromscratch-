using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;
using BrewBotApp.Application.Recipes.Queries;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.Tests.Recipes;

public sealed class RecipePreviewQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid pilsnerMaltId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid saazHopId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid yeastId = Guid.Parse("20000000-0000-0000-0000-000000000003");
    private static readonly Guid styleId = Guid.Parse("30000000-0000-0000-0000-000000000001");
    private static readonly Guid policyId = Guid.Parse("40000000-0000-0000-0000-000000000001");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var readRepo = new PreviewRepoFake();
        var styleRepo = new StyleRepoFake();
        var calc = new BrewRecipeAndBatchCalculator();
        var access = new QueryAccessService(new ActorFake(ownerId));

        Assert.Throws<ArgumentNullException>(() =>
            new RecipePreviewQueries(null!, styleRepo, calc, access)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new RecipePreviewQueries(readRepo, null!, calc, access)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new RecipePreviewQueries(readRepo, styleRepo, null!, access)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new RecipePreviewQueries(readRepo, styleRepo, calc, null!)
        );
    }

    [Fact]
    public async Task PreviewAndCalculateAsync_respects_cancellation_and_authentication()
    {
        var readRepo = new PreviewRepoFake();
        var styleRepo = new StyleRepoFake();
        var queries = new RecipePreviewQueries(
            readRepo,
            styleRepo,
            new BrewRecipeAndBatchCalculator(),
            new QueryAccessService(new ActorFake(ownerId))
        );

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.PreviewAndCalculateAsync(new RecipePreviewQuery([]), cts.Token)
        );

        var unauthQueries = new RecipePreviewQueries(
            readRepo,
            styleRepo,
            new BrewRecipeAndBatchCalculator(),
            new QueryAccessService(new ActorFake(Guid.Empty))
        );
        var unauth = await unauthQueries.PreviewAndCalculateAsync(new RecipePreviewQuery([]));
        Assert.False(unauth.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, unauth.Error!.Kind);
        Assert.Equal(0, readRepo.CanonicalCalls);
    }

    [Fact]
    public async Task PreviewAndCalculateAsync_rejects_invalid_requests_and_step_cycles()
    {
        var queries = CreateQueries(new PreviewRepoFake(), new StyleRepoFake());

        Assert.Equal(
            QueryFailureKind.InvalidRequest,
            (await queries.PreviewAndCalculateAsync(null!)).Error!.Kind
        );
        Assert.Equal(
            QueryFailureKind.InvalidRequest,
            (
                await queries.PreviewAndCalculateAsync(
                    new RecipePreviewQuery([], BeerStyleId: Guid.Empty)
                )
            )
                .Error!
                .Kind
        );
        Assert.Equal(
            QueryFailureKind.InvalidRequest,
            (
                await queries.PreviewAndCalculateAsync(
                    new RecipePreviewQuery([], CalculationPolicyId: Guid.Empty)
                )
            )
                .Error!
                .Kind
        );
        Assert.Equal(
            QueryFailureKind.InvalidRequest,
            (
                await queries.PreviewAndCalculateAsync(
                    new RecipePreviewQuery(
                        [],
                        Targets: new RecipeTargetsInput(TargetVolumeMl: 20000m)
                    )
                )
            )
                .Error!
                .Kind
        );
        Assert.Equal(
            QueryFailureKind.InvalidRequest,
            (
                await queries.PreviewAndCalculateAsync(
                    new RecipePreviewQuery([], IbuMethod: (IbuMethod)999)
                )
            )
                .Error!
                .Kind
        );

        var cycleSteps = new RecipePreviewQuery(
            [],
            Steps:
            [
                new RecipeStepInput("Timed", 0, "Step A", ClientKey: "a", ParentStepClientKey: "b"),
                new RecipeStepInput("Timed", 1, "Step B", ClientKey: "b", ParentStepClientKey: "a"),
            ]
        );
        var cycleResult = await queries.PreviewAndCalculateAsync(cycleSteps);
        Assert.False(cycleResult.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, cycleResult.Error!.Kind);
    }

    [Fact]
    public async Task PreviewAndCalculateAsync_rejects_missing_or_inactive_canonical_or_kind_mismatch_or_missing_style_or_policy()
    {
        var readRepo = new PreviewRepoFake();
        readRepo.Canonicals[pilsnerMaltId] = new RecipeCanonicalIngredientSummary(
            pilsnerMaltId,
            "Malt",
            "Pilsner Malt",
            IsActive: true
        );
        readRepo.Canonicals[saazHopId] = new RecipeCanonicalIngredientSummary(
            saazHopId,
            "Hop",
            "Saaz",
            IsActive: false
        );

        var styleRepo = new StyleRepoFake();
        var queries = CreateQueries(readRepo, styleRepo);

        var missingCanonical = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery([
                new RecipeIngredientInput(
                    "Unknown",
                    100m,
                    "g",
                    0,
                    "Mash",
                    CanonicalIngredientId: Guid.NewGuid()
                ),
            ])
        );
        Assert.Equal(QueryFailureKind.NotFound, missingCanonical.Error!.Kind);
        Assert.Equal("CanonicalIngredientId", missingCanonical.Error.Field);

        var inactiveCanonical = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery([
                new RecipeIngredientInput(
                    "Saaz",
                    30m,
                    "g",
                    0,
                    "Boil",
                    CanonicalIngredientId: saazHopId
                ),
            ])
        );
        Assert.Equal(QueryFailureKind.NotFound, inactiveCanonical.Error!.Kind);
        Assert.Equal("CanonicalIngredientId", inactiveCanonical.Error.Field);

        var kindMismatch = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery([
                new RecipeIngredientInput(
                    "Pilsner",
                    4000m,
                    "g",
                    0,
                    "Mash",
                    CanonicalIngredientId: pilsnerMaltId,
                    IngredientKind: "Hop"
                ),
            ])
        );
        Assert.Equal(QueryFailureKind.InvalidRequest, kindMismatch.Error!.Kind);

        var missingStyle = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery([], BeerStyleId: styleId)
        );
        Assert.Equal(QueryFailureKind.NotFound, missingStyle.Error!.Kind);
        Assert.Equal("BeerStyleId", missingStyle.Error.Field);

        var missingPolicy = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery([], CalculationPolicyId: policyId)
        );
        Assert.Equal(QueryFailureKind.NotFound, missingPolicy.Error!.Kind);
        Assert.Equal("CalculationPolicyId", missingPolicy.Error.Field);
    }

    [Fact]
    public async Task PreviewAndCalculateAsync_calculates_full_recipe_with_style_comparison_and_nested_hop_timing()
    {
        var readRepo = new PreviewRepoFake();
        readRepo.Canonicals[pilsnerMaltId] = new RecipeCanonicalIngredientSummary(
            pilsnerMaltId,
            "Malt",
            "Pilsner Malt",
            IsActive: true
        );
        readRepo.Canonicals[saazHopId] = new RecipeCanonicalIngredientSummary(
            saazHopId,
            "Hop",
            "Saaz",
            IsActive: true
        );
        readRepo.Canonicals[yeastId] = new RecipeCanonicalIngredientSummary(
            yeastId,
            "Yeast",
            "W-34/70",
            IsActive: true
        );

        var styleRepo = new StyleRepoFake
        {
            Style = new BeerStyleDetails(
                styleId,
                "BJCP",
                "2021",
                "2021-v1",
                "3B",
                "Czech Premium Pale Lager",
                null,
                new BeerStyleRange(11.0m, 14.5m),
                new BeerStyleRange(2.5m, 5.0m),
                new BeerStyleRange(4.2m, 5.8m),
                new BeerStyleRange(30m, 45m),
                new BeerStyleRange(7m, 12m),
                new BeerStyleWaterTargets(
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    null
                ),
                null,
                true,
                DateTimeOffset.UtcNow
            ),
        };

        var queries = CreateQueries(readRepo, styleRepo);

        var query = new RecipePreviewQuery(
            Name: "Czech Pilsner",
            BeerStyleId: styleId,
            Targets: new RecipeTargetsInput(
                TargetVolumeMl: 20000m,
                TargetVolumeBasis: "IntoFermenter",
                EfficiencyPercent: 75m,
                EfficiencyBasis: "IntoFermenter"
            ),
            Ingredients:
            [
                new RecipeIngredientInput(
                    "Weyermann Pilsner",
                    4500m,
                    "g",
                    0,
                    "Mash",
                    ClientKey: "malt-1",
                    CanonicalIngredientId: pilsnerMaltId,
                    ColorEbc: 3.5m,
                    ExtractPercent: 80m,
                    ExtractBasis: "DryBasis",
                    MoisturePercent: 4m
                ),
                new RecipeIngredientInput(
                    "Saaz Bittering",
                    60m,
                    "g",
                    1,
                    "Boil",
                    ClientKey: "hop-1",
                    CanonicalIngredientId: saazHopId,
                    Form: "Pellet",
                    AlphaAcidPercent: 3.5m
                ),
                new RecipeIngredientInput(
                    "Saaz Aroma",
                    30m,
                    "g",
                    2,
                    "Boil",
                    ClientKey: "hop-2",
                    CanonicalIngredientId: saazHopId,
                    Form: "Pellet",
                    AlphaAcidPercent: 3.5m
                ),
                new RecipeIngredientInput(
                    "Saaz Dry Hop",
                    20m,
                    "g",
                    3,
                    "Fermentation",
                    ClientKey: "hop-dry",
                    CanonicalIngredientId: saazHopId,
                    Form: "Pellet",
                    AlphaAcidPercent: 3.5m
                ),
                new RecipeIngredientInput(
                    "Saflager W-34/70",
                    1m,
                    "each",
                    4,
                    "Fermentation",
                    ClientKey: "yeast-1",
                    CanonicalIngredientId: yeastId
                ),
            ],
            Steps:
            [
                new RecipeStepInput(
                    "Timed",
                    0,
                    "Boil 60 min",
                    ClientKey: "boil-root",
                    DurationSeconds: 3600
                ),
                new RecipeStepInput(
                    "Action",
                    0,
                    "Add Saaz 60 min",
                    ClientKey: "add-hop-1",
                    ParentStepClientKey: "boil-root",
                    IngredientClientKey: "hop-1",
                    RelativeOffsetSeconds: 0
                ),
                new RecipeStepInput(
                    "Action",
                    1,
                    "Add Saaz 10 min",
                    ClientKey: "add-hop-2",
                    ParentStepClientKey: "boil-root",
                    IngredientClientKey: "hop-2",
                    RelativeOffsetSeconds: 3000
                ),
            ],
            PreBoilVolumeMl: 23000m,
            YeastApparentAttenuationPercent: 78m
        );

        var result = await queries.PreviewAndCalculateAsync(query);

        Assert.True(result.IsSuccess);
        var preview = result.Value!;
        Assert.Equal(CalculationStatus.Success, preview.Status);
        Assert.NotNull(preview.Summary);
        Assert.Equal(
            MetricStatus.Calculated,
            preview.Summary!.OriginalGravity!.OriginalGravityBrix.Status
        );
        Assert.True(preview.Summary.OriginalGravity.OriginalGravityBrix.Value > 10m);
        Assert.Equal(MetricStatus.Calculated, preview.Summary.Bitterness!.TotalIbu.Status);
        Assert.True(preview.Summary.Bitterness.TotalIbu.Value > 10m);
        Assert.Equal(MetricStatus.Calculated, preview.Summary.Color!.Ebc.Status);
        Assert.Equal(
            MetricStatus.Calculated,
            preview.Summary.FermentationAndAlcohol!.AbvPercent.Status
        );

        Assert.NotNull(preview.BeerStyle);
        Assert.Equal("3B", preview.BeerStyle!.Code);
        Assert.NotNull(preview.StyleComparison);
        Assert.Equal(RecipeStyleMetricStatus.InRange, preview.StyleComparison!.OgBrix.Status);
        Assert.True(preview.ReadyToSave);
        Assert.Empty(preview.SaveReadinessIssues);

        // Dry hop excluded as non-thermal without missing inputs error.
        var skippedDry = Assert.Single(preview.SkippedFromCalculation);
        Assert.Equal("Saaz Dry Hop", skippedDry.OriginalName);
        Assert.Empty(preview.MissingInputs);
    }

    [Fact]
    public async Task PreviewAndCalculateAsync_HopForm_accepts_whole_leaf_and_cones_plugs_aliases_with_equal_positive_ibu()
    {
        var readRepo = new PreviewRepoFake();
        readRepo.Canonicals[pilsnerMaltId] = new RecipeCanonicalIngredientSummary(
            pilsnerMaltId,
            "Malt",
            "Pilsner Malt",
            IsActive: true
        );
        readRepo.Canonicals[saazHopId] = new RecipeCanonicalIngredientSummary(
            saazHopId,
            "Hop",
            "Saaz",
            IsActive: true
        );
        var queries = CreateQueries(readRepo, new StyleRepoFake());

        async Task<RecipePreviewResult> RunWithHopFormAsync(string? form)
        {
            var query = new RecipePreviewQuery(
                Name: "Hop Alias Preview",
                Targets: new RecipeTargetsInput(
                    TargetVolumeMl: 20000m,
                    TargetVolumeBasis: "IntoFermenter",
                    EfficiencyPercent: 75m,
                    EfficiencyBasis: "IntoFermenter"
                ),
                Ingredients:
                [
                    new RecipeIngredientInput(
                        "Weyermann Pilsner",
                        4500m,
                        "g",
                        0,
                        "Mash",
                        ClientKey: "malt-1",
                        CanonicalIngredientId: pilsnerMaltId,
                        ColorEbc: 3.5m,
                        ExtractPercent: 80m,
                        ExtractBasis: "DryBasis",
                        MoisturePercent: 4m
                    ),
                    new RecipeIngredientInput(
                        "Saaz Bittering",
                        40m,
                        "g",
                        1,
                        "Boil",
                        ClientKey: "hop-1",
                        CanonicalIngredientId: saazHopId,
                        Form: form,
                        AlphaAcidPercent: 5.0m
                    ),
                ],
                Steps:
                [
                    new RecipeStepInput(
                        "Timed",
                        0,
                        "Boil 60 min",
                        ClientKey: "boil-root",
                        DurationSeconds: 3600
                    ),
                    new RecipeStepInput(
                        "Action",
                        0,
                        "Add Saaz 60 min",
                        ClientKey: "add-hop-1",
                        ParentStepClientKey: "boil-root",
                        IngredientClientKey: "hop-1",
                        RelativeOffsetSeconds: 0
                    ),
                ],
                PreBoilVolumeMl: 23000m,
                YeastApparentAttenuationPercent: 78m
            );

            var res = await queries.PreviewAndCalculateAsync(query);
            Assert.True(res.IsSuccess, $"Unexpected error for form '{form}': {res.Error}");
            return res.Value!;
        }

        var wholeLeaf = await RunWithHopFormAsync("WholeLeaf");
        var cones = await RunWithHopFormAsync(" cones ");
        var wholeLeafSpaced = await RunWithHopFormAsync(" whole leaf ");
        var plugs = await RunWithHopFormAsync(" plugs ");
        var unknown = await RunWithHopFormAsync("cryo");

        Assert.Equal(MetricStatus.Calculated, wholeLeaf.Summary!.Bitterness!.TotalIbu.Status);
        Assert.True(wholeLeaf.Summary.Bitterness.TotalIbu.Value > 0m);
        Assert.Equal(MetricStatus.Calculated, cones.Summary!.Bitterness!.TotalIbu.Status);
        Assert.Equal(
            wholeLeaf.Summary.Bitterness.TotalIbu.Value,
            cones.Summary.Bitterness.TotalIbu.Value
        );
        Assert.Equal(
            wholeLeaf.Summary.Bitterness.TotalIbu.Value,
            wholeLeafSpaced.Summary!.Bitterness!.TotalIbu.Value
        );
        Assert.Equal(MetricStatus.Calculated, plugs.Summary!.Bitterness!.TotalIbu.Status);
        Assert.True(plugs.Summary.Bitterness.TotalIbu.Value > 0m);
        Assert.Empty(cones.MissingInputs);
        Assert.Empty(plugs.MissingInputs);
        Assert.Contains(unknown.MissingInputs, m => m.Code == DiagnosticCodes.MissingHopForm);
    }

    [Fact]
    public async Task PreviewAndCalculateAsync_uses_calculation_policy_default_efficiency_when_omitted()
    {
        var readRepo = new PreviewRepoFake
        {
            Policy = new RecipeCalculationPolicySummary(
                policyId,
                "default-homebrew",
                1,
                72m,
                "IntoFermenter"
            ),
        };
        readRepo.Canonicals[pilsnerMaltId] = new RecipeCanonicalIngredientSummary(
            pilsnerMaltId,
            "Malt",
            "Pilsner Malt",
            IsActive: true
        );

        var queries = CreateQueries(readRepo, new StyleRepoFake());
        var result = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery(
                Name: "Policy Draft",
                CalculationPolicyId: policyId,
                Targets: new RecipeTargetsInput(20000m, "IntoFermenter"),
                Ingredients:
                [
                    new RecipeIngredientInput(
                        "Pilsner",
                        4000m,
                        "g",
                        0,
                        "Mash",
                        CanonicalIngredientId: pilsnerMaltId,
                        ExtractPercent: 80m,
                        ExtractBasis: "AsIs"
                    ),
                ]
            )
        );

        Assert.True(result.IsSuccess);
        var preview = result.Value!;
        Assert.Equal(
            MetricStatus.Calculated,
            preview.Summary!.OriginalGravity!.OriginalGravitySg.Status
        );
        Assert.Contains(preview.Assumptions, a => a.Source == AssumptionSource.PolicyDefault);
    }

    [Fact]
    public async Task PreviewAndCalculateAsync_handles_missing_volume_empty_fermentables_and_unknown_extract_without_invalid_input()
    {
        var readRepo = new PreviewRepoFake();
        var queries = CreateQueries(readRepo, new StyleRepoFake());

        // 1. Missing TargetVolumeMl -> Unavailable + not ready to save.
        var noVol = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery(
                Name: "No Volume",
                Ingredients:
                [
                    new RecipeIngredientInput(
                        "Mystery Malt",
                        4000m,
                        "g",
                        0,
                        "Mash",
                        IngredientKind: "Malt"
                    ),
                ]
            )
        );
        Assert.True(noVol.IsSuccess);
        Assert.Equal(CalculationStatus.Unavailable, noVol.Value!.Status);
        Assert.False(noVol.Value.ReadyToSave);
        Assert.Contains(noVol.Value.MissingInputs, m => m.Field == "TargetVolumeMl");
        Assert.True(noVol.Value.Ingredients[0].RequiresCanonicalMapping);

        // 2. Zero fermentables, boil hops with step duration -> Partial IBU without calculator InvalidInput crash.
        var hopsOnly = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery(
                Targets: new RecipeTargetsInput(20000m, "IntoFermenter"),
                Ingredients:
                [
                    new RecipeIngredientInput(
                        "Cascade",
                        25m,
                        "g",
                        0,
                        "Boil",
                        ClientKey: "h1",
                        IngredientKind: "Hop",
                        Form: "Pellet",
                        AlphaAcidPercent: 6.0m
                    ),
                ],
                Steps:
                [
                    new RecipeStepInput(
                        "Timed",
                        0,
                        "Boil",
                        IngredientClientKey: "h1",
                        DurationSeconds: 1800
                    ),
                ],
                BoilGravitySg: 1.045m
            )
        );
        Assert.True(hopsOnly.IsSuccess);
        Assert.Equal(CalculationStatus.Partial, hopsOnly.Value!.Status);
        Assert.Null(hopsOnly.Value.Summary!.OriginalGravity);
        Assert.Equal(MetricStatus.Calculated, hopsOnly.Value.Summary.Bitterness!.TotalIbu.Status);
        Assert.Contains(hopsOnly.Value.MissingInputs, m => m.Field == "Fermentables");

        // 3. Zero efficiency percent -> does not fail with InvalidRequest/InvalidInput; reports missing/unavailable.
        var zeroEff = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery(
                Name: "Zero Eff",
                Targets: new RecipeTargetsInput(
                    20000m,
                    "IntoFermenter",
                    EfficiencyPercent: 0m,
                    EfficiencyBasis: "IntoFermenter"
                ),
                Ingredients:
                [
                    new RecipeIngredientInput(
                        "Malt",
                        4000m,
                        "g",
                        0,
                        "Mash",
                        IngredientKind: "Malt",
                        ExtractPercent: 80m,
                        ExtractBasis: "AsIs"
                    ),
                ]
            )
        );
        Assert.True(zeroEff.IsSuccess);
        Assert.Contains(zeroEff.Value!.MissingInputs, m => m.Field == "EfficiencyPercent");

        // 4. Liquid extract in ml with density -> Derived mass assumption + Color EBC null stays Unknown in comparison.
        var liquidMalt = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery(
                Name: "Liquid Draft",
                Targets: new RecipeTargetsInput(
                    20000m,
                    "IntoFermenter",
                    EfficiencyPercent: 100m,
                    EfficiencyBasis: "IntoFermenter"
                ),
                Ingredients:
                [
                    new RecipeIngredientInput(
                        "LME",
                        2000m,
                        "ml",
                        0,
                        "Boil",
                        IngredientKind: "Adjunct",
                        ExtractPercent: 80m,
                        ExtractBasis: "AsIs",
                        DensityGPerMl: 1.38m
                    ),
                    new RecipeIngredientInput(
                        "Special Each",
                        1m,
                        "each",
                        1,
                        "Mash",
                        IngredientKind: "Malt"
                    ),
                ]
            )
        );
        Assert.True(liquidMalt.IsSuccess);
        Assert.Contains(liquidMalt.Value!.Assumptions, a => a.Source == AssumptionSource.Derived);
        Assert.Contains(
            liquidMalt.Value.SkippedFromCalculation,
            s => s.OriginalName == "Special Each"
        );

        // 5. Volume * Density overflow returns InvalidRequest instead of throwing OverflowException.
        var overflowResult = await queries.PreviewAndCalculateAsync(
            new RecipePreviewQuery(
                Name: "Overflow Draft",
                Targets: new RecipeTargetsInput(20000m, "IntoFermenter"),
                Ingredients:
                [
                    new RecipeIngredientInput(
                        "Huge Extract",
                        1_000_000_000m,
                        "ml",
                        0,
                        "Boil",
                        IngredientKind: "Adjunct",
                        ExtractPercent: 80m,
                        ExtractBasis: "AsIs",
                        DensityGPerMl: 5000m
                    ),
                ]
            )
        );
        Assert.False(overflowResult.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, overflowResult.Error!.Kind);
        Assert.Equal("Ingredients[0].Amount", overflowResult.Error.Field);
    }

    [Fact]
    public async Task PreviewAndCalculateAsync_resolves_whirlpool_step_offsets_skips_out_of_range_and_uses_next_valid_step()
    {
        var queries = CreateQueries(new PreviewRepoFake(), new StyleRepoFake());
        var malt = new RecipeIngredientInput(
            "Pilsner Malt",
            4000m,
            "g",
            0,
            "Mash",
            ClientKey: "malt-1",
            IngredientKind: "Malt",
            ExtractPercent: 80m,
            ExtractBasis: "DryBasis",
            MoisturePercent: 4m,
            ColorEbc: 3.5m
        );
        var wpHop = new RecipeIngredientInput(
            "Magnum Whirlpool",
            30m,
            "g",
            1,
            "Whirlpool",
            ClientKey: "wp-hop",
            IngredientKind: "Hop",
            Form: "Pellet",
            AlphaAcidPercent: 12m
        );

        async Task<RecipePreviewResult> RunWithSteps(IReadOnlyList<RecipeStepInput> steps)
        {
            var res = await queries.PreviewAndCalculateAsync(
                new RecipePreviewQuery(
                    Name: "Whirlpool Timing",
                    Targets: new RecipeTargetsInput(
                        20000m,
                        "IntoFermenter",
                        EfficiencyPercent: 75m,
                        EfficiencyBasis: "IntoFermenter"
                    ),
                    Ingredients: [malt, wpHop],
                    Steps: steps,
                    PreBoilVolumeMl: 24000m
                )
            );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            return res.Value!;
        }

        var parent600 = new RecipeStepInput(
            "Timed",
            0,
            "Whirlpool 10m",
            ClientKey: "wp-parent",
            DurationSeconds: 600,
            TemperatureMinC: 80m,
            TemperatureMaxC: 80m
        );

        var offset500 = await RunWithSteps([
            parent600,
            new(
                "Action",
                1,
                "Add at 500s",
                ParentStepClientKey: "wp-parent",
                IngredientClientKey: "wp-hop",
                RelativeOffsetSeconds: 500
            ),
        ]);
        var direct100At80 = await RunWithSteps([
            new(
                "Timed",
                0,
                "Direct 100s @ 80C",
                IngredientClientKey: "wp-hop",
                DurationSeconds: 100,
                TemperatureMinC: 80m,
                TemperatureMaxC: 80m
            ),
        ]);
        Assert.DoesNotContain(offset500.MissingInputs, m => m.Code == "MissingHopWhirlpoolTime");
        Assert.True(offset500.Summary!.Bitterness!.TotalIbu.Value > 0m);
        Assert.Equal(
            direct100At80.Summary!.Bitterness!.TotalIbu.Value,
            offset500.Summary!.Bitterness!.TotalIbu.Value
        );

        var offset600 = await RunWithSteps([
            parent600,
            new(
                "Action",
                1,
                "Add at 600s",
                ParentStepClientKey: "wp-parent",
                IngredientClientKey: "wp-hop",
                RelativeOffsetSeconds: 600
            ),
        ]);
        Assert.DoesNotContain(offset600.MissingInputs, m => m.Code == "MissingHopWhirlpoolTime");
        Assert.Equal(0m, offset600.Summary!.Bitterness!.TotalIbu.Value);

        var offset700 = await RunWithSteps([
            parent600,
            new(
                "Action",
                1,
                "Add at 700s",
                ParentStepClientKey: "wp-parent",
                IngredientClientKey: "wp-hop",
                RelativeOffsetSeconds: 700
            ),
        ]);
        Assert.Contains(offset700.MissingInputs, m => m.Code == "MissingHopWhirlpoolTime");
        Assert.Equal(CalculationStatus.Partial, offset700.Status);
        Assert.Equal(MetricStatus.Unavailable, offset700.Summary!.Bitterness!.TotalIbu.Status);
        Assert.Null(offset700.Summary.Bitterness.TotalIbu.Value);
        Assert.True(offset700.Summary.OriginalGravity!.OriginalGravityBrix.Value > 0m);
        Assert.True(offset700.Summary.Color!.Ebc.Value > 0m);

        var fallbackToSecond = await RunWithSteps([
            parent600 with
            {
                TemperatureMinC = 95m,
                TemperatureMaxC = 95m,
            },
            new(
                "Action",
                1,
                "Invalid offset 700",
                ParentStepClientKey: "wp-parent",
                IngredientClientKey: "wp-hop",
                RelativeOffsetSeconds: 700,
                TemperatureMinC: 95m,
                TemperatureMaxC: 95m
            ),
            new(
                "Timed",
                2,
                "Whirlpool 2",
                ClientKey: "wp-parent-2",
                DurationSeconds: 600,
                TemperatureMinC: 80m,
                TemperatureMaxC: 80m
            ),
            new(
                "Action",
                3,
                "Valid offset 300",
                ParentStepClientKey: "wp-parent-2",
                IngredientClientKey: "wp-hop",
                RelativeOffsetSeconds: 300
            ),
        ]);
        var direct300At80 = await RunWithSteps([
            new(
                "Timed",
                0,
                "Direct 300s @ 80C",
                IngredientClientKey: "wp-hop",
                DurationSeconds: 300,
                TemperatureMinC: 80m,
                TemperatureMaxC: 80m
            ),
        ]);
        Assert.DoesNotContain(
            fallbackToSecond.MissingInputs,
            m => m.Code == "MissingHopWhirlpoolTime"
        );
        Assert.Equal(
            direct300At80.Summary!.Bitterness!.TotalIbu.Value,
            fallbackToSecond.Summary!.Bitterness!.TotalIbu.Value
        );

        var ownDuration = await RunWithSteps([
            parent600,
            new(
                "Action",
                1,
                "Own 300s",
                ParentStepClientKey: "wp-parent",
                IngredientClientKey: "wp-hop",
                DurationSeconds: 300,
                RelativeOffsetSeconds: 700
            ),
        ]);
        Assert.Equal(
            direct300At80.Summary.Bitterness.TotalIbu.Value,
            ownDuration.Summary!.Bitterness!.TotalIbu.Value
        );

        var inheritedParent = await RunWithSteps([
            parent600,
            new(
                "Action",
                1,
                "Inherit 600s",
                ParentStepClientKey: "wp-parent",
                IngredientClientKey: "wp-hop"
            ),
        ]);
        Assert.True(
            inheritedParent.Summary!.Bitterness!.TotalIbu.Value
                > direct300At80.Summary.Bitterness.TotalIbu.Value
        );

        var missingTemp = await RunWithSteps([
            new(
                "Timed",
                0,
                "Whirlpool 300s no temp",
                IngredientClientKey: "wp-hop",
                DurationSeconds: 300
            ),
        ]);
        Assert.DoesNotContain(missingTemp.MissingInputs, m => m.Code == "MissingHopWhirlpoolTime");
        Assert.Contains(
            missingTemp.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingWhirlpoolTemperature
        );
    }

    private static RecipePreviewQueries CreateQueries(
        PreviewRepoFake readRepo,
        StyleRepoFake styleRepo
    ) =>
        new(
            readRepo,
            styleRepo,
            new BrewRecipeAndBatchCalculator(),
            new QueryAccessService(new ActorFake(ownerId))
        );

    private sealed class ActorFake(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => false;
    }

    [Fact]
    public async Task PreviewAndCalculateAsync_distinguishes_no_hops_and_zero_exposure_from_unknown_whirlpool_time_with_style_comparison()
    {
        var styleId = Guid.Parse("30000000-0000-0000-0000-000000000322");
        var styleRepo = new StyleRepoFake
        {
            Style = new BeerStyleDetails(
                styleId,
                "BJCP",
                "2021",
                "2021-v1",
                "3B",
                "Czech Premium Pale Lager",
                null,
                new BeerStyleRange(11.0m, 14.5m),
                new BeerStyleRange(2.5m, 5.0m),
                new BeerStyleRange(4.2m, 5.8m),
                new BeerStyleRange(30m, 45m),
                new BeerStyleRange(7m, 12m),
                new BeerStyleWaterTargets(
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    null
                ),
                null,
                true,
                DateTimeOffset.UtcNow
            ),
        };
        var queries = CreateQueries(new PreviewRepoFake(), styleRepo);

        var malt = new RecipeIngredientInput(
            "Pilsner Malt",
            4000m,
            "g",
            0,
            "Mash",
            ClientKey: "malt-1",
            IngredientKind: "Malt",
            ExtractPercent: 80m,
            ExtractBasis: "DryBasis",
            MoisturePercent: 4m,
            ColorEbc: 3.5m
        );
        var wpHop = new RecipeIngredientInput(
            "Magnum Whirlpool",
            30m,
            "g",
            1,
            "Whirlpool",
            ClientKey: "wp-hop",
            IngredientKind: "Hop",
            Form: "Pellet",
            AlphaAcidPercent: 12m
        );
        var boilHop = new RecipeIngredientInput(
            "Magnum Boil",
            20m,
            "g",
            2,
            "Boil",
            ClientKey: "boil-hop",
            IngredientKind: "Hop",
            Form: "Pellet",
            AlphaAcidPercent: 12m
        );
        var parent600 = new RecipeStepInput(
            "Timed",
            0,
            "Whirlpool 10m",
            ClientKey: "wp-parent",
            DurationSeconds: 600,
            TemperatureMinC: 80m,
            TemperatureMaxC: 80m
        );

        async Task<RecipePreviewResult> RunAsync(
            IReadOnlyList<RecipeIngredientInput> ingredients,
            IReadOnlyList<RecipeStepInput> steps
        )
        {
            var res = await queries.PreviewAndCalculateAsync(
                new RecipePreviewQuery(
                    Name: "Whirlpool IBU Preview",
                    BeerStyleId: styleId,
                    Targets: new RecipeTargetsInput(
                        20000m,
                        "IntoFermenter",
                        EfficiencyPercent: 75m,
                        EfficiencyBasis: "IntoFermenter"
                    ),
                    Ingredients: ingredients,
                    Steps: steps,
                    PreBoilVolumeMl: 24000m,
                    YeastApparentAttenuationPercent: 78m
                )
            );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            return res.Value!;
        }

        // 1. No hops -> genuine 0 IBU
        var noHops = await RunAsync([malt], []);
        Assert.Equal(MetricStatus.Calculated, noHops.Summary!.Bitterness!.TotalIbu.Status);
        Assert.Equal(0m, noHops.Summary.Bitterness.TotalIbu.Value);
        Assert.Equal(RecipeStyleMetricStatus.BelowRange, noHops.StyleComparison!.Ibu.Status);

        // 2. Offset 600 of 600 -> genuine 0s exposure -> 0 IBU
        var offset600 = await RunAsync(
            [malt, wpHop],
            [
                parent600,
                new(
                    "Action",
                    1,
                    "Add at 600s",
                    ParentStepClientKey: "wp-parent",
                    IngredientClientKey: "wp-hop",
                    RelativeOffsetSeconds: 600
                ),
            ]
        );
        Assert.DoesNotContain(offset600.MissingInputs, m => m.Code == "MissingHopWhirlpoolTime");
        Assert.Equal(MetricStatus.Calculated, offset600.Summary!.Bitterness!.TotalIbu.Status);
        Assert.Equal(0m, offset600.Summary.Bitterness.TotalIbu.Value);
        Assert.Equal(RecipeStyleMetricStatus.BelowRange, offset600.StyleComparison!.Ibu.Status);

        // 3. Offset 700 of 600 (no usable step) -> MissingHopWhirlpoolTime, Unavailable IBU (null), Unknown style comparison, OG & Color retained
        var offset700 = await RunAsync(
            [malt, wpHop],
            [
                parent600,
                new(
                    "Action",
                    1,
                    "Add at 700s",
                    ParentStepClientKey: "wp-parent",
                    IngredientClientKey: "wp-hop",
                    RelativeOffsetSeconds: 700
                ),
            ]
        );
        Assert.Equal(CalculationStatus.Partial, offset700.Status);
        Assert.Contains(offset700.MissingInputs, m => m.Code == "MissingHopWhirlpoolTime");
        Assert.Equal(MetricStatus.Unavailable, offset700.Summary!.Bitterness!.TotalIbu.Status);
        Assert.Null(offset700.Summary.Bitterness.TotalIbu.Value);
        Assert.Equal(RecipeStyleMetricStatus.Unknown, offset700.StyleComparison!.Ibu.Status);
        Assert.True(offset700.Summary.OriginalGravity!.OriginalGravityBrix.Value > 0m);
        Assert.True(offset700.Summary.Color!.Ebc.Value > 0m);

        // 4. Offset 700 + valid second hop -> partial known contribution preserved with MetricStatus.Partial and excluded ID
        var partialKnown = await RunAsync(
            [malt, wpHop, boilHop],
            [
                parent600,
                new(
                    "Action",
                    1,
                    "Add at 700s",
                    ParentStepClientKey: "wp-parent",
                    IngredientClientKey: "wp-hop",
                    RelativeOffsetSeconds: 700
                ),
                new(
                    "Timed",
                    2,
                    "Boil 60m",
                    IngredientClientKey: "boil-hop",
                    DurationSeconds: 3600,
                    TemperatureMinC: 100m,
                    TemperatureMaxC: 100m
                ),
            ]
        );
        Assert.Equal(CalculationStatus.Partial, partialKnown.Status);
        Assert.Contains(partialKnown.MissingInputs, m => m.Code == "MissingHopWhirlpoolTime");
        Assert.Equal(MetricStatus.Partial, partialKnown.Summary!.Bitterness!.TotalIbu.Status);
        Assert.True(partialKnown.Summary.Bitterness.TotalIbu.Value > 0m);
        Assert.Contains("wp-hop", partialKnown.Summary.Bitterness.ExcludedHopIds);

        // 5. Offset 700 + valid boil hop + boil hop missing AA% -> Partial with both excluded IDs
        var missingAaBoilHop = new RecipeIngredientInput(
            "Mystery Boil",
            15m,
            "g",
            3,
            "Boil",
            ClientKey: "no-aa-hop",
            IngredientKind: "Hop",
            Form: "Pellet",
            AlphaAcidPercent: null
        );
        var partialWithExistingExclusion = await RunAsync(
            [malt, wpHop, boilHop, missingAaBoilHop],
            [
                parent600,
                new(
                    "Action",
                    1,
                    "Add at 700s",
                    ParentStepClientKey: "wp-parent",
                    IngredientClientKey: "wp-hop",
                    RelativeOffsetSeconds: 700
                ),
                new(
                    "Timed",
                    2,
                    "Boil 60m",
                    IngredientClientKey: "boil-hop",
                    DurationSeconds: 3600,
                    TemperatureMinC: 100m,
                    TemperatureMaxC: 100m
                ),
                new(
                    "Timed",
                    3,
                    "Boil 30m",
                    IngredientClientKey: "no-aa-hop",
                    DurationSeconds: 1800,
                    TemperatureMinC: 100m,
                    TemperatureMaxC: 100m
                ),
            ]
        );
        Assert.Equal(CalculationStatus.Partial, partialWithExistingExclusion.Status);
        Assert.Equal(
            MetricStatus.Partial,
            partialWithExistingExclusion.Summary!.Bitterness!.TotalIbu.Status
        );
        Assert.True(partialWithExistingExclusion.Summary.Bitterness.TotalIbu.Value > 0m);
        Assert.Contains(
            "no-aa-hop",
            partialWithExistingExclusion.Summary.Bitterness.ExcludedHopIds
        );
        Assert.Contains("wp-hop", partialWithExistingExclusion.Summary.Bitterness.ExcludedHopIds);

        // 6. Offset 700 + only boil hop missing AA% -> Unavailable preserved with both excluded IDs
        var unavailableWithSkipped = await RunAsync(
            [malt, wpHop, missingAaBoilHop],
            [
                parent600,
                new(
                    "Action",
                    1,
                    "Add at 700s",
                    ParentStepClientKey: "wp-parent",
                    IngredientClientKey: "wp-hop",
                    RelativeOffsetSeconds: 700
                ),
                new(
                    "Timed",
                    2,
                    "Boil 30m",
                    IngredientClientKey: "no-aa-hop",
                    DurationSeconds: 1800,
                    TemperatureMinC: 100m,
                    TemperatureMaxC: 100m
                ),
            ]
        );
        Assert.Equal(CalculationStatus.Partial, unavailableWithSkipped.Status);
        Assert.Equal(
            MetricStatus.Unavailable,
            unavailableWithSkipped.Summary!.Bitterness!.TotalIbu.Status
        );
        Assert.Null(unavailableWithSkipped.Summary.Bitterness.TotalIbu.Value);
        Assert.Equal(
            RecipeStyleMetricStatus.Unknown,
            unavailableWithSkipped.StyleComparison!.Ibu.Status
        );
        Assert.Contains("no-aa-hop", unavailableWithSkipped.Summary.Bitterness.ExcludedHopIds);
        Assert.Contains("wp-hop", unavailableWithSkipped.Summary.Bitterness.ExcludedHopIds);
    }

    [Fact]
    public async Task PreviewAndCalculateAsync_marks_mixed_unknown_thermal_hops_partial_and_preserves_exclusions_in_hop_only_branch()
    {
        var queries = CreateQueries(new PreviewRepoFake(), new StyleRepoFake());

        var wpHop = new RecipeIngredientInput(
            "Magnum Whirlpool",
            30m,
            "g",
            0,
            "Whirlpool",
            ClientKey: "wp-hop",
            IngredientKind: "Hop",
            Form: "Pellet",
            AlphaAcidPercent: 12m
        );
        var boilHop = new RecipeIngredientInput(
            "Magnum Boil",
            20m,
            "g",
            1,
            "Boil",
            ClientKey: "boil-hop",
            IngredientKind: "Hop",
            Form: "Pellet",
            AlphaAcidPercent: 12m
        );
        var missingAaBoilHop = new RecipeIngredientInput(
            "Mystery Boil",
            15m,
            "g",
            2,
            "Boil",
            ClientKey: "no-aa-hop",
            IngredientKind: "Hop",
            Form: "Pellet",
            AlphaAcidPercent: null
        );
        var parent600 = new RecipeStepInput(
            "Timed",
            0,
            "Whirlpool 10m",
            ClientKey: "wp-parent",
            DurationSeconds: 600,
            TemperatureMinC: 80m,
            TemperatureMaxC: 80m
        );

        async Task<RecipePreviewResult> RunHopOnlyAsync(
            IReadOnlyList<RecipeIngredientInput> ingredients,
            IReadOnlyList<RecipeStepInput> steps
        )
        {
            var res = await queries.PreviewAndCalculateAsync(
                new RecipePreviewQuery(
                    Name: "Hop-Only Thermal Preview",
                    Targets: new RecipeTargetsInput(20000m, "IntoFermenter"),
                    Ingredients: ingredients,
                    Steps: steps,
                    BoilGravitySg: 1.045m
                )
            );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            return res.Value!;
        }

        // 1. Mixed skipped whirlpool + valid boil hop -> Partial metric with excluded wp-hop
        var mixed = await RunHopOnlyAsync(
            [wpHop, boilHop],
            [
                parent600,
                new(
                    "Action",
                    1,
                    "Add at 700s",
                    ParentStepClientKey: "wp-parent",
                    IngredientClientKey: "wp-hop",
                    RelativeOffsetSeconds: 700
                ),
                new("Timed", 2, "Boil 60m", IngredientClientKey: "boil-hop", DurationSeconds: 3600),
            ]
        );
        Assert.Equal(CalculationStatus.Partial, mixed.Status);
        Assert.Contains(mixed.MissingInputs, m => m.Code == "MissingHopWhirlpoolTime");
        Assert.Equal(MetricStatus.Partial, mixed.Summary!.Bitterness!.TotalIbu.Status);
        Assert.True(mixed.Summary.Bitterness.TotalIbu.Value > 0m);
        Assert.Contains("wp-hop", mixed.Summary.Bitterness.ExcludedHopIds);

        // 2. Mixed skipped whirlpool + valid boil hop + boil hop missing AA% -> Partial with both excluded IDs
        var mixedWithExistingExclusion = await RunHopOnlyAsync(
            [wpHop, boilHop, missingAaBoilHop],
            [
                parent600,
                new(
                    "Action",
                    1,
                    "Add at 700s",
                    ParentStepClientKey: "wp-parent",
                    IngredientClientKey: "wp-hop",
                    RelativeOffsetSeconds: 700
                ),
                new("Timed", 2, "Boil 60m", IngredientClientKey: "boil-hop", DurationSeconds: 3600),
                new(
                    "Timed",
                    3,
                    "Boil 30m",
                    IngredientClientKey: "no-aa-hop",
                    DurationSeconds: 1800
                ),
            ]
        );
        Assert.Equal(CalculationStatus.Partial, mixedWithExistingExclusion.Status);
        Assert.Equal(
            MetricStatus.Partial,
            mixedWithExistingExclusion.Summary!.Bitterness!.TotalIbu.Status
        );
        Assert.True(mixedWithExistingExclusion.Summary.Bitterness.TotalIbu.Value > 0m);
        Assert.Contains("no-aa-hop", mixedWithExistingExclusion.Summary.Bitterness.ExcludedHopIds);
        Assert.Contains("wp-hop", mixedWithExistingExclusion.Summary.Bitterness.ExcludedHopIds);

        // 3. Skipped whirlpool + only boil hop missing AA% -> Unavailable preserved with both excluded IDs
        var unavailableHopOnly = await RunHopOnlyAsync(
            [wpHop, missingAaBoilHop],
            [
                parent600,
                new(
                    "Action",
                    1,
                    "Add at 700s",
                    ParentStepClientKey: "wp-parent",
                    IngredientClientKey: "wp-hop",
                    RelativeOffsetSeconds: 700
                ),
                new(
                    "Timed",
                    2,
                    "Boil 30m",
                    IngredientClientKey: "no-aa-hop",
                    DurationSeconds: 1800
                ),
            ]
        );
        Assert.Equal(CalculationStatus.Unavailable, unavailableHopOnly.Status);
        Assert.Equal(
            MetricStatus.Unavailable,
            unavailableHopOnly.Summary!.Bitterness!.TotalIbu.Status
        );
        Assert.Null(unavailableHopOnly.Summary.Bitterness.TotalIbu.Value);
        Assert.Contains("no-aa-hop", unavailableHopOnly.Summary.Bitterness.ExcludedHopIds);
        Assert.Contains("wp-hop", unavailableHopOnly.Summary.Bitterness.ExcludedHopIds);
    }

    [Fact]
    public async Task PreviewAndCalculateAsync_partial_og_withholds_predicted_fg_and_abv_while_preserving_independent_color_and_ibu()
    {
        var readRepo = new PreviewRepoFake();
        readRepo.Canonicals[pilsnerMaltId] = new RecipeCanonicalIngredientSummary(
            pilsnerMaltId,
            "Malt",
            "Pilsner Malt",
            IsActive: true
        );
        readRepo.Canonicals[saazHopId] = new RecipeCanonicalIngredientSummary(
            saazHopId,
            "Hop",
            "Saaz",
            IsActive: true
        );

        var styleRepo = new StyleRepoFake
        {
            Style = new BeerStyleDetails(
                styleId,
                "BJCP",
                "2021",
                "2021-v1",
                "3B",
                "Czech Premium Pale Lager",
                null,
                new BeerStyleRange(11.0m, 14.5m),
                new BeerStyleRange(2.5m, 5.0m),
                new BeerStyleRange(4.2m, 5.8m),
                new BeerStyleRange(30m, 45m),
                new BeerStyleRange(7m, 12m),
                new BeerStyleWaterTargets(
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    new BeerStyleRange(null, null),
                    null
                ),
                null,
                true,
                DateTimeOffset.UtcNow
            ),
        };

        var queries = CreateQueries(readRepo, styleRepo);

        RecipePreviewQuery BuildQuery(decimal? secondExtractPercent) =>
            new(
                Name: "Partial Extract Preview",
                BeerStyleId: styleId,
                Targets: new RecipeTargetsInput(
                    TargetVolumeMl: 20000m,
                    TargetVolumeBasis: "IntoFermenter",
                    EfficiencyPercent: 75m,
                    EfficiencyBasis: "IntoFermenter"
                ),
                Ingredients:
                [
                    new RecipeIngredientInput(
                        "Pilsner Malt",
                        4000m,
                        "g",
                        0,
                        "Mash",
                        ClientKey: "malt-1",
                        CanonicalIngredientId: pilsnerMaltId,
                        ColorEbc: 4.0m,
                        ExtractPercent: 80m,
                        ExtractBasis: "AsIs"
                    ),
                    new RecipeIngredientInput(
                        "Specialty Malt Missing Extract",
                        1000m,
                        "g",
                        1,
                        "Mash",
                        ClientKey: "malt-2",
                        CanonicalIngredientId: pilsnerMaltId,
                        ColorEbc: 20.0m,
                        ExtractPercent: secondExtractPercent,
                        ExtractBasis: "AsIs"
                    ),
                    new RecipeIngredientInput(
                        "Saaz Bittering",
                        60m,
                        "g",
                        2,
                        "Boil",
                        ClientKey: "hop-1",
                        CanonicalIngredientId: saazHopId,
                        Form: "Pellet",
                        AlphaAcidPercent: 3.5m
                    ),
                ],
                Steps:
                [
                    new RecipeStepInput(
                        "Timed",
                        0,
                        "Boil 60 min",
                        ClientKey: "boil-root",
                        DurationSeconds: 3600
                    ),
                    new RecipeStepInput(
                        "Action",
                        0,
                        "Add Saaz 60 min",
                        ClientKey: "add-hop-1",
                        ParentStepClientKey: "boil-root",
                        IngredientClientKey: "hop-1",
                        RelativeOffsetSeconds: 0
                    ),
                ],
                BoilGravitySg: 1.050m,
                YeastApparentAttenuationPercent: 78m
            );

        // 1. Partial OG (second fermentable missing extract) -> partial OG, diagnostic, EBC & IBU preserved; predicted FG & ABV withheld
        var partialResult = await queries.PreviewAndCalculateAsync(BuildQuery(null));
        Assert.True(partialResult.IsSuccess);
        var partial = partialResult.Value!;
        Assert.Equal(CalculationStatus.Partial, partial.Status);
        Assert.Contains(
            partial.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingFermentableExtract && m.TargetId == "malt-2"
        );
        Assert.NotNull(partial.Summary);
        Assert.Equal(
            MetricStatus.Partial,
            partial.Summary!.OriginalGravity!.OriginalGravitySg.Status
        );
        Assert.NotNull(partial.Summary.OriginalGravity.OriginalGravitySg.Value);
        Assert.Equal(MetricStatus.Calculated, partial.Summary.Color!.Ebc.Status);
        Assert.True(partial.Summary.Color.Ebc.Value > 0m);
        Assert.Equal(MetricStatus.Calculated, partial.Summary.Bitterness!.TotalIbu.Status);
        Assert.True(partial.Summary.Bitterness.TotalIbu.Value > 0m);

        Assert.DoesNotContain(partial.Assumptions, a => a.ParameterName == "AbvBasis");
        Assert.DoesNotContain(
            partial.Assumptions,
            a => a.ParameterName == nameof(RecipeSummaryRequest.YeastApparentAttenuationPercent)
        );

        if (partial.Summary.FermentationAndAlcohol is { } partialFerm)
        {
            Assert.NotEqual(MetricStatus.Calculated, partialFerm.OriginalGravitySg.Status);
            Assert.Equal(MetricStatus.Unavailable, partialFerm.PredictedFinalGravitySg.Status);
            Assert.Null(partialFerm.PredictedFinalGravitySg.Value);
            Assert.Equal(MetricStatus.Unavailable, partialFerm.PredictedFinalGravityBrix.Status);
            Assert.Null(partialFerm.PredictedFinalGravityBrix.Value);
            Assert.Equal(MetricStatus.Unavailable, partialFerm.AbvPercent.Status);
            Assert.Null(partialFerm.AbvPercent.Value);
            Assert.Equal(MetricStatus.Unavailable, partialFerm.CaloriesKcalPer100Ml.Status);
            Assert.Null(partialFerm.CaloriesKcalPer100Ml.Value);
            Assert.Equal(MetricStatus.Unavailable, partialFerm.RealExtractPlato.Status);
            Assert.Null(partialFerm.RealExtractPlato.Value);
        }

        Assert.NotNull(partial.StyleComparison);
        Assert.NotNull(partial.StyleComparison!.OgBrix.CalculatedValue);
        Assert.NotEqual(RecipeStyleMetricStatus.Unknown, partial.StyleComparison.Ibu.Status);
        Assert.NotEqual(RecipeStyleMetricStatus.Unknown, partial.StyleComparison.ColorEbc.Status);
        Assert.Equal(RecipeStyleMetricStatus.Unknown, partial.StyleComparison.FgBrix.Status);
        Assert.Null(partial.StyleComparison.FgBrix.CalculatedValue);
        Assert.Equal(RecipeStyleMetricStatus.Unknown, partial.StyleComparison.AbvPercent.Status);
        Assert.Null(partial.StyleComparison.AbvPercent.CalculatedValue);

        // 2. Control with complete extract -> Success with predicted FG, ABV, and populated style comparison
        var completeResult = await queries.PreviewAndCalculateAsync(BuildQuery(75m));
        Assert.True(completeResult.IsSuccess);
        var complete = completeResult.Value!;
        Assert.Equal(CalculationStatus.Success, complete.Status);
        Assert.Equal(
            MetricStatus.Calculated,
            complete.Summary!.OriginalGravity!.OriginalGravitySg.Status
        );
        Assert.Equal(
            MetricStatus.Calculated,
            complete.Summary.FermentationAndAlcohol!.PredictedFinalGravitySg.Status
        );
        Assert.Equal(
            MetricStatus.Calculated,
            complete.Summary.FermentationAndAlcohol.AbvPercent.Status
        );
        Assert.NotEqual(RecipeStyleMetricStatus.Unknown, complete.StyleComparison!.FgBrix.Status);
        Assert.NotEqual(
            RecipeStyleMetricStatus.Unknown,
            complete.StyleComparison.AbvPercent.Status
        );
    }

    private sealed class PreviewRepoFake : IRecipePreviewReadRepository
    {
        public int CanonicalCalls { get; private set; }
        public Dictionary<Guid, RecipeCanonicalIngredientSummary> Canonicals { get; } = new();
        public RecipeCalculationPolicySummary? Policy { get; set; }

        public Task<
            IReadOnlyDictionary<Guid, RecipeCanonicalIngredientSummary>
        > GetCanonicalIngredientsByIdsAsync(
            IReadOnlyList<Guid> canonicalIngredientIds,
            CancellationToken cancellationToken = default
        )
        {
            this.CanonicalCalls++;
            IReadOnlyDictionary<Guid, RecipeCanonicalIngredientSummary> matches =
                canonicalIngredientIds
                    .Where(this.Canonicals.ContainsKey)
                    .Distinct()
                    .ToDictionary(id => id, id => this.Canonicals[id]);
            return Task.FromResult(matches);
        }

        public Task<RecipeCalculationPolicySummary?> GetCalculationPolicyAsync(
            Guid calculationPolicyId,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                this.Policy?.CalculationPolicyId == calculationPolicyId ? this.Policy : null
            );
    }

    private sealed class StyleRepoFake : IBeerStyleReadRepository
    {
        public BeerStyleDetails? Style { get; set; }

        public Task<BeerStylePage> SearchStylesAsync(
            BeerStyleSearchQuery query,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<BeerStyleDetails?> GetStyleDetailsAsync(
            Guid beerStyleId,
            bool includeInactive,
            CancellationToken cancellationToken = default
        )
        {
            if (this.Style is null || this.Style.BeerStyleId != beerStyleId)
            {
                return Task.FromResult<BeerStyleDetails?>(null);
            }

            if (!includeInactive && !this.Style.IsActive)
            {
                return Task.FromResult<BeerStyleDetails?>(null);
            }

            return Task.FromResult<BeerStyleDetails?>(this.Style);
        }
    }
}
