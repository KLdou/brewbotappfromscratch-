using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Volumes;

namespace BrewBotApp.Application.Tests.BrewPlans;

public sealed class BrewPlanAdaptationQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid recipeId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid recipeVersionId = Guid.Parse(
        "22222222-2222-2222-2222-222222222202"
    );
    private static readonly Guid styleId = Guid.Parse("33333333-3333-3333-3333-333333333301");
    private static readonly Guid policyId = Guid.Parse("44444444-4444-4444-4444-444444444401");
    private static readonly Guid pilsnerCanonicalId = Guid.Parse(
        "55555555-5555-5555-5555-555555555501"
    );
    private static readonly Guid magnumCanonicalId = Guid.Parse(
        "55555555-5555-5555-5555-555555555502"
    );
    private static readonly Guid yeastCanonicalId = Guid.Parse(
        "55555555-5555-5555-5555-555555555503"
    );
    private static readonly Guid kettleId = Guid.Parse("66666666-6666-6666-6666-666666666601");
    private static readonly Guid fermenterId = Guid.Parse("66666666-6666-6666-6666-666666666602");
    private static readonly Guid waterProfileId = Guid.Parse(
        "77777777-7777-7777-7777-777777777701"
    );
    private static readonly Guid planId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid revisionId = Guid.Parse("88888888-8888-8888-8888-888888888802");
    private static readonly Guid planHopIngredientId = Guid.Parse(
        "88888888-8888-8888-8888-888888888803"
    );
    private static readonly Guid planMaltIngredientId = Guid.Parse(
        "88888888-8888-8888-8888-888888888804"
    );
    private static readonly Guid replacementPackageId = Guid.Parse(
        "99999999-9999-9999-9999-999999999901"
    );

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new AdaptationReadRepoFake();
        var styleRepo = new StyleReadRepoFake();
        var recipeCalc = new BrewRecipeAndBatchCalculator();
        var volumeCalc = new BrewVolumeAndEquipmentCalculator();
        var access = new QueryAccessService(new ActorFake(ownerId));
        var time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));

        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanAdaptationQueries(null!, styleRepo, recipeCalc, volumeCalc, access, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanAdaptationQueries(repo, null!, recipeCalc, volumeCalc, access, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanAdaptationQueries(repo, styleRepo, null!, volumeCalc, access, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanAdaptationQueries(repo, styleRepo, recipeCalc, null!, access, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanAdaptationQueries(repo, styleRepo, recipeCalc, volumeCalc, null!, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanAdaptationQueries(repo, styleRepo, recipeCalc, volumeCalc, access, null!)
        );
    }

    [Fact]
    public async Task Queries_check_cancellation_and_authentication()
    {
        var repo = new AdaptationReadRepoFake();
        var authed = CreateQueries(repo, new StyleReadRepoFake(), ownerId);
        var unauthed = CreateQueries(repo, new StyleReadRepoFake(), Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.PreviewAdaptationAsync(
                new BrewPlanAdaptationPreviewQuery(recipeVersionId),
                cts.Token
            )
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.CalculateIngredientSubstitutionAsync(
                new BrewPlanSubstitutionQuery(planId, planHopIngredientId),
                cts.Token
            )
        );

        var unauthPreview = await unauthed.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(recipeVersionId)
        );
        Assert.False(unauthPreview.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, unauthPreview.Error!.Kind);

        var unauthSub = await unauthed.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(planId, planHopIngredientId)
        );
        Assert.False(unauthSub.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, unauthSub.Error!.Kind);
        Assert.Equal(0, repo.SourceRecipeCalls);
    }

    [Fact]
    public async Task PreviewAdaptationAsync_validates_inputs_and_not_found()
    {
        var repo = new AdaptationReadRepoFake();
        var queries = CreateQueries(repo, new StyleReadRepoFake(), ownerId);

        Assert.Equal(
            QueryFailureKind.InvalidRequest,
            (await queries.PreviewAdaptationAsync(null!)).Error!.Kind
        );
        Assert.Equal(
            QueryFailureKind.InvalidRequest,
            (await queries.PreviewAdaptationAsync(new BrewPlanAdaptationPreviewQuery(Guid.Empty)))
                .Error!
                .Kind
        );
        Assert.Equal(
            QueryFailureKind.InvalidRequest,
            (
                await queries.PreviewAdaptationAsync(
                    new BrewPlanAdaptationPreviewQuery(recipeVersionId, TargetVolumeMl: 0m)
                )
            )
                .Error!
                .Kind
        );
        Assert.Equal(
            QueryFailureKind.InvalidRequest,
            (
                await queries.PreviewAdaptationAsync(
                    new BrewPlanAdaptationPreviewQuery(recipeVersionId, TargetVolumeBasis: "Bogus")
                )
            )
                .Error!
                .Kind
        );
        Assert.Equal(
            QueryFailureKind.InvalidRequest,
            (
                await queries.PreviewAdaptationAsync(
                    new BrewPlanAdaptationPreviewQuery(recipeVersionId, IbuMethod: "Garetz")
                )
            )
                .Error!
                .Kind
        );

        repo.SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Failure(
            new QueryError(QueryFailureKind.NotFound, "RecipeVersionId")
        );
        var missingRecipe = await queries.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(recipeVersionId)
        );
        Assert.False(missingRecipe.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, missingRecipe.Error!.Kind);
    }

    [Fact]
    public async Task PreviewAdaptationAsync_scales_20L_to_25L_with_default_IntoFermenter_basis_and_read_only_stock()
    {
        var repo = new AdaptationReadRepoFake
        {
            SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                CreateStandardRecipeVersion(targetVolumeMl: 20000m, efficiencyPercent: 75m)
            ),
            StockPools =
            [
                new BrewPlanCanonicalStockPoolRead(pilsnerCanonicalId, "g", 8000m, 2000m),
                new BrewPlanCanonicalStockPoolRead(magnumCanonicalId, "g", 100m, 90m),
            ],
        };
        var styleRepo = new StyleReadRepoFake { Details = CreatePilsnerStyle() };
        var queries = CreateQueries(repo, styleRepo, ownerId);

        var result = await queries.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(
                recipeVersionId,
                TargetVolumeMl: 25000m,
                PreBoilVolumeMl: 28000m,
                YeastApparentAttenuationPercent: 78m
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var preview = result.Value!;
        // ScaleRecipe falls back to linear hop scaling without original boil gravity (Partial + warning),
        // which must not be silently promoted to Success.
        Assert.Equal(CalculationStatus.Partial, preview.Status);
        Assert.Contains(
            preview.Diagnostics,
            d => d.Code == DiagnosticCodes.HopScalingLinearFallbackWarning
        );
        Assert.Equal(20000m, preview.OriginalVolumeMl);
        Assert.Equal("IntoFermenter", preview.OriginalVolumeBasis);
        Assert.Equal(25000m, preview.TargetVolumeMl);
        Assert.Equal("IntoFermenter", preview.TargetVolumeBasis);
        Assert.Equal(1.25m, preview.VolumeScaleFactor);
        Assert.Equal(1.0m, preview.EfficiencyScaleFactor);
        Assert.Equal(25000m, preview.CalculatedTargets.TargetVolumeMl);
        Assert.NotNull(preview.CalculatedTargets.TargetOgBrix);
        Assert.NotNull(preview.CalculatedTargets.TargetIbu);
        Assert.NotNull(preview.StyleComparison);

        // Pilsner 4000 g * 1.25 = 5000 g; Magnum 20 g scaled; Yeast 1 each -> rounded integer >= 1
        var pilsner = Assert.Single(preview.Ingredients, i => i.OriginalName == "Pilsner Malt");
        Assert.Equal(4000m, pilsner.OriginalAmount);
        Assert.Equal(5000m, pilsner.AdaptedAmount);
        Assert.Equal(1.25m, pilsner.ScaleFactor);

        // Availability: Pilsner 8000 total - 2000 reserved = 6000 free >= 5000 (Sufficient)
        // Magnum: 100 total - 90 reserved = 10 free < ~25 (Shortfall)
        var pilsnerStock = Assert.Single(
            preview.Availability,
            a => a.CanonicalIngredientId == pilsnerCanonicalId
        );
        Assert.Equal(6000m, pilsnerStock.FreeAmount);
        Assert.Equal(0m, pilsnerStock.ShortfallAmount);
        Assert.Equal("Sufficient", pilsnerStock.AvailabilityStatus);

        var magnumStock = Assert.Single(
            preview.Availability,
            a => a.CanonicalIngredientId == magnumCanonicalId
        );
        Assert.Equal(10m, magnumStock.FreeAmount);
        Assert.True(magnumStock.ShortfallAmount > 0m);
        Assert.Equal("Shortfall", magnumStock.AvailabilityStatus);
    }

    [Fact]
    public async Task PreviewAdaptationAsync_HopForm_accepts_whole_leaf_and_cones_plugs_aliases_with_equal_positive_ibu()
    {
        async Task<BrewPlanAdaptationPreview> RunWithHopFormAsync(string? form)
        {
            var baseRecipe = CreateStandardRecipeVersion(
                targetVolumeMl: 20000m,
                efficiencyPercent: 75m
            );
            var updatedIngredients = baseRecipe
                .Ingredients.Select(i => i.OriginalName == "Magnum" ? i with { Form = form } : i)
                .ToArray();
            var repo = new AdaptationReadRepoFake
            {
                SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                    baseRecipe with
                    {
                        Ingredients = updatedIngredients,
                    }
                ),
            };
            var queries = CreateQueries(repo, new StyleReadRepoFake(), ownerId);
            var result = await queries.PreviewAdaptationAsync(
                new BrewPlanAdaptationPreviewQuery(
                    recipeVersionId,
                    TargetVolumeMl: 20000m,
                    PreBoilVolumeMl: 23000m,
                    YeastApparentAttenuationPercent: 78m
                )
            );
            Assert.True(result.IsSuccess, $"Unexpected error for form '{form}': {result.Error}");
            return result.Value!;
        }

        var wholeLeaf = await RunWithHopFormAsync("WholeLeaf");
        var cones = await RunWithHopFormAsync(" cones ");
        var wholeLeafSpaced = await RunWithHopFormAsync(" whole leaf ");
        var plugs = await RunWithHopFormAsync(" plugs ");
        var unknown = await RunWithHopFormAsync("cryo");

        Assert.NotNull(wholeLeaf.CalculatedTargets.TargetIbu);
        Assert.True(wholeLeaf.CalculatedTargets.TargetIbu > 0m);
        Assert.Equal(wholeLeaf.CalculatedTargets.TargetIbu, cones.CalculatedTargets.TargetIbu);
        Assert.Equal(
            wholeLeaf.CalculatedTargets.TargetIbu,
            wholeLeafSpaced.CalculatedTargets.TargetIbu
        );
        Assert.NotNull(plugs.CalculatedTargets.TargetIbu);
        Assert.True(plugs.CalculatedTargets.TargetIbu > 0m);

        Assert.DoesNotContain(cones.Diagnostics, d => d.Code == DiagnosticCodes.MissingHopForm);
        Assert.DoesNotContain(plugs.Diagnostics, d => d.Code == DiagnosticCodes.MissingHopForm);
        Assert.Contains(unknown.Diagnostics, d => d.Code == DiagnosticCodes.MissingHopForm);
    }

    [Fact]
    public async Task PreviewAdaptationAsync_handles_missing_original_volume_without_crashing_and_emits_non_blocking_equipment_warnings()
    {
        var repo = new AdaptationReadRepoFake
        {
            SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                CreateStandardRecipeVersion(targetVolumeMl: null, efficiencyPercent: null)
            ),
            Policy = new BrewPlanCalculationPolicyRead(
                policyId,
                "default-v1",
                1,
                72m,
                "IntoFermenter",
                "Tinseth"
            ),
            EquipmentCandidates = new Dictionary<Guid, BrewPlanEquipmentCandidateRead>
            {
                [kettleId] = new(
                    kettleId,
                    "Kettle",
                    "Small Kettle",
                    "Maintenance",
                    "Descaling",
                    CapacityMl: 20000m,
                    WorkingMinMl: 5000m,
                    WorkingRecommendedMl: 15000m,
                    WorkingMaxMl: 18000m,
                    FermentationMaxMl: null,
                    BoilOffMlPerHour: 2000m,
                    IsArchived: false,
                    Powers: [],
                    ActiveOccupancies:
                    [
                        new BrewPlanEquipmentOccupancyRead(
                            Guid.NewGuid(),
                            "Active Pilsner",
                            Guid.NewGuid()
                        ),
                    ]
                ),
                [fermenterId] = new(
                    fermenterId,
                    "Fermenter",
                    "Unknown Limits Fermenter",
                    "Unknown",
                    null,
                    CapacityMl: null,
                    WorkingMinMl: null,
                    WorkingRecommendedMl: null,
                    WorkingMaxMl: null,
                    FermentationMaxMl: null,
                    BoilOffMlPerHour: null,
                    IsArchived: false,
                    Powers: [],
                    ActiveOccupancies: []
                ),
            },
        };
        var queries = CreateQueries(repo, new StyleReadRepoFake(), ownerId);

        var result = await queries.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(
                recipeVersionId,
                TargetVolumeMl: 25000m,
                CalculationPolicyId: policyId,
                SelectedEquipment:
                [
                    new BrewPlanEquipmentSelectionInput(kettleId, "Kettle"),
                    new BrewPlanEquipmentSelectionInput(fermenterId, "Fermenter"),
                ]
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var preview = result.Value!;
        Assert.Equal(CalculationStatus.Partial, preview.Status);
        Assert.Contains("MissingOriginalVolume", preview.MissingInputs);
        Assert.Null(preview.VolumeScaleFactor);
        // Original amounts preserved when original volume is missing
        Assert.Equal(
            4000m,
            Assert.Single(preview.Ingredients, i => i.OriginalName == "Pilsner Malt").AdaptedAmount
        );

        // Non-blocking equipment warnings: occupancy, maintenance, working max exceeded, unknown limits
        Assert.Contains(
            preview.EquipmentWarnings,
            w => w.EquipmentId == kettleId && w.WarningCode == "EquipmentOccupied"
        );
        Assert.Contains(
            preview.EquipmentWarnings,
            w => w.EquipmentId == kettleId && w.WarningCode == "EquipmentInMaintenance"
        );
        Assert.Contains(
            preview.EquipmentWarnings,
            w =>
                w.EquipmentId == kettleId
                && w.WarningCode == DiagnosticCodes.KettleCapacityExceeded
                && w.LimitMl == 18000m
        );
        Assert.Contains(
            preview.EquipmentWarnings,
            w => w.EquipmentId == fermenterId && w.WarningCode == "UnknownEquipmentLimits"
        );
    }

    [Fact]
    public async Task CalculateIngredientSubstitutionAsync_follows_ExampleB_for_known_and_unknown_hop_alpha_acid()
    {
        var repo = new AdaptationReadRepoFake
        {
            SubstitutionTargetResult = QueryResult<BrewPlanSubstitutionTargetRead>.Success(
                CreateHopTarget(alphaAcidPercent: 12m, boilTimeSeconds: 3600)
            ),
            ReplacementPackage = new BrewPlanReplacementPackageRead(
                replacementPackageId,
                magnumCanonicalId,
                "Hop",
                "Magnum",
                "Magnum Pellet 2025",
                CurrentAmount: 100m,
                ReservedByOtherPlansAmount: 30m,
                FreeAmount: 70m,
                InitialUnit: "g",
                IsOpened: true,
                BestBeforeDate: new DateOnly(2026, 11, 1), // Expired relative to 2026-12-09
                ManufacturerName: "HopSteiner",
                CountryOfOrigin: "Germany",
                Form: "Pellet",
                CropYear: 2025,
                AlphaAcidPercent: 14.2m,
                ColorEbc: null,
                ExtractPercent: null,
                ExtractBasis: null,
                MoisturePercent: null,
                ConcentrationPercent: null,
                ConcentrationBasis: null,
                DensityGPerMl: null,
                GrainState: null
            ),
        };
        var queries = CreateQueries(repo, new StyleReadRepoFake(), ownerId);

        var knownResult = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(
                planId,
                planHopIngredientId,
                ReplacementPackageId: replacementPackageId
            )
        );

        Assert.True(knownResult.IsSuccess, $"Unexpected error: {knownResult.Error}");
        var calc = knownResult.Value!;
        Assert.Equal(CalculationStatus.Success, calc.Status);
        Assert.Equal(16.90m, calc.RecommendedAmount);
        Assert.Equal("g", calc.RecommendedUnit);
        Assert.Equal("Package", calc.ReplacementPropertyBasis);
        Assert.NotNull(calc.PackageAvailability);
        Assert.Equal(70m, calc.PackageAvailability!.FreeAmount);
        Assert.True(calc.PackageAvailability.IsExpired);
        Assert.Contains(calc.Diagnostics, d => d.Code == "ExpiredReplacementPackage");
        Assert.Contains(calc.KnownDifferences, d => d.PropertyName == "AlphaAcidPercent");

        // Unknown original AA -> must NOT fabricate AA!
        repo.SubstitutionTargetResult = QueryResult<BrewPlanSubstitutionTargetRead>.Success(
            CreateHopTarget(alphaAcidPercent: null, boilTimeSeconds: 3600)
        );
        var unknownResult = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(
                planId,
                planHopIngredientId,
                ReplacementPackageId: replacementPackageId
            )
        );

        Assert.True(unknownResult.IsSuccess, $"Unexpected error: {unknownResult.Error}");
        var unavailable = unknownResult.Value!;
        Assert.Equal(CalculationStatus.Unavailable, unavailable.Status);
        Assert.Null(unavailable.RecommendedAmount);
        Assert.Contains("OriginalAlphaAcidMissing", unavailable.MissingInputs);
    }

    [Fact]
    public async Task CalculateIngredientSubstitutionAsync_supports_fermentable_extract_and_explicit_reference_fallback()
    {
        var repo = new AdaptationReadRepoFake
        {
            SubstitutionTargetResult = QueryResult<BrewPlanSubstitutionTargetRead>.Success(
                CreateMaltTarget(extractPercent: 80m, extractBasis: "DryBasis", moisturePercent: 4m)
            ),
            CanonicalReference = new BrewPlanCanonicalReferenceRead(
                pilsnerCanonicalId,
                "Malt",
                "Vienna Malt",
                IsActive: true,
                LatestReferenceId: Guid.Parse("aaaaaaaa-0000-0000-0000-000000000099"),
                ReferenceIngredientKind: "Malt",
                Form: "Grain",
                AlphaAcidPercent: null,
                ColorEbc: 8m,
                ExtractPercent: 76m,
                ExtractBasis: "DryBasis",
                MoisturePercent: 4m
            ),
        };
        var queries = CreateQueries(repo, new StyleReadRepoFake(), ownerId);

        var result = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(
                planId,
                planMaltIngredientId,
                ReplacementCanonicalIngredientId: pilsnerCanonicalId,
                ReplacementName: "Vienna Malt",
                UseReferenceExtractFallback: true
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var calc = result.Value!;
        Assert.Equal(CalculationStatus.Success, calc.Status);
        Assert.Equal("Reference", calc.ReplacementPropertyBasis);
        Assert.Equal(repo.CanonicalReference.LatestReferenceId, calc.ReplacementReferenceId);
        // 4000 g * 80% / 76% = 4210.5263... -> rounded by calculator to 2 decimals = 4210.53 g
        Assert.Equal(4210.53m, calc.RecommendedAmount);
        Assert.Contains(calc.Assumptions, a => a.ParameterName == "ReferencePropertyFallback");
    }

    [Fact]
    public async Task PreviewAdaptationAsync_scales_liquid_ml_fermentable_once_without_double_counting_density()
    {
        var liquidSource = CreateStandardRecipeVersion(
            targetVolumeMl: 20000m,
            efficiencyPercent: 75m
        ) with
        {
            Ingredients =
            [
                new(
                    Guid.Parse("10000000-0000-0000-0000-000000000010"),
                    pilsnerCanonicalId,
                    "Adjunct",
                    "Liquid Malt Extract",
                    "Adjunct",
                    "Briess LME",
                    1000m,
                    "ml",
                    0,
                    "Mash",
                    null,
                    null,
                    "Liquid",
                    null,
                    null,
                    3.5m,
                    80m,
                    "AsIs",
                    null,
                    80m,
                    "MassFraction",
                    1.4m,
                    null
                ),
            ],
            Steps = [],
        };
        var gramSource = liquidSource with
        {
            Ingredients =
            [
                liquidSource.Ingredients[0] with
                {
                    Amount = 1400m,
                    Unit = "g",
                    DensityGPerMl = null,
                },
            ],
        };

        var queriesLiquid = CreateQueries(
            new AdaptationReadRepoFake
            {
                SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                    liquidSource
                ),
            },
            new StyleReadRepoFake(),
            ownerId
        );
        var queriesGram = CreateQueries(
            new AdaptationReadRepoFake
            {
                SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                    gramSource
                ),
            },
            new StyleReadRepoFake(),
            ownerId
        );

        var liquidRes = await queriesLiquid.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(recipeVersionId, TargetVolumeMl: 40000m)
        );
        var gramRes = await queriesGram.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(recipeVersionId, TargetVolumeMl: 40000m)
        );

        Assert.True(liquidRes.IsSuccess, $"Unexpected error: {liquidRes.Error}");
        Assert.True(gramRes.IsSuccess, $"Unexpected error: {gramRes.Error}");
        var liquidIng = Assert.Single(liquidRes.Value!.Ingredients);
        Assert.Equal("ml", liquidIng.Unit);
        // 1000 ml (1400 g) doubled -> 2000 ml (NOT 2800 g labeled as ml!)
        Assert.Equal(2000m, liquidIng.AdaptedAmount);
        // OG must match the equivalent 2800 g gram recipe (no double multiplication by DensityGPerMl)
        Assert.Equal(
            gramRes.Value!.CalculatedTargets.TargetOgBrix,
            liquidRes.Value.CalculatedTargets.TargetOgBrix
        );
    }

    [Fact]
    public async Task PreviewAdaptationAsync_handles_zero_original_volume_trimmed_role_and_not_found_resources()
    {
        var kettleId = Guid.Parse("90000000-0000-0000-0000-000000000001");
        var powerId = Guid.Parse("90000000-0000-0000-0000-000000000002");
        var missingEquipId = Guid.Parse("90000000-0000-0000-0000-000000000003");
        var policyId = Guid.Parse("90000000-0000-0000-0000-000000000004");
        var waterId = Guid.Parse("90000000-0000-0000-0000-000000000005");

        var repo = new AdaptationReadRepoFake
        {
            SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                CreateStandardRecipeVersion(targetVolumeMl: 0m, efficiencyPercent: 75m)
            ),
            EquipmentCandidates = new Dictionary<Guid, BrewPlanEquipmentCandidateRead>
            {
                [kettleId] = new(
                    kettleId,
                    "Fermenter",
                    "Conical 30L",
                    "Available",
                    null,
                    30000m,
                    10000m,
                    25000m,
                    27000m,
                    27000m,
                    null,
                    false,
                    [new BrewPlanEquipmentPowerRead(powerId, 2000, null)],
                    []
                ),
            },
        };
        var queries = CreateQueries(repo, new StyleReadRepoFake(), ownerId);

        // Zero source volume + padded role " Fermenter " -> MissingOriginalVolume, no DivideByZero, trimmed Role in warning
        var zeroVolRes = await queries.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(
                recipeVersionId,
                TargetVolumeMl: 35000m,
                SelectedEquipment:
                [
                    new BrewPlanEquipmentSelectionInput(kettleId, "  Fermenter  ", null),
                ]
            )
        );
        Assert.True(zeroVolRes.IsSuccess, $"Unexpected error: {zeroVolRes.Error}");
        Assert.Contains("MissingOriginalVolume", zeroVolRes.Value!.MissingInputs);
        Assert.Contains(
            zeroVolRes.Value.EquipmentWarnings,
            w => w.Role == "Fermenter" && w.WarningCode == "FermenterCapacityExceeded"
        );

        // Missing CalculationPolicyId, EquipmentId, PowerId, WaterProfileId -> NotFound
        var noPolicy = await queries.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(recipeVersionId, CalculationPolicyId: policyId)
        );
        Assert.Equal(QueryFailureKind.NotFound, noPolicy.Error!.Kind);
        Assert.Equal("CalculationPolicyId", noPolicy.Error.Field);

        var noEquip = await queries.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(
                recipeVersionId,
                SelectedEquipment:
                [
                    new BrewPlanEquipmentSelectionInput(missingEquipId, "Boil", null),
                ]
            )
        );
        Assert.Equal(QueryFailureKind.NotFound, noEquip.Error!.Kind);
        Assert.Equal("SelectedEquipment[0].EquipmentId", noEquip.Error.Field);

        var noPower = await queries.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(
                recipeVersionId,
                SelectedEquipment:
                [
                    new BrewPlanEquipmentSelectionInput(kettleId, "Boil", missingEquipId),
                ]
            )
        );
        Assert.Equal(QueryFailureKind.NotFound, noPower.Error!.Kind);
        Assert.Equal("SelectedEquipment[0].PowerId", noPower.Error.Field);

        var noWater = await queries.PreviewAdaptationAsync(
            new BrewPlanAdaptationPreviewQuery(
                recipeVersionId,
                WaterSelections:
                [
                    new BrewPlanWaterSelectionPreviewInput("Mash", waterId, null, 18000m),
                ]
            )
        );
        Assert.Equal(QueryFailureKind.NotFound, noWater.Error!.Kind);
        Assert.Equal("WaterSelections[0].WaterProfileId", noWater.Error.Field);
    }

    [Fact]
    public async Task CalculateIngredientSubstitutionAsync_enforces_unmapped_canonical_boundary_and_propagates_missing_inputs()
    {
        var unmappedPkgId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000101");
        var repo = new AdaptationReadRepoFake
        {
            SubstitutionTargetResult = QueryResult<BrewPlanSubstitutionTargetRead>.Success(
                CreateMaltTarget(extractPercent: 80m, extractBasis: "DryBasis", moisturePercent: 4m)
            ),
            ReplacementPackage = new BrewPlanReplacementPackageRead(
                unmappedPkgId,
                CanonicalIngredientId: null,
                CanonicalKind: null,
                CanonicalName: null,
                OriginalName: "Unmapped Farm Malt",
                CurrentAmount: 6000m,
                ReservedByOtherPlansAmount: 0m,
                FreeAmount: 6000m,
                InitialUnit: "g",
                IsOpened: false,
                BestBeforeDate: null,
                ManufacturerName: null,
                CountryOfOrigin: null,
                Form: "Grain",
                CropYear: null,
                AlphaAcidPercent: null,
                ColorEbc: 5m,
                ExtractPercent: null,
                ExtractBasis: null,
                MoisturePercent: null,
                ConcentrationPercent: null,
                ConcentrationBasis: null,
                DensityGPerMl: null,
                GrainState: "Whole"
            ),
            CanonicalReference = new BrewPlanCanonicalReferenceRead(
                pilsnerCanonicalId,
                "Malt",
                "Pilsner Malt",
                true,
                Guid.NewGuid(),
                "Malt",
                "Grain",
                null,
                3.5m,
                81m,
                "DryBasis",
                4m
            ),
        };
        var queries = CreateQueries(repo, new StyleReadRepoFake(), ownerId);

        // Unmapped package with UseReferenceExtractFallback=true MUST NOT inherit original Pilsner CanonicalIngredientId
        var unmappedRes = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(
                planId,
                planMaltIngredientId,
                ReplacementPackageId: unmappedPkgId,
                UseReferenceExtractFallback: true
            )
        );
        Assert.True(unmappedRes.IsSuccess, $"Unexpected error: {unmappedRes.Error}");
        Assert.Null(unmappedRes.Value!.ReplacementCanonicalIngredientId);
        Assert.Null(unmappedRes.Value.ReplacementReferenceId);
        Assert.Equal(CalculationStatus.Unavailable, unmappedRes.Value.Status);
        Assert.Contains("ReplacementExtractMissing", unmappedRes.Value.MissingInputs);

        // Hop with DryBasis/MissingHopForm propagates calculator MissingInputs to result.MissingInputs
        var hopDryBasisMissingForm = CreateHopTarget(alphaAcidPercent: 5.0m, boilTimeSeconds: 3600);
        repo.SubstitutionTargetResult = QueryResult<BrewPlanSubstitutionTargetRead>.Success(
            hopDryBasisMissingForm
        );
        repo.ReplacementPackage = null;

        var missingFormRes = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(
                planId,
                planHopIngredientId,
                ReplacementName: "Custom Hop",
                ReplacementAlphaAcidPercent: 10.0m,
                ReplacementForm: "LeafWithoutMatch"
            )
        );
        Assert.True(missingFormRes.IsSuccess);
        // Unknown replacement form defaults/calculates or misses form depending on calculator; test non-gram & DryBasis moisture missing
        var dryHopTarget = CreateHopTarget(alphaAcidPercent: 5.0m, boilTimeSeconds: 432000);
        repo.SubstitutionTargetResult = QueryResult<BrewPlanSubstitutionTargetRead>.Success(
            dryHopTarget with
            {
                Ingredient = dryHopTarget.Ingredient with { Stage = "Fermentation" },
            }
        );
        var dryHopRes = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(
                planId,
                planHopIngredientId,
                ReplacementName: "Simcoe",
                ReplacementAlphaAcidPercent: 10.0m,
                ReplacementForm: "Pellet"
            )
        );
        Assert.True(dryHopRes.IsSuccess);
        Assert.Equal(20m * 5.0m / 10.0m, dryHopRes.Value!.RecommendedAmount);

        // Non-g unit and non-applicable kind (Yeast) return Unavailable with explicit MissingInputs
        var liquidTarget = CreateMaltTarget(80m, "AsIs", null);
        repo.SubstitutionTargetResult = QueryResult<BrewPlanSubstitutionTargetRead>.Success(
            liquidTarget with
            {
                Ingredient = liquidTarget.Ingredient with { Unit = "ml" },
            }
        );
        var nonGramRes = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(planId, planMaltIngredientId, ReplacementName: "LME")
        );
        Assert.Equal(CalculationStatus.Unavailable, nonGramRes.Value!.Status);
        Assert.Contains("GramQuantityRequired", nonGramRes.Value.MissingInputs);

        repo.SubstitutionTargetResult = QueryResult<BrewPlanSubstitutionTargetRead>.Success(
            liquidTarget with
            {
                Ingredient = liquidTarget.Ingredient with
                {
                    Unit = "each",
                    DeclaredIngredientKind = "Yeast",
                    Identity = new IngredientIdentity("Yeast", null),
                },
            }
        );
        // Unit "each" fails gram check first; test gram-based Yeast -> EquivalenceNotApplicableForKind
        repo.SubstitutionTargetResult = QueryResult<BrewPlanSubstitutionTargetRead>.Success(
            liquidTarget with
            {
                Ingredient = liquidTarget.Ingredient with
                {
                    Unit = "g",
                    DeclaredIngredientKind = "Yeast",
                    Identity = new IngredientIdentity("Yeast", null),
                },
            }
        );
        var yeastRes = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(planId, planMaltIngredientId, ReplacementName: "US-05")
        );
        Assert.Equal(CalculationStatus.Unavailable, yeastRes.Value!.Status);
        Assert.Contains("EquivalenceNotApplicableForKind", yeastRes.Value.MissingInputs);

        // Null / empty GUID boundary guards
        var nullRes = await queries.CalculateIngredientSubstitutionAsync(null!);
        Assert.Equal(QueryFailureKind.InvalidRequest, nullRes.Error!.Kind);
        var badIds = await queries.CalculateIngredientSubstitutionAsync(
            new BrewPlanSubstitutionQuery(Guid.Empty, planHopIngredientId)
        );
        Assert.Equal(QueryFailureKind.InvalidRequest, badIds.Error!.Kind);
    }

    [Fact]
    public async Task PreviewAdaptationAsync_deducts_canonical_stock_pool_sequentially_for_repeated_ingredients()
    {
        var hopId1 = Guid.Parse("10000000-0000-0000-0000-000000000011");
        var hopId2 = Guid.Parse("10000000-0000-0000-0000-000000000012");
        var yeastId1 = Guid.Parse("10000000-0000-0000-0000-000000000013");
        var yeastId2 = Guid.Parse("10000000-0000-0000-0000-000000000014");

        var baseRecipe = CreateStandardRecipeVersion(
            targetVolumeMl: 20000m,
            efficiencyPercent: 75m
        );
        var repeatedSource = baseRecipe with
        {
            Ingredients =
            [
                baseRecipe.Ingredients[1] with
                {
                    IngredientId = hopId1,
                    OriginalName = "Magnum Bittering",
                    Amount = 60m,
                    Position = 0,
                },
                baseRecipe.Ingredients[1] with
                {
                    IngredientId = hopId2,
                    OriginalName = "Magnum Flavor",
                    Amount = 60m,
                    Position = 1,
                },
                baseRecipe.Ingredients[2] with
                {
                    IngredientId = yeastId1,
                    OriginalName = "Yeast Primary",
                    Amount = 1m,
                    Unit = "each",
                    Position = 2,
                },
                baseRecipe.Ingredients[2] with
                {
                    IngredientId = yeastId2,
                    OriginalName = "Yeast Backup",
                    Amount = 1m,
                    Unit = "each",
                    Position = 3,
                },
            ],
            Steps = [],
        };

        var repo = new AdaptationReadRepoFake
        {
            SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                repeatedSource
            ),
            StockPools =
            [
                new BrewPlanCanonicalStockPoolRead(magnumCanonicalId, "g", 100m, 0m),
                new BrewPlanCanonicalStockPoolRead(yeastCanonicalId, "each", 1.5m, 0m),
            ],
        };

        var result = await CreateQueries(repo, new StyleReadRepoFake(), ownerId)
            .PreviewAdaptationAsync(new BrewPlanAdaptationPreviewQuery(recipeVersionId));

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var avail = result.Value!.Availability;
        Assert.Equal(4, avail.Count);

        Assert.Equal(100m, avail[0].FreeAmount);
        Assert.Equal(0m, avail[0].ShortfallAmount);
        Assert.Equal("Sufficient", avail[0].AvailabilityStatus);

        Assert.Equal(40m, avail[1].FreeAmount);
        Assert.Equal(20m, avail[1].ShortfallAmount);
        Assert.Equal("Shortfall", avail[1].AvailabilityStatus);

        Assert.Equal(1.5m, avail[2].FreeAmount);
        Assert.Equal(0m, avail[2].ShortfallAmount);
        Assert.Equal("Sufficient", avail[2].AvailabilityStatus);

        Assert.Equal(0.5m, avail[3].FreeAmount);
        Assert.Equal(1m, avail[3].ShortfallAmount);
        Assert.Equal("Shortfall", avail[3].AvailabilityStatus);
    }

    [Fact]
    public async Task PreviewAdaptationAsync_uses_whirlpool_utilization_with_temperature_and_reports_missing_whirlpool_time()
    {
        var malt = CreateStandardRecipeVersion(20000m, 75m).Ingredients[0];
        var hop = CreateStandardRecipeVersion(20000m, 75m).Ingredients[1] with
        {
            Stage = "Whirlpool",
            Position = 1,
        };
        var boilHop = hop with { Stage = "Boil" };

        var boilStepId = Guid.Parse("20000000-0000-0000-0000-000000000011");
        var wpParentStepId = Guid.Parse("20000000-0000-0000-0000-000000000012");
        var wpChildStepId = Guid.Parse("20000000-0000-0000-0000-000000000013");

        var boilSource = CreateStandardRecipeVersion(20000m, 75m) with
        {
            Ingredients = [malt, boilHop],
            Steps =
            [
                new(
                    boilStepId,
                    null,
                    boilHop.IngredientId,
                    "Action",
                    0,
                    "Boil 20m",
                    null,
                    1200,
                    null,
                    100m,
                    100m,
                    null,
                    null,
                    null
                ),
            ],
        };

        var whirlpoolSource = CreateStandardRecipeVersion(20000m, 75m) with
        {
            Ingredients = [malt, hop],
            Steps =
            [
                new(
                    wpParentStepId,
                    null,
                    null,
                    "Timed",
                    0,
                    "Whirlpool 20m at 80C",
                    null,
                    1200,
                    null,
                    80m,
                    80m,
                    null,
                    null,
                    null
                ),
                new(
                    wpChildStepId,
                    wpParentStepId,
                    hop.IngredientId,
                    "Action",
                    1,
                    "Add Magnum",
                    null,
                    null,
                    0,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
            ],
        };

        var missingWpSource = CreateStandardRecipeVersion(20000m, 75m) with
        {
            Ingredients = [malt, hop],
            Steps = [],
        };

        var boilRes = await CreateQueries(
                new AdaptationReadRepoFake
                {
                    SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                        boilSource
                    ),
                },
                new StyleReadRepoFake(),
                ownerId
            )
            .PreviewAdaptationAsync(
                new BrewPlanAdaptationPreviewQuery(recipeVersionId, PreBoilVolumeMl: 24000m)
            );
        var wpRes = await CreateQueries(
                new AdaptationReadRepoFake
                {
                    SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                        whirlpoolSource
                    ),
                },
                new StyleReadRepoFake(),
                ownerId
            )
            .PreviewAdaptationAsync(
                new BrewPlanAdaptationPreviewQuery(recipeVersionId, PreBoilVolumeMl: 24000m)
            );
        var wpScaledRes = await CreateQueries(
                new AdaptationReadRepoFake
                {
                    SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                        whirlpoolSource
                    ),
                },
                new StyleReadRepoFake(),
                ownerId
            )
            .PreviewAdaptationAsync(
                new BrewPlanAdaptationPreviewQuery(
                    recipeVersionId,
                    TargetVolumeMl: 40000m,
                    PreBoilVolumeMl: 48000m
                )
            );
        var missingRes = await CreateQueries(
                new AdaptationReadRepoFake
                {
                    SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                        missingWpSource
                    ),
                },
                new StyleReadRepoFake(),
                ownerId
            )
            .PreviewAdaptationAsync(
                new BrewPlanAdaptationPreviewQuery(recipeVersionId, PreBoilVolumeMl: 24000m)
            );

        Assert.True(boilRes.IsSuccess);
        Assert.True(wpRes.IsSuccess);
        Assert.NotNull(wpRes.Value!.CalculatedTargets.TargetIbu);
        Assert.True(wpRes.Value.CalculatedTargets.TargetIbu > 0m);
        Assert.True(
            wpRes.Value.CalculatedTargets.TargetIbu < boilRes.Value!.CalculatedTargets.TargetIbu
        );
        Assert.True(wpScaledRes.IsSuccess);
        Assert.InRange(
            wpScaledRes.Value!.CalculatedTargets.TargetIbu!.Value,
            wpRes.Value.CalculatedTargets.TargetIbu.Value - 0.5m,
            wpRes.Value.CalculatedTargets.TargetIbu.Value + 0.5m
        );

        Assert.True(missingRes.IsSuccess);
        Assert.Contains("MissingHopWhirlpoolTime", missingRes.Value!.MissingInputs);
        Assert.Contains(missingRes.Value.Diagnostics, d => d.Code == "MissingHopWhirlpoolTime");
    }

    [Fact]
    public async Task CalculateIngredientSubstitutionAsync_passes_verified_plan_and_line_ids_and_preserves_independent_free_amount()
    {
        var replacementPkgId = Guid.NewGuid();
        var repo = new AdaptationReadRepoFake
        {
            SubstitutionTargetResult = QueryResult<BrewPlanSubstitutionTargetRead>.Success(
                CreateHopTarget(12m, 3600)
            ),
            ReplacementPackage = new BrewPlanReplacementPackageRead(
                replacementPkgId,
                magnumCanonicalId,
                "Hop",
                "Magnum",
                "Magnum 100g",
                CurrentAmount: 100m,
                ReservedByOtherPlansAmount: 15m,
                FreeAmount: 65m,
                InitialUnit: "g",
                IsOpened: true,
                BestBeforeDate: new DateOnly(2027, 6, 1),
                ManufacturerName: null,
                CountryOfOrigin: null,
                Form: "Pellet",
                CropYear: 2025,
                AlphaAcidPercent: 12m,
                ColorEbc: null,
                ExtractPercent: null,
                ExtractBasis: null,
                MoisturePercent: null,
                ConcentrationPercent: null,
                ConcentrationBasis: null,
                DensityGPerMl: null,
                GrainState: null
            ),
        };

        var result = await CreateQueries(repo, new StyleReadRepoFake(), ownerId)
            .CalculateIngredientSubstitutionAsync(
                new BrewPlanSubstitutionQuery(
                    planId,
                    planHopIngredientId,
                    ReplacementPackageId: replacementPkgId
                )
            );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal(planId, repo.LastExcludingBrewPlanId);
        Assert.Equal(planHopIngredientId, repo.LastExcludingPlanIngredientId);
        Assert.NotNull(result.Value!.PackageAvailability);
        Assert.Equal(100m, result.Value.PackageAvailability!.CurrentAmount);
        Assert.Equal(15m, result.Value.PackageAvailability.ReservedByOtherPlansAmount);
        Assert.Equal(65m, result.Value.PackageAvailability.FreeAmount);

        // When target lookup fails (e.g., foreign/missing plan), replacement package read must not be called.
        var notFoundRepo = new AdaptationReadRepoFake
        {
            SubstitutionTargetResult = QueryResult<BrewPlanSubstitutionTargetRead>.Failure(
                new QueryError(QueryFailureKind.NotFound, "BrewPlanId")
            ),
        };
        var notFoundRes = await CreateQueries(notFoundRepo, new StyleReadRepoFake(), ownerId)
            .CalculateIngredientSubstitutionAsync(
                new BrewPlanSubstitutionQuery(
                    planId,
                    planHopIngredientId,
                    ReplacementPackageId: replacementPkgId
                )
            );

        Assert.False(notFoundRes.IsSuccess);
        Assert.Null(notFoundRepo.LastExcludingBrewPlanId);
        Assert.Null(notFoundRepo.LastExcludingPlanIngredientId);
    }

    [Fact]
    public async Task PreviewAdaptationAsync_preserves_exact_fractional_amount_and_availability_when_scaling_rejected_while_ordinary_scaling_rounds()
    {
        var malt = CreateStandardRecipeVersion(20000m, 75m).Ingredients[0];
        var wpHopId = Guid.Parse("10000000-0000-0000-0000-000000000191");
        var microCanonicalId = Guid.Parse("10000000-0000-0000-0000-000000000192");
        var microIngId = Guid.Parse("10000000-0000-0000-0000-000000000193");

        var wpHop = new BrewPlanSourceRecipeIngredientRead(
            wpHopId,
            magnumCanonicalId,
            "Hop",
            "Magnum",
            "Hop",
            "Magnum Whirlpool",
            30m,
            "g",
            1,
            "Whirlpool",
            null,
            null,
            "Pellet",
            2025,
            12m,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null
        );
        var microAdditive = new BrewPlanSourceRecipeIngredientRead(
            microIngId,
            microCanonicalId,
            "WaterSalt",
            "Potassium Metabisulfite",
            "WaterSalt",
            "Campden Micro Dose",
            0.004m,
            "g",
            2,
            "Mash",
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
            null
        );

        BrewPlanSourceRecipeVersionRead BuildSource(decimal tempC) =>
            CreateStandardRecipeVersion(20000m, 75m) with
            {
                Ingredients = [malt, wpHop, microAdditive],
                Steps =
                [
                    new(
                        Guid.Parse("20000000-0000-0000-0000-000000000191"),
                        null,
                        wpHopId,
                        "Timed",
                        0,
                        "Whirlpool 20m",
                        null,
                        1200,
                        null,
                        tempC,
                        tempC,
                        null,
                        null,
                        null
                    ),
                ],
            };

        var stockPools = new List<BrewPlanCanonicalStockPoolRead>
        {
            new(microCanonicalId, "g", TotalPhysicalAmount: 0.004m, ReservedAmount: 0m),
        };

        // 1. Scaling explicitly rejected (Whirlpool 101C): exact 0.004g preserved in adapted line & availability, no shortfall
        var rejectedRepo = new AdaptationReadRepoFake
        {
            SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                BuildSource(101m)
            ),
            StockPools = stockPools,
        };
        var rejected = await CreateQueries(rejectedRepo, new StyleReadRepoFake(), ownerId)
            .PreviewAdaptationAsync(
                new BrewPlanAdaptationPreviewQuery(
                    recipeVersionId,
                    TargetVolumeMl: 25000m,
                    TargetVolumeBasis: "IntoFermenter"
                )
            );
        Assert.True(rejected.IsSuccess);
        Assert.Equal(CalculationStatus.Unavailable, rejected.Value!.Status);
        Assert.Null(rejected.Value.VolumeScaleFactor);
        Assert.Null(rejected.Value.EfficiencyScaleFactor);
        var rejectedMicro = rejected.Value.Ingredients.Single(i =>
            i.SourceIngredientId == microIngId
        );
        Assert.Equal(0.004m, rejectedMicro.OriginalAmount);
        Assert.Equal(0.004m, rejectedMicro.AdaptedAmount);
        Assert.Equal(1m, rejectedMicro.ScaleFactor);
        var rejectedAvail = rejected.Value.Availability.Single(a => a.Position == 2);
        Assert.Equal(0.004m, rejectedAvail.RequiredAmount);
        Assert.Equal(0m, rejectedAvail.ShortfallAmount);
        Assert.Equal("Sufficient", rejectedAvail.AvailabilityStatus);

        // 2. Control: ordinary successful scaling (80C, even with volume factor 1) still rounds per existing rules
        var okRepo = new AdaptationReadRepoFake
        {
            SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                BuildSource(80m)
            ),
            StockPools = stockPools,
        };
        var ok = await CreateQueries(okRepo, new StyleReadRepoFake(), ownerId)
            .PreviewAdaptationAsync(
                new BrewPlanAdaptationPreviewQuery(
                    recipeVersionId,
                    TargetVolumeMl: 20000m,
                    TargetVolumeBasis: "IntoFermenter"
                )
            );
        Assert.True(ok.IsSuccess);
        Assert.Equal(1m, ok.Value!.VolumeScaleFactor);
        var okMicro = ok.Value.Ingredients.Single(i => i.SourceIngredientId == microIngId);
        Assert.Equal(0.01m, okMicro.AdaptedAmount);
    }

    [Fact]
    public async Task PreviewAdaptationAsync_distinguishes_no_hops_and_zero_exposure_from_unknown_whirlpool_time_in_ibu_and_style_comparison()
    {
        var styleId = Guid.Parse("30000000-0000-0000-0000-000000000322");
        var styleRepo = new StyleReadRepoFake
        {
            Details = new BeerStyleDetails(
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

        var malt = CreateStandardRecipeVersion(20000m, 75m).Ingredients[0];
        var wpHopId = Guid.Parse("10000000-0000-0000-0000-000000000322");
        var boilHopId = Guid.Parse("10000000-0000-0000-0000-000000000323");
        var parentId = Guid.Parse("20000000-0000-0000-0000-000000000322");
        var wpHop = new BrewPlanSourceRecipeIngredientRead(
            wpHopId,
            magnumCanonicalId,
            "Hop",
            "Magnum",
            "Hop",
            "Magnum Whirlpool",
            30m,
            "g",
            1,
            "Whirlpool",
            null,
            null,
            "Pellet",
            2025,
            12m,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null
        );
        var boilHop = new BrewPlanSourceRecipeIngredientRead(
            boilHopId,
            magnumCanonicalId,
            "Hop",
            "Magnum",
            "Hop",
            "Magnum Boil",
            20m,
            "g",
            2,
            "Boil",
            null,
            null,
            "Pellet",
            2025,
            12m,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null
        );
        var parent600 = new BrewPlanSourceRecipeStepRead(
            parentId,
            null,
            null,
            "Timed",
            0,
            "Whirlpool 10m",
            null,
            600,
            null,
            80m,
            80m,
            null,
            null,
            null
        );

        async Task<BrewPlanAdaptationPreview> RunAsync(
            IReadOnlyList<BrewPlanSourceRecipeIngredientRead> ingredients,
            IReadOnlyList<BrewPlanSourceRecipeStepRead> steps
        )
        {
            var repo = new AdaptationReadRepoFake
            {
                SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                    CreateStandardRecipeVersion(20000m, 75m) with
                    {
                        BeerStyleId = styleId,
                        TargetIbu = 35m,
                        Ingredients = ingredients,
                        Steps = steps,
                    }
                ),
            };
            var res = await CreateQueries(repo, styleRepo, ownerId)
                .PreviewAdaptationAsync(
                    new BrewPlanAdaptationPreviewQuery(
                        recipeVersionId,
                        PreBoilVolumeMl: 24000m,
                        YeastApparentAttenuationPercent: 78m
                    )
                );
            Assert.True(res.IsSuccess);
            return res.Value!;
        }

        // 1. No hops -> genuine 0 IBU
        var noHops = await RunAsync([malt], []);
        Assert.DoesNotContain("MissingHopWhirlpoolTime", noHops.MissingInputs);
        Assert.Equal(0m, noHops.CalculatedTargets.TargetIbu);
        Assert.Equal(BrewPlanStyleMetricStatus.BelowRange, noHops.StyleComparison!.Ibu.Status);

        // 2. Offset 600 of 600 -> genuine 0s exposure -> 0 IBU
        var offset600 = await RunAsync(
            [malt, wpHop],
            [
                parent600,
                new(
                    Guid.NewGuid(),
                    parentId,
                    wpHopId,
                    "Action",
                    1,
                    "Add at 600s",
                    null,
                    null,
                    600,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
            ]
        );
        Assert.DoesNotContain("MissingHopWhirlpoolTime", offset600.MissingInputs);
        Assert.Equal(0m, offset600.CalculatedTargets.TargetIbu);
        Assert.Equal(BrewPlanStyleMetricStatus.BelowRange, offset600.StyleComparison!.Ibu.Status);

        // 3. Offset 700 of 600 (no usable step) -> MissingHopWhirlpoolTime, null IBU, Unknown style comparison, OG & color retained
        var offset700 = await RunAsync(
            [malt, wpHop],
            [
                parent600,
                new(
                    Guid.NewGuid(),
                    parentId,
                    wpHopId,
                    "Action",
                    1,
                    "Add at 700s",
                    null,
                    null,
                    700,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
            ]
        );
        Assert.Equal(CalculationStatus.Partial, offset700.Status);
        Assert.Contains("MissingHopWhirlpoolTime", offset700.MissingInputs);
        Assert.Null(offset700.CalculatedTargets.TargetIbu);
        Assert.Equal(BrewPlanStyleMetricStatus.Unknown, offset700.StyleComparison!.Ibu.Status);
        Assert.True(offset700.CalculatedTargets.TargetOgBrix > 0m);
        Assert.True(offset700.CalculatedTargets.TargetColorEbc > 0m);

        // 4. Offset 700 + valid second hop -> partial known contribution preserved
        var partialKnown = await RunAsync(
            [malt, wpHop, boilHop],
            [
                parent600,
                new(
                    Guid.NewGuid(),
                    parentId,
                    wpHopId,
                    "Action",
                    1,
                    "Add at 700s",
                    null,
                    null,
                    700,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
                new(
                    Guid.NewGuid(),
                    null,
                    boilHopId,
                    "Timed",
                    2,
                    "Boil 60m",
                    null,
                    3600,
                    null,
                    100m,
                    100m,
                    null,
                    null,
                    null
                ),
            ]
        );
        Assert.Equal(CalculationStatus.Partial, partialKnown.Status);
        Assert.Contains("MissingHopWhirlpoolTime", partialKnown.MissingInputs);
        Assert.True(partialKnown.CalculatedTargets.TargetIbu > 0m);
    }

    [Fact]
    public async Task PreviewAdaptationAsync_passes_explicit_target_efficiency_to_ScaleRecipe_when_source_unknown_while_preserving_unset_and_policy_default()
    {
        var malt = CreateStandardRecipeVersion(20000m, 75m).Ingredients[0] with { Amount = 4000m };
        var sourceNoEff = CreateStandardRecipeVersion(20000m, null) with
        {
            EfficiencyPercent = null,
            EfficiencyBasis = null,
            Ingredients = [malt],
            Steps = [],
        };

        // 1. Explicit target 80% + unknown source efficiency, 20->25L, 4kg malt, no hops, attenuation 78%
        var explicitRepo = new AdaptationReadRepoFake
        {
            SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(sourceNoEff),
        };
        var explicitRes = await CreateQueries(explicitRepo, new StyleReadRepoFake(), ownerId)
            .PreviewAdaptationAsync(
                new BrewPlanAdaptationPreviewQuery(
                    recipeVersionId,
                    TargetVolumeMl: 25000m,
                    TargetVolumeBasis: "IntoFermenter",
                    TargetEfficiencyPercent: 80m,
                    TargetEfficiencyBasis: "IntoFermenter",
                    YeastApparentAttenuationPercent: 78m
                )
            );
        Assert.True(explicitRes.IsSuccess);
        Assert.Equal(CalculationStatus.Partial, explicitRes.Value!.Status);
        Assert.Contains("MissingEfficiency", explicitRes.Value.MissingInputs);
        var missEff = Assert.Single(
            explicitRes.Value.Diagnostics,
            d => d.Code == "MissingEfficiency"
        );
        Assert.Equal("OriginalEfficiencyPercent", missEff.Field);
        Assert.Equal(1.25m, explicitRes.Value.VolumeScaleFactor);
        Assert.Equal(5000m, Assert.Single(explicitRes.Value.Ingredients).AdaptedAmount);
        Assert.True(explicitRes.Value.CalculatedTargets.TargetOgBrix > 0m);
        Assert.True(explicitRes.Value.CalculatedTargets.TargetFgBrix > 0m);
        Assert.True(explicitRes.Value.CalculatedTargets.TargetAbvPercent > 0m);

        // 2. Control: both source and target unset (no policy) -> ScaleRecipe omits OriginalEfficiencyPercent MissingEfficiency, linear 4->5kg
        var unsetRepo = new AdaptationReadRepoFake
        {
            SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(sourceNoEff),
        };
        var unsetRes = await CreateQueries(unsetRepo, new StyleReadRepoFake(), ownerId)
            .PreviewAdaptationAsync(
                new BrewPlanAdaptationPreviewQuery(
                    recipeVersionId,
                    TargetVolumeMl: 25000m,
                    TargetVolumeBasis: "IntoFermenter",
                    YeastApparentAttenuationPercent: 78m
                )
            );
        Assert.True(unsetRes.IsSuccess);
        Assert.DoesNotContain(
            unsetRes.Value!.Diagnostics,
            d => d.Code == "MissingEfficiency" && d.Field == "OriginalEfficiencyPercent"
        );
        Assert.Equal(5000m, Assert.Single(unsetRes.Value.Ingredients).AdaptedAmount);

        // 3. Control: source unset, target unset, policy default 75% -> no MissingEfficiency, Success, linear 4->5kg
        var policyId = Guid.Parse("40000000-0000-0000-0000-000000000323");
        var policyRepo = new AdaptationReadRepoFake
        {
            SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                sourceNoEff with
                {
                    CalculationPolicyId = policyId,
                }
            ),
            Policy = new BrewPlanCalculationPolicyRead(
                policyId,
                "default-75",
                1,
                75m,
                "IntoFermenter",
                "Tinseth"
            ),
        };
        var policyRes = await CreateQueries(policyRepo, new StyleReadRepoFake(), ownerId)
            .PreviewAdaptationAsync(
                new BrewPlanAdaptationPreviewQuery(
                    recipeVersionId,
                    TargetVolumeMl: 25000m,
                    TargetVolumeBasis: "IntoFermenter",
                    YeastApparentAttenuationPercent: 78m
                )
            );
        Assert.True(policyRes.IsSuccess);
        Assert.Equal(CalculationStatus.Success, policyRes.Value!.Status);
        Assert.DoesNotContain("MissingEfficiency", policyRes.Value.MissingInputs);
        Assert.Equal(5000m, Assert.Single(policyRes.Value.Ingredients).AdaptedAmount);
    }

    [Fact]
    public async Task PreviewAdaptationAsync_reports_Unavailable_and_diagnostics_on_whirlpool_101C_without_stale_targets_or_silent_fallback()
    {
        var malt = CreateStandardRecipeVersion(20000m, 75m).Ingredients[0];
        var wpHopId = Guid.Parse("10000000-0000-0000-0000-000000000091");
        var wpHop = new BrewPlanSourceRecipeIngredientRead(
            wpHopId,
            magnumCanonicalId,
            "Hop",
            "Magnum",
            "Hop",
            "Magnum Whirlpool",
            30m,
            "g",
            1,
            "Whirlpool",
            null,
            null,
            "Pellet",
            2025,
            12m,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null
        );

        BrewPlanSourceRecipeVersionRead BuildSource(decimal tempC, bool includeMalt) =>
            CreateStandardRecipeVersion(20000m, 75m) with
            {
                TargetOgBrix = 12.3m,
                TargetFgBrix = 3.1m,
                TargetAbvPercent = 5.1m,
                TargetIbu = 33.3m,
                TargetColorEbc = 8.8m,
                Ingredients = includeMalt ? [malt, wpHop] : [wpHop],
                Steps =
                [
                    new(
                        Guid.Parse("20000000-0000-0000-0000-000000000091"),
                        null,
                        wpHopId,
                        "Timed",
                        0,
                        "Whirlpool 20m",
                        null,
                        1200,
                        null,
                        tempC,
                        tempC,
                        null,
                        null,
                        null
                    ),
                ],
            };

        var query = new BrewPlanAdaptationPreviewQuery(
            recipeVersionId,
            TargetVolumeMl: 25000m,
            TargetVolumeBasis: "IntoFermenter",
            TargetEfficiencyPercent: 80m,
            TargetEfficiencyBasis: "IntoFermenter",
            PreBoilVolumeMl: 28000m,
            YeastApparentAttenuationPercent: 78m
        );

        // 1. 101°C on full recipe (ScaleRecipe + CalculateRecipeSummary both fail with OutOfRangeTemperature)
        var res101 = await CreateQueries(
                new AdaptationReadRepoFake
                {
                    SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                        BuildSource(101m, includeMalt: true)
                    ),
                },
                new StyleReadRepoFake(),
                ownerId
            )
            .PreviewAdaptationAsync(query);

        Assert.True(res101.IsSuccess, $"Unexpected error: {res101.Error}");
        Assert.Equal(CalculationStatus.Unavailable, res101.Value!.Status);
        var tempDiag = Assert.Single(
            res101.Value.Diagnostics,
            d => d.Code == DiagnosticCodes.OutOfRangeTemperature
        );
        Assert.Equal(DiagnosticSeverity.Error, tempDiag.Severity);
        Assert.Contains("WhirlpoolTemperatureC", tempDiag.Field ?? "", StringComparison.Ordinal);
        Assert.Contains("Magnum Whirlpool", tempDiag.Message, StringComparison.Ordinal);

        // No silent linear fallback on ScaleRecipe error: original amounts preserved and scale factors null
        Assert.Null(res101.Value.VolumeScaleFactor);
        Assert.Null(res101.Value.EfficiencyScaleFactor);
        Assert.Equal(malt.Amount, res101.Value.Ingredients[0].AdaptedAmount);
        Assert.Equal(wpHop.Amount, res101.Value.Ingredients[1].AdaptedAmount);

        // No stale marker targets and no fabricated zeros; independent fields preserved
        Assert.Equal(25000m, res101.Value.CalculatedTargets.TargetVolumeMl);
        Assert.Equal("IntoFermenter", res101.Value.CalculatedTargets.TargetVolumeBasis);
        Assert.Equal(80m, res101.Value.CalculatedTargets.EfficiencyPercent);
        Assert.Equal("IntoFermenter", res101.Value.CalculatedTargets.EfficiencyBasis);
        Assert.Null(res101.Value.CalculatedTargets.TargetOgBrix);
        Assert.Null(res101.Value.CalculatedTargets.TargetFgBrix);
        Assert.Null(res101.Value.CalculatedTargets.TargetAbvPercent);
        Assert.Null(res101.Value.CalculatedTargets.TargetIbu);
        Assert.Null(res101.Value.CalculatedTargets.TargetColorEbc);

        // 2. Summary-only error without ScaleRecipe error (no fermentables -> ScaleRecipe skipped, summary fails at 101°C)
        var resSummaryOnly = await CreateQueries(
                new AdaptationReadRepoFake
                {
                    SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                        BuildSource(101m, includeMalt: false)
                    ),
                },
                new StyleReadRepoFake(),
                ownerId
            )
            .PreviewAdaptationAsync(query);

        Assert.True(resSummaryOnly.IsSuccess);
        Assert.Equal(CalculationStatus.Unavailable, resSummaryOnly.Value!.Status);
        Assert.Single(
            resSummaryOnly.Value.Diagnostics,
            d => d.Code == DiagnosticCodes.OutOfRangeTemperature
        );
        Assert.Null(resSummaryOnly.Value.CalculatedTargets.TargetOgBrix);
        Assert.Null(resSummaryOnly.Value.CalculatedTargets.TargetIbu);
        Assert.Null(resSummaryOnly.Value.CalculatedTargets.TargetColorEbc);

        // 3. Valid 100°C and 80°C succeed without OutOfRangeTemperature
        foreach (var validTemp in new[] { 100m, 80m })
        {
            var resValid = await CreateQueries(
                    new AdaptationReadRepoFake
                    {
                        SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                            BuildSource(validTemp, includeMalt: true)
                        ),
                    },
                    new StyleReadRepoFake(),
                    ownerId
                )
                .PreviewAdaptationAsync(query);

            Assert.True(resValid.IsSuccess);
            // ScaleRecipe uses linear hop fallback without original boil gravity => Partial (not Unavailable)
            Assert.Equal(CalculationStatus.Partial, resValid.Value!.Status);
            Assert.DoesNotContain(
                resValid.Value.Diagnostics,
                d => d.Code == DiagnosticCodes.OutOfRangeTemperature
            );
            Assert.NotNull(resValid.Value.VolumeScaleFactor);
            Assert.NotNull(resValid.Value.EfficiencyScaleFactor);
            Assert.NotNull(resValid.Value.CalculatedTargets.TargetOgBrix);
            Assert.NotNull(resValid.Value.CalculatedTargets.TargetIbu);
            Assert.True(resValid.Value.CalculatedTargets.TargetIbu > 0m);
        }
    }

    [Fact]
    public async Task PreviewAdaptationAsync_resolves_whirlpool_step_offsets_skips_out_of_range_and_uses_next_valid_step()
    {
        var malt = CreateStandardRecipeVersion(20000m, 75m).Ingredients[0];
        var wpHopId = Guid.Parse("10000000-0000-0000-0000-000000000092");
        var parentId = Guid.Parse("20000000-0000-0000-0000-000000000092");
        var parent2Id = Guid.Parse("20000000-0000-0000-0000-000000000093");
        var wpHop = new BrewPlanSourceRecipeIngredientRead(
            wpHopId,
            magnumCanonicalId,
            "Hop",
            "Magnum",
            "Hop",
            "Magnum Whirlpool",
            30m,
            "g",
            1,
            "Whirlpool",
            null,
            null,
            "Pellet",
            2025,
            12m,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null
        );

        async Task<BrewPlanAdaptationPreview> RunWithSteps(
            IReadOnlyList<BrewPlanSourceRecipeStepRead> steps
        )
        {
            var src = CreateStandardRecipeVersion(20000m, 75m) with
            {
                Ingredients = [malt, wpHop],
                Steps = steps,
            };
            var res = await CreateQueries(
                    new AdaptationReadRepoFake
                    {
                        SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                            src
                        ),
                    },
                    new StyleReadRepoFake(),
                    ownerId
                )
                .PreviewAdaptationAsync(
                    new BrewPlanAdaptationPreviewQuery(recipeVersionId, PreBoilVolumeMl: 24000m)
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            return res.Value!;
        }

        var parent600 = new BrewPlanSourceRecipeStepRead(
            parentId,
            null,
            null,
            "Timed",
            0,
            "Whirlpool 10m",
            null,
            600,
            null,
            80m,
            80m,
            null,
            null,
            null
        );

        // Offset 500 under parent 600 -> 100s -> matches explicit 100s @ 80C
        var offset500 = await RunWithSteps([
            parent600,
            new(
                Guid.NewGuid(),
                parentId,
                wpHopId,
                "Action",
                1,
                "Add at 500s",
                null,
                null,
                500,
                null,
                null,
                null,
                null,
                null
            ),
        ]);
        var direct100At80 = await RunWithSteps([
            new(
                Guid.NewGuid(),
                null,
                wpHopId,
                "Timed",
                0,
                "Direct 100s @ 80C",
                null,
                100,
                null,
                80m,
                80m,
                null,
                null,
                null
            ),
        ]);
        Assert.DoesNotContain("MissingHopWhirlpoolTime", offset500.MissingInputs);
        Assert.True(offset500.CalculatedTargets.TargetIbu > 0m);
        Assert.Equal(
            direct100At80.CalculatedTargets.TargetIbu,
            offset500.CalculatedTargets.TargetIbu
        );

        // Offset 600 under parent 600 -> known 0s (no MissingHopWhirlpoolTime, 0 IBU)
        var offset600 = await RunWithSteps([
            parent600,
            new(
                Guid.NewGuid(),
                parentId,
                wpHopId,
                "Action",
                1,
                "Add at 600s",
                null,
                null,
                600,
                null,
                null,
                null,
                null,
                null
            ),
        ]);
        Assert.DoesNotContain("MissingHopWhirlpoolTime", offset600.MissingInputs);
        Assert.Equal(0m, offset600.CalculatedTargets.TargetIbu);

        // Offset 700 under parent 600 -> invalid step skipped -> MissingHopWhirlpoolTime (NOT 0s)
        var offset700 = await RunWithSteps([
            parent600,
            new(
                Guid.NewGuid(),
                parentId,
                wpHopId,
                "Action",
                1,
                "Add at 700s",
                null,
                null,
                700,
                null,
                null,
                null,
                null,
                null
            ),
        ]);
        Assert.Contains("MissingHopWhirlpoolTime", offset700.MissingInputs);

        // Invalid step (offset 700, 95°C) followed by valid step (parent2 600s, offset 300s -> 300s @ 80°C)
        var parent2 = new BrewPlanSourceRecipeStepRead(
            parent2Id,
            null,
            null,
            "Timed",
            2,
            "Whirlpool 2",
            null,
            600,
            null,
            80m,
            80m,
            null,
            null,
            null
        );
        var fallbackToSecond = await RunWithSteps([
            parent600 with
            {
                TemperatureMinC = 95m,
                TemperatureMaxC = 95m,
            },
            new(
                Guid.NewGuid(),
                parentId,
                wpHopId,
                "Action",
                1,
                "Invalid offset 700",
                null,
                null,
                700,
                95m,
                95m,
                null,
                null,
                null
            ),
            parent2,
            new(
                Guid.NewGuid(),
                parent2Id,
                wpHopId,
                "Action",
                3,
                "Valid offset 300",
                null,
                null,
                300,
                null,
                null,
                null,
                null,
                null
            ),
        ]);
        var direct300At80 = await RunWithSteps([
            new(
                Guid.NewGuid(),
                null,
                wpHopId,
                "Timed",
                0,
                "Direct 300s @ 80C",
                null,
                300,
                null,
                80m,
                80m,
                null,
                null,
                null
            ),
        ]);
        Assert.DoesNotContain("MissingHopWhirlpoolTime", fallbackToSecond.MissingInputs);
        Assert.Equal(
            direct300At80.CalculatedTargets.TargetIbu,
            fallbackToSecond.CalculatedTargets.TargetIbu
        );

        // Own duration has priority over parent+offset; missing offset inherits parent duration
        var ownDuration = await RunWithSteps([
            parent600,
            new(
                Guid.NewGuid(),
                parentId,
                wpHopId,
                "Action",
                1,
                "Own 300s",
                null,
                300,
                700,
                null,
                null,
                null,
                null,
                null
            ),
        ]);
        Assert.Equal(
            direct300At80.CalculatedTargets.TargetIbu,
            ownDuration.CalculatedTargets.TargetIbu
        );

        var inheritedParent = await RunWithSteps([
            parent600,
            new(
                Guid.NewGuid(),
                parentId,
                wpHopId,
                "Action",
                1,
                "Inherit 600s",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null
            ),
        ]);
        Assert.True(
            inheritedParent.CalculatedTargets.TargetIbu > direct300At80.CalculatedTargets.TargetIbu
        );

        // Missing temperature with valid 300s duration: reports MissingWhirlpoolTemperature, NOT MissingHopWhirlpoolTime
        var missingTemp = await RunWithSteps([
            new(
                Guid.NewGuid(),
                null,
                wpHopId,
                "Timed",
                0,
                "Whirlpool 300s no temp",
                null,
                300,
                null,
                null,
                null,
                null,
                null,
                null
            ),
        ]);
        Assert.DoesNotContain("MissingHopWhirlpoolTime", missingTemp.MissingInputs);
        Assert.Contains(DiagnosticCodes.MissingWhirlpoolTemperature, missingTemp.MissingInputs);
    }

    [Fact]
    public async Task PreviewAdaptationAsync_propagates_non_error_partial_and_unavailable_statuses_and_missing_inputs_from_scaling_and_summary()
    {
        var realCalc = new BrewRecipeAndBatchCalculator();
        var source = CreateStandardRecipeVersion(20000m, 75m);
        var query = new BrewPlanAdaptationPreviewQuery(
            recipeVersionId,
            TargetVolumeMl: 25000m,
            PreBoilVolumeMl: 28000m,
            YeastApparentAttenuationPercent: 78m
        );

        BrewPlanAdaptationQueries BuildQueries(IBrewRecipeAndBatchCalculator calc) =>
            new(
                new AdaptationReadRepoFake
                {
                    SourceRecipeResult = QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
                        source
                    ),
                },
                new StyleReadRepoFake(),
                calc,
                new BrewVolumeAndEquipmentCalculator(),
                new QueryAccessService(new ActorFake(ownerId)),
                new FixedTimeProvider(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero))
            );

        // 1. ScaleRecipe returns Unavailable (no errors) with MissingInputs while summary succeeds -> Partial + fallback linear scale + missing code preserved
        var scalingUnavailableCalc = new ControlledRecipeCalculator(
            realCalc,
            scaleOverride: _ => new CalculationResult<RecipeScalingData>(
                CalculationStatus.Unavailable,
                null,
                [],
                [],
                [],
                [
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingEfficiency,
                        DiagnosticSeverity.MissingInput,
                        "OriginalEfficiencyPercent",
                        "Missing efficiency for scaling."
                    ),
                ],
                []
            ),
            summaryOverride: req =>
            {
                var r = realCalc.CalculateRecipeSummary(req);
                return r with { Status = CalculationStatus.Success, MissingInputs = [] };
            }
        );
        var resScaleUnavail = await BuildQueries(scalingUnavailableCalc)
            .PreviewAdaptationAsync(query);
        Assert.True(resScaleUnavail.IsSuccess);
        Assert.Equal(CalculationStatus.Partial, resScaleUnavail.Value!.Status);
        Assert.Equal(1.25m, resScaleUnavail.Value.VolumeScaleFactor);
        Assert.Contains(DiagnosticCodes.MissingEfficiency, resScaleUnavail.Value.MissingInputs);
        Assert.Single(
            resScaleUnavail.Value.Diagnostics,
            d => d.Code == DiagnosticCodes.MissingEfficiency
        );

        // 2. ScaleRecipe returns Partial (no errors) with MissingInputs while summary succeeds -> Partial + missing code preserved
        var scalingPartialCalc = new ControlledRecipeCalculator(
            realCalc,
            scaleOverride: req =>
            {
                var r = realCalc.ScaleRecipe(req);
                return r with
                {
                    Status = CalculationStatus.Partial,
                    Errors = [],
                    MissingInputs =
                    [
                        new CalculationDiagnostic(
                            DiagnosticCodes.MissingHopAlphaAcid,
                            DiagnosticSeverity.MissingInput,
                            "HopAdditions[0].AlphaAcidPercent",
                            "Missing hop alpha acid."
                        ),
                    ],
                };
            },
            summaryOverride: req =>
            {
                var r = realCalc.CalculateRecipeSummary(req);
                return r with { Status = CalculationStatus.Success, MissingInputs = [] };
            }
        );
        var resScalePartial = await BuildQueries(scalingPartialCalc).PreviewAdaptationAsync(query);
        Assert.True(resScalePartial.IsSuccess);
        Assert.Equal(CalculationStatus.Partial, resScalePartial.Value!.Status);
        Assert.Contains(DiagnosticCodes.MissingHopAlphaAcid, resScalePartial.Value.MissingInputs);
        Assert.Single(
            resScalePartial.Value.Diagnostics,
            d => d.Code == DiagnosticCodes.MissingHopAlphaAcid
        );

        // 3. ScaleRecipe succeeds while summary returns Unavailable (no errors) -> Partial (never promoted to Success)
        var summaryUnavailableCalc = new ControlledRecipeCalculator(
            realCalc,
            scaleOverride: req =>
            {
                var r = realCalc.ScaleRecipe(req);
                return r with
                {
                    Status = CalculationStatus.Success,
                    Errors = [],
                    MissingInputs = [],
                    Warnings = [],
                };
            },
            summaryOverride: _ => new CalculationResult<RecipeSummaryData>(
                CalculationStatus.Unavailable,
                null,
                [],
                [],
                [],
                [],
                []
            )
        );
        var resSummaryUnavail = await BuildQueries(summaryUnavailableCalc)
            .PreviewAdaptationAsync(query);
        Assert.True(resSummaryUnavail.IsSuccess);
        Assert.Equal(CalculationStatus.Partial, resSummaryUnavail.Value!.Status);

        // 4. Both succeed with no missing inputs -> Success
        var bothSuccessCalc = new ControlledRecipeCalculator(
            realCalc,
            scaleOverride: req =>
            {
                var r = realCalc.ScaleRecipe(req);
                return r with
                {
                    Status = CalculationStatus.Success,
                    Errors = [],
                    MissingInputs = [],
                    Warnings = [],
                };
            },
            summaryOverride: req =>
            {
                var r = realCalc.CalculateRecipeSummary(req);
                return r with { Status = CalculationStatus.Success, MissingInputs = [] };
            }
        );
        var resBothSuccess = await BuildQueries(bothSuccessCalc).PreviewAdaptationAsync(query);
        Assert.True(resBothSuccess.IsSuccess);
        Assert.Equal(CalculationStatus.Success, resBothSuccess.Value!.Status);
    }

    private sealed class ControlledRecipeCalculator(
        IBrewRecipeAndBatchCalculator inner,
        Func<RecipeScalingRequest, CalculationResult<RecipeScalingData>>? scaleOverride = null,
        Func<RecipeSummaryRequest, CalculationResult<RecipeSummaryData>>? summaryOverride = null
    ) : IBrewRecipeAndBatchCalculator
    {
        public CalculationResult<OriginalGravityData> CalculateOriginalGravity(
            OriginalGravityRequest request
        ) => inner.CalculateOriginalGravity(request);

        public CalculationResult<BitternessData> CalculateBitterness(BitternessRequest request) =>
            inner.CalculateBitterness(request);

        public CalculationResult<ColorData> CalculateColor(ColorRequest request) =>
            inner.CalculateColor(request);

        public CalculationResult<FermentationAndAlcoholData> CalculateFermentationAndAlcohol(
            FermentationAndAlcoholRequest request
        ) => inner.CalculateFermentationAndAlcohol(request);

        public CalculationResult<FermentableSubstitutionData> SubstituteFermentable(
            FermentableSubstitutionRequest request
        ) => inner.SubstituteFermentable(request);

        public CalculationResult<HopSubstitutionData> SubstituteHop(
            HopSubstitutionRequest request
        ) => inner.SubstituteHop(request);

        public CalculationResult<RecipeScalingData> ScaleRecipe(RecipeScalingRequest request) =>
            scaleOverride is not null ? scaleOverride(request) : inner.ScaleRecipe(request);

        public CalculationResult<RecipeSummaryData> CalculateRecipeSummary(
            RecipeSummaryRequest request
        ) =>
            summaryOverride is not null
                ? summaryOverride(request)
                : inner.CalculateRecipeSummary(request);

        public CalculationResult<BatchRecalculationData> RecalculateBatchForGrainBillChange(
            BatchRecalculationRequest request
        ) => inner.RecalculateBatchForGrainBillChange(request);

        public CalculationResult<HopAgingData> CalculateAgedHopAlphaAcid(HopAgingRequest request) =>
            inner.CalculateAgedHopAlphaAcid(request);
    }

    private static BrewPlanAdaptationQueries CreateQueries(
        AdaptationReadRepoFake repo,
        StyleReadRepoFake styleRepo,
        Guid actorUserId
    ) =>
        new(
            repo,
            styleRepo,
            new BrewRecipeAndBatchCalculator(),
            new BrewVolumeAndEquipmentCalculator(),
            new QueryAccessService(new ActorFake(actorUserId)),
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero))
        );

    private static BrewPlanSourceRecipeVersionRead CreateStandardRecipeVersion(
        decimal? targetVolumeMl,
        decimal? efficiencyPercent
    ) =>
        new(
            recipeId,
            recipeVersionId,
            RevisionNumber: 1,
            RecipeName: "Bohemian Pilsner",
            VersionNameSnapshot: "Bohemian Pilsner v1",
            IsRecipeArchived: false,
            AcceptedAt: new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero),
            BeerStyleId: styleId,
            CalculationPolicyId: null,
            TargetVolumeMl: targetVolumeMl,
            TargetVolumeBasis: targetVolumeMl.HasValue ? "IntoFermenter" : null,
            TargetOgBrix: null,
            TargetFgBrix: null,
            TargetAbvPercent: null,
            TargetIbu: null,
            TargetColorEbc: null,
            EfficiencyPercent: efficiencyPercent,
            EfficiencyBasis: efficiencyPercent.HasValue ? "IntoFermenter" : null,
            Ingredients:
            [
                new(
                    Guid.Parse("10000000-0000-0000-0000-000000000001"),
                    pilsnerCanonicalId,
                    "Malt",
                    "Pilsner",
                    "Malt",
                    "Pilsner Malt",
                    4000m,
                    "g",
                    0,
                    "Mash",
                    "Weyermann",
                    "Germany",
                    "Grain",
                    null,
                    null,
                    3.5m,
                    80m,
                    "DryBasis",
                    4m,
                    null,
                    null,
                    null,
                    "Whole"
                ),
                new(
                    Guid.Parse("10000000-0000-0000-0000-000000000002"),
                    magnumCanonicalId,
                    "Hop",
                    "Magnum",
                    "Hop",
                    "Magnum",
                    20m,
                    "g",
                    1,
                    "Boil",
                    null,
                    null,
                    "Pellet",
                    2025,
                    12m,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
                new(
                    Guid.Parse("10000000-0000-0000-0000-000000000003"),
                    yeastCanonicalId,
                    "Yeast",
                    "W-34/70",
                    "Yeast",
                    "Saflager W-34/70",
                    1m,
                    "each",
                    2,
                    "Fermentation",
                    "Fermentis",
                    null,
                    "Dry",
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
            ],
            Steps:
            [
                new(
                    Guid.Parse("20000000-0000-0000-0000-000000000001"),
                    null,
                    null,
                    "Timed",
                    0,
                    "Boil 60 min",
                    null,
                    3600,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
                new(
                    Guid.Parse("20000000-0000-0000-0000-000000000002"),
                    Guid.Parse("20000000-0000-0000-0000-000000000001"),
                    Guid.Parse("10000000-0000-0000-0000-000000000002"),
                    "Action",
                    1,
                    "Add Magnum",
                    null,
                    null,
                    0,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
            ]
        );

    private static BrewPlanSubstitutionTargetRead CreateHopTarget(
        decimal? alphaAcidPercent,
        int? boilTimeSeconds
    ) =>
        new(
            planId,
            revisionId,
            "Draft",
            25000m,
            "IntoFermenter",
            12.0m,
            75m,
            new BrewPlanIngredient(
                planHopIngredientId,
                new IngredientIdentity("Hop", magnumCanonicalId),
                "Hop",
                "Magnum",
                recipeVersionId,
                null,
                null,
                null,
                "Magnum",
                20m,
                "g",
                1,
                "Boil",
                "Recipe",
                "Tracked",
                null,
                null,
                "Pellet",
                null,
                alphaAcidPercent,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null
            ),
            boilTimeSeconds
        );

    private static BrewPlanSubstitutionTargetRead CreateMaltTarget(
        decimal? extractPercent,
        string? extractBasis,
        decimal? moisturePercent
    ) =>
        new(
            planId,
            revisionId,
            "Draft",
            25000m,
            "IntoFermenter",
            12.0m,
            75m,
            new BrewPlanIngredient(
                planMaltIngredientId,
                new IngredientIdentity("Malt", pilsnerCanonicalId),
                "Malt",
                "Pilsner",
                recipeVersionId,
                null,
                null,
                null,
                "Pilsner Malt",
                4000m,
                "g",
                0,
                "Mash",
                "Recipe",
                "Tracked",
                null,
                null,
                "Grain",
                null,
                null,
                3.5m,
                extractPercent,
                extractBasis,
                moisturePercent,
                null,
                null,
                null,
                "Whole"
            ),
            null
        );

    private static BeerStyleDetails CreatePilsnerStyle() =>
        new(
            styleId,
            "BJCP",
            "2021",
            "2021.1",
            "3B",
            "Czech Premium Pale Lager",
            "Lager",
            new BeerStyleRange(11.0m, 14.7m),
            new BeerStyleRange(3.3m, 4.5m),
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
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)
        );

    private sealed class ActorFake(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => false;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class AdaptationReadRepoFake : IBrewPlanAdaptationReadRepository
    {
        public int SourceRecipeCalls { get; private set; }
        public QueryResult<BrewPlanSourceRecipeVersionRead> SourceRecipeResult { get; set; } =
            QueryResult<BrewPlanSourceRecipeVersionRead>.Failure(
                new QueryError(QueryFailureKind.NotFound, "RecipeVersionId")
            );
        public BrewPlanCalculationPolicyRead? Policy { get; set; }
        public IReadOnlyDictionary<
            Guid,
            BrewPlanEquipmentCandidateRead
        > EquipmentCandidates { get; set; } =
            new Dictionary<Guid, BrewPlanEquipmentCandidateRead>();
        public IReadOnlyDictionary<
            Guid,
            BrewPlanWaterProfileSummaryRead
        > WaterProfiles { get; set; } = new Dictionary<Guid, BrewPlanWaterProfileSummaryRead>();
        public IReadOnlyList<BrewPlanCanonicalStockPoolRead> StockPools { get; set; } = [];
        public QueryResult<BrewPlanSubstitutionTargetRead> SubstitutionTargetResult { get; set; } =
            QueryResult<BrewPlanSubstitutionTargetRead>.Failure(
                new QueryError(QueryFailureKind.NotFound, "PlanIngredientId")
            );
        public BrewPlanReplacementPackageRead? ReplacementPackage { get; set; }
        public BrewPlanCanonicalReferenceRead? CanonicalReference { get; set; }

        public Task<QueryResult<BrewPlanSourceRecipeVersionRead>> GetSourceRecipeVersionAsync(
            Guid ownerId,
            Guid recipeVersionId,
            bool includeArchivedRecipe,
            CancellationToken cancellationToken = default
        )
        {
            this.SourceRecipeCalls++;
            return Task.FromResult(this.SourceRecipeResult);
        }

        public Task<BrewPlanCalculationPolicyRead?> GetCalculationPolicyAsync(
            Guid calculationPolicyId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.Policy);

        public Task<
            IReadOnlyDictionary<Guid, BrewPlanEquipmentCandidateRead>
        > GetEquipmentCandidatesAsync(
            Guid ownerId,
            IReadOnlyCollection<Guid> equipmentIds,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.EquipmentCandidates);

        public Task<
            IReadOnlyDictionary<Guid, BrewPlanWaterProfileSummaryRead>
        > GetWaterProfilesAsync(
            Guid ownerId,
            IReadOnlyCollection<Guid> waterProfileIds,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.WaterProfiles);

        public Task<
            IReadOnlyList<BrewPlanCanonicalStockPoolRead>
        > GetStockAvailabilityForCanonicalsAsync(
            Guid ownerId,
            IReadOnlyCollection<Guid> canonicalIds,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.StockPools);

        public Task<
            QueryResult<BrewPlanSubstitutionTargetRead>
        > GetPlanIngredientForSubstitutionAsync(
            Guid ownerId,
            Guid brewPlanId,
            Guid planIngredientId,
            Guid? revisionId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.SubstitutionTargetResult);

        public Guid? LastExcludingBrewPlanId { get; private set; }
        public Guid? LastExcludingPlanIngredientId { get; private set; }

        public Task<BrewPlanReplacementPackageRead?> GetReplacementPackageAsync(
            Guid ownerId,
            Guid packageId,
            Guid? excludingBrewPlanId = null,
            Guid? excludingPlanIngredientId = null,
            CancellationToken cancellationToken = default
        )
        {
            this.LastExcludingBrewPlanId = excludingBrewPlanId;
            this.LastExcludingPlanIngredientId = excludingPlanIngredientId;
            return Task.FromResult(this.ReplacementPackage);
        }

        public Task<BrewPlanCanonicalReferenceRead?> GetCanonicalWithLatestReferenceAsync(
            Guid canonicalIngredientId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.CanonicalReference);
    }

    private sealed class StyleReadRepoFake : IBeerStyleReadRepository
    {
        public BeerStyleDetails? Details { get; set; }

        public Task<BeerStylePage> SearchStylesAsync(
            BeerStyleSearchQuery query,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<BeerStyleDetails?> GetStyleDetailsAsync(
            Guid beerStyleId,
            bool includeInactive,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.Details);
    }
}
