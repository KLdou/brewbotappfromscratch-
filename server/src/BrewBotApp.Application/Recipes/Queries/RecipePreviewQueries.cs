using System.Globalization;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.Recipes.Queries;

public sealed class RecipePreviewQueries : IRecipePreviewQueries
{
    private readonly IRecipePreviewReadRepository previewReadRepository;
    private readonly IBeerStyleReadRepository styleReadRepository;
    private readonly IBrewRecipeAndBatchCalculator recipeCalculator;
    private readonly IQueryAccessService accessService;

    public RecipePreviewQueries(
        IRecipePreviewReadRepository previewReadRepository,
        IBeerStyleReadRepository styleReadRepository,
        IBrewRecipeAndBatchCalculator recipeCalculator,
        IQueryAccessService accessService
    )
    {
        this.previewReadRepository =
            previewReadRepository ?? throw new ArgumentNullException(nameof(previewReadRepository));
        this.styleReadRepository =
            styleReadRepository ?? throw new ArgumentNullException(nameof(styleReadRepository));
        this.recipeCalculator =
            recipeCalculator ?? throw new ArgumentNullException(nameof(recipeCalculator));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
    }

    public async Task<QueryResult<RecipePreviewResult>> PreviewAndCalculateAsync(
        RecipePreviewQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<RecipePreviewResult>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<RecipePreviewResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        var (validation, normalizedName, targets, ingredients, steps) = ValidateQuery(query);
        if (validation is not null)
        {
            return QueryResult<RecipePreviewResult>.Failure(validation);
        }

        var canonicalIds = ingredients
            .Where(i => i.CanonicalIngredientId.HasValue)
            .Select(i => i.CanonicalIngredientId!.Value)
            .Distinct()
            .ToArray();

        IReadOnlyDictionary<Guid, RecipeCanonicalIngredientSummary> canonicalMap;
        if (canonicalIds.Length > 0)
        {
            canonicalMap = await this.previewReadRepository.GetCanonicalIngredientsByIdsAsync(
                canonicalIds,
                cancellationToken
            );
        }
        else
        {
            canonicalMap = new Dictionary<Guid, RecipeCanonicalIngredientSummary>();
        }

        var resolvedIngredients = new List<RecipePreviewIngredientResolution>(ingredients.Count);
        for (var i = 0; i < ingredients.Count; i++)
        {
            var item = ingredients[i];
            if (!item.CanonicalIngredientId.HasValue)
            {
                resolvedIngredients.Add(
                    new RecipePreviewIngredientResolution(
                        item.Position,
                        item.ClientKey,
                        item.OriginalName,
                        item.IngredientKind,
                        null,
                        null,
                        RequiresCanonicalMapping: true
                    )
                );
                continue;
            }

            if (
                !canonicalMap.TryGetValue(item.CanonicalIngredientId.Value, out var canonical)
                || !canonical.IsActive
            )
            {
                return QueryResult<RecipePreviewResult>.Failure(
                    new QueryError(QueryFailureKind.NotFound, "CanonicalIngredientId")
                );
            }

            if (
                item.IngredientKind is not null
                && !string.Equals(
                    item.IngredientKind,
                    canonical.Kind,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                return QueryResult<RecipePreviewResult>.Failure(
                    new QueryError(
                        QueryFailureKind.InvalidRequest,
                        $"Ingredients[{i}].IngredientKind"
                    )
                );
            }

            resolvedIngredients.Add(
                new RecipePreviewIngredientResolution(
                    item.Position,
                    item.ClientKey,
                    item.OriginalName,
                    canonical.Kind,
                    canonical.CanonicalIngredientId,
                    canonical.Name,
                    RequiresCanonicalMapping: false
                )
            );
        }

        BeerStyleDetails? styleDetails = null;
        RecipeBeerStyle? recipeStyle = null;
        if (query.BeerStyleId.HasValue)
        {
            styleDetails = await this.styleReadRepository.GetStyleDetailsAsync(
                query.BeerStyleId.Value,
                query.IncludeInactiveStyle,
                cancellationToken
            );
            if (styleDetails is null)
            {
                return QueryResult<RecipePreviewResult>.Failure(
                    new QueryError(QueryFailureKind.NotFound, "BeerStyleId")
                );
            }

            recipeStyle = new RecipeBeerStyle(
                styleDetails.BeerStyleId,
                styleDetails.Standard,
                styleDetails.StandardVersion,
                styleDetails.DatasetRevision,
                styleDetails.Code,
                styleDetails.Name
            );
        }

        RecipeCalculationPolicySummary? policy = null;
        if (query.CalculationPolicyId.HasValue)
        {
            policy = await this.previewReadRepository.GetCalculationPolicyAsync(
                query.CalculationPolicyId.Value,
                cancellationToken
            );
            if (policy is null)
            {
                return QueryResult<RecipePreviewResult>.Failure(
                    new QueryError(QueryFailureKind.NotFound, "CalculationPolicyId")
                );
            }
        }

        var formulas = new List<FormulaMetadata>();
        var assumptions = new List<CalculationAssumption>();
        var missingInputs = new List<CalculationDiagnostic>();
        var warnings = new List<CalculationDiagnostic>();
        var skipped = new List<RecipePreviewSkippedIngredient>();

        var (fermentables, hopAdditions, unknownThermalHopIds, inputError) = BuildCalculatorInputs(
            ingredients,
            resolvedIngredients,
            steps,
            assumptions,
            missingInputs,
            skipped
        );
        if (inputError is not null)
        {
            return QueryResult<RecipePreviewResult>.Failure(inputError);
        }

        var (effectiveEfficiency, effectiveEfficiencyBasis, efficiencySource) = ResolveEfficiency(
            targets,
            policy,
            missingInputs
        );

        var saveIssues = BuildSaveReadinessIssues(
            normalizedName,
            ingredients.Count,
            targets.TargetVolumeMl
        );

        if (!targets.TargetVolumeMl.HasValue || targets.TargetVolumeMl.Value <= 0m)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    "MissingTargetVolume",
                    DiagnosticSeverity.MissingInput,
                    "TargetVolumeMl",
                    "Positive TargetVolumeMl is required to calculate gravity, color, and bitterness.",
                    RecommendedQuestion: "What is the target batch volume in ml?"
                )
            );

            var unavailablePreview = new RecipePreviewResult(
                CalculationStatus.Unavailable,
                null,
                recipeStyle,
                styleDetails is not null ? BuildStyleComparison(null, styleDetails) : null,
                resolvedIngredients,
                skipped,
                formulas,
                assumptions,
                missingInputs,
                warnings,
                ReadyToSave: false,
                saveIssues
            );
            return QueryResult<RecipePreviewResult>.Success(unavailablePreview);
        }

        var targetVolumeMl = targets.TargetVolumeMl.Value;
        var effectivePreBoilVolumeMl =
            query.PreBoilVolumeMl
            ?? (
                string.Equals(targets.TargetVolumeBasis, "PreBoil", StringComparison.Ordinal)
                    ? targetVolumeMl
                    : null
            );

        RecipeSummaryData? summaryData = null;
        CalculationStatus status;

        if (fermentables.Count == 0)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    "MissingFermentables",
                    DiagnosticSeverity.MissingInput,
                    "Fermentables",
                    "At least one fermentable with known mass is required to calculate OG and beer color.",
                    RecommendedQuestion: "Which fermentables (and masses in g or ml with density) are included?"
                )
            );

            if (hopAdditions.Count > 0)
            {
                var ibuResult = this.recipeCalculator.CalculateBitterness(
                    new BitternessRequest(
                        targetVolumeMl,
                        hopAdditions,
                        query.BoilGravitySg,
                        query.BoilGravityBrix,
                        query.IbuMethod
                    )
                );

                if (ibuResult.Status == CalculationStatus.InvalidInput)
                {
                    return QueryResult<RecipePreviewResult>.Failure(
                        MapCalculatorInvalidInput(ibuResult.Errors)
                    );
                }

                MergeMetadata(ibuResult, formulas, assumptions, missingInputs, warnings);
                var adjustedBitterness = ApplyUnknownThermalHops(
                    ibuResult.Data,
                    hopAdditions.Count,
                    unknownThermalHopIds
                );
                summaryData = new RecipeSummaryData(null, adjustedBitterness, null, null);
                status =
                    ibuResult.Status == CalculationStatus.Unavailable
                        ? CalculationStatus.Unavailable
                        : CalculationStatus.Partial;
            }
            else
            {
                status = CalculationStatus.Unavailable;
            }
        }
        else
        {
            var summaryRequest = new RecipeSummaryRequest(
                TargetVolumeMl: targetVolumeMl,
                Fermentables: fermentables,
                HopAdditions: hopAdditions,
                EfficiencyPercent: effectiveEfficiency,
                EfficiencyBasis: effectiveEfficiencyBasis,
                EfficiencySource: efficiencySource,
                KettleLossMl: query.KettleLossMl,
                BoilGravitySg: query.BoilGravitySg,
                BoilGravityBrix: query.BoilGravityBrix,
                PreBoilVolumeMl: effectivePreBoilVolumeMl,
                YeastApparentAttenuationPercent: query.YeastApparentAttenuationPercent,
                IbuMethod: query.IbuMethod
            );

            var summaryResult = this.recipeCalculator.CalculateRecipeSummary(summaryRequest);
            if (summaryResult.Status == CalculationStatus.InvalidInput)
            {
                return QueryResult<RecipePreviewResult>.Failure(
                    MapCalculatorInvalidInput(summaryResult.Errors)
                );
            }

            MergeMetadata(summaryResult, formulas, assumptions, missingInputs, warnings);
            summaryData = summaryResult.Data;
            if (summaryData is not null && unknownThermalHopIds.Count > 0)
            {
                summaryData = summaryData with
                {
                    Bitterness = ApplyUnknownThermalHops(
                        summaryData.Bitterness,
                        hopAdditions.Count,
                        unknownThermalHopIds
                    ),
                };
            }

            status =
                skipped.Count > 0
                && summaryResult.Status == CalculationStatus.Success
                && missingInputs.Count > 0
                    ? CalculationStatus.Partial
                    : summaryResult.Status;
        }

        var comparison = styleDetails is not null
            ? BuildStyleComparison(summaryData, styleDetails)
            : null;

        var result = new RecipePreviewResult(
            status,
            summaryData,
            recipeStyle,
            comparison,
            resolvedIngredients,
            skipped,
            formulas,
            assumptions,
            missingInputs,
            warnings,
            ReadyToSave: saveIssues.Count == 0,
            saveIssues
        );

        return QueryResult<RecipePreviewResult>.Success(result);
    }

    private static (
        QueryError? Error,
        string? NormalizedName,
        PreparedRecipeTargets Targets,
        IReadOnlyList<PreparedRecipeIngredient> Ingredients,
        IReadOnlyList<PreparedRecipeStep> Steps
    ) ValidateQuery(RecipePreviewQuery query)
    {
        if (query.BeerStyleId.HasValue && query.BeerStyleId.Value == Guid.Empty)
        {
            return (
                new QueryError(QueryFailureKind.InvalidRequest, "BeerStyleId"),
                null,
                null!,
                [],
                []
            );
        }

        if (query.CalculationPolicyId.HasValue && query.CalculationPolicyId.Value == Guid.Empty)
        {
            return (
                new QueryError(QueryFailureKind.InvalidRequest, "CalculationPolicyId"),
                null,
                null!,
                [],
                []
            );
        }

        if (!Enum.IsDefined(query.IbuMethod))
        {
            return (
                new QueryError(QueryFailureKind.InvalidRequest, "IbuMethod"),
                null,
                null!,
                [],
                []
            );
        }

        if (query.KettleLossMl.HasValue && query.KettleLossMl.Value < 0m)
        {
            return (
                new QueryError(QueryFailureKind.InvalidRequest, "KettleLossMl"),
                null,
                null!,
                [],
                []
            );
        }

        if (query.PreBoilVolumeMl.HasValue && query.PreBoilVolumeMl.Value <= 0m)
        {
            return (
                new QueryError(QueryFailureKind.InvalidRequest, "PreBoilVolumeMl"),
                null,
                null!,
                [],
                []
            );
        }

        if (
            query.BoilGravitySg.HasValue
            && (query.BoilGravitySg.Value < 1.00001m || query.BoilGravitySg.Value > 1.25m)
        )
        {
            return (
                new QueryError(QueryFailureKind.InvalidRequest, "BoilGravitySg"),
                null,
                null!,
                [],
                []
            );
        }

        if (
            query.BoilGravityBrix.HasValue
            && (query.BoilGravityBrix.Value < 0.01m || query.BoilGravityBrix.Value > 85m)
        )
        {
            return (
                new QueryError(QueryFailureKind.InvalidRequest, "BoilGravityBrix"),
                null,
                null!,
                [],
                []
            );
        }

        if (
            query.YeastApparentAttenuationPercent.HasValue
            && (
                query.YeastApparentAttenuationPercent.Value < 0m
                || query.YeastApparentAttenuationPercent.Value > 110m
            )
        )
        {
            return (
                new QueryError(QueryFailureKind.InvalidRequest, "YeastApparentAttenuationPercent"),
                null,
                null!,
                [],
                []
            );
        }

        string? normalizedName = null;
        if (!string.IsNullOrWhiteSpace(query.Name))
        {
            if (
                !RecipeValidation.TryNormalizeName(
                    query.Name,
                    "Name",
                    out var validName,
                    out var nameErr
                )
            )
            {
                return (ToQueryError(nameErr!), null, null!, [], []);
            }

            normalizedName = validName;
        }
        else if (query.Name is not null && query.Name.Contains('\0', StringComparison.Ordinal))
        {
            return (new QueryError(QueryFailureKind.InvalidRequest, "Name"), null, null!, [], []);
        }

        if (!RecipeValidation.TryNormalizeTargets(query.Targets, out var targets, out var err))
        {
            return (ToQueryError(err!), null, null!, [], []);
        }

        if (
            !RecipeValidation.TryNormalizeIngredientsAndSteps(
                query.Ingredients,
                query.Steps,
                requireAtLeastOneIngredient: false,
                out var ingredients,
                out var steps,
                out err
            )
        )
        {
            return (ToQueryError(err!), null, null!, [], []);
        }

        return (null, normalizedName, targets, ingredients, steps);
    }

    private static (
        List<FermentableInput> Fermentables,
        List<HopAdditionInput> HopAdditions,
        List<string> UnknownThermalHopIds,
        QueryError? Error
    ) BuildCalculatorInputs(
        IReadOnlyList<PreparedRecipeIngredient> ingredients,
        IReadOnlyList<RecipePreviewIngredientResolution> resolved,
        IReadOnlyList<PreparedRecipeStep> steps,
        List<CalculationAssumption> assumptions,
        List<CalculationDiagnostic> missingInputs,
        List<RecipePreviewSkippedIngredient> skipped
    )
    {
        var fermentables = new List<FermentableInput>();
        var hopAdditions = new List<HopAdditionInput>();
        var unknownThermalHopIds = new List<string>();

        var stepsByIngredientIndex = new Dictionary<int, List<PreparedRecipeStep>>();
        for (var i = 0; i < steps.Count; i++)
        {
            var s = steps[i];
            if (!s.IngredientIndex.HasValue)
            {
                continue;
            }

            if (!stepsByIngredientIndex.TryGetValue(s.IngredientIndex.Value, out var list))
            {
                list = [];
                stepsByIngredientIndex[s.IngredientIndex.Value] = list;
            }

            list.Add(s);
        }

        for (var i = 0; i < ingredients.Count; i++)
        {
            var ing = ingredients[i];
            var kind = resolved[i].EffectiveKind;
            var calcId = ing.ClientKey ?? string.Create(CultureInfo.InvariantCulture, $"ing-{i}");

            if (
                string.Equals(kind, "Malt", StringComparison.Ordinal)
                || (
                    string.Equals(kind, "Adjunct", StringComparison.Ordinal)
                    && (ing.ExtractPercent.HasValue || ing.ColorEbc.HasValue)
                )
            )
            {
                if (!TryResolveMassG(ing, i, assumptions, out var massG, out var massError))
                {
                    return (fermentables, hopAdditions, unknownThermalHopIds, massError);
                }

                if (!massG.HasValue)
                {
                    skipped.Add(
                        new RecipePreviewSkippedIngredient(
                            ing.Position,
                            ing.ClientKey,
                            ing.OriginalName,
                            $"Fermentable '{ing.OriginalName}' uses unit '{ing.Unit}' without mass/density conversion."
                        )
                    );
                    missingInputs.Add(
                        new CalculationDiagnostic(
                            "MissingFermentableMass",
                            DiagnosticSeverity.MissingInput,
                            $"Ingredients[{i}].Amount",
                            $"Mass in g (or ml with DensityGPerMl) is required for fermentable '{ing.OriginalName}'."
                        )
                    );
                    continue;
                }

                var extractBasis = ing.ExtractBasis switch
                {
                    "AsIs" => ExtractBasis.AsIs,
                    "DryBasis" => ExtractBasis.DryBasis,
                    _ => (ExtractBasis?)null,
                };

                var affectedByMash =
                    string.Equals(kind, "Malt", StringComparison.Ordinal)
                    || string.Equals(ing.Stage, "Mash", StringComparison.Ordinal);

                fermentables.Add(
                    new FermentableInput(
                        calcId,
                        ing.OriginalName,
                        massG.Value,
                        ing.ExtractPercent,
                        extractBasis,
                        ing.MoisturePercent,
                        ing.ColorEbc,
                        affectedByMash
                    )
                );
            }
            else if (string.Equals(kind, "Hop", StringComparison.Ordinal))
            {
                if (
                    !string.Equals(ing.Stage, "Boil", StringComparison.Ordinal)
                    && !string.Equals(ing.Stage, "Whirlpool", StringComparison.Ordinal)
                )
                {
                    skipped.Add(
                        new RecipePreviewSkippedIngredient(
                            ing.Position,
                            ing.ClientKey,
                            ing.OriginalName,
                            $"Stage '{ing.Stage}' is excluded from thermal boil/whirlpool IBU calculation."
                        )
                    );
                    continue;
                }

                if (!TryResolveMassG(ing, i, assumptions, out var massG, out var massError))
                {
                    return (fermentables, hopAdditions, unknownThermalHopIds, massError);
                }

                if (!massG.HasValue)
                {
                    skipped.Add(
                        new RecipePreviewSkippedIngredient(
                            ing.Position,
                            ing.ClientKey,
                            ing.OriginalName,
                            $"Hop '{ing.OriginalName}' uses unit '{ing.Unit}' without mass/density conversion."
                        )
                    );
                    missingInputs.Add(
                        new CalculationDiagnostic(
                            "MissingHopMass",
                            DiagnosticSeverity.MissingInput,
                            $"Ingredients[{i}].Amount",
                            $"Mass in g is required for hop '{ing.OriginalName}'."
                        )
                    );
                    continue;
                }

                stepsByIngredientIndex.TryGetValue(i, out var linkedSteps);
                var (durationSeconds, tempC) = ResolveHopTimingAndTemperature(linkedSteps, steps);

                if (string.Equals(ing.Stage, "Boil", StringComparison.Ordinal))
                {
                    if (!durationSeconds.HasValue)
                    {
                        unknownThermalHopIds.Add(calcId);
                        skipped.Add(
                            new RecipePreviewSkippedIngredient(
                                ing.Position,
                                ing.ClientKey,
                                ing.OriginalName,
                                $"Boil hop '{ing.OriginalName}' has no linked step duration."
                            )
                        );
                        missingInputs.Add(
                            new CalculationDiagnostic(
                                "MissingHopBoilTime",
                                DiagnosticSeverity.MissingInput,
                                $"Ingredients[{i}]",
                                $"Link hop '{ing.OriginalName}' to a Boil step with DurationSeconds (or RelativeOffsetSeconds under a timed Boil parent step)."
                            )
                        );
                        continue;
                    }

                    hopAdditions.Add(
                        new HopAdditionInput(
                            calcId,
                            ing.OriginalName,
                            massG.Value,
                            ing.AlphaAcidPercent,
                            TimeSpan.FromSeconds(durationSeconds.Value),
                            MapHopForm(ing.Form)
                        )
                    );
                }
                else
                {
                    if (!durationSeconds.HasValue)
                    {
                        unknownThermalHopIds.Add(calcId);
                        skipped.Add(
                            new RecipePreviewSkippedIngredient(
                                ing.Position,
                                ing.ClientKey,
                                ing.OriginalName,
                                $"Whirlpool hop '{ing.OriginalName}' has no linked step duration."
                            )
                        );
                        missingInputs.Add(
                            new CalculationDiagnostic(
                                "MissingHopWhirlpoolTime",
                                DiagnosticSeverity.MissingInput,
                                $"Ingredients[{i}]",
                                $"Link whirlpool hop '{ing.OriginalName}' to a step with DurationSeconds."
                            )
                        );
                        continue;
                    }

                    hopAdditions.Add(
                        new HopAdditionInput(
                            calcId,
                            ing.OriginalName,
                            massG.Value,
                            ing.AlphaAcidPercent,
                            TimeSpan.Zero,
                            MapHopForm(ing.Form),
                            WhirlpoolTime: TimeSpan.FromSeconds(durationSeconds.Value),
                            WhirlpoolTemperatureC: tempC
                        )
                    );
                }
            }
        }

        return (fermentables, hopAdditions, unknownThermalHopIds, null);
    }

    private static bool TryResolveMassG(
        PreparedRecipeIngredient ingredient,
        int index,
        List<CalculationAssumption> assumptions,
        out decimal? massG,
        out QueryError? error
    )
    {
        if (string.Equals(ingredient.Unit, "g", StringComparison.Ordinal))
        {
            massG = ingredient.Amount;
            error = null;
            return true;
        }

        if (
            string.Equals(ingredient.Unit, "ml", StringComparison.Ordinal)
            && ingredient.DensityGPerMl.HasValue
        )
        {
            decimal computed;
            try
            {
                computed = Math.Round(
                    checked(ingredient.Amount * ingredient.DensityGPerMl.Value),
                    6,
                    MidpointRounding.AwayFromZero
                );
            }
            catch (OverflowException)
            {
                massG = null;
                error = new QueryError(
                    QueryFailureKind.InvalidRequest,
                    $"Ingredients[{index}].Amount"
                );
                return false;
            }

            if (computed > RecipeValidation.MaxNumeric18Scale6)
            {
                massG = null;
                error = new QueryError(
                    QueryFailureKind.InvalidRequest,
                    $"Ingredients[{index}].Amount"
                );
                return false;
            }

            assumptions.Add(
                new CalculationAssumption(
                    "VolumeToMassConversion",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Converted {ingredient.OriginalName}: {ingredient.Amount:0.##} ml * {ingredient.DensityGPerMl.Value:0.####} g/ml = {computed:0.##} g."
                    ),
                    AssumptionSource.Derived,
                    ingredient.OriginalName
                )
            );
            massG = computed;
            error = null;
            return true;
        }

        massG = null;
        error = null;
        return true;
    }

    private static (int? DurationSeconds, decimal? TemperatureC) ResolveHopTimingAndTemperature(
        IReadOnlyList<PreparedRecipeStep>? linkedSteps,
        IReadOnlyList<PreparedRecipeStep> allSteps
    )
    {
        if (linkedSteps is null || linkedSteps.Count == 0)
        {
            return (null, null);
        }

        foreach (var step in linkedSteps)
        {
            PreparedRecipeStep? parent =
                step.ParentStepIndex.HasValue
                && step.ParentStepIndex.Value >= 0
                && step.ParentStepIndex.Value < allSteps.Count
                    ? allSteps[step.ParentStepIndex.Value]
                    : null;

            var duration = HopStepTiming.ResolveDurationSeconds(
                step.DurationSeconds,
                step.RelativeOffsetSeconds,
                parent?.DurationSeconds
            );

            if (duration.HasValue)
            {
                var temp = HopStepTiming.ResolveTemperatureC(
                    step.TemperatureMinC,
                    step.TemperatureMaxC,
                    parent?.TemperatureMinC,
                    parent?.TemperatureMaxC
                );
                return (duration, temp);
            }
        }

        return (null, null);
    }

    private static HopForm? MapHopForm(string? form) => BrewSessionHopForm.Parse(form);

    private static (
        decimal? EfficiencyPercent,
        EfficiencyBasis Basis,
        AssumptionSource Source
    ) ResolveEfficiency(
        PreparedRecipeTargets targets,
        RecipeCalculationPolicySummary? policy,
        List<CalculationDiagnostic> missingInputs
    )
    {
        if (targets.EfficiencyPercent.HasValue)
        {
            var basis = string.Equals(
                targets.EfficiencyBasis,
                "MashExtraction",
                StringComparison.Ordinal
            )
                ? EfficiencyBasis.MashExtraction
                : EfficiencyBasis.IntoFermenter;

            if (targets.EfficiencyPercent.Value == 0m)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        "ZeroEfficiency",
                        DiagnosticSeverity.MissingInput,
                        "EfficiencyPercent",
                        "EfficiencyPercent of 0% cannot produce dissolved extract gravity."
                    )
                );
                return (null, basis, AssumptionSource.ExplicitInput);
            }

            return (targets.EfficiencyPercent.Value, basis, AssumptionSource.ExplicitInput);
        }

        if (policy is not null && policy.InitialEfficiencyPercent > 0m)
        {
            var policyBasis = string.Equals(
                policy.EfficiencyBasis,
                "MashExtraction",
                StringComparison.Ordinal
            )
                ? EfficiencyBasis.MashExtraction
                : EfficiencyBasis.IntoFermenter;

            return (policy.InitialEfficiencyPercent, policyBasis, AssumptionSource.PolicyDefault);
        }

        return (null, EfficiencyBasis.IntoFermenter, AssumptionSource.ExplicitInput);
    }

    private static RecipeStyleComparison BuildStyleComparison(
        RecipeSummaryData? summary,
        BeerStyleDetails style
    )
    {
        var ogBrix = summary?.OriginalGravity?.OriginalGravityBrix.Status
            is MetricStatus.Calculated
                or MetricStatus.Partial
            ? summary.OriginalGravity.OriginalGravityBrix.Value
            : null;

        var fgMetric = summary?.FermentationAndAlcohol?.MeasuredFinalGravityBrix.Value is not null
            ? summary.FermentationAndAlcohol.MeasuredFinalGravityBrix
            : summary?.FermentationAndAlcohol?.PredictedFinalGravityBrix;

        var fgBrix =
            fgMetric is not null
            && fgMetric.Status is MetricStatus.Calculated or MetricStatus.Partial
                ? fgMetric.Value
                : null;

        var abv = summary?.FermentationAndAlcohol?.AbvPercent.Status
            is MetricStatus.Calculated
                or MetricStatus.Partial
            ? summary.FermentationAndAlcohol.AbvPercent.Value
            : null;

        var ibu = summary?.Bitterness?.TotalIbu.Status
            is MetricStatus.Calculated
                or MetricStatus.Partial
            ? summary.Bitterness.TotalIbu.Value
            : null;

        var color = summary?.Color?.Ebc.Status is MetricStatus.Calculated or MetricStatus.Partial
            ? summary.Color.Ebc.Value
            : null;

        return new RecipeStyleComparison(
            CompareMetric(ogBrix, "°Brix", style.OgBrix),
            CompareMetric(fgBrix, "°Brix", style.FgBrix),
            CompareMetric(abv, "%", style.AbvPercent),
            CompareMetric(ibu, "IBU", style.Ibu),
            CompareMetric(color, "EBC", style.ColorEbc)
        );
    }

    private static RecipeStyleMetricComparison CompareMetric(
        decimal? value,
        string unit,
        BeerStyleRange range
    )
    {
        if (!value.HasValue || (!range.Min.HasValue && !range.Max.HasValue))
        {
            return new RecipeStyleMetricComparison(
                value,
                unit,
                range,
                RecipeStyleMetricStatus.Unknown
            );
        }

        var status = RecipeStyleMetricStatus.InRange;
        if (range.Min.HasValue && value.Value < range.Min.Value)
        {
            status = RecipeStyleMetricStatus.BelowRange;
        }
        else if (range.Max.HasValue && value.Value > range.Max.Value)
        {
            status = RecipeStyleMetricStatus.AboveRange;
        }

        return new RecipeStyleMetricComparison(value, unit, range, status);
    }

    private static List<string> BuildSaveReadinessIssues(
        string? normalizedName,
        int ingredientCount,
        decimal? targetVolumeMl
    )
    {
        var issues = new List<string>();
        if (string.IsNullOrWhiteSpace(normalizedName))
        {
            issues.Add("Recipe Name is required to save.");
        }

        if (ingredientCount == 0)
        {
            issues.Add("At least one ingredient is required to save.");
        }

        if (!targetVolumeMl.HasValue || targetVolumeMl.Value <= 0m)
        {
            issues.Add("Positive TargetVolumeMl is required for full batch calculations.");
        }

        return issues;
    }

    private static void MergeMetadata<T>(
        CalculationResult<T> source,
        List<FormulaMetadata> formulas,
        List<CalculationAssumption> assumptions,
        List<CalculationDiagnostic> missingInputs,
        List<CalculationDiagnostic> warnings
    )
    {
        foreach (var formula in source.FormulasUsed)
        {
            if (!formulas.Contains(formula))
            {
                formulas.Add(formula);
            }
        }

        assumptions.AddRange(source.Assumptions);
        missingInputs.AddRange(source.MissingInputs);
        warnings.AddRange(source.Warnings);
    }

    private static BitternessData? ApplyUnknownThermalHops(
        BitternessData? bitterness,
        int knownHopCount,
        IReadOnlyList<string> unknownThermalHopIds
    )
    {
        if (unknownThermalHopIds.Count == 0 || bitterness is null)
        {
            return bitterness;
        }

        var mergedExcludedHopIds = MergeExcludedHopIds(
            bitterness.ExcludedHopIds,
            unknownThermalHopIds
        );

        if (knownHopCount == 0)
        {
            return new BitternessData(
                new CalculatedMetric<decimal>(
                    Value: null,
                    MetricStatus.Unavailable,
                    "IBU",
                    Formula: bitterness.TotalIbu.Formula,
                    CompletenessNote: "Thermal hop exposure time is unknown; bitterness cannot be calculated."
                ),
                Additions: [],
                ExcludedHopIds: mergedExcludedHopIds
            );
        }

        if (bitterness.TotalIbu.Status == MetricStatus.Unavailable)
        {
            return bitterness with { ExcludedHopIds = mergedExcludedHopIds };
        }

        var note = string.IsNullOrWhiteSpace(bitterness.TotalIbu.CompletenessNote)
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Partial IBU: excluded {mergedExcludedHopIds.Count} hop addition(s) with unknown thermal exposure time ({string.Join(", ", mergedExcludedHopIds)})."
            )
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{bitterness.TotalIbu.CompletenessNote} Also excluded thermal hop addition(s) with unknown exposure time ({string.Join(", ", unknownThermalHopIds)})."
            );

        return bitterness with
        {
            TotalIbu = bitterness.TotalIbu with
            {
                Status = MetricStatus.Partial,
                CompletenessNote = note,
            },
            ExcludedHopIds = mergedExcludedHopIds,
        };
    }

    private static IReadOnlyList<string> MergeExcludedHopIds(
        IReadOnlyList<string> existing,
        IReadOnlyList<string> additional
    )
    {
        if (existing.Count == 0)
        {
            return additional;
        }

        var merged = new List<string>(existing.Count + additional.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < existing.Count; i++)
        {
            if (seen.Add(existing[i]))
            {
                merged.Add(existing[i]);
            }
        }

        for (var i = 0; i < additional.Count; i++)
        {
            if (seen.Add(additional[i]))
            {
                merged.Add(additional[i]);
            }
        }

        return merged;
    }

    private static QueryError MapCalculatorInvalidInput(
        IReadOnlyList<CalculationDiagnostic> errors
    ) => new(QueryFailureKind.InvalidRequest, errors.Count > 0 ? errors[0].Field : "query");

    private static QueryError ToQueryError(CommandError err) =>
        new(
            err.Kind switch
            {
                CommandFailureKind.AuthenticationRequired =>
                    QueryFailureKind.AuthenticationRequired,
                CommandFailureKind.PermissionDenied => QueryFailureKind.PermissionDenied,
                CommandFailureKind.NotFound => QueryFailureKind.NotFound,
                CommandFailureKind.InvalidData => QueryFailureKind.InvalidData,
                _ => QueryFailureKind.InvalidRequest,
            },
            err.Field
        );
}
