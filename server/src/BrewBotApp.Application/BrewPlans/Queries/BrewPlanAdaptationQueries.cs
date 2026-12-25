using System.Globalization;
using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Volumes;

namespace BrewBotApp.Application.BrewPlans.Queries;

public sealed class BrewPlanAdaptationQueries : IBrewPlanAdaptationQueries
{
    private readonly IBrewPlanAdaptationReadRepository adaptationRepository;
    private readonly IBeerStyleReadRepository styleReadRepository;
    private readonly IBrewRecipeAndBatchCalculator recipeCalculator;
    private readonly IBrewVolumeAndEquipmentCalculator volumeCalculator;
    private readonly IQueryAccessService accessService;
    private readonly TimeProvider timeProvider;

    public BrewPlanAdaptationQueries(
        IBrewPlanAdaptationReadRepository adaptationRepository,
        IBeerStyleReadRepository styleReadRepository,
        IBrewRecipeAndBatchCalculator recipeCalculator,
        IBrewVolumeAndEquipmentCalculator volumeCalculator,
        IQueryAccessService accessService,
        TimeProvider timeProvider
    )
    {
        this.adaptationRepository =
            adaptationRepository ?? throw new ArgumentNullException(nameof(adaptationRepository));
        this.styleReadRepository =
            styleReadRepository ?? throw new ArgumentNullException(nameof(styleReadRepository));
        this.recipeCalculator =
            recipeCalculator ?? throw new ArgumentNullException(nameof(recipeCalculator));
        this.volumeCalculator =
            volumeCalculator ?? throw new ArgumentNullException(nameof(volumeCalculator));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<QueryResult<BrewPlanAdaptationPreview>> PreviewAdaptationAsync(
        BrewPlanAdaptationPreviewQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BrewPlanAdaptationPreview>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BrewPlanAdaptationPreview>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        var (validationError, normalized) = ValidatePreviewQuery(query);
        if (validationError is not null)
        {
            return QueryResult<BrewPlanAdaptationPreview>.Failure(validationError);
        }

        var sourceResult = await this.adaptationRepository.GetSourceRecipeVersionAsync(
            access.UserId,
            normalized.RecipeVersionId,
            normalized.IncludeArchivedRecipe,
            cancellationToken
        );
        if (!sourceResult.IsSuccess)
        {
            return QueryResult<BrewPlanAdaptationPreview>.Failure(sourceResult.Error!);
        }

        var source = sourceResult.Value!;

        var assumptions = new List<CalculationAssumption>();
        var diagnostics = new List<CalculationDiagnostic>();
        var missingInputs = new List<string>();

        var effectivePolicyId = normalized.CalculationPolicyId ?? source.CalculationPolicyId;
        BrewPlanCalculationPolicyRead? policy = null;
        if (effectivePolicyId.HasValue)
        {
            policy = await this.adaptationRepository.GetCalculationPolicyAsync(
                effectivePolicyId.Value,
                cancellationToken
            );
            if (policy is null && normalized.CalculationPolicyId.HasValue)
            {
                return QueryResult<BrewPlanAdaptationPreview>.Failure(
                    new QueryError(QueryFailureKind.NotFound, "CalculationPolicyId")
                );
            }
        }

        BeerStyleDetails? styleDetails = null;
        BrewPlanBeerStyle? planStyle = null;
        if (source.BeerStyleId.HasValue)
        {
            styleDetails = await this.styleReadRepository.GetStyleDetailsAsync(
                source.BeerStyleId.Value,
                includeInactive: true,
                cancellationToken
            );
            if (styleDetails is not null)
            {
                planStyle = new BrewPlanBeerStyle(
                    styleDetails.BeerStyleId,
                    styleDetails.Standard,
                    styleDetails.StandardVersion,
                    styleDetails.DatasetRevision,
                    styleDetails.Code,
                    styleDetails.Name
                );
            }
        }

        var selectedEquipment = normalized.SelectedEquipment ?? [];
        var equipmentWarnings = new List<BrewPlanEquipmentWarning>();
        if (selectedEquipment.Count > 0)
        {
            var equipmentIds = selectedEquipment.Select(e => e.EquipmentId).Distinct().ToArray();
            var candidates = await this.adaptationRepository.GetEquipmentCandidatesAsync(
                access.UserId,
                equipmentIds,
                cancellationToken
            );

            var resolvedSelections = new List<(
                Guid EquipmentId,
                string Role,
                BrewPlanEquipmentCandidateRead Candidate
            )>(selectedEquipment.Count);
            for (var i = 0; i < selectedEquipment.Count; i++)
            {
                var item = selectedEquipment[i];
                if (
                    !candidates.TryGetValue(item.EquipmentId, out var candidate)
                    || candidate.IsArchived
                )
                {
                    return QueryResult<BrewPlanAdaptationPreview>.Failure(
                        new QueryError(
                            QueryFailureKind.NotFound,
                            $"SelectedEquipment[{i}].EquipmentId"
                        )
                    );
                }

                if (
                    item.PowerId.HasValue
                    && !candidate.Powers.Any(p => p.PowerId == item.PowerId.Value)
                )
                {
                    return QueryResult<BrewPlanAdaptationPreview>.Failure(
                        new QueryError(QueryFailureKind.NotFound, $"SelectedEquipment[{i}].PowerId")
                    );
                }

                resolvedSelections.Add((item.EquipmentId, item.Role, candidate));
            }

            var plannedVolForEquip = normalized.TargetVolumeMl ?? source.TargetVolumeMl;
            var plannedBasisForEquip = normalized.TargetVolumeBasis ?? source.TargetVolumeBasis;
            equipmentWarnings.AddRange(
                BrewPlanEquipmentWarningsEvaluator.Evaluate(
                    resolvedSelections,
                    plannedVolForEquip,
                    plannedBasisForEquip,
                    this.volumeCalculator
                )
            );
        }

        if (normalized.WaterSelections is { Count: > 0 })
        {
            var profileIds = normalized
                .WaterSelections.Where(w => w.WaterProfileId.HasValue)
                .Select(w => w.WaterProfileId!.Value)
                .Distinct()
                .ToArray();
            if (profileIds.Length > 0)
            {
                var profiles = await this.adaptationRepository.GetWaterProfilesAsync(
                    access.UserId,
                    profileIds,
                    cancellationToken
                );
                for (var i = 0; i < normalized.WaterSelections.Count; i++)
                {
                    var ws = normalized.WaterSelections[i];
                    if (
                        ws.WaterProfileId.HasValue
                        && (
                            !profiles.TryGetValue(ws.WaterProfileId.Value, out var wp)
                            || wp.IsArchived
                        )
                    )
                    {
                        return QueryResult<BrewPlanAdaptationPreview>.Failure(
                            new QueryError(
                                QueryFailureKind.NotFound,
                                $"WaterSelections[{i}].WaterProfileId"
                            )
                        );
                    }
                }
            }
        }

        var targetVolumeMl = normalized.TargetVolumeMl ?? source.TargetVolumeMl;
        var targetVolumeBasis = normalized.TargetVolumeMl.HasValue
            ? normalized.TargetVolumeBasis!
            : source.TargetVolumeBasis;

        var targetEfficiencyPercent =
            normalized.TargetEfficiencyPercent
            ?? source.EfficiencyPercent
            ?? policy?.InitialEfficiencyPercent;
        var targetEfficiencyBasis =
            normalized.TargetEfficiencyPercent.HasValue ? normalized.TargetEfficiencyBasis!
            : source.EfficiencyPercent.HasValue ? (source.EfficiencyBasis ?? "IntoFermenter")
            : policy?.InitialEfficiencyPercent.HasValue == true
                ? (policy.EfficiencyBasis ?? "IntoFermenter")
            : null;

        if (
            !normalized.TargetEfficiencyPercent.HasValue
            && !source.EfficiencyPercent.HasValue
            && policy?.InitialEfficiencyPercent.HasValue == true
        )
        {
            assumptions.Add(
                new CalculationAssumption(
                    "DefaultEfficiencyPercent",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Target efficiency defaulted to {policy.InitialEfficiencyPercent.Value:0.##}% ({targetEfficiencyBasis}) from calculation policy '{policy.Key}'."
                    ),
                    AssumptionSource.PolicyDefault,
                    targetEfficiencyBasis
                )
            );
        }

        var effectiveIbuMethod = ResolveIbuMethod(normalized.IbuMethod ?? policy?.IbuMethod);

        // Prepare scaled amounts
        decimal? volumeScaleFactor = null;
        decimal? efficiencyScaleFactor = null;
        CalculationStatus? scalingStatus = null;
        var hasScalingError = false;
        var adaptedAmounts = new decimal[source.Ingredients.Count];
        var ingredientFactors = new decimal[source.Ingredients.Count];

        if (
            (!source.TargetVolumeMl.HasValue || source.TargetVolumeMl.Value <= 0m)
            && normalized.TargetVolumeMl.HasValue
        )
        {
            missingInputs.Add("MissingOriginalVolume");
            diagnostics.Add(
                new CalculationDiagnostic(
                    "MissingOriginalVolume",
                    DiagnosticSeverity.MissingInput,
                    nameof(source.TargetVolumeMl),
                    "Source recipe version has no positive TargetVolumeMl; ingredient quantities were preserved unscaled."
                )
            );
            for (var i = 0; i < source.Ingredients.Count; i++)
            {
                adaptedAmounts[i] = source.Ingredients[i].Amount;
                ingredientFactors[i] = 1m;
            }
        }
        else if (!source.TargetVolumeMl.HasValue || source.TargetVolumeMl.Value <= 0m)
        {
            missingInputs.Add("MissingOriginalVolume");
            for (var i = 0; i < source.Ingredients.Count; i++)
            {
                adaptedAmounts[i] = source.Ingredients[i].Amount;
                ingredientFactors[i] = 1m;
            }
        }
        else
        {
            var effectiveTargetVol = targetVolumeMl ?? source.TargetVolumeMl.Value;
            var canScaleViaCalculator = BuildScalableInputs(
                source,
                out var fermentables,
                out var hops,
                out var others,
                out var indexMap
            );

            if (canScaleViaCalculator && fermentables.Count > 0)
            {
                var scaleOrigEff = source.EfficiencyPercent;
                var scaleTargetEff =
                    source.EfficiencyPercent.HasValue && targetEfficiencyPercent.HasValue
                        ? targetEfficiencyPercent
                        : null;
                if (!scaleOrigEff.HasValue || !scaleTargetEff.HasValue)
                {
                    scaleOrigEff = null;
                    scaleTargetEff = null;
                }

                var effBasisEnum = string.Equals(
                    targetEfficiencyBasis,
                    "MashExtraction",
                    StringComparison.Ordinal
                )
                    ? EfficiencyBasis.MashExtraction
                    : EfficiencyBasis.IntoFermenter;

                var scalingResult = this.recipeCalculator.ScaleRecipe(
                    new RecipeScalingRequest(
                        OriginalVolumeMl: source.TargetVolumeMl.Value,
                        TargetVolumeMl: effectiveTargetVol,
                        Fermentables: fermentables,
                        HopAdditions: hops,
                        OtherAdditions: others,
                        OriginalEfficiencyPercent: scaleOrigEff,
                        TargetEfficiencyPercent: scaleTargetEff,
                        EfficiencyBasis: effBasisEnum,
                        IbuMethod: effectiveIbuMethod
                    )
                );

                scalingStatus = scalingResult.Status;
                assumptions.AddRange(scalingResult.Assumptions);
                AddDiagnosticsDistinct(diagnostics, scalingResult.Warnings);
                AddDiagnosticsDistinct(diagnostics, scalingResult.Errors);
                AddDiagnosticsDistinct(diagnostics, scalingResult.MissingInputs);
                foreach (var miss in scalingResult.MissingInputs)
                {
                    missingInputs.Add(miss.Code);
                }

                if (
                    scalingResult.Status == CalculationStatus.InvalidInput
                    || scalingResult.Errors.Count > 0
                )
                {
                    hasScalingError = true;
                    for (var i = 0; i < source.Ingredients.Count; i++)
                    {
                        adaptedAmounts[i] = source.Ingredients[i].Amount;
                        ingredientFactors[i] = 1m;
                    }
                }
                else if (scalingResult.Data is not null)
                {
                    volumeScaleFactor = scalingResult.Data.VolumeScaleFactor.Value;
                    efficiencyScaleFactor = scalingResult.Data.MashEfficiencyScaleFactor.Value;
                    ApplyScaledResults(
                        source.Ingredients,
                        scalingResult.Data,
                        indexMap,
                        adaptedAmounts,
                        ingredientFactors
                    );
                }
                else
                {
                    FallbackLinearScale(
                        source,
                        effectiveTargetVol,
                        out volumeScaleFactor,
                        out efficiencyScaleFactor,
                        adaptedAmounts,
                        ingredientFactors
                    );
                }
            }
            else
            {
                FallbackLinearScale(
                    source,
                    effectiveTargetVol,
                    out volumeScaleFactor,
                    out efficiencyScaleFactor,
                    adaptedAmounts,
                    ingredientFactors
                );
            }
        }

        // Compute adapted summary targets (OG, FG, ABV, IBU, Color) using BrewRecipeAndBatchCalculator
        var adaptedIngredients = new List<BrewPlanAdaptedIngredientPreview>(
            source.Ingredients.Count
        );
        for (var i = 0; i < source.Ingredients.Count; i++)
        {
            var ing = source.Ingredients[i];
            var effectiveKind = ing.CanonicalKind ?? ing.DeclaredIngredientKind;
            var roundedAmount = RoundAdaptedAmount(adaptedAmounts[i], ing.Unit);
            adaptedIngredients.Add(
                new BrewPlanAdaptedIngredientPreview(
                    ing.Position,
                    ing.IngredientId,
                    new IngredientIdentity(effectiveKind, ing.CanonicalIngredientId),
                    ing.DeclaredIngredientKind,
                    ing.CanonicalName,
                    ing.OriginalName,
                    ing.Amount,
                    roundedAmount,
                    ing.Unit,
                    ing.Stage,
                    Math.Round(ingredientFactors[i], 6, MidpointRounding.AwayFromZero),
                    ing.ManufacturerName,
                    ing.CountryOfOrigin,
                    ing.Form,
                    ing.CropYear,
                    ing.AlphaAcidPercent,
                    ing.ColorEbc,
                    ing.ExtractPercent,
                    ing.ExtractBasis,
                    ing.MoisturePercent,
                    ing.ConcentrationPercent,
                    ing.ConcentrationBasis,
                    ing.DensityGPerMl,
                    ing.GrainState
                )
            );
        }

        var (calculatedTargets, summaryStatus, hasSummaryError) = ComputeSummaryTargets(
            adaptedIngredients,
            source.Steps,
            targetVolumeMl,
            targetVolumeBasis,
            targetEfficiencyPercent,
            targetEfficiencyBasis,
            effectiveIbuMethod,
            normalized.PreBoilVolumeMl,
            normalized.YeastApparentAttenuationPercent,
            source,
            hasScalingError,
            assumptions,
            diagnostics,
            missingInputs
        );

        var styleComparison = styleDetails is null
            ? null
            : CompareWithStyle(calculatedTargets, styleDetails);

        var adaptedSteps = source
            .Steps.Select(s => new BrewPlanAdaptedStepPreview(
                s.StepId,
                s.ParentStepId,
                s.IngredientId,
                s.Kind,
                s.Position,
                s.Name,
                s.Description,
                s.DurationSeconds,
                s.RelativeOffsetSeconds,
                s.TemperatureMinC,
                s.TemperatureMaxC,
                s.PhMin,
                s.PhMax,
                s.ExpectedMeasurement
            ))
            .ToList();

        // Read-only stock availability evaluation
        var canonicalIds = adaptedIngredients
            .Where(i => i.Identity.CanonicalIngredientId.HasValue)
            .Select(i => i.Identity.CanonicalIngredientId!.Value)
            .Distinct()
            .ToArray();
        var stockPools =
            canonicalIds.Length == 0
                ? []
                : await this.adaptationRepository.GetStockAvailabilityForCanonicalsAsync(
                    access.UserId,
                    canonicalIds,
                    cancellationToken
                );

        var poolLookup = stockPools.ToDictionary(p => (p.CanonicalIngredientId, p.Unit));
        var remainingFreeByPool = stockPools.ToDictionary(
            p => (p.CanonicalIngredientId, p.Unit),
            p => Math.Max(0m, p.TotalPhysicalAmount - p.ReservedAmount)
        );
        var availability = new List<BrewPlanIngredientAvailabilityPreview>(
            adaptedIngredients.Count
        );
        foreach (var item in adaptedIngredients)
        {
            if (!item.Identity.CanonicalIngredientId.HasValue)
            {
                availability.Add(
                    new BrewPlanIngredientAvailabilityPreview(
                        item.Position,
                        item.OriginalName,
                        null,
                        null,
                        item.AdaptedAmount,
                        item.Unit,
                        "Tracked",
                        0m,
                        0m,
                        0m,
                        item.AdaptedAmount,
                        "RequiresMapping",
                        RequiresCanonicalMapping: true
                    )
                );
                continue;
            }

            var poolKey = (item.Identity.CanonicalIngredientId.Value, item.Unit);
            poolLookup.TryGetValue(poolKey, out var pool);
            var total = pool?.TotalPhysicalAmount ?? 0m;
            var reserved = pool?.ReservedAmount ?? 0m;
            var freeRemaining = remainingFreeByPool.GetValueOrDefault(poolKey);
            var usableForItem = string.Equals(item.Unit, "each", StringComparison.Ordinal)
                ? Math.Truncate(freeRemaining)
                : freeRemaining;
            var covered = Math.Min(item.AdaptedAmount, usableForItem);
            remainingFreeByPool[poolKey] = Math.Max(0m, freeRemaining - covered);
            var shortfall = Math.Max(0m, item.AdaptedAmount - covered);
            var statusText = shortfall > 0m ? "Shortfall" : "Sufficient";

            availability.Add(
                new BrewPlanIngredientAvailabilityPreview(
                    item.Position,
                    item.OriginalName,
                    item.Identity.CanonicalIngredientId,
                    item.CanonicalName,
                    item.AdaptedAmount,
                    item.Unit,
                    "Tracked",
                    total,
                    reserved,
                    freeRemaining,
                    shortfall,
                    statusText,
                    RequiresCanonicalMapping: false
                )
            );
        }

        var overallStatus =
            hasScalingError || hasSummaryError ? CalculationStatus.Unavailable
            : missingInputs.Count > 0
            || scalingStatus is CalculationStatus.Partial or CalculationStatus.Unavailable
            || summaryStatus is CalculationStatus.Partial or CalculationStatus.Unavailable
                ? CalculationStatus.Partial
            : CalculationStatus.Success;

        return QueryResult<BrewPlanAdaptationPreview>.Success(
            new BrewPlanAdaptationPreview(
                overallStatus,
                source.RecipeId,
                source.RecipeVersionId,
                source.RevisionNumber,
                source.RecipeName,
                source.TargetVolumeMl,
                source.TargetVolumeBasis,
                targetVolumeMl,
                targetVolumeBasis,
                volumeScaleFactor,
                efficiencyScaleFactor,
                calculatedTargets,
                planStyle,
                styleComparison,
                adaptedIngredients,
                adaptedSteps,
                equipmentWarnings,
                availability,
                assumptions,
                diagnostics,
                missingInputs.Distinct(StringComparer.Ordinal).ToList()
            )
        );
    }

    public async Task<
        QueryResult<BrewPlanSubstitutionCalculation>
    > CalculateIngredientSubstitutionAsync(
        BrewPlanSubstitutionQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BrewPlanSubstitutionCalculation>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BrewPlanSubstitutionCalculation>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewPlanId == Guid.Empty)
        {
            return QueryResult<BrewPlanSubstitutionCalculation>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewPlanId")
            );
        }

        if (query.PlanIngredientId == Guid.Empty)
        {
            return QueryResult<BrewPlanSubstitutionCalculation>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "PlanIngredientId")
            );
        }

        if (query.RevisionId == Guid.Empty)
        {
            return QueryResult<BrewPlanSubstitutionCalculation>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "RevisionId")
            );
        }

        if (query.ReplacementPackageId == Guid.Empty)
        {
            return QueryResult<BrewPlanSubstitutionCalculation>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "ReplacementPackageId")
            );
        }

        if (query.ReplacementCanonicalIngredientId == Guid.Empty)
        {
            return QueryResult<BrewPlanSubstitutionCalculation>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "ReplacementCanonicalIngredientId")
            );
        }

        if (
            !BrewPlanValidation.TryNormalizeNumeric(
                query.ReplacementAlphaAcidPercent,
                "ReplacementAlphaAcidPercent",
                0.000001m,
                100m,
                out var explicitAa,
                out var cmdErr
            )
            || !BrewPlanValidation.TryNormalizeNumeric(
                query.ReplacementExtractPercent,
                "ReplacementExtractPercent",
                0.000001m,
                100m,
                out var explicitExtract,
                out cmdErr
            )
            || !BrewPlanValidation.TryNormalizeNumeric(
                query.ReplacementMoisturePercent,
                "ReplacementMoisturePercent",
                0m,
                100m,
                out var explicitMoisture,
                out cmdErr
            )
            || !BrewPlanValidation.TryNormalizeNumeric(
                query.ReplacementColorEbc,
                "ReplacementColorEbc",
                0m,
                BrewPlanValidation.MaxNumeric18Scale6,
                out var explicitColor,
                out cmdErr
            )
        )
        {
            return QueryResult<BrewPlanSubstitutionCalculation>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, cmdErr!.Field ?? "query")
            );
        }

        if (query.ReplacementBoilTimeSeconds.HasValue && query.ReplacementBoilTimeSeconds.Value < 0)
        {
            return QueryResult<BrewPlanSubstitutionCalculation>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "ReplacementBoilTimeSeconds")
            );
        }

        string? explicitExtractBasis = null;
        if (!string.IsNullOrWhiteSpace(query.ReplacementExtractBasis))
        {
            if (
                !BrewPlanValidation.TryCanonicalizeVocabulary(
                    query.ReplacementExtractBasis,
                    BrewPlanValidation.AllowedExtractBases,
                    "ReplacementExtractBasis",
                    out explicitExtractBasis,
                    out _
                )
            )
            {
                return QueryResult<BrewPlanSubstitutionCalculation>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "ReplacementExtractBasis")
                );
            }
        }

        var targetResult = await this.adaptationRepository.GetPlanIngredientForSubstitutionAsync(
            access.UserId,
            query.BrewPlanId,
            query.PlanIngredientId,
            query.RevisionId,
            cancellationToken
        );
        if (!targetResult.IsSuccess)
        {
            return QueryResult<BrewPlanSubstitutionCalculation>.Failure(targetResult.Error!);
        }

        var target = targetResult.Value!;
        var orig = target.Ingredient;
        var origKind = orig.Identity.IngredientKind ?? orig.DeclaredIngredientKind;

        BrewPlanReplacementPackageRead? pkg = null;
        if (query.ReplacementPackageId.HasValue)
        {
            pkg = await this.adaptationRepository.GetReplacementPackageAsync(
                access.UserId,
                query.ReplacementPackageId.Value,
                target.BrewPlanId,
                target.Ingredient.IngredientId,
                cancellationToken
            );
            if (pkg is null)
            {
                return QueryResult<BrewPlanSubstitutionCalculation>.Failure(
                    new QueryError(QueryFailureKind.NotFound, "ReplacementPackageId")
                );
            }
        }

        var effectiveCanonicalId =
            query.ReplacementCanonicalIngredientId
            ?? (
                pkg is not null || !string.IsNullOrWhiteSpace(query.ReplacementName)
                    ? pkg?.CanonicalIngredientId
                    : orig.Identity.CanonicalIngredientId
            );

        BrewPlanCanonicalReferenceRead? canonicalRef = null;
        var needsCanonicalReference =
            query.ReplacementCanonicalIngredientId.HasValue
            || (
                effectiveCanonicalId.HasValue
                && query.UseReferenceExtractFallback
                && string.Equals(origKind, "Malt", StringComparison.OrdinalIgnoreCase)
            );
        if (needsCanonicalReference && effectiveCanonicalId.HasValue)
        {
            canonicalRef = await this.adaptationRepository.GetCanonicalWithLatestReferenceAsync(
                effectiveCanonicalId.Value,
                cancellationToken
            );
            if (query.ReplacementCanonicalIngredientId.HasValue && canonicalRef is null)
            {
                return QueryResult<BrewPlanSubstitutionCalculation>.Failure(
                    new QueryError(QueryFailureKind.NotFound, "ReplacementCanonicalIngredientId")
                );
            }
        }

        var replacementName = !string.IsNullOrWhiteSpace(query.ReplacementName)
            ? query.ReplacementName.Trim()
            : pkg?.OriginalName ?? canonicalRef?.Name ?? orig.OriginalName;

        var assumptions = new List<CalculationAssumption>();
        var diagnostics = new List<CalculationDiagnostic>();
        var missingInputs = new List<string>();
        var differences = new List<BrewPlanSubstitutionDifference>();

        BrewPlanSubstitutionPackageAvailability? packageAvailability = null;
        if (pkg is not null)
        {
            var free = pkg.FreeAmount;
            var today = DateOnly.FromDateTime(this.timeProvider.GetUtcNow().UtcDateTime);
            var isExpired = pkg.BestBeforeDate.HasValue && pkg.BestBeforeDate.Value < today;
            packageAvailability = new BrewPlanSubstitutionPackageAvailability(
                pkg.PackageId,
                pkg.OriginalName,
                pkg.CurrentAmount,
                pkg.ReservedByOtherPlansAmount,
                free,
                pkg.InitialUnit,
                pkg.IsOpened,
                pkg.BestBeforeDate,
                isExpired
            );

            if (isExpired)
            {
                diagnostics.Add(
                    new CalculationDiagnostic(
                        "ExpiredReplacementPackage",
                        DiagnosticSeverity.Warning,
                        nameof(pkg.BestBeforeDate),
                        $"Replacement package '{pkg.OriginalName}' expired on {pkg.BestBeforeDate:yyyy-MM-dd}."
                    )
                );
            }
        }

        var propertyBasis =
            pkg is not null ? "Package"
            : (explicitAa.HasValue || explicitExtract.HasValue || explicitColor.HasValue)
                ? "Explicit"
            : "Unknown";
        Guid? referenceId = null;

        var effectiveReplAa = explicitAa ?? pkg?.AlphaAcidPercent;
        var effectiveReplForm = !string.IsNullOrWhiteSpace(query.ReplacementForm)
            ? query.ReplacementForm.Trim()
            : pkg?.Form;
        var effectiveReplColor = explicitColor ?? pkg?.ColorEbc;
        var effectiveReplExtract = explicitExtract ?? pkg?.ExtractPercent;
        var effectiveReplExtractBasis =
            explicitExtractBasis
            ?? pkg?.ExtractBasis
            ?? (effectiveReplExtract.HasValue ? "Unknown" : null);
        var effectiveReplMoisture = explicitMoisture ?? pkg?.MoisturePercent;

        if (
            string.Equals(origKind, "Malt", StringComparison.OrdinalIgnoreCase)
            && !effectiveReplExtract.HasValue
            && query.UseReferenceExtractFallback
            && canonicalRef?.ExtractPercent.HasValue == true
        )
        {
            effectiveReplExtract = canonicalRef.ExtractPercent;
            effectiveReplExtractBasis = canonicalRef.ExtractBasis ?? "Unknown";
            effectiveReplMoisture ??= canonicalRef.MoisturePercent;
            effectiveReplColor ??= canonicalRef.ColorEbc;
            referenceId = canonicalRef.LatestReferenceId;
            propertyBasis = "Reference";
            assumptions.Add(
                new CalculationAssumption(
                    "ReferencePropertyFallback",
                    $"Used reference extract ({effectiveReplExtract.Value:0.##}%, {effectiveReplExtractBasis}) for '{replacementName}'.",
                    AssumptionSource.PolicyDefault,
                    effectiveReplExtractBasis
                )
            );
        }

        RecordDifferences(
            orig,
            replacementName,
            effectiveReplAa,
            effectiveReplExtract,
            effectiveReplColor,
            effectiveReplForm,
            pkg?.CropYear,
            pkg?.ManufacturerName,
            differences
        );

        if (!string.Equals(orig.Unit, "g", StringComparison.Ordinal))
        {
            diagnostics.Add(
                new CalculationDiagnostic(
                    "UnsupportedSubstitutionUnit",
                    DiagnosticSeverity.Warning,
                    nameof(orig.Unit),
                    $"Automatic equivalence calculation currently requires gram-based ('g') quantities; ingredient '{orig.OriginalName}' uses '{orig.Unit}'."
                )
            );
            missingInputs.Add("GramQuantityRequired");
            return QueryResult<BrewPlanSubstitutionCalculation>.Success(
                new BrewPlanSubstitutionCalculation(
                    CalculationStatus.Unavailable,
                    target.BrewPlanId,
                    target.RevisionId,
                    orig.IngredientId,
                    orig.OriginalName,
                    orig.Amount,
                    orig.Unit,
                    origKind,
                    replacementName,
                    pkg?.PackageId,
                    effectiveCanonicalId,
                    referenceId,
                    propertyBasis,
                    null,
                    orig.Unit,
                    null,
                    packageAvailability,
                    differences,
                    assumptions,
                    diagnostics,
                    missingInputs
                )
            );
        }

        if (string.Equals(origKind, "Hop", StringComparison.OrdinalIgnoreCase))
        {
            if (!orig.AlphaAcidPercent.HasValue)
            {
                missingInputs.Add("OriginalAlphaAcidMissing");
                diagnostics.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingHopAlphaAcid,
                        DiagnosticSeverity.MissingInput,
                        nameof(orig.AlphaAcidPercent),
                        "Original recipe hop does not specify alpha acid %; an exact AA-based equivalence cannot be calculated without an original AA reference."
                    )
                );
            }

            if (!effectiveReplAa.HasValue)
            {
                missingInputs.Add("ReplacementAlphaAcidMissing");
                diagnostics.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingHopAlphaAcid,
                        DiagnosticSeverity.MissingInput,
                        nameof(query.ReplacementAlphaAcidPercent),
                        "Replacement hop alpha acid % is missing."
                    )
                );
            }

            if (missingInputs.Count > 0)
            {
                return QueryResult<BrewPlanSubstitutionCalculation>.Success(
                    new BrewPlanSubstitutionCalculation(
                        CalculationStatus.Unavailable,
                        target.BrewPlanId,
                        target.RevisionId,
                        orig.IngredientId,
                        orig.OriginalName,
                        orig.Amount,
                        orig.Unit,
                        origKind,
                        replacementName,
                        pkg?.PackageId,
                        effectiveCanonicalId,
                        referenceId,
                        propertyBasis,
                        null,
                        "g",
                        null,
                        packageAvailability,
                        differences,
                        assumptions,
                        diagnostics,
                        missingInputs
                    )
                );
            }

            var isBoilOrWhirlpool =
                string.Equals(orig.Stage, "Boil", StringComparison.OrdinalIgnoreCase)
                || string.Equals(orig.Stage, "Whirlpool", StringComparison.OrdinalIgnoreCase);
            TimeSpan? origBoil =
                isBoilOrWhirlpool && target.LinkedBoilTimeSeconds.HasValue
                    ? TimeSpan.FromSeconds(target.LinkedBoilTimeSeconds.Value)
                    : null;
            TimeSpan? replBoil = query.ReplacementBoilTimeSeconds.HasValue
                ? TimeSpan.FromSeconds(query.ReplacementBoilTimeSeconds.Value)
                : origBoil;

            var origForm = ParseHopForm(orig.Form);
            var replForm = ParseHopForm(effectiveReplForm);
            decimal? boilGravitySg = target.TargetOgBrix.HasValue
                ? Math.Round(
                    1m
                        + (
                            target.TargetOgBrix.Value
                            / (258.6m - (target.TargetOgBrix.Value * 0.88m))
                        ),
                    4
                )
                : null;

            var hopSub = this.recipeCalculator.SubstituteHop(
                new HopSubstitutionRequest(
                    OriginalMassG: orig.Amount,
                    OriginalAlphaAcidPercent: orig.AlphaAcidPercent,
                    ReplacementAlphaAcidPercent: effectiveReplAa,
                    OriginalBoilTime: origBoil,
                    ReplacementBoilTime: replBoil,
                    OriginalHopForm: origForm,
                    ReplacementHopForm: replForm,
                    BatchVolumeMl: target.TargetVolumeMl,
                    BoilGravitySg: boilGravitySg
                )
            );

            assumptions.AddRange(hopSub.Assumptions);
            diagnostics.AddRange(hopSub.Warnings);
            diagnostics.AddRange(hopSub.MissingInputs);
            diagnostics.AddRange(hopSub.Errors);
            foreach (var missing in hopSub.MissingInputs)
            {
                missingInputs.Add(missing.Code);
            }

            var recommended = hopSub.Data?.ReplacementMassG.Value;
            var ratio = hopSub.Data?.MassRatio.Value;

            return QueryResult<BrewPlanSubstitutionCalculation>.Success(
                new BrewPlanSubstitutionCalculation(
                    hopSub.Status,
                    target.BrewPlanId,
                    target.RevisionId,
                    orig.IngredientId,
                    orig.OriginalName,
                    orig.Amount,
                    orig.Unit,
                    origKind,
                    replacementName,
                    pkg?.PackageId,
                    effectiveCanonicalId,
                    referenceId,
                    propertyBasis,
                    recommended,
                    "g",
                    ratio,
                    packageAvailability,
                    differences,
                    assumptions,
                    diagnostics,
                    missingInputs
                )
            );
        }

        if (string.Equals(origKind, "Malt", StringComparison.OrdinalIgnoreCase))
        {
            var origBasis = MapExtractBasis(orig.ExtractBasis);
            var replBasis = MapExtractBasis(effectiveReplExtractBasis);

            if (!orig.ExtractPercent.HasValue || !origBasis.HasValue)
            {
                missingInputs.Add("OriginalExtractMissing");
            }

            if (!effectiveReplExtract.HasValue || !replBasis.HasValue)
            {
                missingInputs.Add("ReplacementExtractMissing");
            }

            if (missingInputs.Count > 0)
            {
                diagnostics.Add(
                    new CalculationDiagnostic(
                        "MissingFermentableExtract",
                        DiagnosticSeverity.MissingInput,
                        nameof(query.ReplacementExtractPercent),
                        "Fermentable extract percentage and basis (AsIs or DryBasis) are required on both original and replacement malts."
                    )
                );
                return QueryResult<BrewPlanSubstitutionCalculation>.Success(
                    new BrewPlanSubstitutionCalculation(
                        CalculationStatus.Unavailable,
                        target.BrewPlanId,
                        target.RevisionId,
                        orig.IngredientId,
                        orig.OriginalName,
                        orig.Amount,
                        orig.Unit,
                        origKind,
                        replacementName,
                        pkg?.PackageId,
                        effectiveCanonicalId,
                        referenceId,
                        propertyBasis,
                        null,
                        "g",
                        null,
                        packageAvailability,
                        differences,
                        assumptions,
                        diagnostics,
                        missingInputs
                    )
                );
            }

            var maltSub = this.recipeCalculator.SubstituteFermentable(
                new FermentableSubstitutionRequest(
                    OriginalMassG: orig.Amount,
                    OriginalExtractPercent: orig.ExtractPercent,
                    OriginalExtractBasis: origBasis,
                    OriginalMoisturePercent: orig.MoisturePercent,
                    ReplacementExtractPercent: effectiveReplExtract,
                    ReplacementExtractBasis: replBasis,
                    ReplacementMoisturePercent: effectiveReplMoisture,
                    EfficiencyPercent: target.EfficiencyPercent
                )
            );

            assumptions.AddRange(maltSub.Assumptions);
            diagnostics.AddRange(maltSub.Warnings);
            diagnostics.AddRange(maltSub.MissingInputs);
            diagnostics.AddRange(maltSub.Errors);
            foreach (var missing in maltSub.MissingInputs)
            {
                missingInputs.Add(missing.Code);
            }

            return QueryResult<BrewPlanSubstitutionCalculation>.Success(
                new BrewPlanSubstitutionCalculation(
                    maltSub.Status,
                    target.BrewPlanId,
                    target.RevisionId,
                    orig.IngredientId,
                    orig.OriginalName,
                    orig.Amount,
                    orig.Unit,
                    origKind,
                    replacementName,
                    pkg?.PackageId,
                    effectiveCanonicalId,
                    referenceId,
                    propertyBasis,
                    maltSub.Data?.ReplacementMassG.Value,
                    "g",
                    maltSub.Data?.MassRatio.Value,
                    packageAvailability,
                    differences,
                    assumptions,
                    diagnostics,
                    missingInputs
                )
            );
        }

        missingInputs.Add("EquivalenceNotApplicableForKind");
        diagnostics.Add(
            new CalculationDiagnostic(
                "EquivalenceNotApplicableForKind",
                DiagnosticSeverity.Warning,
                nameof(orig.Identity.IngredientKind),
                $"No automated equivalence formula applies to ingredient kind '{origKind ?? "Unknown"}'."
            )
        );
        return QueryResult<BrewPlanSubstitutionCalculation>.Success(
            new BrewPlanSubstitutionCalculation(
                CalculationStatus.Unavailable,
                target.BrewPlanId,
                target.RevisionId,
                orig.IngredientId,
                orig.OriginalName,
                orig.Amount,
                orig.Unit,
                origKind,
                replacementName,
                pkg?.PackageId,
                effectiveCanonicalId,
                referenceId,
                propertyBasis,
                null,
                orig.Unit,
                null,
                packageAvailability,
                differences,
                assumptions,
                diagnostics,
                missingInputs
            )
        );
    }

    private static (
        QueryError? Error,
        BrewPlanAdaptationPreviewQuery Normalized
    ) ValidatePreviewQuery(BrewPlanAdaptationPreviewQuery query)
    {
        if (query.RecipeVersionId == Guid.Empty)
        {
            return (new QueryError(QueryFailureKind.InvalidRequest, "RecipeVersionId"), query);
        }

        if (query.CalculationPolicyId == Guid.Empty)
        {
            return (new QueryError(QueryFailureKind.InvalidRequest, "CalculationPolicyId"), query);
        }

        if (
            !BrewPlanValidation.TryNormalizeNumeric(
                query.TargetVolumeMl,
                "TargetVolumeMl",
                0.000001m,
                BrewPlanValidation.MaxNumeric18Scale6,
                out var targetVolumeMl,
                out var err
            )
        )
        {
            return (ToQueryError(err!), query);
        }

        string? volumeBasis = null;
        if (targetVolumeMl.HasValue)
        {
            var rawBasis = string.IsNullOrWhiteSpace(query.TargetVolumeBasis)
                ? "IntoFermenter"
                : query.TargetVolumeBasis;
            if (
                !BrewPlanValidation.TryCanonicalizeVocabulary(
                    rawBasis,
                    BrewPlanValidation.AllowedVolumeBases,
                    "TargetVolumeBasis",
                    out volumeBasis,
                    out err
                )
            )
            {
                return (ToQueryError(err!), query);
            }
        }
        else if (!string.IsNullOrWhiteSpace(query.TargetVolumeBasis))
        {
            return (new QueryError(QueryFailureKind.InvalidRequest, "TargetVolumeBasis"), query);
        }

        if (
            !BrewPlanValidation.TryNormalizeNumeric(
                query.TargetEfficiencyPercent,
                "TargetEfficiencyPercent",
                0.000001m,
                100m,
                out var efficiency,
                out err
            )
        )
        {
            return (ToQueryError(err!), query);
        }

        string? efficiencyBasis = null;
        if (efficiency.HasValue)
        {
            var rawEffBasis = string.IsNullOrWhiteSpace(query.TargetEfficiencyBasis)
                ? "IntoFermenter"
                : query.TargetEfficiencyBasis;
            if (
                !BrewPlanValidation.TryCanonicalizeVocabulary(
                    rawEffBasis,
                    BrewPlanValidation.AllowedEfficiencyBases,
                    "TargetEfficiencyBasis",
                    out efficiencyBasis,
                    out err
                )
            )
            {
                return (ToQueryError(err!), query);
            }
        }
        else if (!string.IsNullOrWhiteSpace(query.TargetEfficiencyBasis))
        {
            return (
                new QueryError(QueryFailureKind.InvalidRequest, "TargetEfficiencyBasis"),
                query
            );
        }

        string? ibuMethod = null;
        if (!string.IsNullOrWhiteSpace(query.IbuMethod))
        {
            if (
                !BrewPlanValidation.TryCanonicalizeVocabulary(
                    query.IbuMethod,
                    BrewPlanValidation.AllowedIbuMethods,
                    "IbuMethod",
                    out ibuMethod,
                    out err
                )
            )
            {
                return (ToQueryError(err!), query);
            }
        }

        if (
            !BrewPlanValidation.TryNormalizeNumeric(
                query.PreBoilVolumeMl,
                "PreBoilVolumeMl",
                0.000001m,
                BrewPlanValidation.MaxNumeric18Scale6,
                out var preBoilMl,
                out err
            )
            || !BrewPlanValidation.TryNormalizeNumeric(
                query.YeastApparentAttenuationPercent,
                "YeastApparentAttenuationPercent",
                0m,
                110m,
                out var attenuation,
                out err
            )
        )
        {
            return (ToQueryError(err!), query);
        }

        IReadOnlyList<BrewPlanEquipmentSelectionInput>? normalizedEquipmentInputs = null;
        if (query.SelectedEquipment is not null)
        {
            if (
                !BrewPlanValidation.TryNormalizeEquipmentSelections(
                    query.SelectedEquipment,
                    out var normalizedEquip,
                    out err
                )
            )
            {
                return (ToQueryError(err!), query);
            }

            normalizedEquipmentInputs = normalizedEquip
                .Select(e => new BrewPlanEquipmentSelectionInput(e.EquipmentId, e.Role, e.PowerId))
                .ToList();
        }

        if (query.WaterSelections is not null)
        {
            if (query.WaterSelections.Count > 2)
            {
                return (new QueryError(QueryFailureKind.InvalidRequest, "WaterSelections"), query);
            }

            var seenKinds = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < query.WaterSelections.Count; i++)
            {
                var ws = query.WaterSelections[i];
                if (
                    ws is null
                    || !BrewPlanValidation.TryCanonicalizeVocabulary(
                        ws.Kind,
                        BrewPlanValidation.AllowedWaterKinds,
                        $"WaterSelections[{i}].Kind",
                        out var wKind,
                        out err
                    )
                )
                {
                    return (
                        ToQueryError(
                            err
                                ?? new CommandError(
                                    CommandFailureKind.InvalidRequest,
                                    $"WaterSelections[{i}]"
                                )
                        ),
                        query
                    );
                }

                if (!seenKinds.Add(wKind))
                {
                    return (
                        new QueryError(
                            QueryFailureKind.InvalidRequest,
                            $"WaterSelections[{i}].Kind"
                        ),
                        query
                    );
                }

                if (ws.WaterProfileId == Guid.Empty)
                {
                    return (
                        new QueryError(
                            QueryFailureKind.InvalidRequest,
                            $"WaterSelections[{i}].WaterProfileId"
                        ),
                        query
                    );
                }
            }
        }

        return (
            null,
            query with
            {
                TargetVolumeMl = targetVolumeMl,
                TargetVolumeBasis = volumeBasis,
                TargetEfficiencyPercent = efficiency,
                TargetEfficiencyBasis = efficiencyBasis,
                SelectedEquipment = normalizedEquipmentInputs,
                IbuMethod = ibuMethod,
                PreBoilVolumeMl = preBoilMl,
                YeastApparentAttenuationPercent = attenuation,
            }
        );
    }

    private static bool BuildScalableInputs(
        BrewPlanSourceRecipeVersionRead source,
        out List<FermentableInput> fermentables,
        out List<HopAdditionInput> hops,
        out List<ScalableAdditionInput> others,
        out Dictionary<string, int> indexMap
    )
    {
        fermentables = [];
        hops = [];
        others = [];
        indexMap = new Dictionary<string, int>(StringComparer.Ordinal);

        var stepByIngId = source
            .Steps.Where(s => s.IngredientId.HasValue)
            .GroupBy(s => s.IngredientId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());
        var parentById = source.Steps.ToDictionary(s => s.StepId);

        for (var i = 0; i < source.Ingredients.Count; i++)
        {
            var ing = source.Ingredients[i];
            var kind = ing.CanonicalKind ?? ing.DeclaredIngredientKind;
            var key = string.Create(CultureInfo.InvariantCulture, $"ing-{i}");
            indexMap[key] = i;

            var massG = TryGetMassG(ing);
            if (
                massG.HasValue
                && (
                    string.Equals(kind, "Malt", StringComparison.Ordinal)
                    || (
                        string.Equals(kind, "Adjunct", StringComparison.Ordinal)
                        && (ing.ExtractPercent.HasValue || ing.ColorEbc.HasValue)
                    )
                )
            )
            {
                fermentables.Add(
                    new FermentableInput(
                        key,
                        ing.OriginalName,
                        massG.Value,
                        ing.ExtractPercent,
                        MapExtractBasis(ing.ExtractBasis),
                        ing.MoisturePercent,
                        ing.ColorEbc,
                        AffectedByMashEfficiency: string.Equals(
                            kind,
                            "Malt",
                            StringComparison.Ordinal
                        ) || string.Equals(ing.Stage, "Mash", StringComparison.Ordinal)
                    )
                );
            }
            else if (
                massG.HasValue
                && string.Equals(kind, "Hop", StringComparison.Ordinal)
                && string.Equals(ing.Stage, "Boil", StringComparison.Ordinal)
            )
            {
                var (durationSeconds, _) = ResolveHopTimingAndTemperature(
                    ing.IngredientId,
                    stepByIngId,
                    parentById
                );
                hops.Add(
                    new HopAdditionInput(
                        key,
                        ing.OriginalName,
                        massG.Value,
                        ing.AlphaAcidPercent,
                        TimeSpan.FromSeconds(durationSeconds ?? 0),
                        ParseHopForm(ing.Form)
                    )
                );
            }
            else if (
                massG.HasValue
                && string.Equals(kind, "Hop", StringComparison.Ordinal)
                && string.Equals(ing.Stage, "Whirlpool", StringComparison.Ordinal)
            )
            {
                var (durationSeconds, tempC) = ResolveHopTimingAndTemperature(
                    ing.IngredientId,
                    stepByIngId,
                    parentById
                );
                if (durationSeconds.HasValue)
                {
                    hops.Add(
                        new HopAdditionInput(
                            key,
                            ing.OriginalName,
                            massG.Value,
                            ing.AlphaAcidPercent,
                            TimeSpan.Zero,
                            ParseHopForm(ing.Form),
                            WhirlpoolTime: TimeSpan.FromSeconds(durationSeconds.Value),
                            WhirlpoolTemperatureC: tempC
                        )
                    );
                }
                else
                {
                    others.Add(
                        new ScalableAdditionInput(key, ing.OriginalName, ing.Amount, ing.Unit)
                    );
                }
            }
            else
            {
                others.Add(new ScalableAdditionInput(key, ing.OriginalName, ing.Amount, ing.Unit));
            }
        }

        return true;
    }

    private static void ApplyScaledResults(
        IReadOnlyList<BrewPlanSourceRecipeIngredientRead> originals,
        RecipeScalingData scaled,
        Dictionary<string, int> indexMap,
        decimal[] adaptedAmounts,
        decimal[] ingredientFactors
    )
    {
        for (var i = 0; i < originals.Count; i++)
        {
            adaptedAmounts[i] = originals[i].Amount;
            ingredientFactors[i] = 1m;
        }

        foreach (var f in scaled.Fermentables)
        {
            if (indexMap.TryGetValue(f.Id, out var idx) && f.ScaledMassG.Value.HasValue)
            {
                adaptedAmounts[idx] = ToOriginalUnitAmount(
                    originals[idx],
                    f.ScaledMassG.Value.Value
                );
                ingredientFactors[idx] = f.AppliedScaleFactor;
            }
        }

        foreach (var h in scaled.HopAdditions)
        {
            if (indexMap.TryGetValue(h.Id, out var idx) && h.ScaledMassG.Value.HasValue)
            {
                adaptedAmounts[idx] = ToOriginalUnitAmount(
                    originals[idx],
                    h.ScaledMassG.Value.Value
                );
                ingredientFactors[idx] =
                    h.OriginalMassG > 0m
                        ? h.ScaledMassG.Value.Value / h.OriginalMassG
                        : scaled.VolumeScaleFactor.Value ?? 1m;
            }
        }

        foreach (var o in scaled.OtherAdditions)
        {
            if (indexMap.TryGetValue(o.Id, out var idx) && o.ScaledQuantity.Value.HasValue)
            {
                adaptedAmounts[idx] = o.ScaledQuantity.Value.Value;
                ingredientFactors[idx] =
                    o.OriginalQuantity > 0m
                        ? o.ScaledQuantity.Value.Value / o.OriginalQuantity
                        : scaled.VolumeScaleFactor.Value ?? 1m;
            }
        }
    }

    private static void FallbackLinearScale(
        BrewPlanSourceRecipeVersionRead source,
        decimal targetVolumeMl,
        out decimal? volumeScaleFactor,
        out decimal? efficiencyScaleFactor,
        decimal[] adaptedAmounts,
        decimal[] ingredientFactors
    )
    {
        var origVol = source.TargetVolumeMl!.Value;
        volumeScaleFactor = Math.Round(targetVolumeMl / origVol, 6, MidpointRounding.AwayFromZero);
        efficiencyScaleFactor = 1m;

        for (var i = 0; i < source.Ingredients.Count; i++)
        {
            adaptedAmounts[i] = checked(source.Ingredients[i].Amount * volumeScaleFactor.Value);
            ingredientFactors[i] = volumeScaleFactor.Value;
        }
    }

    private static decimal RoundAdaptedAmount(decimal raw, string unit)
    {
        if (string.Equals(unit, "each", StringComparison.Ordinal))
        {
            var rounded = Math.Round(raw, 0, MidpointRounding.AwayFromZero);
            return rounded < 1m ? 1m : rounded;
        }

        var scaled = Math.Round(raw, 2, MidpointRounding.AwayFromZero);
        return scaled <= 0m ? 0.01m : scaled;
    }

    private (
        BrewPlanTargets Targets,
        CalculationStatus? SummaryStatus,
        bool HasSummaryError
    ) ComputeSummaryTargets(
        IReadOnlyList<BrewPlanAdaptedIngredientPreview> adaptedIngredients,
        IReadOnlyList<BrewPlanSourceRecipeStepRead> steps,
        decimal? targetVolumeMl,
        string? targetVolumeBasis,
        decimal? efficiencyPercent,
        string? efficiencyBasis,
        IbuMethod ibuMethod,
        decimal? preBoilVolumeMl,
        decimal? yeastAttenuation,
        BrewPlanSourceRecipeVersionRead source,
        bool hasScalingError,
        List<CalculationAssumption> assumptions,
        List<CalculationDiagnostic> diagnostics,
        List<string> missingInputs
    )
    {
        if (!targetVolumeMl.HasValue || targetVolumeMl.Value <= 0m)
        {
            return (
                new BrewPlanTargets(
                    targetVolumeMl,
                    targetVolumeBasis,
                    hasScalingError ? null : source.TargetOgBrix,
                    hasScalingError ? null : source.TargetFgBrix,
                    hasScalingError ? null : source.TargetAbvPercent,
                    hasScalingError ? null : source.TargetIbu,
                    hasScalingError ? null : source.TargetColorEbc,
                    efficiencyPercent,
                    efficiencyBasis
                ),
                null,
                false
            );
        }

        var fermentables = new List<FermentableInput>();
        var hops = new List<HopAdditionInput>();
        var stepByIngId = steps
            .Where(s => s.IngredientId.HasValue)
            .GroupBy(s => s.IngredientId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());
        var parentById = steps.ToDictionary(s => s.StepId);

        for (var i = 0; i < adaptedIngredients.Count; i++)
        {
            var ing = adaptedIngredients[i];
            var kind = ing.Identity.IngredientKind ?? ing.DeclaredIngredientKind;
            var massG = TryGetAdaptedMassG(ing);
            if (!massG.HasValue)
            {
                continue;
            }

            if (
                string.Equals(kind, "Malt", StringComparison.Ordinal)
                || (
                    string.Equals(kind, "Adjunct", StringComparison.Ordinal)
                    && (ing.ExtractPercent.HasValue || ing.ColorEbc.HasValue)
                )
            )
            {
                fermentables.Add(
                    new FermentableInput(
                        ing.SourceIngredientId.ToString("D"),
                        ing.OriginalName,
                        massG.Value,
                        ing.ExtractPercent,
                        MapExtractBasis(ing.ExtractBasis),
                        ing.MoisturePercent,
                        ing.ColorEbc,
                        AffectedByMashEfficiency: string.Equals(
                            kind,
                            "Malt",
                            StringComparison.Ordinal
                        ) || string.Equals(ing.Stage, "Mash", StringComparison.Ordinal)
                    )
                );
            }
            else if (
                string.Equals(kind, "Hop", StringComparison.Ordinal)
                && string.Equals(ing.Stage, "Boil", StringComparison.Ordinal)
            )
            {
                var origIng = source.Ingredients[i];
                var (durationSeconds, _) = ResolveHopTimingAndTemperature(
                    origIng.IngredientId,
                    stepByIngId,
                    parentById
                );
                hops.Add(
                    new HopAdditionInput(
                        ing.SourceIngredientId.ToString("D"),
                        ing.OriginalName,
                        massG.Value,
                        ing.AlphaAcidPercent,
                        TimeSpan.FromSeconds(durationSeconds ?? 0),
                        ParseHopForm(ing.Form)
                    )
                );
            }
            else if (
                string.Equals(kind, "Hop", StringComparison.Ordinal)
                && string.Equals(ing.Stage, "Whirlpool", StringComparison.Ordinal)
            )
            {
                var origIng = source.Ingredients[i];
                var (durationSeconds, tempC) = ResolveHopTimingAndTemperature(
                    origIng.IngredientId,
                    stepByIngId,
                    parentById
                );
                if (!durationSeconds.HasValue)
                {
                    missingInputs.Add("MissingHopWhirlpoolTime");
                    diagnostics.Add(
                        new CalculationDiagnostic(
                            "MissingHopWhirlpoolTime",
                            DiagnosticSeverity.MissingInput,
                            $"Ingredients[{i}]",
                            $"Link whirlpool hop '{ing.OriginalName}' to a step with DurationSeconds."
                        )
                    );
                    continue;
                }

                hops.Add(
                    new HopAdditionInput(
                        ing.SourceIngredientId.ToString("D"),
                        ing.OriginalName,
                        massG.Value,
                        ing.AlphaAcidPercent,
                        TimeSpan.Zero,
                        ParseHopForm(ing.Form),
                        WhirlpoolTime: TimeSpan.FromSeconds(durationSeconds.Value),
                        WhirlpoolTemperatureC: tempC
                    )
                );
            }
        }

        if (fermentables.Count == 0 && hops.Count == 0)
        {
            return (
                new BrewPlanTargets(
                    targetVolumeMl,
                    targetVolumeBasis,
                    hasScalingError ? null : source.TargetOgBrix,
                    hasScalingError ? null : source.TargetFgBrix,
                    hasScalingError ? null : source.TargetAbvPercent,
                    hasScalingError ? null : source.TargetIbu,
                    hasScalingError ? null : source.TargetColorEbc,
                    efficiencyPercent,
                    efficiencyBasis
                ),
                null,
                false
            );
        }

        var effBasisEnum = string.Equals(
            efficiencyBasis,
            "MashExtraction",
            StringComparison.Ordinal
        )
            ? EfficiencyBasis.MashExtraction
            : EfficiencyBasis.IntoFermenter;

        var summary = this.recipeCalculator.CalculateRecipeSummary(
            new RecipeSummaryRequest(
                TargetVolumeMl: targetVolumeMl.Value,
                Fermentables: fermentables,
                HopAdditions: hops,
                EfficiencyPercent: efficiencyPercent,
                EfficiencyBasis: effBasisEnum,
                IbuMethod: ibuMethod,
                PreBoilVolumeMl: preBoilVolumeMl,
                YeastApparentAttenuationPercent: yeastAttenuation
            )
        );

        assumptions.AddRange(summary.Assumptions);
        AddDiagnosticsDistinct(diagnostics, summary.Warnings);
        AddDiagnosticsDistinct(diagnostics, summary.Errors);
        AddDiagnosticsDistinct(diagnostics, summary.MissingInputs);
        foreach (var miss in summary.MissingInputs)
        {
            missingInputs.Add(miss.Code);
        }

        var hasSummaryError =
            summary.Status == CalculationStatus.InvalidInput || summary.Errors.Count > 0;
        if (hasScalingError || hasSummaryError)
        {
            return (
                new BrewPlanTargets(
                    targetVolumeMl,
                    targetVolumeBasis,
                    null,
                    null,
                    null,
                    null,
                    null,
                    efficiencyPercent,
                    efficiencyBasis
                ),
                summary.Status,
                hasSummaryError
            );
        }

        var ogBrix = summary.Data?.OriginalGravity?.OriginalGravityBrix.Status
            is MetricStatus.Calculated
                or MetricStatus.Partial
            ? summary.Data.OriginalGravity.OriginalGravityBrix.Value
            : source.TargetOgBrix;
        var fgMetric = summary.Data?.FermentationAndAlcohol?.MeasuredFinalGravityBrix.Value
            is not null
            ? summary.Data.FermentationAndAlcohol.MeasuredFinalGravityBrix
            : summary.Data?.FermentationAndAlcohol?.PredictedFinalGravityBrix;
        var fgBrix =
            fgMetric is not null
            && fgMetric.Status is MetricStatus.Calculated or MetricStatus.Partial
                ? fgMetric.Value
                : source.TargetFgBrix;
        var abv = summary.Data?.FermentationAndAlcohol?.AbvPercent.Status
            is MetricStatus.Calculated
                or MetricStatus.Partial
            ? summary.Data.FermentationAndAlcohol.AbvPercent.Value
            : source.TargetAbvPercent;
        var ibu = summary.Data?.Bitterness?.TotalIbu.Status
            is MetricStatus.Calculated
                or MetricStatus.Partial
            ? summary.Data.Bitterness.TotalIbu.Value
            : source.TargetIbu;
        var color = summary.Data?.Color?.Ebc.Status
            is MetricStatus.Calculated
                or MetricStatus.Partial
            ? summary.Data.Color.Ebc.Value
            : source.TargetColorEbc;

        return (
            new BrewPlanTargets(
                targetVolumeMl,
                targetVolumeBasis,
                ogBrix,
                fgBrix,
                abv,
                ibu,
                color,
                efficiencyPercent,
                efficiencyBasis
            ),
            summary.Status,
            false
        );
    }

    private static BrewPlanStyleComparison CompareWithStyle(
        BrewPlanTargets targets,
        BeerStyleDetails style
    ) =>
        new(
            CompareMetric(targets.TargetOgBrix, style.OgBrix.Min, style.OgBrix.Max, "°Brix"),
            CompareMetric(targets.TargetFgBrix, style.FgBrix.Min, style.FgBrix.Max, "°Brix"),
            CompareMetric(
                targets.TargetAbvPercent,
                style.AbvPercent.Min,
                style.AbvPercent.Max,
                "%"
            ),
            CompareMetric(targets.TargetIbu, style.Ibu.Min, style.Ibu.Max, "IBU"),
            CompareMetric(targets.TargetColorEbc, style.ColorEbc.Min, style.ColorEbc.Max, "EBC")
        );

    private static BrewPlanStyleMetricComparison CompareMetric(
        decimal? calculated,
        decimal? min,
        decimal? max,
        string unit
    )
    {
        if (!calculated.HasValue || (!min.HasValue && !max.HasValue))
        {
            return new BrewPlanStyleMetricComparison(
                calculated,
                min,
                max,
                unit,
                BrewPlanStyleMetricStatus.Unknown
            );
        }

        if (min.HasValue && calculated.Value < min.Value)
        {
            return new BrewPlanStyleMetricComparison(
                calculated,
                min,
                max,
                unit,
                BrewPlanStyleMetricStatus.BelowRange
            );
        }

        if (max.HasValue && calculated.Value > max.Value)
        {
            return new BrewPlanStyleMetricComparison(
                calculated,
                min,
                max,
                unit,
                BrewPlanStyleMetricStatus.AboveRange
            );
        }

        return new BrewPlanStyleMetricComparison(
            calculated,
            min,
            max,
            unit,
            BrewPlanStyleMetricStatus.InRange
        );
    }

    private static decimal ToOriginalUnitAmount(
        BrewPlanSourceRecipeIngredientRead original,
        decimal scaledMassG
    )
    {
        if (
            string.Equals(original.Unit, "ml", StringComparison.Ordinal)
            && original.DensityGPerMl is > 0m
        )
        {
            return scaledMassG / original.DensityGPerMl.Value;
        }

        return scaledMassG;
    }

    private static decimal? TryGetMassG(BrewPlanSourceRecipeIngredientRead ing)
    {
        if (string.Equals(ing.Unit, "g", StringComparison.Ordinal))
        {
            return ing.Amount;
        }

        if (string.Equals(ing.Unit, "ml", StringComparison.Ordinal) && ing.DensityGPerMl is > 0m)
        {
            var prod = ing.Amount * ing.DensityGPerMl.Value;
            return prod <= BrewPlanValidation.MaxNumeric18Scale6 ? prod : null;
        }

        return null;
    }

    private static decimal? TryGetAdaptedMassG(BrewPlanAdaptedIngredientPreview ing)
    {
        if (string.Equals(ing.Unit, "g", StringComparison.Ordinal))
        {
            return ing.AdaptedAmount;
        }

        if (string.Equals(ing.Unit, "ml", StringComparison.Ordinal) && ing.DensityGPerMl is > 0m)
        {
            var prod = ing.AdaptedAmount * ing.DensityGPerMl.Value;
            return prod <= BrewPlanValidation.MaxNumeric18Scale6 ? prod : null;
        }

        return null;
    }

    private static (int? DurationSeconds, decimal? TemperatureC) ResolveHopTimingAndTemperature(
        Guid ingredientId,
        Dictionary<Guid, List<BrewPlanSourceRecipeStepRead>> stepByIngId,
        Dictionary<Guid, BrewPlanSourceRecipeStepRead> parentById
    )
    {
        if (!stepByIngId.TryGetValue(ingredientId, out var linkedSteps))
        {
            return (null, null);
        }

        foreach (var step in linkedSteps)
        {
            BrewPlanSourceRecipeStepRead? parent =
                step.ParentStepId.HasValue
                && parentById.TryGetValue(step.ParentStepId.Value, out var resolvedParent)
                    ? resolvedParent
                    : null;

            var duration = Recipes.HopStepTiming.ResolveDurationSeconds(
                step.DurationSeconds,
                step.RelativeOffsetSeconds,
                parent?.DurationSeconds
            );

            if (duration.HasValue)
            {
                var temp = Recipes.HopStepTiming.ResolveTemperatureC(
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

    private static void AddDiagnosticsDistinct(
        List<CalculationDiagnostic> target,
        IEnumerable<CalculationDiagnostic> items
    )
    {
        foreach (var item in items)
        {
            var exists = target.Any(existing =>
                existing.Severity == item.Severity
                && string.Equals(existing.Code, item.Code, StringComparison.Ordinal)
                && string.Equals(existing.Field, item.Field, StringComparison.Ordinal)
                && string.Equals(existing.Message, item.Message, StringComparison.Ordinal)
            );
            if (!exists)
            {
                target.Add(item);
            }
        }
    }

    private static void RecordDifferences(
        BrewPlanIngredient orig,
        string replacementName,
        decimal? replAa,
        decimal? replExtract,
        decimal? replColor,
        string? replForm,
        int? replCropYear,
        string? replManufacturer,
        List<BrewPlanSubstitutionDifference> differences
    )
    {
        if (!string.Equals(orig.OriginalName, replacementName, StringComparison.OrdinalIgnoreCase))
        {
            differences.Add(
                new BrewPlanSubstitutionDifference("Name", orig.OriginalName, replacementName)
            );
        }

        if (orig.AlphaAcidPercent != replAa && (orig.AlphaAcidPercent.HasValue || replAa.HasValue))
        {
            differences.Add(
                new BrewPlanSubstitutionDifference(
                    "AlphaAcidPercent",
                    orig.AlphaAcidPercent?.ToString("0.##", CultureInfo.InvariantCulture),
                    replAa?.ToString("0.##", CultureInfo.InvariantCulture)
                )
            );
        }

        if (
            orig.ExtractPercent != replExtract
            && (orig.ExtractPercent.HasValue || replExtract.HasValue)
        )
        {
            differences.Add(
                new BrewPlanSubstitutionDifference(
                    "ExtractPercent",
                    orig.ExtractPercent?.ToString("0.##", CultureInfo.InvariantCulture),
                    replExtract?.ToString("0.##", CultureInfo.InvariantCulture)
                )
            );
        }

        if (orig.ColorEbc != replColor && (orig.ColorEbc.HasValue || replColor.HasValue))
        {
            differences.Add(
                new BrewPlanSubstitutionDifference(
                    "ColorEbc",
                    orig.ColorEbc?.ToString("0.##", CultureInfo.InvariantCulture),
                    replColor?.ToString("0.##", CultureInfo.InvariantCulture)
                )
            );
        }

        if (!string.Equals(orig.Form, replForm, StringComparison.OrdinalIgnoreCase))
        {
            differences.Add(new BrewPlanSubstitutionDifference("Form", orig.Form, replForm));
        }

        if (orig.CropYear != replCropYear && (orig.CropYear.HasValue || replCropYear.HasValue))
        {
            differences.Add(
                new BrewPlanSubstitutionDifference(
                    "CropYear",
                    orig.CropYear?.ToString(CultureInfo.InvariantCulture),
                    replCropYear?.ToString(CultureInfo.InvariantCulture)
                )
            );
        }

        if (
            !string.Equals(
                orig.ManufacturerName,
                replManufacturer,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            differences.Add(
                new BrewPlanSubstitutionDifference(
                    "ManufacturerName",
                    orig.ManufacturerName,
                    replManufacturer
                )
            );
        }
    }

    private static IbuMethod ResolveIbuMethod(string? raw) =>
        string.Equals(raw, "Rager", StringComparison.OrdinalIgnoreCase)
            ? IbuMethod.Rager
            : IbuMethod.Tinseth;

    private static ExtractBasis? MapExtractBasis(string? raw) =>
        raw switch
        {
            "AsIs" => ExtractBasis.AsIs,
            "DryBasis" => ExtractBasis.DryBasis,
            _ => null,
        };

    private static HopForm? ParseHopForm(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (
            string.Equals(trimmed, "Pellet", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "Pellets", StringComparison.OrdinalIgnoreCase)
        )
        {
            return HopForm.Pellet;
        }

        if (string.Equals(trimmed, "Plug", StringComparison.OrdinalIgnoreCase))
        {
            return HopForm.Plug;
        }

        if (
            string.Equals(trimmed, "WholeLeaf", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "WholeCone", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "Whole", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "Cone", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "Leaf", StringComparison.OrdinalIgnoreCase)
        )
        {
            return HopForm.WholeLeaf;
        }

        return null;
    }

    private static QueryError ToQueryError(CommandError error) =>
        error.Kind switch
        {
            CommandFailureKind.AuthenticationRequired => new QueryError(
                QueryFailureKind.AuthenticationRequired,
                error.Field
            ),
            CommandFailureKind.PermissionDenied => new QueryError(
                QueryFailureKind.PermissionDenied,
                error.Field
            ),
            CommandFailureKind.NotFound => new QueryError(QueryFailureKind.NotFound, error.Field),
            CommandFailureKind.InvalidData => new QueryError(
                QueryFailureKind.InvalidData,
                error.Field
            ),
            _ => new QueryError(QueryFailureKind.InvalidRequest, error.Field),
        };
}
