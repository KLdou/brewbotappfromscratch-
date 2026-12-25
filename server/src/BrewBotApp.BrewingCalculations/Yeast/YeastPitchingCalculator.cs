using System;
using System.Collections.Generic;
using System.Globalization;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Internal;

namespace BrewBotApp.BrewingCalculations.Yeast;

public sealed class YeastPitchingCalculator : IYeastPitchingCalculator
{
    private const decimal aleStandardPitchRate = 0.75m;
    private const decimal hybridOrStrongAlePitchRate = 1.00m;
    private const decimal lagerStandardPitchRate = 1.50m;
    private const decimal highGravityLagerPitchRate = 2.00m;
    private const decimal maxPitchRateAllowed = 5.00m;

    private const decimal monthlyLiquidSurvivalFactor = 0.79m;
    private const decimal daysPerMonth = 30.0m;
    private const decimal veryLowViabilityWarningPercent = 20.0m;

    private const decimal braukaiserLowInocThreshold = 1.4m;
    private const decimal braukaiserZeroGrowthThreshold = 3.5m;
    private const decimal braukaiserMaxYieldBillionPerGram = 1.4m;
    private const decimal braukaiserIntercept = 2.33m;
    private const decimal braukaiserSlope = 0.67m;

    private const decimal stirPlateMultiplier = 1.00m;
    private const decimal intermittentShakingMultiplier = 0.65m;
    private const decimal noAgitationMultiplier = 0.40m;

    private const decimal maxSgAllowed = 1.250m;
    private const decimal maxExtractAllowedBrix = 50.0m;
    private const decimal maxGravityConsistencyDeltaBrix = 0.25m;

    private static readonly string[] allowedStylePresetNames =
    [
        "AleStandard",
        "HybridOrStrongAle",
        "LagerStandard",
        "HighGravityLager",
    ];

    private static readonly string[] allowedAerationNames =
    [
        "NoAgitation",
        "IntermittentShaking",
        "StirPlate",
    ];

    private static readonly FormulaMetadata pitchRateFormula = new(
        "yeast_pitch_rate_white",
        "1.0.0",
        "Chris White & Jamil Zainasheff, Yeast (2010): Cells_B = rate * V_ml * °P / 1000",
        "Target yeast cell count, dry yeast mass, and liquid pack requirements"
    );

    private static readonly FormulaMetadata viabilityFormula = new(
        "yeast_viability_exponential",
        "1.0.0",
        "Chris White / Brewer's Friend exponential liquid yeast viability decay (21% per 30 days: 100 * 0.79^(days/30))",
        "Liquid yeast viability estimation by package age"
    );

    private static readonly FormulaMetadata starterBraukaiserFormula = new(
        "yeast_starter_braukaiser",
        "1.0.0",
        "Kai Troester (Braukaiser 2012), piecewise extract-based yeast starter growth model",
        "Yeast cell growth in wort starter with aeration method scaling"
    );

    public CalculationResult<YeastPitchingData> CalculatePitchingRate(YeastPitchingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [pitchRateFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.WortVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.WortVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"WortVolumeMl ({request.WortVolumeMl:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        GravityPair? og = ResolveGravityPair(
            request.OriginalGravitySg,
            request.OriginalGravityBrix,
            nameof(request.OriginalGravitySg),
            nameof(request.OriginalGravityBrix),
            DiagnosticCodes.MissingOriginalGravity,
            "Original Gravity (OriginalGravitySg or OriginalGravityBrix) is required to calculate yeast pitching rate.",
            "What is the Original Gravity (SG or °Brix) of your wort?",
            errors,
            missingInputs,
            formulas
        );

        if (request.StylePreset.HasValue && !Enum.IsDefined(request.StylePreset.Value))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.StylePreset),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported YeastStylePreset '{request.StylePreset.Value}'."
                    ),
                    AllowedValues: allowedStylePresetNames
                )
            );
        }

        if (
            request.PitchRateMillionCellsPerMlPerPlato.HasValue
            && (
                request.PitchRateMillionCellsPerMlPerPlato.Value <= 0m
                || request.PitchRateMillionCellsPerMlPerPlato.Value > maxPitchRateAllowed
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.PitchRateMillionCellsPerMlPerPlato),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"PitchRateMillionCellsPerMlPerPlato ({request.PitchRateMillionCellsPerMlPerPlato.Value:0.##}) must be > 0 and <= {maxPitchRateAllowed:0.##}."
                    )
                )
            );
        }

        if (!request.PitchRateMillionCellsPerMlPerPlato.HasValue && !request.StylePreset.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingPitchRate,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.PitchRateMillionCellsPerMlPerPlato),
                    "Either an explicit PitchRateMillionCellsPerMlPerPlato or a StylePreset (AleStandard=0.75, HybridOrStrongAle=1.0, LagerStandard=1.5, HighGravityLager=2.0) is required.",
                    AllowedValues: allowedStylePresetNames,
                    RecommendedQuestion: "Are you brewing an ale (0.75 M/ml/°P), hybrid/strong ale (1.0), or lager (1.5–2.0)?"
                )
            );
        }

        if (
            request.DryYeastCellsPerGramBillion.HasValue
            && request.DryYeastCellsPerGramBillion.Value <= 0m
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveCellCount,
                    DiagnosticSeverity.Error,
                    nameof(request.DryYeastCellsPerGramBillion),
                    "DryYeastCellsPerGramBillion must be greater than 0."
                )
            );
        }

        if (request.DryYeastPackMassG.HasValue && request.DryYeastPackMassG.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeMass,
                    DiagnosticSeverity.Error,
                    nameof(request.DryYeastPackMassG),
                    "DryYeastPackMassG must be greater than 0 g."
                )
            );
        }

        if (request.DryYeastPackMassG.HasValue && !request.DryYeastCellsPerGramBillion.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingDryYeastCellDensity,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.DryYeastCellsPerGramBillion),
                    "DryYeastCellsPerGramBillion is required to calculate dry yeast mass and pack count (e.g., 10 B/g conservative or 20 B/g fresh manufacturer spec).",
                    RecommendedQuestion: "What viable cell count per gram (in billions/g, typically 10–20 B/g) should be assumed for your dry yeast?"
                )
            );
        }

        if (
            request.LiquidPackInitialCellsBillion.HasValue
            && request.LiquidPackInitialCellsBillion.Value <= 0m
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveCellCount,
                    DiagnosticSeverity.Error,
                    nameof(request.LiquidPackInitialCellsBillion),
                    "LiquidPackInitialCellsBillion must be greater than 0."
                )
            );
        }

        if (request.LiquidYeastAgeDays.HasValue && request.LiquidYeastAgeDays.Value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeTime,
                    DiagnosticSeverity.Error,
                    nameof(request.LiquidYeastAgeDays),
                    "LiquidYeastAgeDays cannot be negative."
                )
            );
        }

        if (request.LiquidPackInitialCellsBillion.HasValue && !request.LiquidYeastAgeDays.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingYeastAge,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.LiquidYeastAgeDays),
                    "LiquidYeastAgeDays is required to compute liquid yeast viability and viable cells per pack.",
                    RecommendedQuestion: "How many days old is your liquid yeast pack (from the manufacture date)?"
                )
            );
        }

        if (request.LiquidYeastAgeDays.HasValue && !request.LiquidPackInitialCellsBillion.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingLiquidYeastPackSize,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.LiquidPackInitialCellsBillion),
                    "LiquidPackInitialCellsBillion is required alongside LiquidYeastAgeDays (commonly 100 B or 200 B cells per fresh pack).",
                    RecommendedQuestion: "How many billion cells does a fresh pack of your liquid yeast contain (e.g., 100 B or 200 B)?"
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<YeastPitchingData>(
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
            !og.HasValue
            || (
                !request.PitchRateMillionCellsPerMlPerPlato.HasValue
                && !request.StylePreset.HasValue
            )
        )
        {
            return BuildResult<YeastPitchingData>(
                CalculationStatus.Unavailable,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal pitchRate;
        if (request.PitchRateMillionCellsPerMlPerPlato.HasValue)
        {
            pitchRate = request.PitchRateMillionCellsPerMlPerPlato.Value;
            assumptions.Add(
                new CalculationAssumption(
                    "PitchRate",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{pitchRate:0.##} million cells / ml / °Plato (explicit)"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else
        {
            pitchRate = request.StylePreset!.Value switch
            {
                YeastStylePreset.AleStandard => aleStandardPitchRate,
                YeastStylePreset.HybridOrStrongAle => hybridOrStrongAlePitchRate,
                YeastStylePreset.LagerStandard => lagerStandardPitchRate,
                _ => highGravityLagerPitchRate,
            };
            assumptions.Add(
                new CalculationAssumption(
                    "PitchRate",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{pitchRate:0.##} million cells / ml / °Plato ({request.StylePreset.Value} preset)"
                    ),
                    AssumptionSource.PolicyDefault
                )
            );
        }

        decimal requiredCellsBillion =
            (pitchRate * request.WortVolumeMl * og.Value.Plato) / 1000.0m;

        CalculatedMetric<decimal> dryYeastGMetric;
        CalculatedMetric<decimal> dryPacksMetric;
        if (request.DryYeastCellsPerGramBillion.HasValue)
        {
            decimal dryG = requiredCellsBillion / request.DryYeastCellsPerGramBillion.Value;
            dryYeastGMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(dryG, 2),
                "g",
                pitchRateFormula
            );

            if (request.DryYeastPackMassG.HasValue)
            {
                decimal dryPacks = dryG / request.DryYeastPackMassG.Value;
                dryPacksMetric = CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(dryPacks, 2),
                    "packs",
                    pitchRateFormula
                );
            }
            else
            {
                dryPacksMetric = CalculatedMetricFactory.Unavailable<decimal>(
                    "packs",
                    "DryYeastPackMassG was not provided (e.g., 11.5 g)."
                );
            }
        }
        else
        {
            dryYeastGMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "g",
                "DryYeastCellsPerGramBillion was not provided."
            );
            dryPacksMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "packs",
                "DryYeastCellsPerGramBillion and/or DryYeastPackMassG were not provided."
            );
        }

        CalculatedMetric<decimal> viabilityMetric;
        CalculatedMetric<decimal> viablePerPackMetric;
        CalculatedMetric<decimal> liquidPacksMetric;

        if (request.LiquidPackInitialCellsBillion.HasValue && request.LiquidYeastAgeDays.HasValue)
        {
            double months = (double)(request.LiquidYeastAgeDays.Value / daysPerMonth);
            if (!DecimalMath.TryPow(monthlyLiquidSurvivalFactor, months, out decimal survivalRatio))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NumericOverflow,
                        DiagnosticSeverity.Error,
                        nameof(request.LiquidYeastAgeDays),
                        "Numeric overflow while computing liquid yeast viability."
                    )
                );
                return BuildResult<YeastPitchingData>(
                    CalculationStatus.InvalidInput,
                    null,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }

            decimal viabilityPct = survivalRatio * 100.0m;
            decimal viablePerPack = request.LiquidPackInitialCellsBillion.Value * survivalRatio;
            formulas.Add(viabilityFormula);

            if (viabilityPct < veryLowViabilityWarningPercent)
            {
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.VeryLowYeastViabilityWarning,
                        DiagnosticSeverity.Warning,
                        nameof(request.LiquidYeastAgeDays),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Estimated liquid yeast viability is very low ({viabilityPct:0.##}% at {request.LiquidYeastAgeDays.Value:0.#} days old); a multi-step starter or fresh yeast is strongly recommended."
                        )
                    )
                );
            }

            viabilityMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(viabilityPct, 2),
                "%",
                viabilityFormula
            );
            viablePerPackMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(viablePerPack, 2),
                "billion cells",
                viabilityFormula
            );

            if (viablePerPack > 0m)
            {
                decimal liquidPacks = requiredCellsBillion / viablePerPack;
                liquidPacksMetric = CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(liquidPacks, 2),
                    "packs",
                    viabilityFormula
                );
            }
            else
            {
                liquidPacksMetric = CalculatedMetricFactory.Unavailable<decimal>(
                    "packs",
                    "Viable cells per pack reached 0."
                );
            }
        }
        else
        {
            viabilityMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "%",
                "Liquid yeast pack size and/or age were not provided."
            );
            viablePerPackMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "billion cells",
                "Liquid yeast pack size and/or age were not provided."
            );
            liquidPacksMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "packs",
                "Liquid yeast pack size and/or age were not provided."
            );
        }

        YeastPitchingData data = new(
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(pitchRate, 2),
                "M cells/ml/°P",
                pitchRateFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(requiredCellsBillion, 2),
                "billion cells",
                pitchRateFormula
            ),
            dryYeastGMetric,
            dryPacksMetric,
            viabilityMetric,
            viablePerPackMetric,
            liquidPacksMetric
        );

        CalculationStatus status =
            missingInputs.Count == 0 ? CalculationStatus.Success : CalculationStatus.Partial;

        return BuildResult(status, data, formulas, assumptions, errors, missingInputs, warnings);
    }

    public CalculationResult<YeastStarterData> CalculateYeastStarter(YeastStarterRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [starterBraukaiserFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.TargetCellsBillion <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveCellCount,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetCellsBillion),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"TargetCellsBillion ({request.TargetCellsBillion:0.##}) must be greater than 0."
                    )
                )
            );
        }

        if (request.InitialViableCellsBillion <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveCellCount,
                    DiagnosticSeverity.Error,
                    nameof(request.InitialViableCellsBillion),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"InitialViableCellsBillion ({request.InitialViableCellsBillion:0.##}) must be greater than 0."
                    )
                )
            );
        }

        if (request.StarterVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.StarterVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"StarterVolumeMl ({request.StarterVolumeMl:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        GravityPair? starterGravity = ResolveGravityPair(
            request.StarterGravitySg,
            request.StarterGravityBrix,
            nameof(request.StarterGravitySg),
            nameof(request.StarterGravityBrix),
            DiagnosticCodes.MissingStarterGravity,
            "Starter wort gravity (StarterGravitySg or StarterGravityBrix) is required (typically 1.036–1.040 SG) and is never defaulted silently.",
            "What gravity (SG or °Brix, commonly 1.036–1.040 SG) will you make your yeast starter at?",
            errors,
            missingInputs,
            formulas
        );

        if (!request.AerationMethod.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingStarterAerationMethod,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.AerationMethod),
                    "AerationMethod (NoAgitation, IntermittentShaking, or StirPlate) is required for yeast starter growth estimation.",
                    AllowedValues: allowedAerationNames,
                    RecommendedQuestion: "Will your starter be on a stir plate, intermittently shaken, or static (no agitation)?"
                )
            );
        }
        else if (!Enum.IsDefined(request.AerationMethod.Value))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.AerationMethod),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported YeastAerationMethod '{request.AerationMethod.Value}'."
                    ),
                    AllowedValues: allowedAerationNames
                )
            );
        }

        if (
            request.DmeExtractPercent.HasValue
            && (request.DmeExtractPercent.Value <= 0m || request.DmeExtractPercent.Value > 100m)
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.DmeExtractPercent),
                    "DmeExtractPercent must be > 0% and <= 100% (typically ~95% for dry malt extract)."
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<YeastStarterData>(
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
            return BuildResult<YeastStarterData>(
                CalculationStatus.Unavailable,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal extractMassG =
            request.StarterVolumeMl
            * starterGravity!.Value.Sg
            * (starterGravity.Value.Plato / 100.0m);
        decimal inoculationRate = request.InitialViableCellsBillion / extractMassG;

        decimal baseYieldPerGram;
        if (inoculationRate < braukaiserLowInocThreshold)
        {
            baseYieldPerGram = braukaiserMaxYieldBillionPerGram;
        }
        else if (inoculationRate < braukaiserZeroGrowthThreshold)
        {
            baseYieldPerGram = braukaiserIntercept - (braukaiserSlope * inoculationRate);
            if (baseYieldPerGram <= 0m)
            {
                baseYieldPerGram = 0m;
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.HighInoculationZeroGrowthWarning,
                        DiagnosticSeverity.Warning,
                        nameof(request.StarterVolumeMl),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Inoculation rate ({inoculationRate:0.##} B cells / g extract) yields 0 net cell growth under the Braukaiser model. Increase starter volume."
                        )
                    )
                );
            }
        }
        else
        {
            baseYieldPerGram = 0m;
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.HighInoculationZeroGrowthWarning,
                    DiagnosticSeverity.Warning,
                    nameof(request.StarterVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Inoculation rate ({inoculationRate:0.##} B cells / g extract) meets or exceeds {braukaiserZeroGrowthThreshold:0.#} B/g; Braukaiser model predicts 0 net cell growth. Increase starter volume."
                    )
                )
            );
        }

        decimal aerationMultiplier = request.AerationMethod!.Value switch
        {
            YeastAerationMethod.StirPlate => stirPlateMultiplier,
            YeastAerationMethod.IntermittentShaking => intermittentShakingMultiplier,
            _ => noAgitationMultiplier,
        };

        assumptions.Add(
            new CalculationAssumption(
                nameof(request.AerationMethod),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{request.AerationMethod.Value} (yield multiplier {aerationMultiplier:0.##}x relative to Braukaiser stir-plate curve)"
                ),
                AssumptionSource.PolicyDefault
            )
        );

        decimal newCellsBillion = extractMassG * baseYieldPerGram * aerationMultiplier;
        decimal finalCellsBillion = request.InitialViableCellsBillion + newCellsBillion;
        decimal growthFactor = finalCellsBillion / request.InitialViableCellsBillion;
        decimal surplusOrDeficit = finalCellsBillion - request.TargetCellsBillion;
        bool meetsTarget = finalCellsBillion >= request.TargetCellsBillion;

        if (!meetsTarget)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.StarterDoesNotMeetTargetWarning,
                    DiagnosticSeverity.Warning,
                    nameof(YeastStarterData.FinalCellsBillion),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Starter yields {finalCellsBillion:0.##} B cells, which is {Math.Abs(surplusOrDeficit):0.##} B cells short of TargetCellsBillion ({request.TargetCellsBillion:0.##} B)."
                    ),
                    ClarificationHint: "Increase starter volume, use a stir plate, pitch an additional yeast pack, or build a 2-step starter."
                )
            );
        }

        CalculatedMetric<decimal> dmeMetric = request.DmeExtractPercent.HasValue
            ? CalculatedMetricFactory.Calculated(
                DecimalMath.Round(extractMassG / (request.DmeExtractPercent.Value / 100.0m), 2),
                "g",
                starterBraukaiserFormula
            )
            : CalculatedMetricFactory.Unavailable<decimal>(
                "g",
                "DmeExtractPercent was not provided (e.g., 95% for DME)."
            );

        YeastStarterData data = new(
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(extractMassG, 2),
                "g",
                starterBraukaiserFormula
            ),
            dmeMetric,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(inoculationRate, 4),
                "B cells/g",
                starterBraukaiserFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(growthFactor, 2),
                "ratio",
                starterBraukaiserFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(newCellsBillion, 2),
                "billion cells",
                starterBraukaiserFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(finalCellsBillion, 2),
                "billion cells",
                starterBraukaiserFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(surplusOrDeficit, 2),
                "billion cells",
                starterBraukaiserFormula
            ),
            meetsTarget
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

    private static GravityPair? ResolveGravityPair(
        decimal? sgInput,
        decimal? brixInput,
        string sgField,
        string brixField,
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
            missingInputs.Add(
                new CalculationDiagnostic(
                    missingCode,
                    DiagnosticSeverity.MissingInput,
                    sgField,
                    missingMessage,
                    RecommendedQuestion: missingQuestion
                )
            );
            return null;
        }

        bool validSg = false;
        bool validBrix = false;

        if (sgInput.HasValue)
        {
            if (sgInput.Value <= 1.000m || sgInput.Value > maxSgAllowed)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangeGravity,
                        DiagnosticSeverity.Error,
                        sgField,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{sgField} ({sgInput.Value:0.#####} SG) must be > 1.000 and <= {maxSgAllowed:0.000} SG."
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
            if (brixInput.Value <= 0m || brixInput.Value > maxExtractAllowedBrix)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangeGravity,
                        DiagnosticSeverity.Error,
                        brixField,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{brixField} ({brixInput.Value:0.###} °Brix) must be > 0 and <= {maxExtractAllowedBrix:0.#} °Brix."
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
            if (Math.Abs(brixInput!.Value - derivedBrix) > maxGravityConsistencyDeltaBrix)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.ConflictingInputs,
                        DiagnosticSeverity.Error,
                        sgField,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{sgField} ({sgInput.Value:0.00000} SG) conflicts with {brixField} ({brixInput.Value:0.###} °Brix)."
                        )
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
            decimal plato = GravityMath.SgToPlato(sg);
            AddFormulaIfMissing(formulas, GravityMath.SgToPlatoFormula);
            return new GravityPair(sg, plato);
        }

        decimal brixVal = brixInput!.Value;
        decimal sgFromBrix = GravityMath.ExtractToSg(brixVal);
        AddFormulaIfMissing(formulas, GravityMath.BrixToSgFormula);
        return new GravityPair(sgFromBrix, brixVal);
    }

    private static void AddFormulaIfMissing(List<FormulaMetadata> formulas, FormulaMetadata formula)
    {
        if (!formulas.Contains(formula))
        {
            formulas.Add(formula);
        }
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

    private readonly record struct GravityPair(decimal Sg, decimal Plato);
}
