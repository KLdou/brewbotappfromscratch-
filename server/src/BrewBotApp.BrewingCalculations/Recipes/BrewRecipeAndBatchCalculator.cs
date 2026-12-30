using System;
using System.Collections.Generic;
using System.Globalization;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Internal;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed class BrewRecipeAndBatchCalculator : IBrewRecipeAndBatchCalculator
{
    private const decimal gramsPerPound = 453.59237m;
    private const decimal mlPerUsGallon = 3785.411784m;
    private const decimal ebcPerSrm = 1.97m;
    private const decimal moreyCoefficient = 1.4922m;
    private const double moreyExponent = 0.6859d;
    private const decimal moreyUpperSrmWarning = 50.0m;

    private const decimal wholeLeafUtilizationMultiplier = 1.00m;
    private const decimal plugUtilizationMultiplier = 1.02m;
    private const decimal pelletUtilizationMultiplier = 1.10m;
    private const decimal maxUtilizationMultiplier = 3.00m;

    private const decimal minSgAllowed = 0.980m;
    private const decimal maxSgAllowed = 1.250m;
    private const decimal maxExtractAllowedBrix = 50.0m;
    private const decimal maxGravityConsistencyDeltaBrix = 0.25m;
    private const decimal maxColorEbcAllowed = 5000.0m;
    private const double malowickiEaOverRKelvin = 9773.0d;
    private const double boilingTempKelvin = 373.15d;
    private const decimal minWhirlpoolIsomerizationTempC = 40.0m;
    private const decimal maxWhirlpoolTempC = 100.0m;
    private const decimal minHopStorageTempC = -40.0m;
    private const decimal maxHopStorageTempC = 50.0m;
    private const decimal hopStorageHalfYearDays = 182.5m;
    private const decimal looseOpenStorageFactor = 1.00m;
    private const decimal polyBarrierStorageFactor = 0.75m;
    private const decimal vacuumMylarStorageFactor = 0.50m;

    private static readonly string[] allowedEfficiencyBasisNames =
    [
        "MashExtraction",
        "IntoFermenter",
    ];
    private static readonly string[] allowedExtractBasisNames = ["AsIs", "DryBasis"];
    private static readonly string[] allowedHopFormNames = ["WholeLeaf", "Plug", "Pellet"];
    private static readonly string[] allowedHopPackagingNames =
    [
        "LooseOpen",
        "PolyBarrier",
        "VacuumMylar",
    ];
    private static readonly string[] allowedIbuMethodNames = ["Tinseth", "Rager"];

    private static readonly FormulaMetadata ogExtractFormula = new(
        "og_metric_extract",
        "1.0.0",
        "Metric extract mass balance in °Plato (ASBC / Kunze)",
        "Original Gravity (SG, °Brix, °Plato) from fermentable extract mass and wort volume"
    );

    private static readonly FormulaMetadata batchVolumeRecalcFormula = new(
        "batch_volume_for_target_og",
        "1.0.0",
        "Metric extract mass balance inverse (ASBC / Kunze)",
        "Achievable batch volume to preserve target OG after grain bill change"
    );

    private static readonly FormulaMetadata tinsethIbuFormula = new(
        "tinseth_ibu",
        "1.0.0",
        "Glenn Tinseth (1997), Hop Utilization and Bitterness Equation",
        "Bitterness (IBU) from hop alpha acids, boil time, boil gravity, and hop form multiplier"
    );

    private static readonly FormulaMetadata moreyColorFormula = new(
        "morey_color_ebc",
        "1.0.0",
        "Dan Morey (1998), Malt Color Units to SRM/EBC (1 SRM = 1.97 EBC)",
        "Beer color estimation in MCU, SRM, and EBC"
    );

    private static readonly FormulaMetadata yeastFgPredictionFormula = new(
        "yeast_attenuation_fg_prediction",
        "1.0.0",
        "Standard apparent attenuation forecast AE = OE * (1 - AA%/100)",
        "Predicted final gravity from original extract and yeast apparent attenuation"
    );

    private static readonly FormulaMetadata hopSubstitutionFormula = new(
        "hop_substitution_ibu_preserving",
        "1.0.0",
        "Glenn Tinseth (1997) IBU-preserving ratio m_new = m_orig * (AA_orig * U_orig) / (AA_new * U_new)",
        "Hop mass recalculation to maintain constant IBU across alpha acid, form, or boil time changes"
    );

    private static readonly FormulaMetadata fermentableSubstitutionFormula = new(
        "fermentable_substitution_extract_preserving",
        "1.0.0",
        "Extract mass conservation m_new = m_orig * (e_eff_orig / e_eff_new)",
        "Fermentable mass recalculation to preserve dissolved extract mass"
    );

    private static readonly FormulaMetadata whirlpoolIbuFormula = new(
        "tinseth_malowicki_whirlpool_ibu",
        "1.0.0",
        "Tinseth (1997) with Malowicki (2005) Arrhenius temperature utilization factor (Ea/R = 9773 K)",
        "Sub-boiling whirlpool / hop-stand isomerization IBU contribution"
    );

    private static readonly FormulaMetadata asbcCaloriesFormula = new(
        "asbc_beer33_calories",
        "1.0.0",
        "ASBC Methods of Analysis Beer-33: kcal/100ml = (6.9*ABW + 4.0*(RE - 0.1)) * FG",
        "Beer caloric content and residual carbohydrate/extract density"
    );

    private static readonly FormulaMetadata garetzHopAgingFormula = new(
        "garetz_hop_aging",
        "1.0.0",
        "Mark Garetz (1994), Using Hops: first-order alpha acid decay with HSI, temperature, and packaging factors",
        "Remaining hop alpha acid percentage after storage"
    );

    private static readonly FormulaMetadata ragerIbuFormula = new(
        "rager_ibu",
        "1.0.0",
        "Jackie Rager (1990), Calculating Hop Bitterness in Beer (Zymurgy): U = (18.11 + 13.86*tanh((t-31.32)/18.27))/100 / (1 + GA)",
        "Bitterness (IBU) using the Rager utilization and gravity adjustment model"
    );

    private static readonly FormulaMetadata recipeScalingFormula = new(
        "recipe_scaling_volume_efficiency_ibu",
        "1.0.0",
        "Extract, efficiency, and IBU-preserving recipe scaling across target volume and efficiency changes",
        "Fermentable, hop, and additive scaling for new batch volume and brewhouse/mash efficiency"
    );

    public CalculationResult<OriginalGravityData> CalculateOriginalGravity(
        OriginalGravityRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Fermentables);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [ogExtractFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.TargetVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"TargetVolumeMl ({request.TargetVolumeMl:0.##} ml) must be greater than 0 ml."
                    ),
                    ClarificationHint: "Provide a positive target wort volume in ml (e.g., 20000 ml for 20 L).",
                    RecommendedQuestion: "What is your target batch volume in ml?"
                )
            );
        }

        if (!Enum.IsDefined(request.EfficiencyBasis))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.EfficiencyBasis),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported EfficiencyBasis '{request.EfficiencyBasis}'."
                    ),
                    AllowedValues: allowedEfficiencyBasisNames,
                    RecommendedQuestion: "Is your efficiency measured as MashExtraction or IntoFermenter (brewhouse)?"
                )
            );
        }

        if (!Enum.IsDefined(request.EfficiencySource))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.EfficiencySource),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported EfficiencySource '{request.EfficiencySource}'."
                    )
                )
            );
        }

        if (request.KettleLossMl.HasValue && request.KettleLossMl.Value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.KettleLossMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"KettleLossMl ({request.KettleLossMl.Value:0.##} ml) cannot be negative."
                    )
                )
            );
        }

        if (
            request.EfficiencyPercent.HasValue
            && (request.EfficiencyPercent.Value <= 0m || request.EfficiencyPercent.Value > 100m)
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.EfficiencyPercent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"EfficiencyPercent ({request.EfficiencyPercent.Value:0.##}%) must be > 0% and <= 100%."
                    ),
                    ClarificationHint: "Provide a realistic brewhouse or mash efficiency percentage between 1% and 100% (commonly 65–85%).",
                    RecommendedQuestion: "What efficiency percentage (1–100%) should be used?"
                )
            );
        }

        if (request.Fermentables.Count == 0)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.EmptyCollection,
                    DiagnosticSeverity.Error,
                    nameof(request.Fermentables),
                    "At least one fermentable is required to calculate Original Gravity.",
                    ClarificationHint: "Provide the grain bill / sugars with masses in grams and extract percentages.",
                    RecommendedQuestion: "Which malts or sugars (and in what amounts in grams) are in your recipe?"
                )
            );
        }

        ValidateFermentableInputsForExtract(request.Fermentables, errors);

        if (errors.Count > 0)
        {
            return BuildResult<OriginalGravityData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        ExtractEvaluation extractEval = EvaluateTotalExtract(
            request.Fermentables,
            request.EfficiencyPercent,
            request.EfficiencyBasis,
            request.EfficiencySource,
            missingInputs,
            assumptions
        );

        AssumptionSource effectiveEfficiencySource = request.EfficiencyPercent.HasValue
            ? request.EfficiencySource
            : AssumptionSource.Unknown;

        if (!extractEval.HasAnyIncludedFermentable)
        {
            OriginalGravityData unavailableData = new(
                CalculatedMetricFactory.Unavailable<decimal>(
                    "SG",
                    "Missing efficiency and/or fermentable extract inputs.",
                    ogExtractFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "°Brix",
                    "Missing efficiency and/or fermentable extract inputs.",
                    ogExtractFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "°Plato",
                    "Missing efficiency and/or fermentable extract inputs.",
                    ogExtractFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "g",
                    "Missing efficiency and/or fermentable extract inputs.",
                    ogExtractFormula
                ),
                request.EfficiencyBasis,
                effectiveEfficiencySource,
                extractEval.ExcludedIds
            );

            return BuildResult(
                CalculationStatus.Unavailable,
                unavailableData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal effectiveVolumeMl = request.TargetVolumeMl;
        if (
            request.EfficiencyBasis == EfficiencyBasis.MashExtraction
            && request.KettleLossMl.HasValue
        )
        {
            effectiveVolumeMl = request.TargetVolumeMl + request.KettleLossMl.Value;
            assumptions.Add(
                new CalculationAssumption(
                    "EffectiveExtractVolume",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{effectiveVolumeMl:0.##} ml (TargetVolumeMl {request.TargetVolumeMl:0.##} ml + KettleLossMl {request.KettleLossMl.Value:0.##} ml for MashExtraction basis)"
                    ),
                    AssumptionSource.Derived,
                    nameof(EfficiencyBasis.MashExtraction)
                )
            );
        }
        else
        {
            assumptions.Add(
                new CalculationAssumption(
                    "EffectiveExtractVolume",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{effectiveVolumeMl:0.##} ml (evaluated directly at {request.EfficiencyBasis} basis)"
                    ),
                    AssumptionSource.ExplicitInput,
                    request.EfficiencyBasis.ToString()
                )
            );
        }

        if (
            !GravityMath.TrySolvePlatoFromExtractAndVolume(
                extractEval.TotalExtractG,
                effectiveVolumeMl,
                out decimal platoRaw
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.FormulaRangeExceeded,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetVolumeMl),
                    "Calculated extract concentration exceeds the physically valid °Plato/SG model bounds.",
                    ClarificationHint: "Verify fermentable masses (in grams) and target volume (in ml)."
                )
            );

            return BuildResult<OriginalGravityData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal sgRaw = GravityMath.ExtractToSg(platoRaw);
        decimal brixRaw = GravityMath.SgToBrix(sgRaw);

        formulas.Add(GravityMath.PlatoToSgFormula);
        formulas.Add(GravityMath.SgToBrixFormula);

        if (platoRaw > 35.0m)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.FormulaRangeExceeded,
                    DiagnosticSeverity.Warning,
                    nameof(OriginalGravityData.OriginalGravityPlato),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Calculated OG ({platoRaw:0.##} °Plato / {sgRaw:0.00000} SG) exceeds the typical brewing correlation ceiling (35 °Plato)."
                    )
                )
            );
        }

        bool isPartial = extractEval.ExcludedIds.Count > 0 || missingInputs.Count > 0;
        string? partialNote = isPartial
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Partial OG: excluded {extractEval.ExcludedIds.Count} fermentable(s) due to missing extract, moisture, or efficiency inputs ({string.Join(", ", extractEval.ExcludedIds)})."
            )
            : null;

        OriginalGravityData data = new(
            CreateExactOrPartialMetric(
                DecimalMath.Round(sgRaw, 5),
                "SG",
                ogExtractFormula,
                isPartial,
                partialNote
            ),
            CreateExactOrPartialMetric(
                DecimalMath.Round(brixRaw, 3),
                "°Brix",
                GravityMath.SgToBrixFormula,
                isPartial,
                partialNote
            ),
            CreateExactOrPartialMetric(
                DecimalMath.Round(platoRaw, 3),
                "°Plato",
                ogExtractFormula,
                isPartial,
                partialNote
            ),
            CreateExactOrPartialMetric(
                DecimalMath.Round(extractEval.TotalExtractG, 2),
                "g",
                ogExtractFormula,
                isPartial,
                partialNote
            ),
            request.EfficiencyBasis,
            effectiveEfficiencySource,
            extractEval.ExcludedIds
        );

        return BuildResult(
            isPartial ? CalculationStatus.Partial : CalculationStatus.Success,
            data,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    public CalculationResult<BatchRecalculationData> RecalculateBatchForGrainBillChange(
        BatchRecalculationRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.ActualFermentables);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [batchVolumeRecalcFormula];
        List<CalculationAssumption> assumptions = [];

        if (!Enum.IsDefined(request.EfficiencyBasis))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.EfficiencyBasis),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported EfficiencyBasis '{request.EfficiencyBasis}'."
                    ),
                    AllowedValues: allowedEfficiencyBasisNames
                )
            );
        }

        if (!Enum.IsDefined(request.EfficiencySource))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.EfficiencySource),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported EfficiencySource '{request.EfficiencySource}'."
                    )
                )
            );
        }

        if (request.OriginalTargetVolumeMl.HasValue && request.OriginalTargetVolumeMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.OriginalTargetVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"OriginalTargetVolumeMl ({request.OriginalTargetVolumeMl.Value:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        if (request.KettleLossMl.HasValue && request.KettleLossMl.Value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.KettleLossMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"KettleLossMl ({request.KettleLossMl.Value:0.##} ml) cannot be negative."
                    )
                )
            );
        }

        if (
            request.EfficiencyPercent.HasValue
            && (request.EfficiencyPercent.Value <= 0m || request.EfficiencyPercent.Value > 100m)
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.EfficiencyPercent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"EfficiencyPercent ({request.EfficiencyPercent.Value:0.##}%) must be > 0% and <= 100%."
                    )
                )
            );
        }

        if (request.ActualFermentables.Count == 0)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.EmptyCollection,
                    DiagnosticSeverity.Error,
                    nameof(request.ActualFermentables),
                    "At least one fermentable is required in ActualFermentables."
                )
            );
        }

        ValidateFermentableInputsForExtract(request.ActualFermentables, errors);

        GravityPair? targetOg = ResolveGravityPair(
            request.TargetOgSg,
            request.TargetOgBrix,
            nameof(request.TargetOgSg),
            nameof(request.TargetOgBrix),
            requireAboveWater: true,
            DiagnosticCodes.MissingOriginalGravity,
            "Target Original Gravity (TargetOgSg or TargetOgBrix) is required to recalculate achievable batch volume.",
            "What target Original Gravity (in SG or °Brix) do you want to maintain?",
            errors,
            missingInputs,
            formulas
        );

        if (errors.Count > 0)
        {
            return BuildResult<BatchRecalculationData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        ExtractEvaluation extractEval = EvaluateTotalExtract(
            request.ActualFermentables,
            request.EfficiencyPercent,
            request.EfficiencyBasis,
            request.EfficiencySource,
            missingInputs,
            assumptions
        );

        if (!targetOg.HasValue || !extractEval.HasAnyIncludedFermentable)
        {
            BatchRecalculationData unavailableData = new(
                targetOg.HasValue
                    ? CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(targetOg.Value.Sg, 5),
                        "SG"
                    )
                    : CalculatedMetricFactory.Unavailable<decimal>(
                        "SG",
                        "Target OG was not provided."
                    ),
                targetOg.HasValue
                    ? CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(targetOg.Value.Brix, 3),
                        "°Brix"
                    )
                    : CalculatedMetricFactory.Unavailable<decimal>(
                        "°Brix",
                        "Target OG was not provided."
                    ),
                extractEval.HasAnyIncludedFermentable
                    ? CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(extractEval.TotalExtractG, 2),
                        "g",
                        ogExtractFormula
                    )
                    : CalculatedMetricFactory.Unavailable<decimal>(
                        "g",
                        "Missing fermentable extract or efficiency inputs."
                    ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ml",
                    "Missing target OG, extract, or efficiency inputs.",
                    batchVolumeRecalcFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ml",
                    "Missing target OG, extract, or efficiency inputs.",
                    batchVolumeRecalcFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ml",
                    "Missing achievable volume or OriginalTargetVolumeMl."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "SG",
                    "Missing extract or OriginalTargetVolumeMl."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "°Brix",
                    "Missing extract or OriginalTargetVolumeMl."
                ),
                extractEval.ExcludedIds
            );

            return BuildResult(
                CalculationStatus.Unavailable,
                unavailableData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal targetSg = targetOg.Value.Sg;
        decimal targetPlato = targetOg.Value.Plato;
        decimal extractDensityGPerMl = targetSg * (targetPlato / 100m);
        decimal achievableBasisVolumeMl = extractEval.TotalExtractG / extractDensityGPerMl;

        decimal? predictedIntoFermenterMl;
        decimal? predictedPostBoilMl = null;

        if (
            request.EfficiencyBasis == EfficiencyBasis.MashExtraction
            && request.KettleLossMl.HasValue
        )
        {
            predictedPostBoilMl = achievableBasisVolumeMl;
            decimal fermMl = achievableBasisVolumeMl - request.KettleLossMl.Value;
            if (fermMl < 0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeCalculatedVolume,
                        DiagnosticSeverity.Error,
                        nameof(BatchRecalculationData.PredictedIntoFermenterMl),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Achievable post-boil volume ({achievableBasisVolumeMl:0.##} ml) is smaller than KettleLossMl ({request.KettleLossMl.Value:0.##} ml), leaving negative fermenter volume ({fermMl:0.##} ml)."
                        ),
                        ClarificationHint: "Lower target OG, add more fermentables, or verify KettleLossMl."
                    )
                );

                return BuildResult<BatchRecalculationData>(
                    CalculationStatus.InvalidInput,
                    null,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }

            predictedIntoFermenterMl = fermMl;
        }
        else
        {
            predictedIntoFermenterMl = achievableBasisVolumeMl;
            if (request.EfficiencyBasis == EfficiencyBasis.MashExtraction)
            {
                predictedPostBoilMl = achievableBasisVolumeMl;
                assumptions.Add(
                    new CalculationAssumption(
                        "MashExtractionVolumeBasis",
                        "KettleLossMl not provided; PredictedIntoFermenterMl equals post-boil wort volume at MashExtraction basis.",
                        AssumptionSource.ExplicitInput,
                        nameof(EfficiencyBasis.MashExtraction)
                    )
                );
            }
        }

        bool isPartial = extractEval.ExcludedIds.Count > 0 || missingInputs.Count > 0;
        string? partialNote = isPartial
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Partial recalculation: excluded {extractEval.ExcludedIds.Count} fermentable(s) ({string.Join(", ", extractEval.ExcludedIds)})."
            )
            : null;

        CalculatedMetric<decimal> volumeDeltaMetric = request.OriginalTargetVolumeMl.HasValue
            ? CreateExactOrPartialMetric(
                DecimalMath.Round(
                    predictedIntoFermenterMl.Value - request.OriginalTargetVolumeMl.Value,
                    2
                ),
                "ml",
                batchVolumeRecalcFormula,
                isPartial,
                partialNote
            )
            : CalculatedMetricFactory.Unavailable<decimal>(
                "ml",
                "OriginalTargetVolumeMl was not provided."
            );

        CalculatedMetric<decimal> ogAtOrigSgMetric;
        CalculatedMetric<decimal> ogAtOrigBrixMetric;

        if (request.OriginalTargetVolumeMl.HasValue)
        {
            decimal origBasisVolume =
                request.EfficiencyBasis == EfficiencyBasis.MashExtraction
                && request.KettleLossMl.HasValue
                    ? request.OriginalTargetVolumeMl.Value + request.KettleLossMl.Value
                    : request.OriginalTargetVolumeMl.Value;

            if (
                GravityMath.TrySolvePlatoFromExtractAndVolume(
                    extractEval.TotalExtractG,
                    origBasisVolume,
                    out decimal origVolPlato
                )
            )
            {
                decimal origVolSg = GravityMath.ExtractToSg(origVolPlato);
                decimal origVolBrix = GravityMath.SgToBrix(origVolSg);
                formulas.Add(ogExtractFormula);
                ogAtOrigSgMetric = CreateExactOrPartialMetric(
                    DecimalMath.Round(origVolSg, 5),
                    "SG",
                    ogExtractFormula,
                    isPartial,
                    partialNote
                );
                ogAtOrigBrixMetric = CreateExactOrPartialMetric(
                    DecimalMath.Round(origVolBrix, 3),
                    "°Brix",
                    GravityMath.SgToBrixFormula,
                    isPartial,
                    partialNote
                );
            }
            else
            {
                ogAtOrigSgMetric = CalculatedMetricFactory.Unavailable<decimal>(
                    "SG",
                    "OG at original volume exceeded model range."
                );
                ogAtOrigBrixMetric = CalculatedMetricFactory.Unavailable<decimal>(
                    "°Brix",
                    "OG at original volume exceeded model range."
                );
            }
        }
        else
        {
            ogAtOrigSgMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "SG",
                "OriginalTargetVolumeMl was not provided."
            );
            ogAtOrigBrixMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "°Brix",
                "OriginalTargetVolumeMl was not provided."
            );
        }

        BatchRecalculationData data = new(
            CalculatedMetricFactory.Calculated(DecimalMath.Round(targetSg, 5), "SG"),
            CalculatedMetricFactory.Calculated(DecimalMath.Round(targetOg.Value.Brix, 3), "°Brix"),
            CreateExactOrPartialMetric(
                DecimalMath.Round(extractEval.TotalExtractG, 2),
                "g",
                ogExtractFormula,
                isPartial,
                partialNote
            ),
            CreateExactOrPartialMetric(
                DecimalMath.Round(predictedIntoFermenterMl.Value, 2),
                "ml",
                batchVolumeRecalcFormula,
                isPartial,
                partialNote
            ),
            predictedPostBoilMl.HasValue
                ? CreateExactOrPartialMetric(
                    DecimalMath.Round(predictedPostBoilMl.Value, 2),
                    "ml",
                    batchVolumeRecalcFormula,
                    isPartial,
                    partialNote
                )
                : CalculatedMetricFactory.Unavailable<decimal>(
                    "ml",
                    "Post-boil volume is only reported separately for MashExtraction basis."
                ),
            volumeDeltaMetric,
            ogAtOrigSgMetric,
            ogAtOrigBrixMetric,
            extractEval.ExcludedIds
        );

        return BuildResult(
            isPartial ? CalculationStatus.Partial : CalculationStatus.Success,
            data,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    public CalculationResult<BitternessData> CalculateBitterness(BitternessRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.HopAdditions);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        FormulaMetadata baseIbuFormula =
            request.IbuMethod == IbuMethod.Rager ? ragerIbuFormula : tinsethIbuFormula;
        List<FormulaMetadata> formulas = [baseIbuFormula];
        List<CalculationAssumption> assumptions = [];

        if (!Enum.IsDefined(request.IbuMethod))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.IbuMethod),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported IbuMethod '{request.IbuMethod}'."
                    ),
                    AllowedValues: allowedIbuMethodNames
                )
            );
        }

        if (request.BatchVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.BatchVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"BatchVolumeMl ({request.BatchVolumeMl:0.##} ml) must be greater than 0 ml."
                    ),
                    ClarificationHint: "Provide a positive post-boil / batch volume in ml."
                )
            );
        }

        ValidateHopAdditions(request.HopAdditions, nameof(request), errors);

        bool requiresBoilGravity = false;
        for (int i = 0; i < request.HopAdditions.Count; i++)
        {
            HopAdditionInput candidate = request.HopAdditions[i];
            bool hasBoil = candidate.BoilTime > TimeSpan.Zero;
            bool hasWhirlpool =
                candidate.WhirlpoolTime.HasValue && candidate.WhirlpoolTime.Value > TimeSpan.Zero;
            if (candidate.MassG > 0m && (hasBoil || hasWhirlpool))
            {
                requiresBoilGravity = true;
                break;
            }
        }

        GravityPair? boilGravity = ResolveGravityPair(
            request.BoilGravitySg,
            request.BoilGravityBrix,
            nameof(request.BoilGravitySg),
            nameof(request.BoilGravityBrix),
            requireAboveWater: false,
            DiagnosticCodes.MissingBoilGravity,
            requiresBoilGravity
                ? $"Boil wort gravity (BoilGravitySg or BoilGravityBrix) is required for {request.IbuMethod} IBU calculation and is never defaulted silently."
                : string.Empty,
            requiresBoilGravity
                ? "What is the average wort gravity during the boil (in SG or °Brix)?"
                : string.Empty,
            errors,
            missingInputs,
            formulas
        );

        if (errors.Count > 0)
        {
            return BuildResult<BitternessData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (request.HopAdditions.Count == 0)
        {
            BitternessData zeroHopsData = new(
                CalculatedMetricFactory.Calculated(0.00m, "IBU", baseIbuFormula),
                [],
                []
            );

            return BuildResult(
                CalculationStatus.Success,
                zeroHopsData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        List<HopBitternessContribution> contributions = [];
        List<string> excludedHopIds = [];

        if (!boilGravity.HasValue && requiresBoilGravity)
        {
            for (int i = 0; i < request.HopAdditions.Count; i++)
            {
                HopAdditionInput hop = request.HopAdditions[i];
                string targetId = string.IsNullOrWhiteSpace(hop.Id)
                    ? string.Create(CultureInfo.InvariantCulture, $"HopAdditions[{i}]")
                    : hop.Id;
                string prefix = string.Create(CultureInfo.InvariantCulture, $"HopAdditions[{i}]");

                if (
                    TryAddKnownZeroHopContribution(
                        hop,
                        targetId,
                        prefix,
                        request.IbuMethod,
                        baseIbuFormula,
                        warnings,
                        contributions
                    )
                )
                {
                    continue;
                }

                bool hasWhirlpool =
                    hop.WhirlpoolTime.HasValue && hop.WhirlpoolTime.Value > TimeSpan.Zero;
                if (hop.MassG > 0m && (hop.BoilTime > TimeSpan.Zero || hasWhirlpool))
                {
                    if (!hop.AlphaAcidPercent.HasValue)
                    {
                        missingInputs.Add(CreateMissingHopAlphaDiagnostic(hop, targetId, prefix));
                    }

                    if (!hop.CustomUtilizationMultiplier.HasValue && !hop.HopForm.HasValue)
                    {
                        missingInputs.Add(CreateMissingHopFormDiagnostic(hop, targetId, prefix));
                    }

                    if (hasWhirlpool && !hop.WhirlpoolTemperatureC.HasValue)
                    {
                        missingInputs.Add(
                            CreateMissingWhirlpoolTempDiagnostic(hop, targetId, prefix)
                        );
                    }
                }

                excludedHopIds.Add(targetId);
                contributions.Add(
                    new HopBitternessContribution(
                        targetId,
                        hop.Name,
                        CalculatedMetricFactory.Unavailable<decimal>(
                            "IBU",
                            "BoilGravitySg / BoilGravityBrix was not provided.",
                            baseIbuFormula
                        ),
                        CalculatedMetricFactory.Unavailable<decimal>(
                            "ratio",
                            "BoilGravitySg / BoilGravityBrix was not provided.",
                            baseIbuFormula
                        ),
                        null
                    )
                );
            }

            BitternessData noBoilGravityData = new(
                CalculatedMetricFactory.Unavailable<decimal>(
                    "IBU",
                    "Boil gravity was not provided.",
                    baseIbuFormula
                ),
                contributions,
                excludedHopIds
            );

            return BuildResult(
                CalculationStatus.Unavailable,
                noBoilGravityData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal bignessFactor = 0m;
        decimal ragerGravityDivisor = 1.0m;
        if (boilGravity.HasValue)
        {
            if (request.IbuMethod == IbuMethod.Rager)
            {
                decimal ga =
                    boilGravity.Value.Sg > 1.050m ? (boilGravity.Value.Sg - 1.050m) / 0.2m : 0m;
                ragerGravityDivisor = 1.0m + ga;
            }
            else if (!TryCalculateTinsethBignessFactor(boilGravity.Value.Sg, out bignessFactor))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NumericOverflow,
                        DiagnosticSeverity.Error,
                        nameof(request.BoilGravitySg),
                        "Numeric overflow while computing Tinseth bigness factor from boil gravity."
                    )
                );

                return BuildResult<BitternessData>(
                    CalculationStatus.InvalidInput,
                    null,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }
        }

        decimal totalIbuRaw = 0m;
        int includedCount = 0;

        for (int i = 0; i < request.HopAdditions.Count; i++)
        {
            HopAdditionInput hop = request.HopAdditions[i];
            string targetId = string.IsNullOrWhiteSpace(hop.Id)
                ? string.Create(CultureInfo.InvariantCulture, $"HopAdditions[{i}]")
                : hop.Id;
            string prefix = string.Create(CultureInfo.InvariantCulture, $"HopAdditions[{i}]");

            if (
                TryAddKnownZeroHopContribution(
                    hop,
                    targetId,
                    prefix,
                    request.IbuMethod,
                    baseIbuFormula,
                    warnings,
                    contributions
                )
            )
            {
                includedCount++;
                continue;
            }

            bool hasWhirlpool =
                hop.WhirlpoolTime.HasValue && hop.WhirlpoolTime.Value > TimeSpan.Zero;

            bool missingHopData = false;
            if (!hop.AlphaAcidPercent.HasValue)
            {
                missingHopData = true;
                missingInputs.Add(CreateMissingHopAlphaDiagnostic(hop, targetId, prefix));
            }

            decimal? formMultiplier = ResolveHopFormMultiplier(
                hop,
                targetId,
                prefix,
                missingInputs,
                assumptions
            );
            if (!formMultiplier.HasValue)
            {
                missingHopData = true;
            }

            if (hasWhirlpool && !hop.WhirlpoolTemperatureC.HasValue)
            {
                missingHopData = true;
                missingInputs.Add(CreateMissingWhirlpoolTempDiagnostic(hop, targetId, prefix));
            }

            if (missingHopData)
            {
                excludedHopIds.Add(targetId);
                contributions.Add(
                    new HopBitternessContribution(
                        targetId,
                        hop.Name,
                        CalculatedMetricFactory.Unavailable<decimal>(
                            "IBU",
                            "Missing hop alpha acid %, hop form, or whirlpool temperature.",
                            baseIbuFormula
                        ),
                        CalculatedMetricFactory.Unavailable<decimal>(
                            "ratio",
                            "Missing hop alpha acid %, hop form, or whirlpool temperature.",
                            baseIbuFormula
                        ),
                        formMultiplier
                    )
                );
                continue;
            }

            decimal effectiveMinutes = 0m;
            FormulaMetadata hopFormula = baseIbuFormula;

            if (hop.BoilTime > TimeSpan.Zero)
            {
                effectiveMinutes += hop.BoilTime.Ticks / (decimal)TimeSpan.TicksPerMinute;
            }

            if (hasWhirlpool)
            {
                decimal wpMinutes =
                    hop.WhirlpoolTime!.Value.Ticks / (decimal)TimeSpan.TicksPerMinute;
                decimal wpTempC = hop.WhirlpoolTemperatureC!.Value;

                decimal tempFactor;
                if (wpTempC < minWhirlpoolIsomerizationTempC)
                {
                    tempFactor = 0m;
                    warnings.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.LowWhirlpoolTemperatureWarning,
                            DiagnosticSeverity.Warning,
                            $"{prefix}.{nameof(HopAdditionInput.WhirlpoolTemperatureC)}",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Hop '{hop.Name}' whirlpool temperature ({wpTempC:0.#} °C) is below {minWhirlpoolIsomerizationTempC:0} °C; thermal alpha acid isomerization is treated as negligible (0 IBU)."
                            ),
                            TargetId: targetId
                        )
                    );
                }
                else if (!TryCalculateMalowickiTempFactor(wpTempC, out tempFactor))
                {
                    errors.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.NumericOverflow,
                            DiagnosticSeverity.Error,
                            $"{prefix}.{nameof(HopAdditionInput.WhirlpoolTemperatureC)}",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Numeric overflow computing whirlpool temperature factor for hop '{hop.Name}'."
                            ),
                            TargetId: targetId
                        )
                    );

                    return BuildResult<BitternessData>(
                        CalculationStatus.InvalidInput,
                        null,
                        formulas,
                        assumptions,
                        errors,
                        missingInputs,
                        warnings
                    );
                }

                decimal equivalentWhirlpoolMinutes = wpMinutes * tempFactor;
                effectiveMinutes += equivalentWhirlpoolMinutes;
                hopFormula = whirlpoolIbuFormula;
                AddFormulaIfMissing(formulas, whirlpoolIbuFormula);
                assumptions.Add(
                    new CalculationAssumption(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"WhirlpoolTempFactor[{targetId}]"
                        ),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{tempFactor:0.####} at {wpTempC:0.#} °C over {wpMinutes:0.##} min (equivalent {equivalentWhirlpoolMinutes:0.##} boil min, Malowicki Arrhenius)"
                        ),
                        AssumptionSource.Derived
                    )
                );
            }

            decimal utilization;
            if (request.IbuMethod == IbuMethod.Rager)
            {
                if (!TryCalculateRagerBaseUtilization(effectiveMinutes, out decimal ragerBaseUtil))
                {
                    errors.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.NumericOverflow,
                            DiagnosticSeverity.Error,
                            $"{prefix}.{nameof(HopAdditionInput.BoilTime)}",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Numeric overflow while computing Rager utilization for hop '{hop.Name}'."
                            ),
                            TargetId: targetId
                        )
                    );

                    return BuildResult<BitternessData>(
                        CalculationStatus.InvalidInput,
                        null,
                        formulas,
                        assumptions,
                        errors,
                        missingInputs,
                        warnings
                    );
                }

                utilization = (ragerBaseUtil * formMultiplier!.Value) / ragerGravityDivisor;
            }
            else
            {
                if (
                    !TryCalculateTinsethBoilTimeFactor(
                        effectiveMinutes,
                        out decimal effectiveTimeFactor
                    )
                )
                {
                    errors.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.NumericOverflow,
                            DiagnosticSeverity.Error,
                            $"{prefix}.{nameof(HopAdditionInput.BoilTime)}",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Numeric overflow while computing Tinseth time factor for hop '{hop.Name}'."
                            ),
                            TargetId: targetId
                        )
                    );

                    return BuildResult<BitternessData>(
                        CalculationStatus.InvalidInput,
                        null,
                        formulas,
                        assumptions,
                        errors,
                        missingInputs,
                        warnings
                    );
                }

                utilization = bignessFactor * effectiveTimeFactor * formMultiplier!.Value;
            }
            decimal hopIbu =
                utilization
                * (hop.MassG * hop.AlphaAcidPercent!.Value * 10000m)
                / request.BatchVolumeMl;

            totalIbuRaw += hopIbu;
            includedCount++;

            contributions.Add(
                new HopBitternessContribution(
                    targetId,
                    hop.Name,
                    CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(hopIbu, 2),
                        "IBU",
                        hopFormula
                    ),
                    CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(utilization, 5),
                        "ratio",
                        hopFormula
                    ),
                    formMultiplier.Value
                )
            );
        }

        if (includedCount == 0)
        {
            BitternessData unavailableData = new(
                CalculatedMetricFactory.Unavailable<decimal>(
                    "IBU",
                    "No hop additions had complete alpha acid and hop form inputs.",
                    baseIbuFormula
                ),
                contributions,
                excludedHopIds
            );

            return BuildResult(
                CalculationStatus.Unavailable,
                unavailableData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        bool isPartial = excludedHopIds.Count > 0;
        string? partialNote = isPartial
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Partial IBU: excluded {excludedHopIds.Count} hop addition(s) with missing AlphaAcidPercent or HopForm ({string.Join(", ", excludedHopIds)})."
            )
            : null;

        BitternessData data = new(
            CreateExactOrPartialMetric(
                DecimalMath.Round(totalIbuRaw, 2),
                "IBU",
                baseIbuFormula,
                isPartial,
                partialNote
            ),
            contributions,
            excludedHopIds
        );

        return BuildResult(
            isPartial ? CalculationStatus.Partial : CalculationStatus.Success,
            data,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    private static bool TryAddKnownZeroHopContribution(
        HopAdditionInput hop,
        string targetId,
        string prefix,
        IbuMethod ibuMethod,
        FormulaMetadata baseIbuFormula,
        List<CalculationDiagnostic> warnings,
        List<HopBitternessContribution> contributions
    )
    {
        if (hop.MassG == 0m)
        {
            contributions.Add(
                new HopBitternessContribution(
                    targetId,
                    hop.Name,
                    CalculatedMetricFactory.Calculated(0.00m, "IBU", baseIbuFormula),
                    CalculatedMetricFactory.Calculated(0.00000m, "ratio", baseIbuFormula),
                    null
                )
            );
            return true;
        }

        bool hasWhirlpool = hop.WhirlpoolTime.HasValue && hop.WhirlpoolTime.Value > TimeSpan.Zero;
        if (hop.BoilTime == TimeSpan.Zero && !hasWhirlpool)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.FlameoutHopNotModeledWarning,
                    DiagnosticSeverity.Warning,
                    $"{prefix}.{nameof(HopAdditionInput.BoilTime)}",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Hop '{hop.Name}' has BoilTime = 0 s and no WhirlpoolTime; standard {ibuMethod} assigns 0 IBU."
                    ),
                    TargetId: targetId
                )
            );

            contributions.Add(
                new HopBitternessContribution(
                    targetId,
                    hop.Name,
                    CalculatedMetricFactory.Calculated(0.00m, "IBU", baseIbuFormula),
                    CalculatedMetricFactory.Calculated(0.00000m, "ratio", baseIbuFormula),
                    null
                )
            );
            return true;
        }

        return false;
    }

    public CalculationResult<ColorData> CalculateColor(ColorRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Fermentables);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [moreyColorFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.BatchVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.BatchVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"BatchVolumeMl ({request.BatchVolumeMl:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        if (request.Fermentables.Count == 0)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.EmptyCollection,
                    DiagnosticSeverity.Error,
                    nameof(request.Fermentables),
                    "At least one fermentable is required to calculate beer color."
                )
            );
        }

        for (int i = 0; i < request.Fermentables.Count; i++)
        {
            FermentableInput item = request.Fermentables[i];
            if (item is null)
            {
                throw new ArgumentNullException(
                    nameof(request),
                    $"Fermentables[{i}] cannot be null."
                );
            }

            string targetId = string.IsNullOrWhiteSpace(item.Id)
                ? string.Create(CultureInfo.InvariantCulture, $"Fermentables[{i}]")
                : item.Id;
            string prefix = string.Create(CultureInfo.InvariantCulture, $"Fermentables[{i}]");

            if (item.MassG < 0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeMass,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(FermentableInput.MassG)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Fermentable '{item.Name}' has negative mass ({item.MassG:0.##} g)."
                        ),
                        TargetId: targetId
                    )
                );
            }

            if (
                item.ColorEbc.HasValue
                && (item.ColorEbc.Value < 0m || item.ColorEbc.Value > maxColorEbcAllowed)
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangePercentage,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(FermentableInput.ColorEbc)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Fermentable '{item.Name}' ColorEbc ({item.ColorEbc.Value:0.##} EBC) must be between 0 and {maxColorEbcAllowed:0.#} EBC."
                        ),
                        TargetId: targetId
                    )
                );
            }
        }

        if (errors.Count > 0)
        {
            return BuildResult<ColorData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal volumeUsGallons = request.BatchVolumeMl / mlPerUsGallon;
        decimal totalMcu = 0m;
        int includedCount = 0;
        List<string> excludedIds = [];

        for (int i = 0; i < request.Fermentables.Count; i++)
        {
            FermentableInput item = request.Fermentables[i];
            string targetId = string.IsNullOrWhiteSpace(item.Id)
                ? string.Create(CultureInfo.InvariantCulture, $"Fermentables[{i}]")
                : item.Id;
            string prefix = string.Create(CultureInfo.InvariantCulture, $"Fermentables[{i}]");

            if (item.MassG == 0m)
            {
                includedCount++;
                continue;
            }

            if (!item.ColorEbc.HasValue)
            {
                excludedIds.Add(targetId);
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingFermentableColor,
                        DiagnosticSeverity.MissingInput,
                        $"{prefix}.{nameof(FermentableInput.ColorEbc)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"ColorEbc is missing for fermentable '{item.Name}' ({targetId}) and is never defaulted to 0."
                        ),
                        TargetId: targetId,
                        ClarificationHint: "Provide the malt/fermentable color in EBC (e.g., Pilsner ~3.5 EBC, Munich ~15 EBC, Roasted Barley ~1200 EBC).",
                        RecommendedQuestion: string.Create(
                            CultureInfo.InvariantCulture,
                            $"What is the color in EBC of '{item.Name}'?"
                        )
                    )
                );
                continue;
            }

            decimal massLb = item.MassG / gramsPerPound;
            decimal lovibondApprox = item.ColorEbc.Value / ebcPerSrm;
            totalMcu += (massLb * lovibondApprox) / volumeUsGallons;
            includedCount++;
        }

        if (includedCount == 0)
        {
            ColorData unavailableData = new(
                CalculatedMetricFactory.Unavailable<decimal>(
                    "MCU",
                    "No fermentables had ColorEbc specified.",
                    moreyColorFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "SRM",
                    "No fermentables had ColorEbc specified.",
                    moreyColorFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "EBC",
                    "No fermentables had ColorEbc specified.",
                    moreyColorFormula
                ),
                excludedIds
            );

            return BuildResult(
                CalculationStatus.Unavailable,
                unavailableData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal srmRaw;
        if (totalMcu == 0m)
        {
            srmRaw = 0m;
        }
        else
        {
            if (!DecimalMath.TryPow(totalMcu, moreyExponent, out decimal mcuPow))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NumericOverflow,
                        DiagnosticSeverity.Error,
                        nameof(request.Fermentables),
                        "Numeric overflow while calculating Morey SRM color."
                    )
                );

                return BuildResult<ColorData>(
                    CalculationStatus.InvalidInput,
                    null,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }

            srmRaw = moreyCoefficient * mcuPow;
        }

        decimal ebcRaw = srmRaw * ebcPerSrm;

        if (srmRaw > moreyUpperSrmWarning)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MoreyUpperRangeWarning,
                    DiagnosticSeverity.Warning,
                    nameof(ColorData.Ebc),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Calculated color ({srmRaw:0.##} SRM / {ebcRaw:0.##} EBC) exceeds Morey's upper calibrated range ({moreyUpperSrmWarning:0.#} SRM / {moreyUpperSrmWarning * ebcPerSrm:0.#} EBC); very dark beers are visually opaque."
                    )
                )
            );
        }

        bool isPartial = excludedIds.Count > 0;
        string? partialNote = isPartial
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Partial color: excluded {excludedIds.Count} fermentable(s) with missing ColorEbc ({string.Join(", ", excludedIds)})."
            )
            : null;

        ColorData data = new(
            CreateExactOrPartialMetric(
                DecimalMath.Round(totalMcu, 4),
                "MCU",
                moreyColorFormula,
                isPartial,
                partialNote
            ),
            CreateExactOrPartialMetric(
                DecimalMath.Round(srmRaw, 2),
                "SRM",
                moreyColorFormula,
                isPartial,
                partialNote
            ),
            CreateExactOrPartialMetric(
                DecimalMath.Round(ebcRaw, 2),
                "EBC",
                moreyColorFormula,
                isPartial,
                partialNote
            ),
            excludedIds
        );

        return BuildResult(
            isPartial ? CalculationStatus.Partial : CalculationStatus.Success,
            data,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    public CalculationResult<FermentationAndAlcoholData> CalculateFermentationAndAlcohol(
        FermentationAndAlcoholRequest request
    ) => this.CalculateFermentationAndAlcoholCore(request, ogIsCalculated: false);

    private CalculationResult<FermentationAndAlcoholData> CalculateFermentationAndAlcoholCore(
        FermentationAndAlcoholRequest request,
        bool ogIsCalculated
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [];
        List<CalculationAssumption> assumptions = [];

        ValidateYeastApparentAttenuation(request.YeastApparentAttenuationPercent, errors);

        GravityPair? og = ResolveGravityPair(
            request.OriginalGravitySg,
            request.OriginalGravityBrix,
            nameof(request.OriginalGravitySg),
            nameof(request.OriginalGravityBrix),
            requireAboveWater: true,
            DiagnosticCodes.MissingOriginalGravity,
            "Original Gravity (OriginalGravitySg or OriginalGravityBrix) is required for FG prediction and ABV calculation.",
            "What was the Original Gravity (SG or °Brix) of the wort?",
            errors,
            missingInputs,
            formulas
        );

        GravityPair? measuredFg = null;
        if (request.MeasuredFinalGravitySg.HasValue || request.MeasuredFinalGravityBrix.HasValue)
        {
            measuredFg = ResolveGravityPair(
                request.MeasuredFinalGravitySg,
                request.MeasuredFinalGravityBrix,
                nameof(request.MeasuredFinalGravitySg),
                nameof(request.MeasuredFinalGravityBrix),
                requireAboveWater: false,
                DiagnosticCodes.MissingFinalGravity,
                string.Empty,
                string.Empty,
                errors,
                missingInputs,
                formulas
            );
        }

        if (og.HasValue && measuredFg.HasValue && measuredFg.Value.Sg > og.Value.Sg)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.FinalGravityExceedsOriginalGravity,
                    DiagnosticSeverity.Error,
                    nameof(request.MeasuredFinalGravitySg),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Measured Final Gravity ({measuredFg.Value.Sg:0.00000} SG) exceeds Original Gravity ({og.Value.Sg:0.00000} SG)."
                    ),
                    ClarificationHint: "Check that OG and FG values are not swapped and that refractometer readings were corrected for alcohol.",
                    RecommendedQuestion: "Your Final Gravity is higher than your Original Gravity—could you verify both readings?"
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<FermentationAndAlcoholData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        bool hasAttenuation = request.YeastApparentAttenuationPercent.HasValue;

        if (!og.HasValue)
        {
            if (!measuredFg.HasValue && !hasAttenuation)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingFinalGravity,
                        DiagnosticSeverity.MissingInput,
                        nameof(request.MeasuredFinalGravitySg),
                        "Provide MeasuredFinalGravitySg/Brix (for actual ABV) or YeastApparentAttenuationPercent (for predicted FG and ABV).",
                        RecommendedQuestion: "Do you have a measured Final Gravity or the yeast's expected attenuation %?"
                    )
                );
            }

            return BuildResult<FermentationAndAlcoholData>(
                CalculationStatus.Unavailable,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal ogSg = og.Value.Sg;
        decimal ogBrix = og.Value.Brix;
        decimal ogPlato = og.Value.Plato;

        CalculatedMetric<decimal> ogSgMetric = CalculatedMetricFactory.Calculated(
            DecimalMath.Round(ogSg, 5),
            "SG"
        );
        CalculatedMetric<decimal> ogBrixMetric = CalculatedMetricFactory.Calculated(
            DecimalMath.Round(ogBrix, 3),
            "°Brix"
        );
        CalculatedMetric<decimal> ogPlatoMetric = CalculatedMetricFactory.Calculated(
            DecimalMath.Round(ogPlato, 3),
            "°Plato"
        );

        if (!measuredFg.HasValue && !hasAttenuation)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingYeastAttenuation,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.YeastApparentAttenuationPercent),
                    "Neither MeasuredFinalGravity nor YeastApparentAttenuationPercent was provided; FG and ABV cannot be computed without one of them.",
                    ClarificationHint: "Ask for either the measured Final Gravity (hydrometer/corrected refractometer) or the yeast strain's apparent attenuation %.",
                    RecommendedQuestion: "What is your measured Final Gravity, or what apparent attenuation (%) does your yeast strain have?"
                )
            );

            FermentationAndAlcoholData ogOnlyData = new(
                ogSgMetric,
                ogBrixMetric,
                ogPlatoMetric,
                CalculatedMetricFactory.Unavailable<decimal>(
                    "SG",
                    "YeastApparentAttenuationPercent was not provided."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "°Brix",
                    "YeastApparentAttenuationPercent was not provided."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "°Plato",
                    "YeastApparentAttenuationPercent was not provided."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "SG",
                    "MeasuredFinalGravity was not provided."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "°Brix",
                    "MeasuredFinalGravity was not provided."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "°Plato",
                    "MeasuredFinalGravity was not provided."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "%",
                    "Missing measured FG or yeast attenuation."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "°Plato",
                    "Missing measured FG or yeast attenuation."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "%",
                    "Missing measured FG or yeast attenuation."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "%",
                    "Missing measured FG or yeast attenuation."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "%",
                    "Missing measured FG or yeast attenuation."
                ),
                false,
                CalculatedMetricFactory.Unavailable<decimal>(
                    "kcal/100ml",
                    "Missing measured FG or yeast attenuation.",
                    asbcCaloriesFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "kcal/500ml",
                    "Missing measured FG or yeast attenuation.",
                    asbcCaloriesFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "g/100ml",
                    "Missing measured FG or yeast attenuation.",
                    asbcCaloriesFormula
                )
            );

            return BuildResult(
                CalculationStatus.Partial,
                ogOnlyData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        // Predicted FG (if yeast attenuation provided)
        decimal? predFgSg = null;
        decimal? predFgBrix = null;
        decimal? predFgPlato = null;

        if (hasAttenuation)
        {
            formulas.Add(yeastFgPredictionFormula);
            decimal yeastAa = request.YeastApparentAttenuationPercent!.Value;
            predFgPlato = ogPlato * (1m - (yeastAa / 100m));
            predFgSg = GravityMath.ExtractToSg(predFgPlato.Value);
            predFgBrix = GravityMath.SgToBrix(predFgSg.Value);

            if (!formulas.Contains(GravityMath.PlatoToSgFormula))
            {
                formulas.Add(GravityMath.PlatoToSgFormula);
            }

            if (!formulas.Contains(GravityMath.SgToBrixFormula))
            {
                formulas.Add(GravityMath.SgToBrixFormula);
            }

            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.YeastApparentAttenuationPercent),
                    string.Create(CultureInfo.InvariantCulture, $"{yeastAa:0.##}%"),
                    AssumptionSource.ExplicitInput
                )
            );
        }

        bool isFromMeasuredFg = measuredFg.HasValue;
        decimal alcoholFgSg = isFromMeasuredFg ? measuredFg!.Value.Sg : predFgSg!.Value;
        decimal alcoholFgPlato = isFromMeasuredFg ? measuredFg!.Value.Plato : predFgPlato!.Value;

        decimal apparentAttenuationPct =
            ogPlato > 0m ? ((ogPlato - alcoholFgPlato) / ogPlato) * 100m : 0m;

        decimal realExtractPlato = GravityMath.CalculateRealExtractPlato(ogPlato, alcoholFgPlato);
        decimal realAttenuationPct =
            ogPlato > 0m ? ((ogPlato - realExtractPlato) / ogPlato) * 100m : 0m;

        decimal abwRaw = GravityMath.CalculateAbwPercent(ogPlato, realExtractPlato);
        decimal abwPct = abwRaw < 0m ? 0m : abwRaw;
        decimal abvPct = GravityMath.CalculateAbvPercent(abwPct, alcoholFgSg);

        decimal nonAshRealExtract = realExtractPlato > 0.1m ? realExtractPlato - 0.1m : 0m;
        decimal caloriesPer100G = (6.9m * abwPct) + (4.0m * nonAshRealExtract);
        decimal caloriesPer100Ml = caloriesPer100G * alcoholFgSg;
        decimal caloriesPer500Ml = caloriesPer100Ml * 5.0m;
        decimal carbsGPer100Ml = nonAshRealExtract * alcoholFgSg;

        formulas.Add(GravityMath.BallingAbvFormula);
        formulas.Add(asbcCaloriesFormula);
        string ogLabel = ogIsCalculated ? "calculated OG" : "provided OG";
        assumptions.Add(
            new CalculationAssumption(
                "AbvBasis",
                isFromMeasuredFg
                    ? $"Calculated from {ogLabel} and measured FG (ASBC Beer-6 / Balling)."
                    : $"Forecasted from {ogLabel} and predicted FG derived from YeastApparentAttenuationPercent.",
                isFromMeasuredFg && !ogIsCalculated
                    ? AssumptionSource.ExplicitInput
                    : AssumptionSource.Derived
            )
        );

        FermentationAndAlcoholData data = new(
            ogSgMetric,
            ogBrixMetric,
            ogPlatoMetric,
            predFgSg.HasValue
                ? CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(predFgSg.Value, 5),
                    "SG",
                    yeastFgPredictionFormula
                )
                : CalculatedMetricFactory.Unavailable<decimal>(
                    "SG",
                    "YeastApparentAttenuationPercent was not provided."
                ),
            predFgBrix.HasValue
                ? CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(predFgBrix.Value, 3),
                    "°Brix",
                    yeastFgPredictionFormula
                )
                : CalculatedMetricFactory.Unavailable<decimal>(
                    "°Brix",
                    "YeastApparentAttenuationPercent was not provided."
                ),
            predFgPlato.HasValue
                ? CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(predFgPlato.Value, 3),
                    "°Plato",
                    yeastFgPredictionFormula
                )
                : CalculatedMetricFactory.Unavailable<decimal>(
                    "°Plato",
                    "YeastApparentAttenuationPercent was not provided."
                ),
            measuredFg.HasValue
                ? CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(measuredFg.Value.Sg, 5),
                    "SG"
                )
                : CalculatedMetricFactory.Unavailable<decimal>(
                    "SG",
                    "MeasuredFinalGravity was not provided."
                ),
            measuredFg.HasValue
                ? CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(measuredFg.Value.Brix, 3),
                    "°Brix"
                )
                : CalculatedMetricFactory.Unavailable<decimal>(
                    "°Brix",
                    "MeasuredFinalGravity was not provided."
                ),
            measuredFg.HasValue
                ? CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(measuredFg.Value.Plato, 3),
                    "°Plato"
                )
                : CalculatedMetricFactory.Unavailable<decimal>(
                    "°Plato",
                    "MeasuredFinalGravity was not provided."
                ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(apparentAttenuationPct, 2),
                "%",
                GravityMath.BallingAbvFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(realExtractPlato, 3),
                "°Plato",
                GravityMath.BallingAbvFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(realAttenuationPct, 2),
                "%",
                GravityMath.BallingAbvFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(abwPct, 2),
                "%",
                GravityMath.BallingAbvFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(abvPct, 2),
                "%",
                GravityMath.BallingAbvFormula
            ),
            isFromMeasuredFg,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(caloriesPer100Ml, 2),
                "kcal/100ml",
                asbcCaloriesFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(caloriesPer500Ml, 1),
                "kcal/500ml",
                asbcCaloriesFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(carbsGPer100Ml, 2),
                "g/100ml",
                asbcCaloriesFormula
            )
        );

        return BuildResult(
            CalculationStatus.Success,
            data,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    public CalculationResult<HopSubstitutionData> SubstituteHop(HopSubstitutionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [hopSubstitutionFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.OriginalMassG < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeMass,
                    DiagnosticSeverity.Error,
                    nameof(request.OriginalMassG),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"OriginalMassG ({request.OriginalMassG:0.##} g) cannot be negative."
                    )
                )
            );
        }

        if (!request.OriginalAlphaAcidPercent.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingHopAlphaAcid,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.OriginalAlphaAcidPercent),
                    "OriginalAlphaAcidPercent is required to substitute a hop by IBU.",
                    ClarificationHint: "Ask for the alpha acid % of the original recipe hop.",
                    RecommendedQuestion: "What is the alpha acid (%) of the original hop in the recipe?"
                )
            );
        }
        else if (
            request.OriginalAlphaAcidPercent.Value <= 0m
            || request.OriginalAlphaAcidPercent.Value > 100m
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.OriginalAlphaAcidPercent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"OriginalAlphaAcidPercent ({request.OriginalAlphaAcidPercent.Value:0.##}%) must be > 0% and <= 100%."
                    )
                )
            );
        }

        if (!request.ReplacementAlphaAcidPercent.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingHopAlphaAcid,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.ReplacementAlphaAcidPercent),
                    "ReplacementAlphaAcidPercent is required to substitute a hop by IBU.",
                    ClarificationHint: "Ask for the alpha acid % printed on the replacement hop package.",
                    RecommendedQuestion: "What is the alpha acid (%) of the replacement hop you have?"
                )
            );
        }
        else if (
            request.ReplacementAlphaAcidPercent.Value <= 0m
            || request.ReplacementAlphaAcidPercent.Value > 100m
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.ReplacementAlphaAcidPercent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"ReplacementAlphaAcidPercent ({request.ReplacementAlphaAcidPercent.Value:0.##}%) must be > 0% and <= 100%."
                    )
                )
            );
        }

        if (request.OriginalBoilTime.HasValue && request.OriginalBoilTime.Value < TimeSpan.Zero)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeTime,
                    DiagnosticSeverity.Error,
                    nameof(request.OriginalBoilTime),
                    "OriginalBoilTime cannot be negative."
                )
            );
        }

        if (
            request.ReplacementBoilTime.HasValue
            && request.ReplacementBoilTime.Value < TimeSpan.Zero
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeTime,
                    DiagnosticSeverity.Error,
                    nameof(request.ReplacementBoilTime),
                    "ReplacementBoilTime cannot be negative."
                )
            );
        }

        if (request.OriginalBoilTime.HasValue ^ request.ReplacementBoilTime.HasValue)
        {
            string missingField = request.OriginalBoilTime.HasValue
                ? nameof(request.ReplacementBoilTime)
                : nameof(request.OriginalBoilTime);
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingBoilTime,
                    DiagnosticSeverity.MissingInput,
                    missingField,
                    "When specifying boil time for one hop in a substitution, provide boil time for both original and replacement hops.",
                    RecommendedQuestion: "What boil time (in minutes) will you use for both the original and replacement hop?"
                )
            );
        }

        if (request.OriginalHopForm.HasValue && !Enum.IsDefined(request.OriginalHopForm.Value))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.OriginalHopForm),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported OriginalHopForm '{request.OriginalHopForm.Value}'."
                    ),
                    AllowedValues: allowedHopFormNames
                )
            );
        }

        if (
            request.ReplacementHopForm.HasValue && !Enum.IsDefined(request.ReplacementHopForm.Value)
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.ReplacementHopForm),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported ReplacementHopForm '{request.ReplacementHopForm.Value}'."
                    ),
                    AllowedValues: allowedHopFormNames
                )
            );
        }

        if (
            request.OriginalCustomUtilizationMultiplier.HasValue
            && (
                request.OriginalCustomUtilizationMultiplier.Value <= 0m
                || request.OriginalCustomUtilizationMultiplier.Value > maxUtilizationMultiplier
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.OriginalCustomUtilizationMultiplier),
                    "OriginalCustomUtilizationMultiplier must be > 0 and <= 3.0."
                )
            );
        }

        if (
            request.ReplacementCustomUtilizationMultiplier.HasValue
            && (
                request.ReplacementCustomUtilizationMultiplier.Value <= 0m
                || request.ReplacementCustomUtilizationMultiplier.Value > maxUtilizationMultiplier
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.ReplacementCustomUtilizationMultiplier),
                    "ReplacementCustomUtilizationMultiplier must be > 0 and <= 3.0."
                )
            );
        }

        if (request.BatchVolumeMl.HasValue && request.BatchVolumeMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.BatchVolumeMl),
                    "BatchVolumeMl must be greater than 0 ml."
                )
            );
        }

        if (
            request.BoilGravitySg.HasValue
            && (
                request.BoilGravitySg.Value < minSgAllowed
                || request.BoilGravitySg.Value > maxSgAllowed
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeGravity,
                    DiagnosticSeverity.Error,
                    nameof(request.BoilGravitySg),
                    "BoilGravitySg is outside the allowed range (0.980–1.250 SG)."
                )
            );
        }

        bool origFormKnown =
            request.OriginalHopForm.HasValue
            || request.OriginalCustomUtilizationMultiplier.HasValue;
        bool replFormKnown =
            request.ReplacementHopForm.HasValue
            || request.ReplacementCustomUtilizationMultiplier.HasValue;
        if (origFormKnown ^ replFormKnown)
        {
            string missingField = origFormKnown
                ? nameof(request.ReplacementHopForm)
                : nameof(request.OriginalHopForm);
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingHopForm,
                    DiagnosticSeverity.MissingInput,
                    missingField,
                    "Hop form was provided for only one side of the substitution; specify both forms to avoid silently mixing Pellet and WholeLeaf utilization.",
                    AllowedValues: allowedHopFormNames,
                    RecommendedQuestion: "What hop form (WholeLeaf, Plug, or Pellet) are both the original and replacement hops?"
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<HopSubstitutionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (missingInputs.Count > 0)
        {
            HopSubstitutionData unavailableData = new(
                request.OriginalMassG,
                CalculatedMetricFactory.Unavailable<decimal>(
                    "g",
                    "Missing required hop substitution inputs.",
                    hopSubstitutionFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ratio",
                    "Missing required hop substitution inputs.",
                    hopSubstitutionFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "IBU",
                    "Missing required hop substitution inputs.",
                    tinsethIbuFormula
                )
            );

            return BuildResult(
                CalculationStatus.Unavailable,
                unavailableData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal origFormMult = 1.00m;
        decimal replFormMult = 1.00m;
        if (origFormKnown && replFormKnown)
        {
            origFormMult =
                request.OriginalCustomUtilizationMultiplier
                ?? GetDefaultFormMultiplier(request.OriginalHopForm!.Value);
            replFormMult =
                request.ReplacementCustomUtilizationMultiplier
                ?? GetDefaultFormMultiplier(request.ReplacementHopForm!.Value);

            assumptions.Add(
                new CalculationAssumption(
                    "HopFormMultipliers",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Original={origFormMult:0.##}, Replacement={replFormMult:0.##}"
                    ),
                    (
                        request.OriginalCustomUtilizationMultiplier.HasValue
                        || request.ReplacementCustomUtilizationMultiplier.HasValue
                    )
                        ? AssumptionSource.ExplicitInput
                        : AssumptionSource.PolicyDefault
                )
            );
        }
        else
        {
            assumptions.Add(
                new CalculationAssumption(
                    "HopFormMultipliers",
                    "Hop form omitted for both hops; assumed identical form (multiplier cancels out).",
                    AssumptionSource.Derived
                )
            );
        }

        decimal timeFactorRatio = 1.0m;
        decimal? origTimeFactor = null;

        if (request.OriginalBoilTime.HasValue && request.ReplacementBoilTime.HasValue)
        {
            if (request.OriginalBoilTime.Value == request.ReplacementBoilTime.Value)
            {
                if (request.OriginalBoilTime.Value > TimeSpan.Zero)
                {
                    decimal sameMinutes =
                        request.OriginalBoilTime.Value.Ticks / (decimal)TimeSpan.TicksPerMinute;
                    if (TryCalculateTinsethBoilTimeFactor(sameMinutes, out decimal tf))
                    {
                        origTimeFactor = tf;
                    }
                }
                else
                {
                    origTimeFactor = 0m;
                }

                assumptions.Add(
                    new CalculationAssumption(
                        "BoilTimeRatio",
                        "Identical boil times; Tinseth time utilization factor cancels out.",
                        AssumptionSource.ExplicitInput
                    )
                );
            }
            else
            {
                if (
                    request.ReplacementBoilTime.Value == TimeSpan.Zero
                    && request.OriginalBoilTime.Value > TimeSpan.Zero
                )
                {
                    errors.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.ZeroUtilizationHopSubstitution,
                            DiagnosticSeverity.Error,
                            nameof(request.ReplacementBoilTime),
                            "Cannot preserve positive boil IBU with a 0-minute replacement boil time (Tinseth utilization is 0 at 0 min).",
                            ClarificationHint: "Provide a positive ReplacementBoilTime in minutes."
                        )
                    );

                    return BuildResult<HopSubstitutionData>(
                        CalculationStatus.InvalidInput,
                        null,
                        formulas,
                        assumptions,
                        errors,
                        missingInputs,
                        warnings
                    );
                }

                decimal origMinutes =
                    request.OriginalBoilTime.Value.Ticks / (decimal)TimeSpan.TicksPerMinute;
                decimal replMinutes =
                    request.ReplacementBoilTime.Value.Ticks / (decimal)TimeSpan.TicksPerMinute;
                if (
                    !TryCalculateTinsethBoilTimeFactor(origMinutes, out decimal origTf)
                    || !TryCalculateTinsethBoilTimeFactor(replMinutes, out decimal replTf)
                    || replTf <= 0m
                )
                {
                    errors.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.NumericOverflow,
                            DiagnosticSeverity.Error,
                            nameof(request.ReplacementBoilTime),
                            "Failed to compute Tinseth boil-time utilization ratio for hop substitution."
                        )
                    );

                    return BuildResult<HopSubstitutionData>(
                        CalculationStatus.InvalidInput,
                        null,
                        formulas,
                        assumptions,
                        errors,
                        missingInputs,
                        warnings
                    );
                }

                origTimeFactor = origTf;
                timeFactorRatio = origTf / replTf;
                formulas.Add(tinsethIbuFormula);
            }
        }
        else
        {
            assumptions.Add(
                new CalculationAssumption(
                    "BoilTimeRatio",
                    "Boil times omitted for both hops; assumed identical boil duration (utilization factor cancels out).",
                    AssumptionSource.Derived
                )
            );
        }

        decimal aaRatio =
            request.OriginalAlphaAcidPercent!.Value / request.ReplacementAlphaAcidPercent!.Value;
        decimal formRatio = origFormMult / replFormMult;
        decimal massRatio = aaRatio * formRatio * timeFactorRatio;
        decimal replacementMassG = request.OriginalMassG * massRatio;

        CalculatedMetric<decimal> targetIbuMetric;
        if (
            request.BatchVolumeMl.HasValue
            && request.BoilGravitySg.HasValue
            && origTimeFactor.HasValue
            && origFormKnown
            && TryCalculateTinsethBignessFactor(request.BoilGravitySg.Value, out decimal bigness)
        )
        {
            if (!formulas.Contains(tinsethIbuFormula))
            {
                formulas.Add(tinsethIbuFormula);
            }

            decimal targetIbu =
                bigness
                * origTimeFactor.Value
                * origFormMult
                * (request.OriginalMassG * request.OriginalAlphaAcidPercent.Value * 10000m)
                / request.BatchVolumeMl.Value;
            targetIbuMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(targetIbu, 2),
                "IBU",
                tinsethIbuFormula
            );
        }
        else
        {
            targetIbuMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "IBU",
                "BatchVolumeMl, BoilGravitySg, BoilTime, and HopForm are all required to report absolute TargetIbu."
            );
        }

        HopSubstitutionData data = new(
            request.OriginalMassG,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(replacementMassG, 2),
                "g",
                hopSubstitutionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(massRatio, 4),
                "ratio",
                hopSubstitutionFormula
            ),
            targetIbuMetric
        );

        return BuildResult(
            CalculationStatus.Success,
            data,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    public CalculationResult<FermentableSubstitutionData> SubstituteFermentable(
        FermentableSubstitutionRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [fermentableSubstitutionFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.OriginalMassG < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeMass,
                    DiagnosticSeverity.Error,
                    nameof(request.OriginalMassG),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"OriginalMassG ({request.OriginalMassG:0.##} g) cannot be negative."
                    )
                )
            );
        }

        ValidateSubstitutionExtractSide(
            request.OriginalExtractPercent,
            request.OriginalExtractBasis,
            request.OriginalMoisturePercent,
            nameof(request.OriginalExtractPercent),
            nameof(request.OriginalExtractBasis),
            nameof(request.OriginalMoisturePercent),
            "original fermentable",
            errors,
            missingInputs
        );

        ValidateSubstitutionExtractSide(
            request.ReplacementExtractPercent,
            request.ReplacementExtractBasis,
            request.ReplacementMoisturePercent,
            nameof(request.ReplacementExtractPercent),
            nameof(request.ReplacementExtractBasis),
            nameof(request.ReplacementMoisturePercent),
            "replacement fermentable",
            errors,
            missingInputs
        );

        if (
            request.EfficiencyPercent.HasValue
            && (request.EfficiencyPercent.Value <= 0m || request.EfficiencyPercent.Value > 100m)
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.EfficiencyPercent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"EfficiencyPercent ({request.EfficiencyPercent.Value:0.##}%) must be > 0% and <= 100%."
                    )
                )
            );
        }

        bool needsEfficiency =
            request.OriginalAffectedByMashEfficiency != request.ReplacementAffectedByMashEfficiency;
        if (needsEfficiency && !request.EfficiencyPercent.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingEfficiency,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.EfficiencyPercent),
                    "EfficiencyPercent is required when substituting between a mashed grain and a direct-addition extract/sugar.",
                    ClarificationHint: "Ask for the brewer's mash/brewhouse efficiency percentage.",
                    RecommendedQuestion: "What efficiency (%) should be used to convert between mashed malt and direct sugar/extract?"
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<FermentableSubstitutionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (missingInputs.Count > 0)
        {
            FermentableSubstitutionData unavailableData = new(
                request.OriginalMassG,
                CalculatedMetricFactory.Unavailable<decimal>(
                    "g",
                    "Missing fermentable extract, basis, moisture, or efficiency inputs.",
                    fermentableSubstitutionFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ratio",
                    "Missing fermentable extract, basis, moisture, or efficiency inputs.",
                    fermentableSubstitutionFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "g",
                    "Missing fermentable extract, basis, moisture, or efficiency inputs.",
                    fermentableSubstitutionFormula
                )
            );

            return BuildResult(
                CalculationStatus.Unavailable,
                unavailableData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal origAsIsFraction = ComputeAsIsExtractFraction(
            request.OriginalExtractPercent!.Value,
            request.OriginalExtractBasis!.Value,
            request.OriginalMoisturePercent
        );

        decimal replAsIsFraction = ComputeAsIsExtractFraction(
            request.ReplacementExtractPercent!.Value,
            request.ReplacementExtractBasis!.Value,
            request.ReplacementMoisturePercent
        );

        if (replAsIsFraction <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.ReplacementExtractPercent),
                    "Effective as-is extract of the replacement fermentable must be greater than 0%."
                )
            );

            return BuildResult<FermentableSubstitutionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal origFactor =
            request.OriginalAffectedByMashEfficiency && request.EfficiencyPercent.HasValue
                ? request.EfficiencyPercent.Value / 100m
                : 1.0m;
        decimal replFactor =
            request.ReplacementAffectedByMashEfficiency && request.EfficiencyPercent.HasValue
                ? request.EfficiencyPercent.Value / 100m
                : 1.0m;

        decimal massRatio = (origAsIsFraction * origFactor) / (replAsIsFraction * replFactor);
        decimal replacementMassG = request.OriginalMassG * massRatio;

        CalculatedMetric<decimal> preservedExtractMetric;
        if (!request.OriginalAffectedByMashEfficiency)
        {
            decimal preserved = request.OriginalMassG * origAsIsFraction;
            preservedExtractMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(preserved, 2),
                "g",
                fermentableSubstitutionFormula
            );
        }
        else if (request.EfficiencyPercent.HasValue)
        {
            decimal preserved =
                request.OriginalMassG * origAsIsFraction * (request.EfficiencyPercent.Value / 100m);
            preservedExtractMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(preserved, 2),
                "g",
                fermentableSubstitutionFormula
            );
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.EfficiencyPercent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{request.EfficiencyPercent.Value:0.##}%"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else
        {
            preservedExtractMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "g",
                "EfficiencyPercent not provided; mass ratio cancels out, so exact extracted sugar mass is not reported."
            );
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.EfficiencyPercent),
                    "Not provided; both fermentables are mashed so efficiency cancels out in the mass ratio.",
                    AssumptionSource.Derived
                )
            );
        }

        FermentableSubstitutionData data = new(
            request.OriginalMassG,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(replacementMassG, 2),
                "g",
                fermentableSubstitutionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(massRatio, 4),
                "ratio",
                fermentableSubstitutionFormula
            ),
            preservedExtractMetric
        );

        return BuildResult(
            CalculationStatus.Success,
            data,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    public CalculationResult<HopAgingData> CalculateAgedHopAlphaAcid(HopAgingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [garetzHopAgingFormula];
        List<CalculationAssumption> assumptions = [];

        if (!request.InitialAlphaAcidPercent.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingHopAlphaAcid,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.InitialAlphaAcidPercent),
                    "InitialAlphaAcidPercent is required to compute aged hop alpha acids.",
                    RecommendedQuestion: "What was the initial alpha acid (%) printed on the hop package?"
                )
            );
        }
        else if (
            request.InitialAlphaAcidPercent.Value < 0m
            || request.InitialAlphaAcidPercent.Value > 100m
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.InitialAlphaAcidPercent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"InitialAlphaAcidPercent ({request.InitialAlphaAcidPercent.Value:0.##}%) must be between 0% and 100%."
                    )
                )
            );
        }

        if (!request.HopStorageIndexPercent.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingHopStorageIndex,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.HopStorageIndexPercent),
                    "HopStorageIndexPercent (% alpha acid lost over 6 months at 20 °C) is required and is never defaulted silently.",
                    ClarificationHint: "Provide the hop variety's 6-month loss percentage at 20 °C (e.g., ~20% for Magnum, ~50% for Cascade).",
                    RecommendedQuestion: "What is the Hop Storage Index / 6-month loss percentage at 20 °C for this hop variety?"
                )
            );
        }
        else if (
            request.HopStorageIndexPercent.Value < 0m
            || request.HopStorageIndexPercent.Value >= 100m
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.HopStorageIndexPercent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"HopStorageIndexPercent ({request.HopStorageIndexPercent.Value:0.##}%) must be >= 0% and < 100%."
                    )
                )
            );
        }

        if (!request.StorageTempC.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingHopStorageTemperature,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.StorageTempC),
                    "StorageTempC (°C) is required to determine temperature decay scaling.",
                    ClarificationHint: "Ask whether the hops were stored in a freezer (~-18 °C), fridge (~4 °C), or room temperature (~20 °C).",
                    RecommendedQuestion: "At what temperature (in °C) were the hops stored?"
                )
            );
        }
        else if (
            request.StorageTempC.Value < minHopStorageTempC
            || request.StorageTempC.Value > maxHopStorageTempC
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeTemperature,
                    DiagnosticSeverity.Error,
                    nameof(request.StorageTempC),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"StorageTempC ({request.StorageTempC.Value:0.##} °C) must be between {minHopStorageTempC:0} and {maxHopStorageTempC:0} °C."
                    )
                )
            );
        }

        if (!request.AgeDays.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingHopAge,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.AgeDays),
                    "AgeDays is required to calculate alpha acid decay over storage duration.",
                    RecommendedQuestion: "How many days (or months) have the hops been stored?"
                )
            );
        }
        else if (request.AgeDays.Value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeTime,
                    DiagnosticSeverity.Error,
                    nameof(request.AgeDays),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"AgeDays ({request.AgeDays.Value:0.##}) cannot be negative."
                    )
                )
            );
        }

        if (request.PackagingType.HasValue && !Enum.IsDefined(request.PackagingType.Value))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.PackagingType),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported PackagingType '{request.PackagingType.Value}'."
                    ),
                    AllowedValues: allowedHopPackagingNames
                )
            );
        }

        if (
            request.CustomStorageFactor.HasValue
            && (request.CustomStorageFactor.Value <= 0m || request.CustomStorageFactor.Value > 2.0m)
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.CustomStorageFactor),
                    "CustomStorageFactor must be > 0 and <= 2.0."
                )
            );
        }

        if (!request.PackagingType.HasValue && !request.CustomStorageFactor.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingHopPackaging,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.PackagingType),
                    "PackagingType (LooseOpen, PolyBarrier, VacuumMylar) or CustomStorageFactor is required.",
                    AllowedValues: allowedHopPackagingNames,
                    RecommendedQuestion: "How were the hops packaged during storage (LooseOpen, PolyBarrier, or VacuumMylar)?"
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<HopAgingData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (missingInputs.Count > 0)
        {
            return BuildResult<HopAgingData>(
                CalculationStatus.Unavailable,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal storageFactor;
        if (request.CustomStorageFactor.HasValue)
        {
            storageFactor = request.CustomStorageFactor.Value;
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.CustomStorageFactor),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{storageFactor:0.###} (explicit override)"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else
        {
            storageFactor = request.PackagingType!.Value switch
            {
                HopPackagingType.LooseOpen => looseOpenStorageFactor,
                HopPackagingType.PolyBarrier => polyBarrierStorageFactor,
                _ => vacuumMylarStorageFactor,
            };
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.PackagingType),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{request.PackagingType.Value} (SF = {storageFactor:0.##}, Garetz policy)"
                    ),
                    AssumptionSource.PolicyDefault
                )
            );
        }

        decimal initialAa = request.InitialAlphaAcidPercent!.Value;
        decimal hsi = request.HopStorageIndexPercent!.Value;
        decimal tempC = request.StorageTempC!.Value;
        decimal ageDays = request.AgeDays!.Value;

        if (!DecimalMath.TryPow(2.0m, (double)((tempC - 20.0m) / 15.0m), out decimal tempFactor))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NumericOverflow,
                    DiagnosticSeverity.Error,
                    nameof(request.StorageTempC),
                    "Numeric overflow computing Garetz temperature factor."
                )
            );
            return BuildResult<HopAgingData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal retainedRatio;
        if (hsi == 0m || ageDays == 0m)
        {
            retainedRatio = 1.0m;
        }
        else
        {
            if (!DecimalMath.TryLog(1.0m - (hsi / 100m), out decimal lnRetention))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NumericOverflow,
                        DiagnosticSeverity.Error,
                        nameof(request.HopStorageIndexPercent),
                        "Failed to evaluate logarithmic hop decay constant."
                    )
                );
                return BuildResult<HopAgingData>(
                    CalculationStatus.InvalidInput,
                    null,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }

            decimal k20PerDay = -lnRetention / hopStorageHalfYearDays;
            double exponent = -(double)(k20PerDay * tempFactor * storageFactor * ageDays);
            if (!DecimalMath.TryExp(exponent, out retainedRatio))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NumericOverflow,
                        DiagnosticSeverity.Error,
                        nameof(request.AgeDays),
                        "Numeric overflow computing exponential hop decay."
                    )
                );
                return BuildResult<HopAgingData>(
                    CalculationStatus.InvalidInput,
                    null,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }
        }

        decimal remainingAa = initialAa * retainedRatio;
        decimal retainedPct = retainedRatio * 100m;

        HopAgingData data = new(
            initialAa,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(remainingAa, 2),
                "%",
                garetzHopAgingFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(retainedPct, 1),
                "%",
                garetzHopAgingFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(tempFactor, 4),
                "ratio",
                garetzHopAgingFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(storageFactor, 2),
                "ratio",
                garetzHopAgingFormula
            )
        );

        return BuildResult(
            CalculationStatus.Success,
            data,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    public CalculationResult<RecipeScalingData> ScaleRecipe(RecipeScalingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Fermentables);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [recipeScalingFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.OriginalVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.OriginalVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"OriginalVolumeMl ({request.OriginalVolumeMl:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        if (request.TargetVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"TargetVolumeMl ({request.TargetVolumeMl:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        if (!Enum.IsDefined(request.EfficiencyBasis))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.EfficiencyBasis),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported EfficiencyBasis '{request.EfficiencyBasis}'."
                    ),
                    AllowedValues: allowedEfficiencyBasisNames
                )
            );
        }

        if (!Enum.IsDefined(request.IbuMethod))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.IbuMethod),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported IbuMethod '{request.IbuMethod}'."
                    ),
                    AllowedValues: allowedIbuMethodNames
                )
            );
        }

        if (
            request.OriginalEfficiencyPercent.HasValue
            && (
                request.OriginalEfficiencyPercent.Value <= 0m
                || request.OriginalEfficiencyPercent.Value > 100m
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.OriginalEfficiencyPercent),
                    "OriginalEfficiencyPercent must be > 0% and <= 100%."
                )
            );
        }

        if (
            request.TargetEfficiencyPercent.HasValue
            && (
                request.TargetEfficiencyPercent.Value <= 0m
                || request.TargetEfficiencyPercent.Value > 100m
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetEfficiencyPercent),
                    "TargetEfficiencyPercent must be > 0% and <= 100%."
                )
            );
        }

        if (request.OriginalEfficiencyPercent.HasValue ^ request.TargetEfficiencyPercent.HasValue)
        {
            string missingField = request.OriginalEfficiencyPercent.HasValue
                ? nameof(request.TargetEfficiencyPercent)
                : nameof(request.OriginalEfficiencyPercent);
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingEfficiency,
                    DiagnosticSeverity.MissingInput,
                    missingField,
                    "When scaling efficiency, both OriginalEfficiencyPercent and TargetEfficiencyPercent must be specified.",
                    RecommendedQuestion: "What are both the original recipe efficiency (%) and your target system efficiency (%)?"
                )
            );
        }

        if (
            request.OriginalBoilGravitySg.HasValue
            && (
                request.OriginalBoilGravitySg.Value < minSgAllowed
                || request.OriginalBoilGravitySg.Value > maxSgAllowed
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeGravity,
                    DiagnosticSeverity.Error,
                    nameof(request.OriginalBoilGravitySg),
                    "OriginalBoilGravitySg is outside the valid range (0.980–1.250 SG)."
                )
            );
        }

        if (
            request.TargetBoilGravitySg.HasValue
            && (
                request.TargetBoilGravitySg.Value < minSgAllowed
                || request.TargetBoilGravitySg.Value > maxSgAllowed
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeGravity,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetBoilGravitySg),
                    "TargetBoilGravitySg is outside the valid range (0.980–1.250 SG)."
                )
            );
        }

        if (request.OriginalPreBoilVolumeMl.HasValue && request.OriginalPreBoilVolumeMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.OriginalPreBoilVolumeMl),
                    "OriginalPreBoilVolumeMl must be greater than 0 ml."
                )
            );
        }

        if (request.TargetPreBoilVolumeMl.HasValue && request.TargetPreBoilVolumeMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetPreBoilVolumeMl),
                    "TargetPreBoilVolumeMl must be greater than 0 ml."
                )
            );
        }

        ValidateFermentableInputsForExtract(request.Fermentables, errors);

        IReadOnlyList<HopAdditionInput> hops = request.HopAdditions ?? [];
        ValidateHopAdditions(hops, nameof(request), errors);

        IReadOnlyList<ScalableAdditionInput> others = request.OtherAdditions ?? [];
        for (int i = 0; i < others.Count; i++)
        {
            ScalableAdditionInput addition = others[i];
            if (addition is null)
            {
                throw new ArgumentNullException(
                    nameof(request),
                    $"OtherAdditions[{i}] cannot be null."
                );
            }

            if (addition.Quantity < 0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeMass,
                        DiagnosticSeverity.Error,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"OtherAdditions[{i}].{nameof(ScalableAdditionInput.Quantity)}"
                        ),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Addition '{addition.Name}' has negative quantity ({addition.Quantity:0.##})."
                        )
                    )
                );
            }
        }

        if (errors.Count > 0)
        {
            return BuildResult<RecipeScalingData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (missingInputs.Count > 0)
        {
            return BuildResult<RecipeScalingData>(
                CalculationStatus.Unavailable,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal volumeFactor = request.TargetVolumeMl / request.OriginalVolumeMl;
        decimal mashEfficiencyFactor = 1.0m;

        if (request.OriginalEfficiencyPercent.HasValue && request.TargetEfficiencyPercent.HasValue)
        {
            mashEfficiencyFactor =
                request.OriginalEfficiencyPercent.Value / request.TargetEfficiencyPercent.Value;
            assumptions.Add(
                new CalculationAssumption(
                    "EfficiencyScaling",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Mash fermentables scaled by {request.OriginalEfficiencyPercent.Value:0.##}% / {request.TargetEfficiencyPercent.Value:0.##}% = {mashEfficiencyFactor:0.####} ({request.EfficiencyBasis} basis)."
                    ),
                    AssumptionSource.ExplicitInput,
                    request.EfficiencyBasis.ToString()
                )
            );
        }
        else
        {
            assumptions.Add(
                new CalculationAssumption(
                    "EfficiencyScaling",
                    "Original and target efficiency omitted; assumed unchanged efficiency (1.0x ratio).",
                    AssumptionSource.Derived,
                    request.EfficiencyBasis.ToString()
                )
            );
        }

        List<ScaledFermentableResult> scaledFermentables = [];
        List<FermentableInput> scaledFermentableInputs = [];
        for (int i = 0; i < request.Fermentables.Count; i++)
        {
            FermentableInput item = request.Fermentables[i];
            string id = string.IsNullOrWhiteSpace(item.Id)
                ? string.Create(CultureInfo.InvariantCulture, $"Fermentables[{i}]")
                : item.Id;
            decimal factor = item.AffectedByMashEfficiency
                ? volumeFactor * mashEfficiencyFactor
                : volumeFactor;
            decimal scaledMassG = DecimalMath.Round(item.MassG * factor, 2);

            scaledFermentables.Add(
                new ScaledFermentableResult(
                    id,
                    item.Name,
                    item.MassG,
                    CalculatedMetricFactory.Calculated(scaledMassG, "g", recipeScalingFormula),
                    item.AffectedByMashEfficiency,
                    DecimalMath.Round(factor, 4)
                )
            );

            scaledFermentableInputs.Add(item with { MassG = scaledMassG });
        }

        // Resolve original & target boil gravities for IBU-compensated hop scaling
        decimal? effectiveOrigBoilSg = request.OriginalBoilGravitySg;
        decimal? effectiveTargetBoilSg = request.TargetBoilGravitySg;

        if (
            !effectiveOrigBoilSg.HasValue
            && request.OriginalPreBoilVolumeMl.HasValue
            && request.Fermentables.Count > 0
        )
        {
            CalculationResult<OriginalGravityData> origPreBoil = this.CalculateOriginalGravity(
                new OriginalGravityRequest(
                    request.OriginalPreBoilVolumeMl.Value,
                    request.Fermentables,
                    request.OriginalEfficiencyPercent,
                    request.EfficiencyBasis
                )
            );
            if (
                origPreBoil.Data?.OriginalGravitySg.Status == MetricStatus.Calculated
                && origPreBoil.Data.OriginalGravitySg.Value.HasValue
            )
            {
                effectiveOrigBoilSg = origPreBoil.Data.OriginalGravitySg.Value.Value;
                assumptions.Add(
                    new CalculationAssumption(
                        "DerivedOriginalBoilGravitySg",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{effectiveOrigBoilSg.Value:0.00000} SG from OriginalPreBoilVolumeMl"
                        ),
                        AssumptionSource.Derived
                    )
                );
            }
        }

        if (
            !effectiveTargetBoilSg.HasValue
            && request.TargetPreBoilVolumeMl.HasValue
            && scaledFermentableInputs.Count > 0
        )
        {
            CalculationResult<OriginalGravityData> targetPreBoil = this.CalculateOriginalGravity(
                new OriginalGravityRequest(
                    request.TargetPreBoilVolumeMl.Value,
                    scaledFermentableInputs,
                    request.TargetEfficiencyPercent,
                    request.EfficiencyBasis
                )
            );
            if (
                targetPreBoil.Data?.OriginalGravitySg.Status == MetricStatus.Calculated
                && targetPreBoil.Data.OriginalGravitySg.Value.HasValue
            )
            {
                effectiveTargetBoilSg = targetPreBoil.Data.OriginalGravitySg.Value.Value;
                assumptions.Add(
                    new CalculationAssumption(
                        "DerivedTargetBoilGravitySg",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{effectiveTargetBoilSg.Value:0.00000} SG from TargetPreBoilVolumeMl"
                        ),
                        AssumptionSource.Derived
                    )
                );
            }
        }

        if (
            effectiveOrigBoilSg.HasValue
            && !effectiveTargetBoilSg.HasValue
            && !request.TargetPreBoilVolumeMl.HasValue
        )
        {
            effectiveTargetBoilSg = effectiveOrigBoilSg;
            assumptions.Add(
                new CalculationAssumption(
                    "TargetBoilGravitySg",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{effectiveTargetBoilSg.Value:0.00000} SG (assumed equal to OriginalBoilGravitySg as OG is preserved)"
                    ),
                    AssumptionSource.Derived
                )
            );
        }

        FormulaMetadata ibuFormula =
            request.IbuMethod == IbuMethod.Rager ? ragerIbuFormula : tinsethIbuFormula;
        List<ScaledHopResult> scaledHops = [];
        bool anyHopLinearFallback = false;

        for (int i = 0; i < hops.Count; i++)
        {
            HopAdditionInput hop = hops[i];
            string targetId = string.IsNullOrWhiteSpace(hop.Id)
                ? string.Create(CultureInfo.InvariantCulture, $"HopAdditions[{i}]")
                : hop.Id;
            string prefix = string.Create(CultureInfo.InvariantCulture, $"HopAdditions[{i}]");

            bool hasWhirlpool =
                hop.WhirlpoolTime.HasValue && hop.WhirlpoolTime.Value > TimeSpan.Zero;
            bool isZeroTimeOrMass =
                hop.MassG == 0m || (hop.BoilTime == TimeSpan.Zero && !hasWhirlpool);

            if (isZeroTimeOrMass)
            {
                decimal linearMass = DecimalMath.Round(hop.MassG * volumeFactor, 2);
                scaledHops.Add(
                    new ScaledHopResult(
                        targetId,
                        hop.Name,
                        hop.MassG,
                        CalculatedMetricFactory.Calculated(linearMass, "g", recipeScalingFormula),
                        false,
                        CalculatedMetricFactory.Calculated(0m, "IBU", ibuFormula)
                    )
                );
                continue;
            }

            bool canCompensateIbu =
                hop.AlphaAcidPercent.HasValue
                && (hop.HopForm.HasValue || hop.CustomUtilizationMultiplier.HasValue)
                && (!hasWhirlpool || hop.WhirlpoolTemperatureC.HasValue)
                && effectiveOrigBoilSg.HasValue
                && effectiveTargetBoilSg.HasValue;

            if (!canCompensateIbu)
            {
                anyHopLinearFallback = true;
                if (!hop.AlphaAcidPercent.HasValue)
                {
                    missingInputs.Add(CreateMissingHopAlphaDiagnostic(hop, targetId, prefix));
                }

                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.HopScalingLinearFallbackWarning,
                        DiagnosticSeverity.Warning,
                        $"{prefix}.{nameof(HopAdditionInput.MassG)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Hop '{hop.Name}' ({targetId}) was scaled linearly by volume ({volumeFactor:0.####}x) because AlphaAcidPercent, HopForm, WhirlpoolTemperatureC, or boil gravity was missing for IBU compensation."
                        ),
                        TargetId: targetId
                    )
                );

                decimal fallbackMass = DecimalMath.Round(hop.MassG * volumeFactor, 2);
                scaledHops.Add(
                    new ScaledHopResult(
                        targetId,
                        hop.Name,
                        hop.MassG,
                        CalculatedMetricFactory.Partial(
                            fallbackMass,
                            "g",
                            "Linear volume scaling only; IBU compensation unavailable.",
                            recipeScalingFormula
                        ),
                        false,
                        CalculatedMetricFactory.Unavailable<decimal>(
                            "IBU",
                            "Insufficient hop or boil gravity inputs for IBU compensation.",
                            ibuFormula
                        )
                    )
                );
                continue;
            }

            CalculationResult<BitternessData> origHopIbu = this.CalculateBitterness(
                new BitternessRequest(
                    request.OriginalVolumeMl,
                    [hop],
                    BoilGravitySg: effectiveOrigBoilSg,
                    IbuMethod: request.IbuMethod
                )
            );

            CalculationResult<BitternessData> targetUnitHopIbu = this.CalculateBitterness(
                new BitternessRequest(
                    request.TargetVolumeMl,
                    [hop],
                    BoilGravitySg: effectiveTargetBoilSg,
                    IbuMethod: request.IbuMethod
                )
            );

            if (
                origHopIbu.Status == CalculationStatus.InvalidInput
                || targetUnitHopIbu.Status == CalculationStatus.InvalidInput
            )
            {
                if (origHopIbu.Status == CalculationStatus.InvalidInput)
                {
                    MergeUniqueDiagnosticsAndMetadata(
                        origHopIbu,
                        formulas,
                        assumptions,
                        errors,
                        missingInputs,
                        warnings
                    );
                }

                if (targetUnitHopIbu.Status == CalculationStatus.InvalidInput)
                {
                    MergeUniqueDiagnosticsAndMetadata(
                        targetUnitHopIbu,
                        formulas,
                        assumptions,
                        errors,
                        missingInputs,
                        warnings
                    );
                }

                return BuildResult<RecipeScalingData>(
                    CalculationStatus.InvalidInput,
                    null,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }

            if (
                origHopIbu.Data?.Additions.Count == 1
                && targetUnitHopIbu.Data?.Additions.Count == 1
                && origHopIbu.Data.Additions[0].Utilization.Value is decimal uOrig
                && targetUnitHopIbu.Data.Additions[0].Utilization.Value is decimal uTarget
                && uTarget > 0m
                && origHopIbu.Data.Additions[0].Ibu.Value is decimal preservedIbuVal
            )
            {
                FormulaMetadata hopIbuFormula =
                    origHopIbu.Data.Additions[0].Ibu.Formula ?? ibuFormula;
                AddFormulaIfMissing(formulas, ibuFormula);
                AddFormulaIfMissing(formulas, hopIbuFormula);
                if (hasWhirlpool)
                {
                    AddFormulaIfMissing(formulas, whirlpoolIbuFormula);
                }

                decimal compensatedMass = hop.MassG * volumeFactor * (uOrig / uTarget);
                scaledHops.Add(
                    new ScaledHopResult(
                        targetId,
                        hop.Name,
                        hop.MassG,
                        CalculatedMetricFactory.Calculated(
                            DecimalMath.Round(compensatedMass, 2),
                            "g",
                            recipeScalingFormula
                        ),
                        true,
                        CalculatedMetricFactory.Calculated(preservedIbuVal, "IBU", hopIbuFormula)
                    )
                );
            }
            else
            {
                anyHopLinearFallback = true;
                foreach (CalculationDiagnostic warning in origHopIbu.Warnings)
                {
                    AddDiagnosticIfMissing(warnings, warning);
                }

                decimal fallbackMass = DecimalMath.Round(hop.MassG * volumeFactor, 2);
                scaledHops.Add(
                    new ScaledHopResult(
                        targetId,
                        hop.Name,
                        hop.MassG,
                        CalculatedMetricFactory.Partial(
                            fallbackMass,
                            "g",
                            "Linear volume scaling fallback (zero utilization).",
                            recipeScalingFormula
                        ),
                        false,
                        CalculatedMetricFactory.Calculated(0m, "IBU", ibuFormula)
                    )
                );
            }
        }

        List<ScaledAdditionResult> scaledOthers = [];
        for (int i = 0; i < others.Count; i++)
        {
            ScalableAdditionInput addition = others[i];
            string id = string.IsNullOrWhiteSpace(addition.Id)
                ? string.Create(CultureInfo.InvariantCulture, $"OtherAdditions[{i}]")
                : addition.Id;
            decimal scaledQty = DecimalMath.Round(addition.Quantity * volumeFactor, 2);
            scaledOthers.Add(
                new ScaledAdditionResult(
                    id,
                    addition.Name,
                    addition.Quantity,
                    CalculatedMetricFactory.Calculated(
                        scaledQty,
                        addition.Unit,
                        recipeScalingFormula
                    ),
                    addition.Unit
                )
            );
        }

        RecipeScalingData data = new(
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(volumeFactor, 4),
                "ratio",
                recipeScalingFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(mashEfficiencyFactor, 4),
                "ratio",
                recipeScalingFormula
            ),
            scaledFermentables,
            scaledHops,
            scaledOthers
        );

        CalculationStatus status =
            anyHopLinearFallback || missingInputs.Count > 0
                ? CalculationStatus.Partial
                : CalculationStatus.Success;

        return BuildResult(status, data, formulas, assumptions, errors, missingInputs, warnings);
    }

    public CalculationResult<RecipeSummaryData> CalculateRecipeSummary(RecipeSummaryRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Fermentables);
        ArgumentNullException.ThrowIfNull(request.HopAdditions);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [];
        List<CalculationAssumption> assumptions = [];

        if (request.TargetVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"TargetVolumeMl ({request.TargetVolumeMl:0.##} ml) must be greater than 0 ml."
                    ),
                    ClarificationHint: "Provide a positive target batch volume in ml (e.g., 20000 ml for 20 L).",
                    RecommendedQuestion: "What is your target batch volume in ml?"
                )
            );
        }

        if (request.PreBoilVolumeMl.HasValue && request.PreBoilVolumeMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.PreBoilVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"PreBoilVolumeMl ({request.PreBoilVolumeMl.Value:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<RecipeSummaryData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        CalculationResult<OriginalGravityData> ogResult = this.CalculateOriginalGravity(
            new OriginalGravityRequest(
                request.TargetVolumeMl,
                request.Fermentables,
                request.EfficiencyPercent,
                request.EfficiencyBasis,
                request.EfficiencySource,
                request.KettleLossMl
            )
        );

        MergeDiagnosticsAndMetadata(
            ogResult,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );

        CalculationResult<ColorData> colorResult = this.CalculateColor(
            new ColorRequest(request.TargetVolumeMl, request.Fermentables)
        );

        MergeDiagnosticsAndMetadata(
            colorResult,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );

        decimal? effectiveBoilSg = request.BoilGravitySg;
        decimal? effectiveBoilBrix = request.BoilGravityBrix;

        if (
            !effectiveBoilSg.HasValue
            && !effectiveBoilBrix.HasValue
            && request.PreBoilVolumeMl.HasValue
            && request.PreBoilVolumeMl.Value > 0m
            && ogResult.Data?.TotalExtractG.Status == MetricStatus.Calculated
            && ogResult.Data.TotalExtractG.Value is decimal knownExtractG
            && GravityMath.TrySolvePlatoFromExtractAndVolume(
                knownExtractG,
                request.PreBoilVolumeMl.Value,
                out decimal derivedBoilPlato
            )
        )
        {
            effectiveBoilSg = DecimalMath.Round(GravityMath.ExtractToSg(derivedBoilPlato), 5);
            assumptions.Add(
                new CalculationAssumption(
                    "DerivedBoilGravitySg",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{effectiveBoilSg.Value:0.00000} SG derived from TotalExtractG ({knownExtractG:0.##} g) in PreBoilVolumeMl ({request.PreBoilVolumeMl.Value:0.##} ml)"
                    ),
                    AssumptionSource.Derived
                )
            );
        }

        CalculationResult<BitternessData> bitternessResult = this.CalculateBitterness(
            new BitternessRequest(
                request.TargetVolumeMl,
                request.HopAdditions,
                effectiveBoilSg,
                effectiveBoilBrix,
                request.IbuMethod
            )
        );

        MergeDiagnosticsAndMetadata(
            bitternessResult,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );

        CalculationResult<FermentationAndAlcoholData>? fermentationResult = null;
        if (
            ogResult.Status == CalculationStatus.Success
            && ogResult.Data?.OriginalGravitySg.Status == MetricStatus.Calculated
            && ogResult.Data.OriginalGravitySg.Value is decimal calculatedOgSg
        )
        {
            fermentationResult = this.CalculateFermentationAndAlcoholCore(
                new FermentationAndAlcoholRequest(
                    OriginalGravitySg: calculatedOgSg,
                    MeasuredFinalGravitySg: request.MeasuredFinalGravitySg,
                    MeasuredFinalGravityBrix: request.MeasuredFinalGravityBrix,
                    YeastApparentAttenuationPercent: request.YeastApparentAttenuationPercent
                ),
                ogIsCalculated: true
            );

            MergeDiagnosticsAndMetadata(
                fermentationResult,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }
        else if (
            ogResult.Data?.OriginalGravitySg.Status == MetricStatus.Partial
            || request.YeastApparentAttenuationPercent.HasValue
            || request.MeasuredFinalGravitySg.HasValue
            || request.MeasuredFinalGravityBrix.HasValue
        )
        {
            fermentationResult = EvaluateSummaryFermentationWithoutAuthoritativeOg(
                request,
                ogResult.Data
            );

            MergeDiagnosticsAndMetadata(
                fermentationResult,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<RecipeSummaryData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        RecipeSummaryData summary = new(
            ogResult.Data,
            bitternessResult.Data,
            colorResult.Data,
            fermentationResult?.Data
        );

        bool anyCalculatedOrPartial =
            (ogResult.Status is CalculationStatus.Success or CalculationStatus.Partial)
            || (bitternessResult.Status is CalculationStatus.Success or CalculationStatus.Partial)
            || (colorResult.Status is CalculationStatus.Success or CalculationStatus.Partial)
            || (
                fermentationResult is not null
                && fermentationResult.Status
                    is CalculationStatus.Success
                        or CalculationStatus.Partial
            );

        bool allSuccess =
            ogResult.Status == CalculationStatus.Success
            && bitternessResult.Status == CalculationStatus.Success
            && colorResult.Status == CalculationStatus.Success
            && fermentationResult is not null
            && fermentationResult.Status == CalculationStatus.Success
            && missingInputs.Count == 0;

        CalculationStatus overallStatus =
            allSuccess ? CalculationStatus.Success
            : anyCalculatedOrPartial ? CalculationStatus.Partial
            : CalculationStatus.Unavailable;

        return BuildResult(
            overallStatus,
            summary,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    private static void ValidateYeastApparentAttenuation(
        decimal? yeastApparentAttenuationPercent,
        List<CalculationDiagnostic> errors
    )
    {
        if (
            yeastApparentAttenuationPercent.HasValue
            && (
                yeastApparentAttenuationPercent.Value < 0m
                || yeastApparentAttenuationPercent.Value > 110m
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(FermentationAndAlcoholRequest.YeastApparentAttenuationPercent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"YeastApparentAttenuationPercent ({yeastApparentAttenuationPercent.Value:0.##}%) must be between 0% and 110%."
                    ),
                    ClarificationHint: "Typical brewing yeast apparent attenuation is 65–85% (up to ~105% for diastaticus or enzyme-assisted dry beers)."
                )
            );
        }
    }

    private static CalculationResult<FermentationAndAlcoholData> EvaluateSummaryFermentationWithoutAuthoritativeOg(
        RecipeSummaryRequest request,
        OriginalGravityData? ogData
    )
    {
        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [];
        List<CalculationAssumption> assumptions = [];

        ValidateYeastApparentAttenuation(request.YeastApparentAttenuationPercent, errors);

        GravityPair? measuredFg = null;
        if (request.MeasuredFinalGravitySg.HasValue || request.MeasuredFinalGravityBrix.HasValue)
        {
            measuredFg = ResolveGravityPair(
                request.MeasuredFinalGravitySg,
                request.MeasuredFinalGravityBrix,
                nameof(request.MeasuredFinalGravitySg),
                nameof(request.MeasuredFinalGravityBrix),
                requireAboveWater: false,
                DiagnosticCodes.MissingFinalGravity,
                string.Empty,
                string.Empty,
                errors,
                missingInputs,
                formulas
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<FermentationAndAlcoholData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        bool isPartialOg = ogData?.OriginalGravitySg.Status == MetricStatus.Partial;
        if (!measuredFg.HasValue && !isPartialOg)
        {
            return BuildResult<FermentationAndAlcoholData>(
                CalculationStatus.Unavailable,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        string ogUnavailableReason = isPartialOg
            ? "Original Gravity is partial because one or more fermentables lack extract inputs; predicted FG and alcohol metrics require a complete OG."
            : "Original Gravity is unavailable; predicted FG and alcohol metrics require a complete OG.";

        CalculatedMetric<decimal> ogSgMetric =
            ogData?.OriginalGravitySg
            ?? CalculatedMetricFactory.Unavailable<decimal>("SG", ogUnavailableReason);
        CalculatedMetric<decimal> ogBrixMetric =
            ogData?.OriginalGravityBrix
            ?? CalculatedMetricFactory.Unavailable<decimal>("°Brix", ogUnavailableReason);
        CalculatedMetric<decimal> ogPlatoMetric =
            ogData?.OriginalGravityPlato
            ?? CalculatedMetricFactory.Unavailable<decimal>("°Plato", ogUnavailableReason);

        FermentationAndAlcoholData data = new(
            ogSgMetric,
            ogBrixMetric,
            ogPlatoMetric,
            CalculatedMetricFactory.Unavailable<decimal>("SG", ogUnavailableReason),
            CalculatedMetricFactory.Unavailable<decimal>("°Brix", ogUnavailableReason),
            CalculatedMetricFactory.Unavailable<decimal>("°Plato", ogUnavailableReason),
            measuredFg.HasValue
                ? CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(measuredFg.Value.Sg, 5),
                    "SG"
                )
                : CalculatedMetricFactory.Unavailable<decimal>(
                    "SG",
                    "MeasuredFinalGravity was not provided."
                ),
            measuredFg.HasValue
                ? CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(measuredFg.Value.Brix, 3),
                    "°Brix"
                )
                : CalculatedMetricFactory.Unavailable<decimal>(
                    "°Brix",
                    "MeasuredFinalGravity was not provided."
                ),
            measuredFg.HasValue
                ? CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(measuredFg.Value.Plato, 3),
                    "°Plato"
                )
                : CalculatedMetricFactory.Unavailable<decimal>(
                    "°Plato",
                    "MeasuredFinalGravity was not provided."
                ),
            CalculatedMetricFactory.Unavailable<decimal>("%", ogUnavailableReason),
            CalculatedMetricFactory.Unavailable<decimal>("°Plato", ogUnavailableReason),
            CalculatedMetricFactory.Unavailable<decimal>("%", ogUnavailableReason),
            CalculatedMetricFactory.Unavailable<decimal>("%", ogUnavailableReason),
            CalculatedMetricFactory.Unavailable<decimal>("%", ogUnavailableReason),
            false,
            CalculatedMetricFactory.Unavailable<decimal>(
                "kcal/100ml",
                ogUnavailableReason,
                asbcCaloriesFormula
            ),
            CalculatedMetricFactory.Unavailable<decimal>(
                "kcal/500ml",
                ogUnavailableReason,
                asbcCaloriesFormula
            ),
            CalculatedMetricFactory.Unavailable<decimal>(
                "g/100ml",
                ogUnavailableReason,
                asbcCaloriesFormula
            )
        );

        return BuildResult(
            measuredFg.HasValue ? CalculationStatus.Partial : CalculationStatus.Unavailable,
            data,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    private static void ValidateHopAdditions(
        IReadOnlyList<HopAdditionInput> hops,
        string requestParamName,
        List<CalculationDiagnostic> errors
    )
    {
        for (int i = 0; i < hops.Count; i++)
        {
            HopAdditionInput hop = hops[i];
            if (hop is null)
            {
                throw new ArgumentNullException(
                    requestParamName,
                    $"HopAdditions[{i}] cannot be null."
                );
            }

            string targetId = string.IsNullOrWhiteSpace(hop.Id)
                ? string.Create(CultureInfo.InvariantCulture, $"HopAdditions[{i}]")
                : hop.Id;
            string prefix = string.Create(CultureInfo.InvariantCulture, $"HopAdditions[{i}]");

            if (hop.MassG < 0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeMass,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(HopAdditionInput.MassG)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Hop '{hop.Name}' has negative mass ({hop.MassG:0.##} g)."
                        ),
                        TargetId: targetId
                    )
                );
            }

            if (hop.BoilTime < TimeSpan.Zero)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeTime,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(HopAdditionInput.BoilTime)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Hop '{hop.Name}' has negative BoilTime."
                        ),
                        TargetId: targetId
                    )
                );
            }

            if (
                hop.AlphaAcidPercent.HasValue
                && (hop.AlphaAcidPercent.Value < 0m || hop.AlphaAcidPercent.Value > 100m)
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangePercentage,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(HopAdditionInput.AlphaAcidPercent)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Hop '{hop.Name}' AlphaAcidPercent ({hop.AlphaAcidPercent.Value:0.##}%) must be between 0% and 100%."
                        ),
                        TargetId: targetId
                    )
                );
            }

            if (hop.HopForm.HasValue && !Enum.IsDefined(hop.HopForm.Value))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.IncompatibleUnit,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(HopAdditionInput.HopForm)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Hop '{hop.Name}' has unsupported HopForm '{hop.HopForm.Value}'."
                        ),
                        TargetId: targetId,
                        AllowedValues: allowedHopFormNames
                    )
                );
            }

            if (
                hop.CustomUtilizationMultiplier.HasValue
                && (
                    hop.CustomUtilizationMultiplier.Value <= 0m
                    || hop.CustomUtilizationMultiplier.Value > maxUtilizationMultiplier
                )
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangePercentage,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(HopAdditionInput.CustomUtilizationMultiplier)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Hop '{hop.Name}' CustomUtilizationMultiplier ({hop.CustomUtilizationMultiplier.Value:0.###}) must be > 0 and <= {maxUtilizationMultiplier:0.##}."
                        ),
                        TargetId: targetId
                    )
                );
            }

            if (hop.WhirlpoolTime.HasValue && hop.WhirlpoolTime.Value < TimeSpan.Zero)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeTime,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(HopAdditionInput.WhirlpoolTime)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Hop '{hop.Name}' has negative WhirlpoolTime."
                        ),
                        TargetId: targetId
                    )
                );
            }

            if (
                hop.WhirlpoolTemperatureC.HasValue
                && (
                    hop.WhirlpoolTemperatureC.Value < 0m
                    || hop.WhirlpoolTemperatureC.Value > maxWhirlpoolTempC
                )
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangeTemperature,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(HopAdditionInput.WhirlpoolTemperatureC)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Hop '{hop.Name}' WhirlpoolTemperatureC ({hop.WhirlpoolTemperatureC.Value:0.##} °C) must be between 0 and {maxWhirlpoolTempC:0} °C."
                        ),
                        TargetId: targetId
                    )
                );
            }
        }
    }

    private static void ValidateFermentableInputsForExtract(
        IReadOnlyList<FermentableInput> fermentables,
        List<CalculationDiagnostic> errors
    )
    {
        for (int i = 0; i < fermentables.Count; i++)
        {
            FermentableInput item = fermentables[i];
            if (item is null)
            {
                throw new ArgumentNullException(
                    nameof(fermentables),
                    $"Fermentables[{i}] cannot be null."
                );
            }

            string targetId = string.IsNullOrWhiteSpace(item.Id)
                ? string.Create(CultureInfo.InvariantCulture, $"Fermentables[{i}]")
                : item.Id;
            string prefix = string.Create(CultureInfo.InvariantCulture, $"Fermentables[{i}]");

            if (item.MassG < 0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeMass,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(FermentableInput.MassG)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Fermentable '{item.Name}' has negative mass ({item.MassG:0.##} g)."
                        ),
                        TargetId: targetId
                    )
                );
            }

            if (
                item.ExtractPercent.HasValue
                && (item.ExtractPercent.Value < 0m || item.ExtractPercent.Value > 100m)
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangePercentage,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(FermentableInput.ExtractPercent)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Fermentable '{item.Name}' ExtractPercent ({item.ExtractPercent.Value:0.##}%) must be between 0% and 100%."
                        ),
                        TargetId: targetId
                    )
                );
            }

            if (item.ExtractBasis.HasValue && !Enum.IsDefined(item.ExtractBasis.Value))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.IncompatibleUnit,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(FermentableInput.ExtractBasis)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Fermentable '{item.Name}' has unsupported ExtractBasis '{item.ExtractBasis.Value}'."
                        ),
                        TargetId: targetId,
                        AllowedValues: allowedExtractBasisNames
                    )
                );
            }

            if (
                item.MoisturePercent.HasValue
                && (item.MoisturePercent.Value < 0m || item.MoisturePercent.Value >= 100m)
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangePercentage,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(FermentableInput.MoisturePercent)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Fermentable '{item.Name}' MoisturePercent ({item.MoisturePercent.Value:0.##}%) must be >= 0% and < 100%."
                        ),
                        TargetId: targetId
                    )
                );
            }
        }
    }

    private static ExtractEvaluation EvaluateTotalExtract(
        IReadOnlyList<FermentableInput> fermentables,
        decimal? efficiencyPercent,
        EfficiencyBasis efficiencyBasis,
        AssumptionSource efficiencySource,
        List<CalculationDiagnostic> missingInputs,
        List<CalculationAssumption> assumptions
    )
    {
        bool anyMashAffected = false;
        for (int i = 0; i < fermentables.Count; i++)
        {
            if (fermentables[i].AffectedByMashEfficiency && fermentables[i].MassG > 0m)
            {
                anyMashAffected = true;
                break;
            }
        }

        if (anyMashAffected)
        {
            if (efficiencyPercent.HasValue)
            {
                assumptions.Add(
                    new CalculationAssumption(
                        "EfficiencyPercent",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{efficiencyPercent.Value:0.##}%"
                        ),
                        efficiencySource,
                        efficiencyBasis.ToString()
                    )
                );
            }
            else
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingEfficiency,
                        DiagnosticSeverity.MissingInput,
                        "EfficiencyPercent",
                        "EfficiencyPercent is required when mashed fermentables are present and is never defaulted silently.",
                        ClarificationHint: "Ask for the brewer's mash or brewhouse efficiency percentage and basis (MashExtraction or IntoFermenter).",
                        AllowedValues: allowedEfficiencyBasisNames,
                        RecommendedQuestion: "What brewhouse or mash efficiency (%) should we use for this recipe?"
                    )
                );

                assumptions.Add(
                    new CalculationAssumption(
                        "EfficiencyPercent",
                        "Unknown; mashed fermentables cannot be converted to dissolved extract.",
                        AssumptionSource.Unknown,
                        efficiencyBasis.ToString()
                    )
                );
            }
        }
        else
        {
            assumptions.Add(
                new CalculationAssumption(
                    "EfficiencyPercent",
                    "Not required because no fermentables depend on mash efficiency.",
                    AssumptionSource.ExplicitInput
                )
            );
        }

        decimal totalExtractG = 0m;
        int includedCount = 0;
        List<string> excludedIds = [];

        for (int i = 0; i < fermentables.Count; i++)
        {
            FermentableInput item = fermentables[i];
            string targetId = string.IsNullOrWhiteSpace(item.Id)
                ? string.Create(CultureInfo.InvariantCulture, $"Fermentables[{i}]")
                : item.Id;
            string prefix = string.Create(CultureInfo.InvariantCulture, $"Fermentables[{i}]");

            if (item.MassG == 0m)
            {
                includedCount++;
                continue;
            }

            bool missingForItem = false;

            if (!item.ExtractPercent.HasValue)
            {
                missingForItem = true;
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingFermentableExtract,
                        DiagnosticSeverity.MissingInput,
                        $"{prefix}.{nameof(FermentableInput.ExtractPercent)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"ExtractPercent is missing for fermentable '{item.Name}' ({targetId}) and is never defaulted silently."
                        ),
                        TargetId: targetId,
                        ClarificationHint: "Provide the malt/sugar extract yield in % (e.g., ~80% for base Pilsner malt, ~95–100% for dry sugar).",
                        RecommendedQuestion: string.Create(
                            CultureInfo.InvariantCulture,
                            $"What is the extract percentage of '{item.Name}'?"
                        )
                    )
                );
            }

            if (!item.ExtractBasis.HasValue)
            {
                missingForItem = true;
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingFermentableExtractBasis,
                        DiagnosticSeverity.MissingInput,
                        $"{prefix}.{nameof(FermentableInput.ExtractBasis)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"ExtractBasis (AsIs or DryBasis) is missing for fermentable '{item.Name}' ({targetId})."
                        ),
                        TargetId: targetId,
                        AllowedValues: allowedExtractBasisNames,
                        RecommendedQuestion: string.Create(
                            CultureInfo.InvariantCulture,
                            $"Is the extract percentage of '{item.Name}' reported on an AsIs or DryBasis?"
                        )
                    )
                );
            }
            else if (
                item.ExtractBasis.Value == ExtractBasis.DryBasis
                && !item.MoisturePercent.HasValue
            )
            {
                missingForItem = true;
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingFermentableMoisture,
                        DiagnosticSeverity.MissingInput,
                        $"{prefix}.{nameof(FermentableInput.MoisturePercent)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"MoisturePercent is required for '{item.Name}' ({targetId}) because ExtractBasis is DryBasis; moisture is never assumed silently."
                        ),
                        TargetId: targetId,
                        ClarificationHint: "Provide the malt moisture percentage from the spec sheet (typically 3.5–5.0%) or switch ExtractBasis to AsIs.",
                        RecommendedQuestion: string.Create(
                            CultureInfo.InvariantCulture,
                            $"What is the moisture percentage of '{item.Name}'?"
                        )
                    )
                );
            }

            if (item.AffectedByMashEfficiency && !efficiencyPercent.HasValue)
            {
                missingForItem = true;
            }

            if (missingForItem)
            {
                excludedIds.Add(targetId);
                continue;
            }

            decimal asIsFraction = ComputeAsIsExtractFraction(
                item.ExtractPercent!.Value,
                item.ExtractBasis!.Value,
                item.MoisturePercent
            );

            decimal factor = item.AffectedByMashEfficiency ? efficiencyPercent!.Value / 100m : 1.0m;

            totalExtractG += item.MassG * asIsFraction * factor;
            includedCount++;
        }

        return new ExtractEvaluation(totalExtractG, includedCount > 0, excludedIds);
    }

    private static decimal ComputeAsIsExtractFraction(
        decimal extractPercent,
        ExtractBasis basis,
        decimal? moisturePercent
    )
    {
        decimal extractFraction = extractPercent / 100m;
        if (basis == ExtractBasis.DryBasis)
        {
            return extractFraction * (1m - (moisturePercent!.Value / 100m));
        }

        return extractFraction;
    }

    private static void ValidateSubstitutionExtractSide(
        decimal? extractPercent,
        ExtractBasis? basis,
        decimal? moisturePercent,
        string extractField,
        string basisField,
        string moistureField,
        string label,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> missingInputs
    )
    {
        if (!extractPercent.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingFermentableExtract,
                    DiagnosticSeverity.MissingInput,
                    extractField,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"ExtractPercent is required for the {label}."
                    ),
                    RecommendedQuestion: string.Create(
                        CultureInfo.InvariantCulture,
                        $"What is the extract percentage of the {label}?"
                    )
                )
            );
        }
        else if (extractPercent.Value <= 0m || extractPercent.Value > 100m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    extractField,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"ExtractPercent for the {label} ({extractPercent.Value:0.##}%) must be > 0% and <= 100%."
                    )
                )
            );
        }

        if (!basis.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingFermentableExtractBasis,
                    DiagnosticSeverity.MissingInput,
                    basisField,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"ExtractBasis (AsIs or DryBasis) is required for the {label}."
                    ),
                    AllowedValues: allowedExtractBasisNames
                )
            );
        }
        else if (!Enum.IsDefined(basis.Value))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    basisField,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported ExtractBasis '{basis.Value}' for the {label}."
                    ),
                    AllowedValues: allowedExtractBasisNames
                )
            );
        }
        else if (basis.Value == ExtractBasis.DryBasis)
        {
            if (!moisturePercent.HasValue)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingFermentableMoisture,
                        DiagnosticSeverity.MissingInput,
                        moistureField,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"MoisturePercent is required for the {label} because ExtractBasis is DryBasis."
                        ),
                        RecommendedQuestion: string.Create(
                            CultureInfo.InvariantCulture,
                            $"What is the moisture percentage of the {label}?"
                        )
                    )
                );
            }
            else if (moisturePercent.Value < 0m || moisturePercent.Value >= 100m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangePercentage,
                        DiagnosticSeverity.Error,
                        moistureField,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"MoisturePercent for the {label} ({moisturePercent.Value:0.##}%) must be >= 0% and < 100%."
                        )
                    )
                );
            }
        }
        else if (
            moisturePercent.HasValue
            && (moisturePercent.Value < 0m || moisturePercent.Value >= 100m)
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    moistureField,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"MoisturePercent for the {label} ({moisturePercent.Value:0.##}%) must be >= 0% and < 100%."
                    )
                )
            );
        }
    }

    private static GravityPair? ResolveGravityPair(
        decimal? sgInput,
        decimal? brixInput,
        string sgField,
        string brixField,
        bool requireAboveWater,
        string missingCode,
        string missingMessage,
        string missingQuestion,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> missingInputs,
        List<FormulaMetadata> formulas
    )
    {
        if (!sgInput.HasValue && !brixInput.HasValue)
        {
            if (!string.IsNullOrEmpty(missingMessage))
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        missingCode,
                        DiagnosticSeverity.MissingInput,
                        sgField,
                        missingMessage,
                        RecommendedQuestion: missingQuestion
                    )
                );
            }

            return null;
        }

        bool validSg = false;
        bool validBrix = false;

        if (sgInput.HasValue)
        {
            decimal minSg = requireAboveWater ? 1.00001m : minSgAllowed;
            if (sgInput.Value < minSg || sgInput.Value > maxSgAllowed)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangeGravity,
                        DiagnosticSeverity.Error,
                        sgField,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{sgField} ({sgInput.Value:0.#####} SG) is outside the valid range ({minSg:0.000}–{maxSgAllowed:0.000} SG)."
                        )
                    )
                );
            }
            else
            {
                validSg = true;
            }
        }

        if (brixInput.HasValue)
        {
            decimal minBrix = requireAboveWater ? 0.01m : -5.0m;
            if (brixInput.Value < minBrix || brixInput.Value > maxExtractAllowedBrix)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangeGravity,
                        DiagnosticSeverity.Error,
                        brixField,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{brixField} ({brixInput.Value:0.###} °Brix) is outside the valid range ({minBrix:0.##}–{maxExtractAllowedBrix:0.#} °Brix)."
                        )
                    )
                );
            }
            else
            {
                validBrix = true;
            }
        }

        if (validSg && validBrix)
        {
            decimal derivedBrix = GravityMath.SgToBrix(sgInput!.Value);
            decimal delta = Math.Abs(brixInput!.Value - derivedBrix);
            if (delta > maxGravityConsistencyDeltaBrix)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.ConflictingInputs,
                        DiagnosticSeverity.Error,
                        sgField,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{sgField} ({sgInput.Value:0.00000} SG ≈ {derivedBrix:0.###} °Brix) conflicts with {brixField} ({brixInput.Value:0.###} °Brix; difference {delta:0.###} °Brix)."
                        ),
                        ClarificationHint: "Provide only one authoritative gravity unit or reconcile the conflicting values."
                    )
                );
                return null;
            }
        }

        if (!validSg && !validBrix)
        {
            return null;
        }

        if (validSg)
        {
            decimal sg = sgInput!.Value;
            decimal brix = GravityMath.SgToBrix(sg);
            decimal plato = GravityMath.SgToPlato(sg);
            AddFormulaIfMissing(formulas, GravityMath.SgToBrixFormula);
            AddFormulaIfMissing(formulas, GravityMath.SgToPlatoFormula);
            return new GravityPair(sg, brix, plato);
        }

        decimal brixVal = brixInput!.Value;
        decimal sgFromBrix = GravityMath.ExtractToSg(brixVal);
        AddFormulaIfMissing(formulas, GravityMath.BrixToSgFormula);
        return new GravityPair(sgFromBrix, brixVal, brixVal);
    }

    private static decimal? ResolveHopFormMultiplier(
        HopAdditionInput hop,
        string targetId,
        string fieldPrefix,
        List<CalculationDiagnostic> missingInputs,
        List<CalculationAssumption> assumptions
    )
    {
        if (hop.CustomUtilizationMultiplier.HasValue)
        {
            assumptions.Add(
                new CalculationAssumption(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"HopUtilizationMultiplier[{targetId}]"
                    ),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{hop.CustomUtilizationMultiplier.Value:0.###} (custom override for '{hop.Name}')"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );

            return hop.CustomUtilizationMultiplier.Value;
        }

        if (!hop.HopForm.HasValue)
        {
            missingInputs.Add(CreateMissingHopFormDiagnostic(hop, targetId, fieldPrefix));
            return null;
        }

        decimal multiplier = GetDefaultFormMultiplier(hop.HopForm.Value);
        assumptions.Add(
            new CalculationAssumption(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"HopUtilizationMultiplier[{targetId}]"
                ),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{multiplier:0.##} ({hop.HopForm.Value} policy for '{hop.Name}')"
                ),
                AssumptionSource.PolicyDefault
            )
        );

        return multiplier;
    }

    private static decimal GetDefaultFormMultiplier(HopForm form)
    {
        return form switch
        {
            HopForm.WholeLeaf => wholeLeafUtilizationMultiplier,
            HopForm.Plug => plugUtilizationMultiplier,
            _ => pelletUtilizationMultiplier,
        };
    }

    private static bool TryCalculateTinsethBignessFactor(
        decimal boilGravitySg,
        out decimal bignessFactor
    )
    {
        double exponent = (double)(boilGravitySg - 1.0m);
        if (!DecimalMath.TryPow(0.000125m, exponent, out decimal gravityTerm))
        {
            bignessFactor = 0m;
            return false;
        }

        bignessFactor = 1.65m * gravityTerm;
        return true;
    }

    private static bool TryCalculateRagerBaseUtilization(
        decimal effectiveMinutes,
        out decimal baseUtilization
    )
    {
        if (effectiveMinutes <= 0m)
        {
            baseUtilization = 0m;
            return true;
        }

        double arg = ((double)effectiveMinutes - 31.32d) / 18.27d;
        if (!DecimalMath.TryTanh(arg, out decimal tanhValue))
        {
            baseUtilization = 0m;
            return false;
        }

        decimal util = (18.11m + (13.86m * tanhValue)) / 100.0m;
        baseUtilization = util < 0m ? 0m : util;
        return true;
    }

    private static bool TryCalculateTinsethBoilTimeFactor(
        decimal boilMinutes,
        out decimal boilTimeFactor
    )
    {
        double exponent = -0.04d * (double)boilMinutes;
        if (!DecimalMath.TryExp(exponent, out decimal expTerm))
        {
            boilTimeFactor = 0m;
            return false;
        }

        boilTimeFactor = (1.0m - expTerm) / 4.15m;
        return true;
    }

    private static bool TryCalculateMalowickiTempFactor(decimal tempC, out decimal tempFactor)
    {
        double tempKelvin = (double)tempC + 273.15d;
        double exponent =
            -malowickiEaOverRKelvin * ((1.0d / tempKelvin) - (1.0d / boilingTempKelvin));
        return DecimalMath.TryExp(exponent, out tempFactor);
    }

    private static CalculationDiagnostic CreateMissingWhirlpoolTempDiagnostic(
        HopAdditionInput hop,
        string targetId,
        string fieldPrefix
    )
    {
        return new CalculationDiagnostic(
            DiagnosticCodes.MissingWhirlpoolTemperature,
            DiagnosticSeverity.MissingInput,
            $"{fieldPrefix}.{nameof(HopAdditionInput.WhirlpoolTemperatureC)}",
            string.Create(
                CultureInfo.InvariantCulture,
                $"WhirlpoolTemperatureC (°C) is required for whirlpool/hop-stand addition '{hop.Name}' ({targetId}) and is never defaulted silently."
            ),
            TargetId: targetId,
            ClarificationHint: "Ask for the wort temperature during the whirlpool/hop-stand in °C (commonly 75–90 °C).",
            RecommendedQuestion: string.Create(
                CultureInfo.InvariantCulture,
                $"At what temperature (in °C) are you steeping '{hop.Name}' during the whirlpool/hop-stand?"
            )
        );
    }

    private static CalculationDiagnostic CreateMissingHopAlphaDiagnostic(
        HopAdditionInput hop,
        string targetId,
        string fieldPrefix
    )
    {
        return new CalculationDiagnostic(
            DiagnosticCodes.MissingHopAlphaAcid,
            DiagnosticSeverity.MissingInput,
            $"{fieldPrefix}.{nameof(HopAdditionInput.AlphaAcidPercent)}",
            string.Create(
                CultureInfo.InvariantCulture,
                $"AlphaAcidPercent is missing for hop '{hop.Name}' ({targetId}) and is never defaulted to 0."
            ),
            TargetId: targetId,
            ClarificationHint: "Ask for the alpha acid percentage printed on the hop package.",
            RecommendedQuestion: string.Create(
                CultureInfo.InvariantCulture,
                $"What is the alpha acid (%) of '{hop.Name}'?"
            )
        );
    }

    private static CalculationDiagnostic CreateMissingHopFormDiagnostic(
        HopAdditionInput hop,
        string targetId,
        string fieldPrefix
    )
    {
        return new CalculationDiagnostic(
            DiagnosticCodes.MissingHopForm,
            DiagnosticSeverity.MissingInput,
            $"{fieldPrefix}.{nameof(HopAdditionInput.HopForm)}",
            string.Create(
                CultureInfo.InvariantCulture,
                $"HopForm is missing for hop '{hop.Name}' ({targetId}); Pellet (1.10x) is never assumed silently."
            ),
            TargetId: targetId,
            ClarificationHint: "Specify WholeLeaf (1.00x), Plug (1.02x), Pellet (1.10x), or an explicit CustomUtilizationMultiplier.",
            AllowedValues: allowedHopFormNames,
            RecommendedQuestion: string.Create(
                CultureInfo.InvariantCulture,
                $"Are you using '{hop.Name}' as pellets, whole leaf cones, or plugs?"
            )
        );
    }

    private static CalculatedMetric<decimal> CreateExactOrPartialMetric(
        decimal value,
        string unit,
        FormulaMetadata formula,
        bool isPartial,
        string? partialNote
    )
    {
        if (isPartial)
        {
            return CalculatedMetricFactory.Partial(
                value,
                unit,
                partialNote ?? "Partial result.",
                formula
            );
        }

        return CalculatedMetricFactory.Calculated(value, unit, formula);
    }

    private static void AddFormulaIfMissing(List<FormulaMetadata> formulas, FormulaMetadata formula)
    {
        if (!formulas.Contains(formula))
        {
            formulas.Add(formula);
        }
    }

    private static void MergeUniqueDiagnosticsAndMetadata<TData>(
        CalculationResult<TData> subResult,
        List<FormulaMetadata> formulas,
        List<CalculationAssumption> assumptions,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> missingInputs,
        List<CalculationDiagnostic> warnings
    )
    {
        for (int i = 0; i < subResult.FormulasUsed.Count; i++)
        {
            AddFormulaIfMissing(formulas, subResult.FormulasUsed[i]);
        }

        assumptions.AddRange(subResult.Assumptions);

        foreach (CalculationDiagnostic error in subResult.Errors)
        {
            AddDiagnosticIfMissing(errors, error);
        }

        foreach (CalculationDiagnostic missing in subResult.MissingInputs)
        {
            AddDiagnosticIfMissing(missingInputs, missing);
        }

        foreach (CalculationDiagnostic warning in subResult.Warnings)
        {
            AddDiagnosticIfMissing(warnings, warning);
        }
    }

    private static void AddDiagnosticIfMissing(
        List<CalculationDiagnostic> diagnostics,
        CalculationDiagnostic candidate
    )
    {
        for (int i = 0; i < diagnostics.Count; i++)
        {
            CalculationDiagnostic existing = diagnostics[i];
            if (
                existing.Code == candidate.Code
                && existing.Severity == candidate.Severity
                && existing.Field == candidate.Field
                && existing.Message == candidate.Message
                && existing.TargetId == candidate.TargetId
            )
            {
                return;
            }
        }

        diagnostics.Add(candidate);
    }

    private static void MergeDiagnosticsAndMetadata<TData>(
        CalculationResult<TData> subResult,
        List<FormulaMetadata> formulas,
        List<CalculationAssumption> assumptions,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> missingInputs,
        List<CalculationDiagnostic> warnings
    )
    {
        for (int i = 0; i < subResult.FormulasUsed.Count; i++)
        {
            AddFormulaIfMissing(formulas, subResult.FormulasUsed[i]);
        }

        assumptions.AddRange(subResult.Assumptions);
        errors.AddRange(subResult.Errors);
        missingInputs.AddRange(subResult.MissingInputs);
        warnings.AddRange(subResult.Warnings);
    }

    private static CalculationResult<TData> BuildResult<TData>(
        CalculationStatus status,
        TData? data,
        List<FormulaMetadata> formulas,
        List<CalculationAssumption> assumptions,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> missingInputs,
        List<CalculationDiagnostic> warnings
    )
    {
        return new CalculationResult<TData>(
            status,
            data,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    private readonly record struct GravityPair(decimal Sg, decimal Brix, decimal Plato);

    private readonly record struct ExtractEvaluation(
        decimal TotalExtractG,
        bool HasAnyIncludedFermentable,
        List<string> ExcludedIds
    );
}
