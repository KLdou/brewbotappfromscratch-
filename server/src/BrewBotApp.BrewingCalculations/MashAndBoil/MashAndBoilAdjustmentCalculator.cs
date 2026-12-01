using System;
using System.Collections.Generic;
using System.Globalization;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Internal;

namespace BrewBotApp.BrewingCalculations.MashAndBoil;

public sealed class MashAndBoilAdjustmentCalculator : IMashAndBoilAdjustmentCalculator
{
    private const decimal maltSpecificHeatRatio = 0.41m;
    private const decimal grainDisplacementMlPerG = 0.67m;
    private const decimal secondsPerHour = 3600m;
    private const decimal minTempC = -20m;
    private const decimal maxLiquidTempC = 100m;
    private const decimal minSgAllowed = 0.980m;
    private const decimal maxSgAllowed = 1.250m;
    private const decimal maxExtractAllowedBrix = 50.0m;
    private const decimal maxGravityConsistencyDeltaBrix = 0.25m;

    private static readonly FormulaMetadata strikeWaterFormula = new(
        "strike_water_palmer",
        "1.0.0",
        "John Palmer, How to Brew (metric heat balance with malt specific heat ratio 0.41)",
        "Strike water temperature to reach initial mash rest temperature"
    );

    private static readonly FormulaMetadata stepInfusionFormula = new(
        "step_infusion_palmer",
        "1.0.0",
        "John Palmer, How to Brew (step infusion water volume heat balance)",
        "Hot/boiling water addition volume to raise mash temperature between rests"
    );

    private static readonly FormulaMetadata wortAdjustmentFormula = new(
        "wort_dilution_boiloff_extract_balance",
        "1.0.0",
        "Dissolved extract mass conservation m_ext = V * SG * (P / 100)",
        "Wort gravity recalculation for dilution, boil-off concentration, or extract/DME addition"
    );

    public CalculationResult<StrikeWaterData> CalculateStrikeWaterTemperature(
        StrikeWaterRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [strikeWaterFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.GrainMassG <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeMass,
                    DiagnosticSeverity.Error,
                    nameof(request.GrainMassG),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"GrainMassG ({request.GrainMassG:0.##} g) must be greater than 0 g."
                    ),
                    RecommendedQuestion: "What is the total mass of milled grain in grams?"
                )
            );
        }

        if (request.MashWaterMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.MashWaterMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"MashWaterMl ({request.MashWaterMl:0.##} ml) must be greater than 0 ml."
                    ),
                    RecommendedQuestion: "What volume of strike water (in ml) are you using for the mash?"
                )
            );
        }

        ValidateTemp(request.GrainTempC, nameof(request.GrainTempC), minTempC, 80m, errors);
        ValidateTemp(
            request.TargetMashTempC,
            nameof(request.TargetMashTempC),
            0m,
            maxLiquidTempC,
            errors
        );

        if (
            request.MashTunThermalMassGWaterEquivalent.HasValue
            && request.MashTunThermalMassGWaterEquivalent.Value < 0m
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeMass,
                    DiagnosticSeverity.Error,
                    nameof(request.MashTunThermalMassGWaterEquivalent),
                    "MashTunThermalMassGWaterEquivalent cannot be negative."
                )
            );
        }

        if (request.MashTunInitialTempC.HasValue)
        {
            ValidateTemp(
                request.MashTunInitialTempC.Value,
                nameof(request.MashTunInitialTempC),
                minTempC,
                maxLiquidTempC,
                errors
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<StrikeWaterData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal tunThermalMassG = request.MashTunThermalMassGWaterEquivalent ?? 0m;
        decimal tunTempC = request.MashTunInitialTempC ?? request.GrainTempC;

        assumptions.Add(
            new CalculationAssumption(
                "MaltSpecificHeatRatio",
                "0.41 (c_p,malt / c_p,water, Palmer)",
                AssumptionSource.PolicyDefault
            )
        );

        if (request.MashTunThermalMassGWaterEquivalent.HasValue)
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.MashTunThermalMassGWaterEquivalent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{tunThermalMassG:0.##} g water eq. at {tunTempC:0.##} °C"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.MashTunThermalMassGWaterEquivalent),
                    "Not specified; calculated for preheated/adiabatic mash tun (0 g water eq.).",
                    AssumptionSource.Unknown
                )
            );
        }

        decimal numerator =
            (
                maltSpecificHeatRatio
                * request.GrainMassG
                * (request.TargetMashTempC - request.GrainTempC)
            ) + (tunThermalMassG * (request.TargetMashTempC - tunTempC));
        decimal strikeTempC = request.TargetMashTempC + (numerator / request.MashWaterMl);

        if (strikeTempC > maxLiquidTempC)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.StrikeWaterAboveBoilingWarning,
                    DiagnosticSeverity.Warning,
                    nameof(StrikeWaterData.StrikeWaterTempC),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Required strike water temperature ({strikeTempC:0.##} °C) exceeds water's boiling point (100 °C)."
                    ),
                    ClarificationHint: "Increase strike water volume (higher water-to-grain ratio), preheat the mash tun, or warm the grain."
                )
            );
        }

        decimal ratioMlPerG = request.MashWaterMl / request.GrainMassG;
        decimal mashTotalVolumeMl =
            request.MashWaterMl + (request.GrainMassG * grainDisplacementMlPerG);

        StrikeWaterData data = new(
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(strikeTempC, 2),
                "°C",
                strikeWaterFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(ratioMlPerG, 2),
                "ml/g",
                strikeWaterFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(mashTotalVolumeMl, 2),
                "ml",
                strikeWaterFormula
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

    public CalculationResult<StepInfusionData> CalculateStepInfusion(StepInfusionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [stepInfusionFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.GrainMassG <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeMass,
                    DiagnosticSeverity.Error,
                    nameof(request.GrainMassG),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"GrainMassG ({request.GrainMassG:0.##} g) must be greater than 0 g."
                    )
                )
            );
        }

        if (request.CurrentMashWaterMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.CurrentMashWaterMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"CurrentMashWaterMl ({request.CurrentMashWaterMl:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        ValidateTemp(
            request.CurrentMashTempC,
            nameof(request.CurrentMashTempC),
            0m,
            maxLiquidTempC,
            errors
        );
        ValidateTemp(
            request.TargetMashTempC,
            nameof(request.TargetMashTempC),
            0m,
            maxLiquidTempC,
            errors
        );
        ValidateTemp(
            request.InfusionWaterTempC,
            nameof(request.InfusionWaterTempC),
            0m,
            maxLiquidTempC,
            errors
        );

        if (
            request.MashTunThermalMassGWaterEquivalent.HasValue
            && request.MashTunThermalMassGWaterEquivalent.Value < 0m
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeMass,
                    DiagnosticSeverity.Error,
                    nameof(request.MashTunThermalMassGWaterEquivalent),
                    "MashTunThermalMassGWaterEquivalent cannot be negative."
                )
            );
        }

        if (request.TargetMashTempC <= request.CurrentMashTempC)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.TargetTempBelowCurrentMash,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetMashTempC),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"TargetMashTempC ({request.TargetMashTempC:0.##} °C) must be higher than CurrentMashTempC ({request.CurrentMashTempC:0.##} °C) for hot water step infusion."
                    )
                )
            );
        }

        if (request.InfusionWaterTempC <= request.TargetMashTempC)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.InfusionTempNotAboveTarget,
                    DiagnosticSeverity.Error,
                    nameof(request.InfusionWaterTempC),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"InfusionWaterTempC ({request.InfusionWaterTempC:0.##} °C) must be strictly greater than TargetMashTempC ({request.TargetMashTempC:0.##} °C)."
                    ),
                    ClarificationHint: "Use hotter infusion water (e.g., 100 °C boiling water) or direct heat / decoction."
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<StepInfusionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal tunThermalMassG = request.MashTunThermalMassGWaterEquivalent ?? 0m;
        assumptions.Add(
            new CalculationAssumption(
                "MaltSpecificHeatRatio",
                "0.41 (c_p,malt / c_p,water, Palmer)",
                AssumptionSource.PolicyDefault
            )
        );

        decimal thermalMass =
            (maltSpecificHeatRatio * request.GrainMassG)
            + request.CurrentMashWaterMl
            + tunThermalMassG;
        decimal infusionWaterMl =
            ((request.TargetMashTempC - request.CurrentMashTempC) * thermalMass)
            / (request.InfusionWaterTempC - request.TargetMashTempC);
        decimal newTotalWaterMl = request.CurrentMashWaterMl + infusionWaterMl;
        decimal newRatioMlPerG = newTotalWaterMl / request.GrainMassG;
        decimal newMashTotalVolumeMl =
            newTotalWaterMl + (request.GrainMassG * grainDisplacementMlPerG);

        StepInfusionData data = new(
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(infusionWaterMl, 2),
                "ml",
                stepInfusionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(newTotalWaterMl, 2),
                "ml",
                stepInfusionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(newRatioMlPerG, 2),
                "ml/g",
                stepInfusionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(newMashTotalVolumeMl, 2),
                "ml",
                stepInfusionFormula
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

    public CalculationResult<WortGravityAdjustmentData> CalculateWortGravityAdjustment(
        WortGravityAdjustmentRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [wortAdjustmentFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.CurrentVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.CurrentVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"CurrentVolumeMl ({request.CurrentVolumeMl:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        GravityPair? currentGravity = ResolveGravityPair(
            request.CurrentGravitySg,
            request.CurrentGravityBrix,
            nameof(request.CurrentGravitySg),
            nameof(request.CurrentGravityBrix),
            requireAboveWater: false,
            DiagnosticCodes.MissingOriginalGravity,
            "Current wort gravity (CurrentGravitySg or CurrentGravityBrix) is required.",
            "What is the current gravity (in SG or °Brix) of your wort?",
            errors,
            missingInputs,
            formulas
        );

        bool hasTargetGravity =
            request.TargetGravitySg.HasValue || request.TargetGravityBrix.HasValue;
        bool hasForwardVolume =
            request.NewVolumeMl.HasValue
            || request.AddedWaterMl.HasValue
            || request.BoilOffVolumeMl.HasValue;

        if (hasTargetGravity && hasForwardVolume)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.ConflictingInputs,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetGravitySg),
                    "Provide either a target gravity (TargetGravitySg/Brix) OR a volume change (NewVolumeMl / AddedWaterMl / BoilOffVolumeMl), not both."
                )
            );
        }

        if (!hasTargetGravity && !hasForwardVolume)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingAdjustmentGoal,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.TargetGravitySg),
                    "Specify either a TargetGravity (SG/°Brix) to solve for water/boil-off/DME, or a volume change (NewVolumeMl, AddedWaterMl, or BoilOffVolumeMl) to compute the resulting gravity.",
                    RecommendedQuestion: "What target gravity (SG or °Brix) are you aiming for, or how much water are you adding/boiling off (in ml)?"
                )
            );
        }

        int forwardSpecCount =
            (request.NewVolumeMl.HasValue ? 1 : 0)
            + (request.AddedWaterMl.HasValue ? 1 : 0)
            + (request.BoilOffVolumeMl.HasValue ? 1 : 0);
        if (forwardSpecCount > 1)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.ConflictingInputs,
                    DiagnosticSeverity.Error,
                    nameof(request.NewVolumeMl),
                    "Provide at most one of NewVolumeMl, AddedWaterMl, or BoilOffVolumeMl."
                )
            );
        }

        if (request.NewVolumeMl.HasValue && request.NewVolumeMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.NewVolumeMl),
                    "NewVolumeMl must be greater than 0 ml."
                )
            );
        }

        if (request.AddedWaterMl.HasValue && request.AddedWaterMl.Value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.AddedWaterMl),
                    "AddedWaterMl cannot be negative."
                )
            );
        }

        if (request.BoilOffVolumeMl.HasValue && request.BoilOffVolumeMl.Value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.BoilOffVolumeMl),
                    "BoilOffVolumeMl cannot be negative."
                )
            );
        }

        if (request.BoilOffMlPerHour.HasValue && request.BoilOffMlPerHour.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.BoilOffMlPerHour),
                    "BoilOffMlPerHour must be greater than 0 ml/h."
                )
            );
        }

        if (
            request.ExtractAdditionYieldPercent.HasValue
            && (
                request.ExtractAdditionYieldPercent.Value <= 0m
                || request.ExtractAdditionYieldPercent.Value > 100m
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.ExtractAdditionYieldPercent),
                    "ExtractAdditionYieldPercent must be > 0% and <= 100% (e.g., ~95% for DME, 100% for dry sucrose)."
                )
            );
        }

        GravityPair? targetGravity = null;
        if (hasTargetGravity)
        {
            targetGravity = ResolveGravityPair(
                request.TargetGravitySg,
                request.TargetGravityBrix,
                nameof(request.TargetGravitySg),
                nameof(request.TargetGravityBrix),
                requireAboveWater: true,
                DiagnosticCodes.MissingAdjustmentGoal,
                string.Empty,
                string.Empty,
                errors,
                missingInputs,
                formulas
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<WortGravityAdjustmentData>(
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
            return BuildResult<WortGravityAdjustmentData>(
                CalculationStatus.Unavailable,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal currentMassG = request.CurrentVolumeMl * currentGravity!.Value.Sg;
        decimal currentExtractG = currentMassG * (currentGravity.Value.Plato / 100m);

        if (hasForwardVolume)
        {
            decimal resultingVolumeMl =
                request.NewVolumeMl
                ?? (
                    request.AddedWaterMl.HasValue
                        ? request.CurrentVolumeMl + request.AddedWaterMl.Value
                        : request.CurrentVolumeMl - request.BoilOffVolumeMl!.Value
                );

            if (resultingVolumeMl <= 0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeCalculatedVolume,
                        DiagnosticSeverity.Error,
                        nameof(request.BoilOffVolumeMl),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Resulting wort volume ({resultingVolumeMl:0.##} ml) must be greater than 0 ml."
                        )
                    )
                );
                return BuildResult<WortGravityAdjustmentData>(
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
                !GravityMath.TrySolvePlatoFromExtractAndVolume(
                    currentExtractG,
                    resultingVolumeMl,
                    out decimal resultingPlato
                )
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.FormulaRangeExceeded,
                        DiagnosticSeverity.Error,
                        nameof(request.BoilOffVolumeMl),
                        "Resulting wort concentration exceeds the physically valid °Plato/SG model range."
                    )
                );
                return BuildResult<WortGravityAdjustmentData>(
                    CalculationStatus.InvalidInput,
                    null,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }

            decimal resultingSg = GravityMath.ExtractToSg(resultingPlato);
            decimal resultingBrix = GravityMath.SgToBrix(resultingSg);
            AddFormulaIfMissing(formulas, GravityMath.PlatoToSgFormula);
            AddFormulaIfMissing(formulas, GravityMath.SgToBrixFormula);

            WortGravityAdjustmentData forwardData = new(
                WortAdjustmentAction.ForwardVolumeChange,
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(currentExtractG, 2),
                    "g",
                    wortAdjustmentFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(resultingVolumeMl, 2),
                    "ml",
                    wortAdjustmentFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ml",
                    "Forward volume change mode; see ResultingVolumeMl."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ml",
                    "Forward volume change mode; see ResultingVolumeMl."
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(resultingSg, 5),
                    "SG",
                    GravityMath.PlatoToSgFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(resultingBrix, 3),
                    "°Brix",
                    GravityMath.SgToBrixFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(resultingPlato, 3),
                    "°Plato",
                    wortAdjustmentFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>("ml", "Forward volume change mode."),
                CalculatedMetricFactory.Unavailable<decimal>("ml", "Forward volume change mode."),
                CalculatedMetricFactory.Unavailable<decimal>("s", "Forward volume change mode."),
                null,
                CalculatedMetricFactory.Unavailable<decimal>("g", "Forward volume change mode.")
            );

            return BuildResult(
                CalculationStatus.Success,
                forwardData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal targetPlatoFraction = targetGravity!.Value.Plato / 100m;
        decimal targetExtractDensityGPerMl = targetGravity.Value.Sg * targetPlatoFraction;
        decimal targetVolumeByWaterBalanceMl = currentExtractG / targetExtractDensityGPerMl;
        decimal volumeDiffMl = targetVolumeByWaterBalanceMl - request.CurrentVolumeMl;

        if (Math.Abs(volumeDiffMl) < 0.5m)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NoAdjustmentNeeded,
                    DiagnosticSeverity.Warning,
                    nameof(request.TargetGravitySg),
                    "Current wort gravity already matches TargetGravity; no dilution, boil-off, or extract addition is required."
                )
            );

            CalculatedMetric<decimal> unchangedVolumeMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(request.CurrentVolumeMl, 2),
                "ml",
                wortAdjustmentFormula
            );

            WortGravityAdjustmentData noOpData = new(
                WortAdjustmentAction.None,
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(currentExtractG, 2),
                    "g",
                    wortAdjustmentFormula
                ),
                unchangedVolumeMetric,
                unchangedVolumeMetric,
                unchangedVolumeMetric,
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(targetGravity.Value.Sg, 5),
                    "SG"
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(targetGravity.Value.Brix, 3),
                    "°Brix"
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(targetGravity.Value.Plato, 3),
                    "°Plato"
                ),
                CalculatedMetricFactory.Calculated(0m, "ml", wortAdjustmentFormula),
                CalculatedMetricFactory.Calculated(0m, "ml", wortAdjustmentFormula),
                CalculatedMetricFactory.Calculated(0m, "s", wortAdjustmentFormula),
                TimeSpan.Zero,
                CalculatedMetricFactory.Calculated(0m, "g", wortAdjustmentFormula)
            );

            return BuildResult(
                CalculationStatus.Success,
                noOpData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (volumeDiffMl > 0m)
        {
            WortGravityAdjustmentData diluteData = new(
                WortAdjustmentAction.DiluteWithWater,
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(currentExtractG, 2),
                    "g",
                    wortAdjustmentFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(targetVolumeByWaterBalanceMl, 2),
                    "ml",
                    wortAdjustmentFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ml",
                    "Dilution scenario; boil-off is not applicable."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ml",
                    "Dilution scenario; extract addition is not applicable."
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(targetGravity.Value.Sg, 5),
                    "SG"
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(targetGravity.Value.Brix, 3),
                    "°Brix"
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(targetGravity.Value.Plato, 3),
                    "°Plato"
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(volumeDiffMl, 2),
                    "ml",
                    wortAdjustmentFormula
                ),
                CalculatedMetricFactory.Calculated(0m, "ml", wortAdjustmentFormula),
                CalculatedMetricFactory.Calculated(0m, "s", wortAdjustmentFormula),
                TimeSpan.Zero,
                CalculatedMetricFactory.Calculated(0m, "g", wortAdjustmentFormula)
            );

            return BuildResult(
                CalculationStatus.Success,
                diluteData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        // Scenario A (boil-off): remove water while conserving currentExtractG
        decimal requiredBoilOffMl = -volumeDiffMl;
        CalculatedMetric<decimal> boilSecondsMetric;
        TimeSpan? boilDuration = null;

        if (request.BoilOffMlPerHour.HasValue)
        {
            decimal boilSecondsRaw =
                (requiredBoilOffMl / request.BoilOffMlPerHour.Value) * secondsPerHour;
            decimal boilSeconds = DecimalMath.Round(boilSecondsRaw, 1);
            boilDuration = DecimalMath.SecondsToTimeSpan(boilSeconds);
            boilSecondsMetric = CalculatedMetricFactory.Calculated(
                boilSeconds,
                "s",
                wortAdjustmentFormula
            );
        }
        else
        {
            boilSecondsMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "s",
                "BoilOffMlPerHour was not provided; boil-off volume is calculated, but boil duration cannot be estimated."
            );
        }

        // Scenario B (extract/DME addition without water loss): exact mass balance
        // (E_cur + m_ext) / (M_cur + m_ext) = P_target / 100
        decimal neededPureExtractG =
            ((currentMassG * targetPlatoFraction) - currentExtractG) / (1.0m - targetPlatoFraction);
        decimal volumeAfterExtractMl = (currentMassG + neededPureExtractG) / targetGravity.Value.Sg;

        CalculatedMetric<decimal> extractAdditionMetric;
        if (request.ExtractAdditionYieldPercent.HasValue)
        {
            decimal additionMassG =
                neededPureExtractG / (request.ExtractAdditionYieldPercent.Value / 100m);
            extractAdditionMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(additionMassG, 2),
                "g",
                wortAdjustmentFormula
            );
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.ExtractAdditionYieldPercent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{request.ExtractAdditionYieldPercent.Value:0.##}% (as-is extract yield; mass balance without water loss, volume grows to {volumeAfterExtractMl:0.##} ml)"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else
        {
            extractAdditionMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "g",
                "ExtractAdditionYieldPercent was not provided (e.g. 95% for DME, 100% for dry sugar)."
            );
        }

        WortGravityAdjustmentData concentrateData = new(
            WortAdjustmentAction.BoilOffOrAddExtract,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(currentExtractG, 2),
                "g",
                wortAdjustmentFormula
            ),
            CalculatedMetricFactory.Unavailable<decimal>(
                "ml",
                "Two distinct scenarios exist (boil-off vs extract addition); use ResultingVolumeAfterBoilOffMl or ResultingVolumeAfterExtractAdditionMl.",
                wortAdjustmentFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(targetVolumeByWaterBalanceMl, 2),
                "ml",
                wortAdjustmentFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(volumeAfterExtractMl, 2),
                "ml",
                wortAdjustmentFormula
            ),
            CalculatedMetricFactory.Calculated(DecimalMath.Round(targetGravity.Value.Sg, 5), "SG"),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(targetGravity.Value.Brix, 3),
                "°Brix"
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(targetGravity.Value.Plato, 3),
                "°Plato"
            ),
            CalculatedMetricFactory.Calculated(0m, "ml", wortAdjustmentFormula),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(requiredBoilOffMl, 2),
                "ml",
                wortAdjustmentFormula
            ),
            boilSecondsMetric,
            boilDuration,
            extractAdditionMetric
        );

        return BuildResult(
            CalculationStatus.Success,
            concentrateData,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    private static void ValidateTemp(
        decimal tempC,
        string fieldName,
        decimal minAllowed,
        decimal maxAllowed,
        List<CalculationDiagnostic> errors
    )
    {
        if (tempC < minAllowed || tempC > maxAllowed)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeTemperature,
                    DiagnosticSeverity.Error,
                    fieldName,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{fieldName} ({tempC:0.##} °C) must be between {minAllowed:0} and {maxAllowed:0} °C."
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

    private readonly record struct GravityPair(decimal Sg, decimal Brix, decimal Plato);
}
