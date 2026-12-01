using System;
using System.Collections.Generic;
using System.Globalization;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Internal;

namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed class BrewVolumeAndEquipmentCalculator : IBrewVolumeAndEquipmentCalculator
{
    private const decimal grainDisplacementMlPerG = 0.67m;
    private const decimal waterSpecificHeatJPerGPerC = 4.184m;
    private const decimal waterDensityGPerMl = 1.000m;
    private const decimal secondsPerHour = 3600m;

    private const decimal maxThermalShrinkageAllowedPercent = 20.0m;
    private const decimal maxThermalShrinkageRecommendedPercent = 10.0m;
    private const decimal maxMaltAbsorptionMlPerG = 5.0m;
    private const decimal maxWaterToGrainRatioMlPerG = 30.0m;
    private const decimal minHeatingTempC = 0m;
    private const decimal maxHeatingTempAllowedC = 105m;
    private const decimal maxHeatingTempWarningC = 100m;
    private const decimal minSpecificGravity = 0.980m;
    private const decimal maxSpecificGravity = 1.250m;
    private const decimal maxHeatingSecondsAllowed = 31536000m;

    private static readonly string[] allowedCheckpointNames =
    [
        "PreBoil",
        "PostBoil",
        "IntoFermenter",
        "Packaged",
    ];

    private static readonly FormulaMetadata forwardVolumeFormula = new(
        "volume_balance_forward",
        "1.0.0",
        "Standard brewing volumetric mass balance (Palmer / BeerSmith)",
        "Forward liquid balance from mash and sparge water through packaged volume"
    );

    private static readonly FormulaMetadata reverseVolumeFormula = new(
        "volume_balance_reverse",
        "1.0.0",
        "Standard brewing volumetric mass balance (Palmer / BeerSmith)",
        "Reverse water requirements from target volume checkpoint"
    );

    private static readonly FormulaMetadata mashDisplacementFormula = new(
        "mash_displacement_palmer",
        "1.0.0",
        "John Palmer, How to Brew / Green Bay Rackers (0.67 ml/g)",
        "Total mash volume including displaced grain volume"
    );

    private static readonly FormulaMetadata equipmentConstraintsFormula = new(
        "equipment_constraints_check",
        "1.0.0",
        "Brewing vessel working capacity boundaries",
        "Check kettle, mash tun, and fermenter volume limits"
    );

    private static readonly FormulaMetadata heatingTimeFormula = new(
        "heating_time_thermodynamic",
        "1.0.0",
        "Thermodynamics Q = m * c_p * deltaT (c_p = 4.184 J/(g*C))",
        "Liquid heating energy, 100%-efficiency lower bound, and efficiency-adjusted duration"
    );

    private static readonly FormulaMetadata historicalHeatingRateFormula = new(
        "heating_time_historical_rate",
        "1.0.0",
        "Observed equipment heating rate: t_s = (TargetTempC - StartTempC) / HistoricalHeatingRateCPerSecond",
        "Heating duration forecast from measured equipment heating speed (°C/s)"
    );

    private static readonly FormulaMetadata equipmentPerformanceFormula = new(
        "equipment_performance_moving_average",
        "1.0.0",
        "Arithmetic mean over the last N valid brew observations (heating °C/s and boil-off ml/h)",
        "Suggested equipment heating rate and boil-off rate from brew history"
    );

    public CalculationResult<BrewVolumeData> CalculateForwardVolumes(ForwardVolumeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [forwardVolumeFormula];
        List<CalculationAssumption> assumptions = [];

        ValidateNonNegativeVolume(request.MashWaterMl, nameof(request.MashWaterMl), errors);
        ValidateNonNegativeVolume(request.SpargeWaterMl, nameof(request.SpargeWaterMl), errors);
        ValidateNonNegativeMass(request.GrainMassG, nameof(request.GrainMassG), errors);

        if (request.MashWaterMl == 0m && request.SpargeWaterMl == 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.MashWaterMl),
                    "Total input water (MashWaterMl + SpargeWaterMl) must be greater than 0 ml.",
                    ClarificationHint: "Provide positive mash water and/or sparge water volume in ml.",
                    RecommendedQuestion: "How much mash and sparge water (in ml) are you using?"
                )
            );
        }

        ValidateCommonLossParameters(
            request.MaltAbsorptionMlPerG,
            request.BoilDuration,
            request.BoilOffMlPerHour,
            request.MashTunDeadspaceMl,
            request.HopAbsorptionMl,
            request.KettleTrubLossMl,
            request.FermenterTrubLossMl,
            request.ThermalShrinkagePercent,
            errors,
            warnings
        );

        if (request.EquipmentProfile is not null)
        {
            ValidateEquipmentProfile(
                request.EquipmentProfile,
                nameof(request.EquipmentProfile),
                errors
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<BrewVolumeData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal totalWater = request.MashWaterMl + request.SpargeWaterMl;
        decimal mashTotalWithGrain;
        FormulaMetadata mashTotalFormula;
        if (request.GrainMassG == 0m)
        {
            mashTotalWithGrain = request.MashWaterMl;
            mashTotalFormula = forwardVolumeFormula;
            assumptions.Add(
                new CalculationAssumption(
                    "ZeroGrainBatch",
                    "GrainMassG is 0 g; no grain displacement or absorption applied.",
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else
        {
            mashTotalWithGrain =
                request.MashWaterMl + (request.GrainMassG * grainDisplacementMlPerG);
            mashTotalFormula = mashDisplacementFormula;
            formulas.Add(mashDisplacementFormula);
            assumptions.Add(
                new CalculationAssumption(
                    "GrainDisplacementFactor",
                    "0.67 ml/g (Palmer / Green Bay Rackers)",
                    AssumptionSource.PolicyDefault
                )
            );
        }

        decimal? grainAbsorption = ResolveGrainAbsorption(
            request.GrainMassG,
            request.MaltAbsorptionMlPerG,
            missingInputs,
            assumptions
        );

        if (!request.MashTunDeadspaceMl.HasValue)
        {
            missingInputs.Add(CreateMissingDeadspaceDiagnostic());
        }

        decimal? preBoil = null;
        if (grainAbsorption.HasValue && request.MashTunDeadspaceMl.HasValue)
        {
            decimal preBoilRaw =
                totalWater - grainAbsorption.Value - request.MashTunDeadspaceMl.Value;
            if (preBoilRaw < 0m)
            {
                errors.Add(
                    CreateNegativeVolumeDiagnostic(
                        nameof(BrewVolumeData.PreBoilMl),
                        "PreBoilMl",
                        preBoilRaw,
                        "Total water is less than grain absorption plus mash tun deadspace."
                    )
                );
            }
            else
            {
                preBoil = preBoilRaw;
            }
        }

        decimal? boilOff = ResolveBoilOff(
            request.BoilDuration,
            request.BoilOffMlPerHour,
            requiredForChain: true,
            missingInputs,
            assumptions
        );

        decimal? postBoilHot = null;
        if (preBoil.HasValue && boilOff.HasValue)
        {
            decimal postBoilHotRaw = preBoil.Value - boilOff.Value;
            if (postBoilHotRaw < 0m)
            {
                errors.Add(
                    CreateNegativeVolumeDiagnostic(
                        nameof(BrewVolumeData.PostBoilHotMl),
                        "PostBoilHotMl",
                        postBoilHotRaw,
                        "Boil-off loss exceeds pre-boil wort volume."
                    )
                );
            }
            else
            {
                postBoilHot = postBoilHotRaw;
            }
        }

        if (!request.ThermalShrinkagePercent.HasValue)
        {
            missingInputs.Add(CreateMissingShrinkageDiagnostic());
        }

        decimal? postBoil = null;
        if (postBoilHot.HasValue && request.ThermalShrinkagePercent.HasValue)
        {
            postBoil = postBoilHot.Value * (1m - (request.ThermalShrinkagePercent.Value / 100m));
        }

        if (!request.KettleTrubLossMl.HasValue)
        {
            missingInputs.Add(CreateMissingKettleTrubDiagnostic());
        }

        if (!request.HopAbsorptionMl.HasValue)
        {
            missingInputs.Add(CreateMissingHopAbsorptionDiagnostic());
        }

        decimal? intoFermenter = null;
        if (
            postBoil.HasValue
            && request.KettleTrubLossMl.HasValue
            && request.HopAbsorptionMl.HasValue
        )
        {
            decimal intoFermenterRaw =
                postBoil.Value - request.KettleTrubLossMl.Value - request.HopAbsorptionMl.Value;
            if (intoFermenterRaw < 0m)
            {
                errors.Add(
                    CreateNegativeVolumeDiagnostic(
                        nameof(BrewVolumeData.IntoFermenterMl),
                        "IntoFermenterMl",
                        intoFermenterRaw,
                        "Kettle trub and hop absorption losses exceed chilled post-boil volume."
                    )
                );
            }
            else
            {
                intoFermenter = intoFermenterRaw;
            }
        }

        if (!request.FermenterTrubLossMl.HasValue)
        {
            missingInputs.Add(CreateMissingFermenterTrubDiagnostic());
        }

        decimal? packaged = null;
        if (intoFermenter.HasValue && request.FermenterTrubLossMl.HasValue)
        {
            decimal packagedRaw = intoFermenter.Value - request.FermenterTrubLossMl.Value;
            if (packagedRaw < 0m)
            {
                errors.Add(
                    CreateNegativeVolumeDiagnostic(
                        nameof(BrewVolumeData.PackagedMl),
                        "PackagedMl",
                        packagedRaw,
                        "Fermenter trub loss exceeds volume transferred into the fermenter."
                    )
                );
            }
            else
            {
                packaged = packagedRaw;
            }
        }

        if (errors.Count > 0)
        {
            return BuildResult<BrewVolumeData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        List<EquipmentConstraintViolation> violations = [];
        if (request.EquipmentProfile is not null)
        {
            this.AppendEquipmentCheck(
                request.EquipmentProfile,
                mashTotalWithGrain,
                preBoil,
                postBoilHot,
                postBoil,
                intoFermenter,
                violations,
                formulas,
                warnings
            );
        }

        HeatingTimeData? heatingEstimate = this.TryCalculateOptionalHeating(
            request.HeatingPowerWatts,
            request.HeatingStartTempC,
            request.HeatingTargetTempC,
            request.ThermalEfficiencyPercent,
            preBoil ?? request.MashWaterMl,
            preBoil.HasValue ? "PreBoilMl" : "MashWaterMl",
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );

        if (errors.Count > 0)
        {
            return BuildResult<BrewVolumeData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        BrewVolumeData data = new(
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(totalWater, 2),
                "ml",
                forwardVolumeFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(request.MashWaterMl, 2),
                "ml",
                forwardVolumeFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(request.SpargeWaterMl, 2),
                "ml",
                forwardVolumeFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(mashTotalWithGrain, 2),
                "ml",
                mashTotalFormula
            ),
            CreateOptionalMlMetric(
                grainAbsorption,
                forwardVolumeFormula,
                "MaltAbsorptionMlPerG was not provided."
            ),
            CreateOptionalMlMetric(
                boilOff,
                forwardVolumeFormula,
                "BoilDuration and/or BoilOffMlPerHour were not provided."
            ),
            CreateOptionalMlMetric(
                preBoil,
                forwardVolumeFormula,
                "Missing grain absorption and/or mash tun deadspace."
            ),
            CreateOptionalMlMetric(
                postBoilHot,
                forwardVolumeFormula,
                "Missing pre-boil volume and/or boil-off parameters."
            ),
            CreateOptionalMlMetric(
                postBoil,
                forwardVolumeFormula,
                "Missing post-boil hot volume and/or ThermalShrinkagePercent."
            ),
            CreateOptionalMlMetric(
                intoFermenter,
                forwardVolumeFormula,
                "Missing chilled post-boil volume, KettleTrubLossMl, and/or HopAbsorptionMl."
            ),
            CreateOptionalMlMetric(
                packaged,
                forwardVolumeFormula,
                "Missing IntoFermenterMl and/or FermenterTrubLossMl."
            ),
            violations,
            heatingEstimate
        );

        CalculationStatus status =
            missingInputs.Count == 0 ? CalculationStatus.Success : CalculationStatus.Partial;

        return BuildResult(status, data, formulas, assumptions, errors, missingInputs, warnings);
    }

    public CalculationResult<BrewVolumeData> CalculateReverseWaterRequirements(
        ReverseWaterRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [reverseVolumeFormula];
        List<CalculationAssumption> assumptions = [];

        if (!Enum.IsDefined(request.TargetCheckpoint))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetCheckpoint),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported volume checkpoint '{request.TargetCheckpoint}'."
                    ),
                    ClarificationHint: "Choose one of: PreBoil, PostBoil, IntoFermenter, Packaged.",
                    AllowedValues: allowedCheckpointNames,
                    RecommendedQuestion: "Which target volume checkpoint are you aiming for (PreBoil, PostBoil, IntoFermenter, or Packaged)?"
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
                    ),
                    ClarificationHint: "Provide a positive target batch volume in ml (e.g., 20000 ml for 20 L).",
                    RecommendedQuestion: "What is your target batch volume in ml?"
                )
            );
        }

        ValidateNonNegativeMass(request.GrainMassG, nameof(request.GrainMassG), errors);

        if (request.WaterToGrainRatioMlPerG.HasValue)
        {
            if (
                request.WaterToGrainRatioMlPerG.Value <= 0m
                || request.WaterToGrainRatioMlPerG.Value > maxWaterToGrainRatioMlPerG
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangePercentage,
                        DiagnosticSeverity.Error,
                        nameof(request.WaterToGrainRatioMlPerG),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"WaterToGrainRatioMlPerG ({request.WaterToGrainRatioMlPerG.Value:0.###} ml/g) must be > 0 and <= {maxWaterToGrainRatioMlPerG:0.#} ml/g."
                        ),
                        ClarificationHint: "Typical mash thickness is 2.5–3.5 ml/g (L/kg)."
                    )
                );
            }
        }

        if (request.ExplicitMashWaterMl.HasValue)
        {
            ValidateNonNegativeVolume(
                request.ExplicitMashWaterMl.Value,
                nameof(request.ExplicitMashWaterMl),
                errors
            );
        }

        if (
            request.WaterToGrainRatioMlPerG.HasValue
            && request.ExplicitMashWaterMl.HasValue
            && request.GrainMassG > 0m
        )
        {
            decimal fromRatio = request.GrainMassG * request.WaterToGrainRatioMlPerG.Value;
            if (Math.Abs(fromRatio - request.ExplicitMashWaterMl.Value) > 1.0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.ConflictingInputs,
                        DiagnosticSeverity.Error,
                        nameof(request.ExplicitMashWaterMl),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"ExplicitMashWaterMl ({request.ExplicitMashWaterMl.Value:0.##} ml) conflicts with WaterToGrainRatioMlPerG ({request.WaterToGrainRatioMlPerG.Value:0.##} ml/g × {request.GrainMassG:0.##} g = {fromRatio:0.##} ml)."
                        ),
                        ClarificationHint: "Provide either WaterToGrainRatioMlPerG or ExplicitMashWaterMl, not both conflicting values.",
                        RecommendedQuestion: "Should mash water be determined from your water-to-grain ratio or from the explicit mash water volume?"
                    )
                );
            }
        }

        ValidateCommonLossParameters(
            request.MaltAbsorptionMlPerG,
            request.BoilDuration,
            request.BoilOffMlPerHour,
            request.MashTunDeadspaceMl,
            request.HopAbsorptionMl,
            request.KettleTrubLossMl,
            request.FermenterTrubLossMl,
            request.ThermalShrinkagePercent,
            errors,
            warnings
        );

        if (request.EquipmentProfile is not null)
        {
            ValidateEquipmentProfile(
                request.EquipmentProfile,
                nameof(request.EquipmentProfile),
                errors
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<BrewVolumeData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal? preBoil = null;
        decimal? postBoilHot = null;
        decimal? postBoil = null;
        decimal? intoFermenter = null;
        decimal? packaged = null;

        // Seed the target checkpoint
        switch (request.TargetCheckpoint)
        {
            case VolumeCheckpoint.PreBoil:
                preBoil = request.TargetVolumeMl;
                break;
            case VolumeCheckpoint.PostBoil:
                postBoil = request.TargetVolumeMl;
                break;
            case VolumeCheckpoint.IntoFermenter:
                intoFermenter = request.TargetVolumeMl;
                break;
            default:
                packaged = request.TargetVolumeMl;
                break;
        }

        // Walk UPWARDS from target checkpoint to PreBoil
        if (request.TargetCheckpoint >= VolumeCheckpoint.Packaged)
        {
            if (request.FermenterTrubLossMl.HasValue)
            {
                intoFermenter = packaged!.Value + request.FermenterTrubLossMl.Value;
            }
            else
            {
                missingInputs.Add(CreateMissingFermenterTrubDiagnostic());
            }
        }

        if (request.TargetCheckpoint >= VolumeCheckpoint.IntoFermenter)
        {
            if (!request.KettleTrubLossMl.HasValue)
            {
                missingInputs.Add(CreateMissingKettleTrubDiagnostic());
            }

            if (!request.HopAbsorptionMl.HasValue)
            {
                missingInputs.Add(CreateMissingHopAbsorptionDiagnostic());
            }

            if (
                intoFermenter.HasValue
                && request.KettleTrubLossMl.HasValue
                && request.HopAbsorptionMl.HasValue
            )
            {
                postBoil =
                    intoFermenter.Value
                    + request.KettleTrubLossMl.Value
                    + request.HopAbsorptionMl.Value;
            }
        }

        bool needsBoilUpstream = request.TargetCheckpoint >= VolumeCheckpoint.PostBoil;
        if (needsBoilUpstream)
        {
            if (!request.ThermalShrinkagePercent.HasValue)
            {
                missingInputs.Add(CreateMissingShrinkageDiagnostic());
            }
            else if (postBoil.HasValue)
            {
                decimal shrinkFactor = 1m - (request.ThermalShrinkagePercent.Value / 100m);
                postBoilHot = postBoil.Value / shrinkFactor;
            }
        }

        decimal? boilOff = ResolveBoilOff(
            request.BoilDuration,
            request.BoilOffMlPerHour,
            requiredForChain: needsBoilUpstream,
            missingInputs,
            assumptions
        );

        if (needsBoilUpstream && postBoilHot.HasValue && boilOff.HasValue)
        {
            preBoil = postBoilHot.Value + boilOff.Value;
        }

        // Walk UPWARDS from PreBoil to TotalWaterMl
        decimal? grainAbsorption = ResolveGrainAbsorption(
            request.GrainMassG,
            request.MaltAbsorptionMlPerG,
            missingInputs,
            assumptions
        );

        if (!request.MashTunDeadspaceMl.HasValue)
        {
            missingInputs.Add(CreateMissingDeadspaceDiagnostic());
        }

        decimal? totalWater = null;
        if (preBoil.HasValue && grainAbsorption.HasValue && request.MashTunDeadspaceMl.HasValue)
        {
            totalWater = preBoil.Value + grainAbsorption.Value + request.MashTunDeadspaceMl.Value;
        }

        // Mash / Sparge split
        decimal? mashWater = null;
        decimal? spargeWater = null;
        decimal? mashTotalWithGrain = null;

        if (request.GrainMassG == 0m)
        {
            mashWater = request.ExplicitMashWaterMl ?? 0m;
            mashTotalWithGrain = mashWater.Value;
            assumptions.Add(
                new CalculationAssumption(
                    "ZeroGrainBatch",
                    "GrainMassG is 0 g; no grain displacement or mash water-to-grain ratio required.",
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else if (request.ExplicitMashWaterMl.HasValue)
        {
            mashWater = request.ExplicitMashWaterMl.Value;
            mashTotalWithGrain = mashWater.Value + (request.GrainMassG * grainDisplacementMlPerG);
            formulas.Add(mashDisplacementFormula);
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.ExplicitMashWaterMl),
                    string.Create(CultureInfo.InvariantCulture, $"{mashWater.Value:0.##} ml"),
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else if (request.WaterToGrainRatioMlPerG.HasValue)
        {
            mashWater = request.GrainMassG * request.WaterToGrainRatioMlPerG.Value;
            mashTotalWithGrain = mashWater.Value + (request.GrainMassG * grainDisplacementMlPerG);
            formulas.Add(mashDisplacementFormula);
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.WaterToGrainRatioMlPerG),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{request.WaterToGrainRatioMlPerG.Value:0.###} ml/g"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingWaterToGrainRatio,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.WaterToGrainRatioMlPerG),
                    "Water-to-grain ratio (ml/g) or explicit mash water volume is required to split total water into mash and sparge volumes.",
                    ClarificationHint: "Ask for the desired mash thickness (typically 2.5–3.5 ml/g) or explicit strike water volume in ml (or BIAB full-volume mash).",
                    RecommendedQuestion: "What water-to-grain ratio (in ml/g, e.g. 3.0) or strike water volume (in ml) do you want for mashing?"
                )
            );
        }

        if (mashTotalWithGrain.HasValue && request.GrainMassG > 0m)
        {
            assumptions.Add(
                new CalculationAssumption(
                    "GrainDisplacementFactor",
                    "0.67 ml/g (Palmer / Green Bay Rackers)",
                    AssumptionSource.PolicyDefault
                )
            );
        }

        if (totalWater.HasValue && mashWater.HasValue)
        {
            decimal spargeRaw = totalWater.Value - mashWater.Value;
            if (spargeRaw < 0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeCalculatedVolume,
                        DiagnosticSeverity.Error,
                        nameof(BrewVolumeData.SpargeWaterMl),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Calculated sparge water is negative ({spargeRaw:0.##} ml): mash water ({mashWater.Value:0.##} ml) exceeds total required water ({totalWater.Value:0.##} ml)."
                        ),
                        ClarificationHint: "Lower WaterToGrainRatioMlPerG or ExplicitMashWaterMl, or use full-volume no-sparge mashing equal to TotalWaterMl.",
                        RecommendedQuestion: "Your mash water exceeds total required water—would you like to reduce the water-to-grain ratio or do a full-volume no-sparge mash?"
                    )
                );
            }
            else
            {
                spargeWater = spargeRaw;
            }
        }

        // Walk DOWNWARDS opportunistically from target checkpoint (never adds MissingInputs for below-target params)
        if (request.TargetCheckpoint < VolumeCheckpoint.PostBoil)
        {
            if (preBoil.HasValue && boilOff.HasValue)
            {
                decimal hotRaw = preBoil.Value - boilOff.Value;
                if (hotRaw < 0m)
                {
                    errors.Add(
                        CreateNegativeVolumeDiagnostic(
                            nameof(BrewVolumeData.PostBoilHotMl),
                            "PostBoilHotMl",
                            hotRaw,
                            "Boil-off exceeds target pre-boil volume."
                        )
                    );
                }
                else
                {
                    postBoilHot = hotRaw;
                }
            }

            if (postBoilHot.HasValue && request.ThermalShrinkagePercent.HasValue)
            {
                postBoil =
                    postBoilHot.Value * (1m - (request.ThermalShrinkagePercent.Value / 100m));
            }
        }

        if (request.TargetCheckpoint < VolumeCheckpoint.IntoFermenter)
        {
            if (
                postBoil.HasValue
                && request.KettleTrubLossMl.HasValue
                && request.HopAbsorptionMl.HasValue
            )
            {
                decimal fermRaw =
                    postBoil.Value - request.KettleTrubLossMl.Value - request.HopAbsorptionMl.Value;
                if (fermRaw < 0m)
                {
                    errors.Add(
                        CreateNegativeVolumeDiagnostic(
                            nameof(BrewVolumeData.IntoFermenterMl),
                            "IntoFermenterMl",
                            fermRaw,
                            "Kettle trub and hop absorption losses exceed chilled post-boil volume."
                        )
                    );
                }
                else
                {
                    intoFermenter = fermRaw;
                }
            }
        }

        if (request.TargetCheckpoint < VolumeCheckpoint.Packaged)
        {
            if (intoFermenter.HasValue && request.FermenterTrubLossMl.HasValue)
            {
                decimal pkgRaw = intoFermenter.Value - request.FermenterTrubLossMl.Value;
                if (pkgRaw < 0m)
                {
                    errors.Add(
                        CreateNegativeVolumeDiagnostic(
                            nameof(BrewVolumeData.PackagedMl),
                            "PackagedMl",
                            pkgRaw,
                            "Fermenter trub loss exceeds IntoFermenterMl."
                        )
                    );
                }
                else
                {
                    packaged = pkgRaw;
                }
            }
        }

        if (errors.Count > 0)
        {
            return BuildResult<BrewVolumeData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        List<EquipmentConstraintViolation> violations = [];
        if (request.EquipmentProfile is not null)
        {
            this.AppendEquipmentCheck(
                request.EquipmentProfile,
                mashTotalWithGrain,
                preBoil,
                postBoilHot,
                postBoil,
                intoFermenter,
                violations,
                formulas,
                warnings
            );
        }

        decimal? heatingVolume = preBoil ?? mashWater ?? totalWater;
        string heatingVolumeLabel =
            preBoil.HasValue ? "PreBoilMl"
            : mashWater.HasValue ? "MashWaterMl"
            : "TotalWaterMl";

        HeatingTimeData? heatingEstimate = this.TryCalculateOptionalHeating(
            request.HeatingPowerWatts,
            request.HeatingStartTempC,
            request.HeatingTargetTempC,
            request.ThermalEfficiencyPercent,
            heatingVolume,
            heatingVolumeLabel,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );

        if (errors.Count > 0)
        {
            return BuildResult<BrewVolumeData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        BrewVolumeData data = new(
            CreateOptionalMlMetric(
                totalWater,
                reverseVolumeFormula,
                "Missing upstream volume or loss parameters."
            ),
            CreateOptionalMlMetric(
                mashWater,
                reverseVolumeFormula,
                "Missing WaterToGrainRatioMlPerG or ExplicitMashWaterMl."
            ),
            CreateOptionalMlMetric(
                spargeWater,
                reverseVolumeFormula,
                "Missing TotalWaterMl and/or MashWaterMl."
            ),
            CreateOptionalMlMetric(
                mashTotalWithGrain,
                mashDisplacementFormula,
                "Missing MashWaterMl."
            ),
            CreateOptionalMlMetric(
                grainAbsorption,
                reverseVolumeFormula,
                "MaltAbsorptionMlPerG was not provided."
            ),
            CreateOptionalMlMetric(
                boilOff,
                reverseVolumeFormula,
                "BoilDuration and/or BoilOffMlPerHour were not provided."
            ),
            CreateOptionalMlMetric(
                preBoil,
                reverseVolumeFormula,
                "Missing upstream boil-off or shrinkage parameters."
            ),
            CreateOptionalMlMetric(
                postBoilHot,
                reverseVolumeFormula,
                "Missing chilled post-boil volume or ThermalShrinkagePercent."
            ),
            CreateOptionalMlMetric(
                postBoil,
                reverseVolumeFormula,
                "Missing kettle/hop loss or upstream parameters."
            ),
            CreateOptionalMlMetric(
                intoFermenter,
                reverseVolumeFormula,
                "Downstream kettle/hop losses or FermenterTrubLossMl were not provided."
            ),
            CreateOptionalMlMetric(
                packaged,
                reverseVolumeFormula,
                "FermenterTrubLossMl was not provided."
            ),
            violations,
            heatingEstimate
        );

        CalculationStatus status =
            missingInputs.Count == 0 ? CalculationStatus.Success : CalculationStatus.Partial;

        return BuildResult(status, data, formulas, assumptions, errors, missingInputs, warnings);
    }

    public CalculationResult<EquipmentCheckData> CheckEquipmentConstraints(
        EquipmentCheckRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Equipment);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [equipmentConstraintsFormula];
        List<CalculationAssumption> assumptions = [];

        ValidateEquipmentProfile(request.Equipment, nameof(request.Equipment), errors);

        if (request.MashTotalVolumeWithGrainMl.HasValue)
        {
            ValidateNonNegativeVolume(
                request.MashTotalVolumeWithGrainMl.Value,
                nameof(request.MashTotalVolumeWithGrainMl),
                errors
            );
        }

        if (request.PreBoilMl.HasValue)
        {
            ValidateNonNegativeVolume(request.PreBoilMl.Value, nameof(request.PreBoilMl), errors);
        }

        if (request.PostBoilHotMl.HasValue)
        {
            ValidateNonNegativeVolume(
                request.PostBoilHotMl.Value,
                nameof(request.PostBoilHotMl),
                errors
            );
        }

        if (request.PostBoilMl.HasValue)
        {
            ValidateNonNegativeVolume(request.PostBoilMl.Value, nameof(request.PostBoilMl), errors);
        }

        if (request.IntoFermenterMl.HasValue)
        {
            ValidateNonNegativeVolume(
                request.IntoFermenterMl.Value,
                nameof(request.IntoFermenterMl),
                errors
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<EquipmentCheckData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        bool hasAnyLimit =
            request.Equipment.MinimumWorkingMl.HasValue
            || request.Equipment.RecommendedWorkingMl.HasValue
            || request.Equipment.MaximumWorkingMl.HasValue
            || request.Equipment.MaximumMashTunMl.HasValue
            || request.Equipment.MaximumFermentationMl.HasValue;

        if (!hasAnyLimit)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingEquipmentLimits,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.Equipment),
                    "No equipment volume limits were specified in EquipmentProfile.",
                    ClarificationHint: "Provide at least one vessel limit (MinimumWorkingMl, RecommendedWorkingMl, MaximumWorkingMl, MaximumMashTunMl, or MaximumFermentationMl).",
                    RecommendedQuestion: "What are the working and maximum capacities (in ml) of your kettle, mash tun, and fermenter?"
                )
            );
        }

        bool hasAnyVolume =
            request.MashTotalVolumeWithGrainMl.HasValue
            || request.PreBoilMl.HasValue
            || request.PostBoilHotMl.HasValue
            || request.PostBoilMl.HasValue
            || request.IntoFermenterMl.HasValue;

        if (!hasAnyVolume)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingVolumeCheckpoints,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.PreBoilMl),
                    "At least one batch volume checkpoint is required to evaluate equipment constraints.",
                    ClarificationHint: "Provide one or more calculated volumes (MashTotalVolumeWithGrainMl, PreBoilMl, PostBoilHotMl, PostBoilMl, IntoFermenterMl)."
                )
            );
        }

        if (missingInputs.Count > 0)
        {
            return BuildResult<EquipmentCheckData>(
                CalculationStatus.Unavailable,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        List<EquipmentConstraintViolation> violations = [];
        EvaluateEquipmentLimits(
            request.Equipment,
            request.MashTotalVolumeWithGrainMl,
            request.PreBoilMl,
            request.PostBoilHotMl,
            request.PostBoilMl,
            request.IntoFermenterMl,
            violations,
            warnings
        );

        EquipmentCheckData data = new(violations.Count == 0, violations);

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

    public CalculationResult<HeatingTimeData> EstimateHeatingTime(HeatingTimeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [heatingTimeFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.VolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.VolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"VolumeMl ({request.VolumeMl:0.##} ml) must be greater than 0 ml."
                    ),
                    ClarificationHint: "Provide a positive liquid volume to heat in ml."
                )
            );
        }

        ValidateHeatingTemperature(
            request.StartTempC,
            nameof(request.StartTempC),
            errors,
            warnings
        );
        ValidateHeatingTemperature(
            request.TargetTempC,
            nameof(request.TargetTempC),
            errors,
            warnings
        );

        if (request.TargetTempC < request.StartTempC)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.ConflictingInputs,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetTempC),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"TargetTempC ({request.TargetTempC:0.##} °C) is lower than StartTempC ({request.StartTempC:0.##} °C); heating time requires TargetTempC >= StartTempC."
                    ),
                    ClarificationHint: "Confirm the start and target temperatures for heating (this calculator does not model chilling).",
                    RecommendedQuestion: "What are the starting and target temperatures (in °C) for heating?"
                )
            );
        }

        if (request.HeatingPowerWatts.HasValue && request.HeatingPowerWatts.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositivePower,
                    DiagnosticSeverity.Error,
                    nameof(request.HeatingPowerWatts),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"HeatingPowerWatts ({request.HeatingPowerWatts.Value:0.##} W) must be greater than 0 W."
                    ),
                    ClarificationHint: "Provide the burner or heating element power in Watts (e.g., 2000 W or 3500 W).",
                    RecommendedQuestion: "What is the heating power of your kettle or element in Watts?"
                )
            );
        }

        if (
            request.HistoricalHeatingRateCPerSecond.HasValue
            && request.HistoricalHeatingRateCPerSecond.Value <= 0m
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveHeatingRate,
                    DiagnosticSeverity.Error,
                    nameof(request.HistoricalHeatingRateCPerSecond),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"HistoricalHeatingRateCPerSecond ({request.HistoricalHeatingRateCPerSecond.Value:0.#####} °C/s) must be greater than 0 °C/s."
                    ),
                    ClarificationHint: "Provide a positive observed heating rate in °C/s (for example, 0.025 °C/s = 1.5 °C/min)."
                )
            );
        }

        if (request.HeatingPowerWatts.HasValue && request.HistoricalHeatingRateCPerSecond.HasValue)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.ConflictingInputs,
                    DiagnosticSeverity.Error,
                    nameof(request.HistoricalHeatingRateCPerSecond),
                    "Both HeatingPowerWatts and HistoricalHeatingRateCPerSecond were provided; specify only one heating model per request.",
                    ClarificationHint: "Pass either HeatingPowerWatts (+ ThermalEfficiencyPercent) for thermodynamic estimation OR HistoricalHeatingRateCPerSecond for empirical equipment rate estimation.",
                    RecommendedQuestion: "Should we estimate heating time using your burner/element power (Watts) or your historical equipment heating rate (°C/s)?"
                )
            );
        }

        if (
            request.ThermalEfficiencyPercent.HasValue
            && (
                request.ThermalEfficiencyPercent.Value <= 0m
                || request.ThermalEfficiencyPercent.Value > 100m
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.ThermalEfficiencyPercent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"ThermalEfficiencyPercent ({request.ThermalEfficiencyPercent.Value:0.##}%) must be greater than 0% and at most 100%."
                    ),
                    ClarificationHint: "Provide realistic thermal efficiency between 1% and 100% (typically 75–90% for electric kettles, 40–65% for gas burners).",
                    RecommendedQuestion: "What thermal efficiency (%) should we assume for your heat source?"
                )
            );
        }

        if (
            request.SpecificGravity.HasValue
            && (
                request.SpecificGravity.Value < minSpecificGravity
                || request.SpecificGravity.Value > maxSpecificGravity
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeGravity,
                    DiagnosticSeverity.Error,
                    nameof(request.SpecificGravity),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"SpecificGravity ({request.SpecificGravity.Value:0.#####}) must be between {minSpecificGravity:0.000} and {maxSpecificGravity:0.000}."
                    )
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<HeatingTimeData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal density = request.SpecificGravity ?? waterDensityGPerMl;
        decimal specificHeatJPerGPerC = waterSpecificHeatJPerGPerC;

        if (request.SpecificGravity.HasValue)
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.SpecificGravity),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{density:0.0000} g/ml (explicit wort/liquid density)"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );

            if (density > 1.000m)
            {
                decimal plato = GravityMath.SgToPlato(density);
                specificHeatJPerGPerC = waterSpecificHeatJPerGPerC * (1.0m - (0.006m * plato));
                assumptions.Add(
                    new CalculationAssumption(
                        "SpecificHeatCapacity",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{specificHeatJPerGPerC:0.####} J/(g*°C) (wort adjusted via c_p = 4.184*(1 - 0.006*°P) at {plato:0.###} °P)"
                        ),
                        AssumptionSource.Derived
                    )
                );
            }
            else
            {
                assumptions.Add(
                    new CalculationAssumption(
                        "SpecificHeatCapacity",
                        "4.184 J/(g*°C) (liquid water)",
                        AssumptionSource.PolicyDefault
                    )
                );
            }
        }
        else
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.SpecificGravity),
                    "1.000 g/ml (pure water density; SpecificGravity not specified)",
                    AssumptionSource.PolicyDefault
                )
            );

            assumptions.Add(
                new CalculationAssumption(
                    "SpecificHeatCapacity",
                    "4.184 J/(g*°C) (liquid water)",
                    AssumptionSource.PolicyDefault
                )
            );
        }

        decimal deltaT = request.TargetTempC - request.StartTempC;
        decimal massG = request.VolumeMl * density;
        decimal energyJ = massG * specificHeatJPerGPerC * deltaT;
        decimal energyKj = energyJ / 1000m;

        CalculatedMetric<decimal> energyMetric = CalculatedMetricFactory.Calculated(
            DecimalMath.Round(energyKj, 2),
            "kJ",
            heatingTimeFormula
        );

        if (deltaT == 0m)
        {
            HeatingTimeData zeroDeltaData = new(
                energyMetric,
                CalculatedMetricFactory.Calculated(0m, "s", heatingTimeFormula),
                TimeSpan.Zero,
                CalculatedMetricFactory.Calculated(0m, "s", heatingTimeFormula),
                TimeSpan.Zero
            );

            return BuildResult(
                CalculationStatus.Success,
                zeroDeltaData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (request.HistoricalHeatingRateCPerSecond.HasValue)
        {
            decimal rate = request.HistoricalHeatingRateCPerSecond.Value;
            decimal histSecondsRaw = deltaT / rate;

            if (histSecondsRaw > maxHeatingSecondsAllowed)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NumericOverflow,
                        DiagnosticSeverity.Error,
                        nameof(request.HistoricalHeatingRateCPerSecond),
                        "Calculated heating duration from historical rate exceeds supported bounds (1 year)."
                    )
                );

                return BuildResult<HeatingTimeData>(
                    CalculationStatus.InvalidInput,
                    null,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }

            formulas.Add(historicalHeatingRateFormula);
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.HistoricalHeatingRateCPerSecond),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{rate:0.#####} °C/s (historical equipment heating rate)"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );

            decimal histSeconds = DecimalMath.Round(histSecondsRaw, 2);
            TimeSpan histDuration = DecimalMath.SecondsToTimeSpan(histSeconds);

            HeatingTimeData historicalData = new(
                energyMetric,
                CalculatedMetricFactory.Unavailable<decimal>(
                    "s",
                    "HeatingPowerWatts was not provided; 100%-efficiency power lower bound is unavailable when using historical heating rate."
                ),
                null,
                CalculatedMetricFactory.Calculated(histSeconds, "s", historicalHeatingRateFormula),
                histDuration
            );

            return BuildResult(
                CalculationStatus.Success,
                historicalData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (!request.HeatingPowerWatts.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingHeatingPower,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.HeatingPowerWatts),
                    "Heating power in Watts is required to estimate heating duration.",
                    ClarificationHint: "Ask for the kettle element or burner output in Watts.",
                    RecommendedQuestion: "What is the heating power (in Watts) of your kettle or burner?"
                )
            );

            if (!request.ThermalEfficiencyPercent.HasValue)
            {
                missingInputs.Add(CreateMissingThermalEfficiencyDiagnostic());
            }

            HeatingTimeData energyOnlyData = new(
                energyMetric,
                CalculatedMetricFactory.Unavailable<decimal>(
                    "s",
                    "HeatingPowerWatts was not provided.",
                    heatingTimeFormula
                ),
                null,
                CalculatedMetricFactory.Unavailable<decimal>(
                    "s",
                    "HeatingPowerWatts and/or ThermalEfficiencyPercent were not provided.",
                    heatingTimeFormula
                ),
                null
            );

            return BuildResult(
                CalculationStatus.Partial,
                energyOnlyData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal powerW = request.HeatingPowerWatts.Value;
        decimal theoreticalMinSecondsRaw = energyJ / powerW;

        if (theoreticalMinSecondsRaw > maxHeatingSecondsAllowed)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NumericOverflow,
                    DiagnosticSeverity.Error,
                    nameof(request.HeatingPowerWatts),
                    "Calculated heating duration exceeds supported bounds (1 year); verify volume and heating power."
                )
            );

            return BuildResult<HeatingTimeData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal theoreticalMinSeconds = DecimalMath.Round(theoreticalMinSecondsRaw, 2);
        TimeSpan theoreticalMinDuration = DecimalMath.SecondsToTimeSpan(theoreticalMinSeconds);

        CalculatedMetric<decimal> theoreticalMinMetric = CalculatedMetricFactory.Calculated(
            theoreticalMinSeconds,
            "s",
            heatingTimeFormula
        );

        if (!request.ThermalEfficiencyPercent.HasValue)
        {
            missingInputs.Add(CreateMissingThermalEfficiencyDiagnostic());
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.HeatingTimeLowerBoundOnly,
                    DiagnosticSeverity.Warning,
                    nameof(request.ThermalEfficiencyPercent),
                    "ThermalEfficiencyPercent was not provided. Only the physical lower bound at 100% efficiency (TheoreticalMinimumDuration) was calculated; real heating time will be longer due to heat losses.",
                    ClarificationHint: "Do not present TheoreticalMinimumDuration as a realistic estimate; ask the user for thermal efficiency (e.g., 80–90% electric, 45–60% gas)."
                )
            );

            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.ThermalEfficiencyPercent),
                    "Unknown; EstimatedHeatingDuration left null, TheoreticalMinimumDuration reflects 100% efficiency lower bound.",
                    AssumptionSource.Unknown
                )
            );

            HeatingTimeData partialHeatingData = new(
                energyMetric,
                theoreticalMinMetric,
                theoreticalMinDuration,
                CalculatedMetricFactory.Unavailable<decimal>(
                    "s",
                    "ThermalEfficiencyPercent was not provided; real heating time cannot be predicted without accounting for heat loss.",
                    heatingTimeFormula
                ),
                null
            );

            return BuildResult(
                CalculationStatus.Partial,
                partialHeatingData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal efficiencyRatio = request.ThermalEfficiencyPercent.Value / 100m;
        decimal estimatedSecondsRaw = energyJ / (powerW * efficiencyRatio);

        if (estimatedSecondsRaw > maxHeatingSecondsAllowed)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NumericOverflow,
                    DiagnosticSeverity.Error,
                    nameof(request.ThermalEfficiencyPercent),
                    "Calculated heating duration exceeds supported bounds (1 year); verify volume, power, and thermal efficiency."
                )
            );

            return BuildResult<HeatingTimeData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal estimatedSeconds = DecimalMath.Round(estimatedSecondsRaw, 2);
        TimeSpan estimatedDuration = DecimalMath.SecondsToTimeSpan(estimatedSeconds);

        assumptions.Add(
            new CalculationAssumption(
                nameof(request.ThermalEfficiencyPercent),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{request.ThermalEfficiencyPercent.Value:0.##}%"
                ),
                AssumptionSource.ExplicitInput
            )
        );

        HeatingTimeData fullHeatingData = new(
            energyMetric,
            theoreticalMinMetric,
            theoreticalMinDuration,
            CalculatedMetricFactory.Calculated(estimatedSeconds, "s", heatingTimeFormula),
            estimatedDuration
        );

        return BuildResult(
            CalculationStatus.Success,
            fullHeatingData,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    public CalculationResult<EquipmentPerformanceEstimateData> EstimateEquipmentPerformance(
        EquipmentPerformanceEstimateRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [equipmentPerformanceFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.SampleWindowSize <= 0)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.InvalidSampleWindowSize,
                    DiagnosticSeverity.Error,
                    nameof(request.SampleWindowSize),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"SampleWindowSize ({request.SampleWindowSize}) must be greater than 0."
                    ),
                    RecommendedQuestion: "How many recent valid brew observations should be averaged (for example, 5)?"
                )
            );
        }

        IReadOnlyList<HeatingRateObservation> heatingObservations =
            request.HeatingObservations ?? [];
        IReadOnlyList<BoilOffObservation> boilOffObservations = request.BoilOffObservations ?? [];

        if (heatingObservations.Count == 0 && boilOffObservations.Count == 0)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingPerformanceObservations,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.HeatingObservations),
                    "At least one heating or boil-off observation is required to estimate equipment performance.",
                    RecommendedQuestion: "Please provide recent measured heating rates (°C/s) and/or boil-off rates (ml/h)."
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<EquipmentPerformanceEstimateData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        List<string> ignoredIds = [];
        List<decimal> validHeatingRates = [];
        int ignoredHeatingCount = 0;

        for (int i = 0; i < heatingObservations.Count; i++)
        {
            HeatingRateObservation obs = heatingObservations[i];
            if (obs is null)
            {
                throw new ArgumentNullException(
                    nameof(request),
                    $"HeatingObservations[{i}] cannot be null."
                );
            }

            string obsId = string.IsNullOrWhiteSpace(obs.ObservationId)
                ? string.Create(CultureInfo.InvariantCulture, $"HeatingObservations[{i}]")
                : obs.ObservationId;

            if (!obs.IsValid)
            {
                ignoredHeatingCount++;
                ignoredIds.Add(obsId);
                continue;
            }

            decimal? rate = ResolveHeatingObservationRate(obs);
            if (rate.HasValue && rate.Value > 0m)
            {
                validHeatingRates.Add(rate.Value);
            }
            else
            {
                ignoredHeatingCount++;
                ignoredIds.Add(obsId);
            }
        }

        List<decimal> validBoilOffRates = [];
        int ignoredBoilOffCount = 0;

        for (int i = 0; i < boilOffObservations.Count; i++)
        {
            BoilOffObservation obs = boilOffObservations[i];
            if (obs is null)
            {
                throw new ArgumentNullException(
                    nameof(request),
                    $"BoilOffObservations[{i}] cannot be null."
                );
            }

            string obsId = string.IsNullOrWhiteSpace(obs.ObservationId)
                ? string.Create(CultureInfo.InvariantCulture, $"BoilOffObservations[{i}]")
                : obs.ObservationId;

            if (!obs.IsValid)
            {
                ignoredBoilOffCount++;
                ignoredIds.Add(obsId);
                continue;
            }

            decimal? rate = ResolveBoilOffObservationRate(obs);
            if (rate.HasValue && rate.Value >= 0m)
            {
                validBoilOffRates.Add(rate.Value);
            }
            else
            {
                ignoredBoilOffCount++;
                ignoredIds.Add(obsId);
            }
        }

        int usedHeatingCount = Math.Min(validHeatingRates.Count, request.SampleWindowSize);
        CalculatedMetric<decimal> heatingRateMetric;
        if (usedHeatingCount > 0)
        {
            decimal sum = 0m;
            int startIndex = validHeatingRates.Count - usedHeatingCount;
            for (int i = startIndex; i < validHeatingRates.Count; i++)
            {
                sum += validHeatingRates[i];
            }

            decimal avgHeating = sum / usedHeatingCount;
            heatingRateMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(avgHeating, 5),
                "°C/s",
                equipmentPerformanceFormula
            );
        }
        else
        {
            heatingRateMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "°C/s",
                "No valid heating rate observations were available.",
                equipmentPerformanceFormula
            );
            if (heatingObservations.Count > 0 || boilOffObservations.Count > 0)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingPerformanceObservations,
                        DiagnosticSeverity.MissingInput,
                        nameof(request.HeatingObservations),
                        "No valid heating rate observations were available to suggest HeatingRateCPerSecond."
                    )
                );
            }
        }

        int usedBoilOffCount = Math.Min(validBoilOffRates.Count, request.SampleWindowSize);
        CalculatedMetric<decimal> boilOffRateMetric;
        if (usedBoilOffCount > 0)
        {
            decimal sum = 0m;
            int startIndex = validBoilOffRates.Count - usedBoilOffCount;
            for (int i = startIndex; i < validBoilOffRates.Count; i++)
            {
                sum += validBoilOffRates[i];
            }

            decimal avgBoilOff = sum / usedBoilOffCount;
            boilOffRateMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(avgBoilOff, 2),
                "ml/h",
                equipmentPerformanceFormula
            );
        }
        else
        {
            boilOffRateMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "ml/h",
                "No valid boil-off observations were available.",
                equipmentPerformanceFormula
            );
            if (heatingObservations.Count > 0 || boilOffObservations.Count > 0)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingPerformanceObservations,
                        DiagnosticSeverity.MissingInput,
                        nameof(request.BoilOffObservations),
                        "No valid boil-off observations were available to suggest BoilOffMlPerHour."
                    )
                );
            }
        }

        assumptions.Add(
            new CalculationAssumption(
                nameof(request.SampleWindowSize),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Averaged over last N <= {request.SampleWindowSize} valid observations (read-only suggestion; does not mutate equipment profile)."
                ),
                AssumptionSource.ExplicitInput
            )
        );

        EquipmentPerformanceEstimateData data = new(
            request.SampleWindowSize,
            heatingRateMetric,
            usedHeatingCount,
            ignoredHeatingCount,
            boilOffRateMetric,
            usedBoilOffCount,
            ignoredBoilOffCount,
            ignoredIds
        );

        CalculationStatus status =
            usedHeatingCount == 0 && usedBoilOffCount == 0 ? CalculationStatus.Unavailable
            : usedHeatingCount > 0 && usedBoilOffCount > 0 ? CalculationStatus.Success
            : CalculationStatus.Partial;

        return BuildResult(status, data, formulas, assumptions, errors, missingInputs, warnings);
    }

    private static decimal? ResolveHeatingObservationRate(HeatingRateObservation obs)
    {
        if (obs.HeatingRateCPerSecond.HasValue)
        {
            return obs.HeatingRateCPerSecond.Value > 0m ? obs.HeatingRateCPerSecond.Value : null;
        }

        if (
            obs.StartTempC.HasValue
            && obs.TargetTempC.HasValue
            && obs.Duration.HasValue
            && obs.Duration.Value > TimeSpan.Zero
        )
        {
            decimal deltaT = obs.TargetTempC.Value - obs.StartTempC.Value;
            if (deltaT <= 0m)
            {
                return null;
            }

            decimal seconds = obs.Duration.Value.Ticks / (decimal)TimeSpan.TicksPerSecond;
            return seconds > 0m ? deltaT / seconds : null;
        }

        return null;
    }

    private static decimal? ResolveBoilOffObservationRate(BoilOffObservation obs)
    {
        if (obs.BoilOffMlPerHour.HasValue)
        {
            return obs.BoilOffMlPerHour.Value >= 0m ? obs.BoilOffMlPerHour.Value : null;
        }

        if (
            obs.PreBoilMl.HasValue
            && obs.PostBoilHotMl.HasValue
            && obs.BoilDuration.HasValue
            && obs.BoilDuration.Value > TimeSpan.Zero
        )
        {
            decimal lostMl = obs.PreBoilMl.Value - obs.PostBoilHotMl.Value;
            if (lostMl < 0m)
            {
                return null;
            }

            decimal hours = obs.BoilDuration.Value.Ticks / (decimal)TimeSpan.TicksPerHour;
            return hours > 0m ? lostMl / hours : null;
        }

        return null;
    }

    private void AppendEquipmentCheck(
        EquipmentProfile profile,
        decimal? mashTotalWithGrain,
        decimal? preBoil,
        decimal? postBoilHot,
        decimal? postBoil,
        decimal? intoFermenter,
        List<EquipmentConstraintViolation> violations,
        List<FormulaMetadata> formulas,
        List<CalculationDiagnostic> warnings
    )
    {
        bool hasAnyLimit =
            profile.MinimumWorkingMl.HasValue
            || profile.RecommendedWorkingMl.HasValue
            || profile.MaximumWorkingMl.HasValue
            || profile.MaximumMashTunMl.HasValue
            || profile.MaximumFermentationMl.HasValue;

        if (!hasAnyLimit)
        {
            return;
        }

        CalculationResult<EquipmentCheckData> checkResult = this.CheckEquipmentConstraints(
            new EquipmentCheckRequest(
                profile,
                mashTotalWithGrain,
                preBoil,
                postBoilHot,
                postBoil,
                intoFermenter
            )
        );

        if (!formulas.Contains(equipmentConstraintsFormula))
        {
            formulas.Add(equipmentConstraintsFormula);
        }

        if (checkResult.Data is not null)
        {
            violations.AddRange(checkResult.Data.Violations);
        }

        warnings.AddRange(checkResult.Warnings);
    }

    private HeatingTimeData? TryCalculateOptionalHeating(
        decimal? powerWatts,
        decimal? startTempC,
        decimal? targetTempC,
        decimal? thermalEfficiencyPercent,
        decimal? volumeMl,
        string volumeLabel,
        List<FormulaMetadata> formulas,
        List<CalculationAssumption> assumptions,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> missingInputs,
        List<CalculationDiagnostic> warnings
    )
    {
        bool heatingRequested =
            powerWatts.HasValue
            || startTempC.HasValue
            || targetTempC.HasValue
            || thermalEfficiencyPercent.HasValue;

        if (!heatingRequested)
        {
            return null;
        }

        bool missingTemp = false;
        if (!startTempC.HasValue)
        {
            missingTemp = true;
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingHeatingTemperature,
                    DiagnosticSeverity.MissingInput,
                    "HeatingStartTempC",
                    "HeatingStartTempC (°C) is required when requesting a heating time estimate.",
                    ClarificationHint: "Provide the initial liquid temperature in °C.",
                    RecommendedQuestion: "What is the starting liquid temperature (in °C) before heating?"
                )
            );
        }

        if (!targetTempC.HasValue)
        {
            missingTemp = true;
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingHeatingTemperature,
                    DiagnosticSeverity.MissingInput,
                    "HeatingTargetTempC",
                    "HeatingTargetTempC (°C) is required when requesting a heating time estimate.",
                    ClarificationHint: "Provide the target temperature in °C (e.g., 100 °C for boil or strike temp).",
                    RecommendedQuestion: "What target temperature (in °C) are you heating the liquid to?"
                )
            );
        }

        if (missingTemp || !volumeMl.HasValue || volumeMl.Value <= 0m)
        {
            if (!powerWatts.HasValue)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingHeatingPower,
                        DiagnosticSeverity.MissingInput,
                        "HeatingPowerWatts",
                        "HeatingPowerWatts (W) is required to estimate heating time.",
                        RecommendedQuestion: "What is your kettle's heating power in Watts?"
                    )
                );
            }

            return null;
        }

        CalculationResult<HeatingTimeData> heatingResult = this.EstimateHeatingTime(
            new HeatingTimeRequest(
                volumeMl.Value,
                startTempC!.Value,
                targetTempC!.Value,
                powerWatts,
                thermalEfficiencyPercent
            )
        );

        if (!formulas.Contains(heatingTimeFormula))
        {
            formulas.Add(heatingTimeFormula);
        }

        assumptions.Add(
            new CalculationAssumption(
                "HeatingEstimateVolume",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{volumeMl.Value:0.##} ml ({volumeLabel})"
                ),
                AssumptionSource.Derived
            )
        );

        foreach (CalculationAssumption assumption in heatingResult.Assumptions)
        {
            assumptions.Add(assumption);
        }

        errors.AddRange(heatingResult.Errors);
        missingInputs.AddRange(heatingResult.MissingInputs);
        warnings.AddRange(heatingResult.Warnings);

        return heatingResult.Data;
    }

    private static void EvaluateEquipmentLimits(
        EquipmentProfile profile,
        decimal? mashTotalWithGrain,
        decimal? preBoil,
        decimal? postBoilHot,
        decimal? postBoil,
        decimal? intoFermenter,
        List<EquipmentConstraintViolation> violations,
        List<CalculationDiagnostic> warnings
    )
    {
        if (
            profile.MaximumMashTunMl.HasValue
            && mashTotalWithGrain.HasValue
            && mashTotalWithGrain.Value > profile.MaximumMashTunMl.Value
        )
        {
            decimal delta = DecimalMath.Round(
                mashTotalWithGrain.Value - profile.MaximumMashTunMl.Value,
                2
            );
            string msg = string.Create(
                CultureInfo.InvariantCulture,
                $"Total mash volume with grain ({mashTotalWithGrain.Value:0.##} ml) exceeds mash tun capacity ({profile.MaximumMashTunMl.Value:0.##} ml) by {delta:0.##} ml."
            );

            violations.Add(
                new EquipmentConstraintViolation(
                    DiagnosticCodes.MashTunCapacityExceeded,
                    "MashTotalVolumeWithGrainMl",
                    DecimalMath.Round(mashTotalWithGrain.Value, 2),
                    DecimalMath.Round(profile.MaximumMashTunMl.Value, 2),
                    delta,
                    msg
                )
            );

            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MashTunCapacityExceeded,
                    DiagnosticSeverity.Warning,
                    nameof(BrewVolumeData.MashTotalVolumeWithGrainMl),
                    msg,
                    ClarificationHint: "Reduce grain bill, use a thicker mash (lower water-to-grain ratio), or split the mash."
                )
            );
        }

        decimal? kettleUpperCheckVolume = preBoil ?? postBoilHot ?? postBoil;
        string kettleUpperCheckLabel =
            preBoil.HasValue ? nameof(BrewVolumeData.PreBoilMl)
            : postBoilHot.HasValue ? nameof(BrewVolumeData.PostBoilHotMl)
            : nameof(BrewVolumeData.PostBoilMl);

        if (kettleUpperCheckVolume.HasValue)
        {
            if (
                profile.MaximumWorkingMl.HasValue
                && kettleUpperCheckVolume.Value > profile.MaximumWorkingMl.Value
            )
            {
                decimal delta = DecimalMath.Round(
                    kettleUpperCheckVolume.Value - profile.MaximumWorkingMl.Value,
                    2
                );
                string msg = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Kettle volume ({kettleUpperCheckLabel}: {kettleUpperCheckVolume.Value:0.##} ml) exceeds kettle maximum working capacity ({profile.MaximumWorkingMl.Value:0.##} ml) by {delta:0.##} ml."
                );

                violations.Add(
                    new EquipmentConstraintViolation(
                        DiagnosticCodes.KettleCapacityExceeded,
                        kettleUpperCheckLabel,
                        DecimalMath.Round(kettleUpperCheckVolume.Value, 2),
                        DecimalMath.Round(profile.MaximumWorkingMl.Value, 2),
                        delta,
                        msg
                    )
                );

                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.KettleCapacityExceeded,
                        DiagnosticSeverity.Warning,
                        kettleUpperCheckLabel,
                        msg,
                        ClarificationHint: "Scale down batch volume, use top-up water post-boil, or use a larger kettle."
                    )
                );
            }
            else if (
                profile.RecommendedWorkingMl.HasValue
                && kettleUpperCheckVolume.Value > profile.RecommendedWorkingMl.Value
            )
            {
                decimal delta = DecimalMath.Round(
                    kettleUpperCheckVolume.Value - profile.RecommendedWorkingMl.Value,
                    2
                );
                string msg = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Kettle volume ({kettleUpperCheckLabel}: {kettleUpperCheckVolume.Value:0.##} ml) exceeds kettle recommended working volume ({profile.RecommendedWorkingMl.Value:0.##} ml) by {delta:0.##} ml; boil-over risk increases."
                );

                violations.Add(
                    new EquipmentConstraintViolation(
                        DiagnosticCodes.KettleRecommendedVolumeExceeded,
                        kettleUpperCheckLabel,
                        DecimalMath.Round(kettleUpperCheckVolume.Value, 2),
                        DecimalMath.Round(profile.RecommendedWorkingMl.Value, 2),
                        delta,
                        msg
                    )
                );

                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.KettleRecommendedVolumeExceeded,
                        DiagnosticSeverity.Warning,
                        kettleUpperCheckLabel,
                        msg,
                        ClarificationHint: "Watch closely for boil-over or consider anti-foam / slightly reducing kettle volume."
                    )
                );
            }
        }

        if (
            preBoil.HasValue
            && profile.MinimumWorkingMl.HasValue
            && preBoil.Value < profile.MinimumWorkingMl.Value
        )
        {
            decimal delta = DecimalMath.Round(preBoil.Value - profile.MinimumWorkingMl.Value, 2);
            string msg = string.Create(
                CultureInfo.InvariantCulture,
                $"Pre-boil volume ({preBoil.Value:0.##} ml) is below kettle minimum working volume ({profile.MinimumWorkingMl.Value:0.##} ml) by {Math.Abs(delta):0.##} ml."
            );

            violations.Add(
                new EquipmentConstraintViolation(
                    DiagnosticCodes.KettleBelowMinimumWorkingVolume,
                    nameof(BrewVolumeData.PreBoilMl),
                    DecimalMath.Round(preBoil.Value, 2),
                    DecimalMath.Round(profile.MinimumWorkingMl.Value, 2),
                    delta,
                    msg
                )
            );

            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.KettleBelowMinimumWorkingVolume,
                    DiagnosticSeverity.Warning,
                    nameof(BrewVolumeData.PreBoilMl),
                    msg,
                    ClarificationHint: "Increase batch volume so the heating element and temperature probe remain safely submerged."
                )
            );
        }

        decimal? endOfBoilKettleVolume = postBoilHot ?? postBoil;
        string endOfBoilLabel = postBoilHot.HasValue
            ? nameof(BrewVolumeData.PostBoilHotMl)
            : nameof(BrewVolumeData.PostBoilMl);

        if (
            profile.MinimumWorkingMl.HasValue
            && endOfBoilKettleVolume.HasValue
            && endOfBoilKettleVolume.Value < profile.MinimumWorkingMl.Value
        )
        {
            decimal delta = DecimalMath.Round(
                endOfBoilKettleVolume.Value - profile.MinimumWorkingMl.Value,
                2
            );
            string msg = string.Create(
                CultureInfo.InvariantCulture,
                $"End-of-boil kettle volume ({endOfBoilLabel}: {endOfBoilKettleVolume.Value:0.##} ml) drops below kettle minimum working volume ({profile.MinimumWorkingMl.Value:0.##} ml) by {Math.Abs(delta):0.##} ml."
            );

            violations.Add(
                new EquipmentConstraintViolation(
                    DiagnosticCodes.KettleBelowMinimumWorkingVolume,
                    endOfBoilLabel,
                    DecimalMath.Round(endOfBoilKettleVolume.Value, 2),
                    DecimalMath.Round(profile.MinimumWorkingMl.Value, 2),
                    delta,
                    msg
                )
            );

            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.KettleBelowMinimumWorkingVolume,
                    DiagnosticSeverity.Warning,
                    endOfBoilLabel,
                    msg,
                    ClarificationHint: "Increase batch volume or shorten boil so the heating element is not exposed at the end of the boil."
                )
            );
        }

        if (
            profile.MaximumFermentationMl.HasValue
            && intoFermenter.HasValue
            && intoFermenter.Value > profile.MaximumFermentationMl.Value
        )
        {
            decimal delta = DecimalMath.Round(
                intoFermenter.Value - profile.MaximumFermentationMl.Value,
                2
            );
            string msg = string.Create(
                CultureInfo.InvariantCulture,
                $"Volume into fermenter ({intoFermenter.Value:0.##} ml) exceeds maximum fermentation capacity ({profile.MaximumFermentationMl.Value:0.##} ml) by {delta:0.##} ml."
            );

            violations.Add(
                new EquipmentConstraintViolation(
                    DiagnosticCodes.FermenterCapacityExceeded,
                    nameof(BrewVolumeData.IntoFermenterMl),
                    DecimalMath.Round(intoFermenter.Value, 2),
                    DecimalMath.Round(profile.MaximumFermentationMl.Value, 2),
                    delta,
                    msg
                )
            );

            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.FermenterCapacityExceeded,
                    DiagnosticSeverity.Warning,
                    nameof(BrewVolumeData.IntoFermenterMl),
                    msg,
                    ClarificationHint: "Scale down the batch, split across two fermenters, or use a blow-off tube with a larger vessel."
                )
            );
        }
    }

    private static void ValidateEquipmentProfile(
        EquipmentProfile profile,
        string fieldPrefix,
        List<CalculationDiagnostic> errors
    )
    {
        if (profile.MinimumWorkingMl.HasValue && profile.MinimumWorkingMl.Value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeVolume,
                    DiagnosticSeverity.Error,
                    $"{fieldPrefix}.{nameof(EquipmentProfile.MinimumWorkingMl)}",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"MinimumWorkingMl ({profile.MinimumWorkingMl.Value:0.##} ml) cannot be negative."
                    )
                )
            );
        }

        if (profile.RecommendedWorkingMl.HasValue && profile.RecommendedWorkingMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    $"{fieldPrefix}.{nameof(EquipmentProfile.RecommendedWorkingMl)}",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"RecommendedWorkingMl ({profile.RecommendedWorkingMl.Value:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        if (profile.MaximumWorkingMl.HasValue && profile.MaximumWorkingMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    $"{fieldPrefix}.{nameof(EquipmentProfile.MaximumWorkingMl)}",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"MaximumWorkingMl ({profile.MaximumWorkingMl.Value:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        if (profile.MaximumMashTunMl.HasValue && profile.MaximumMashTunMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    $"{fieldPrefix}.{nameof(EquipmentProfile.MaximumMashTunMl)}",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"MaximumMashTunMl ({profile.MaximumMashTunMl.Value:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        if (profile.MaximumFermentationMl.HasValue && profile.MaximumFermentationMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    $"{fieldPrefix}.{nameof(EquipmentProfile.MaximumFermentationMl)}",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"MaximumFermentationMl ({profile.MaximumFermentationMl.Value:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        if (
            profile.MinimumWorkingMl.HasValue
            && profile.RecommendedWorkingMl.HasValue
            && profile.MinimumWorkingMl.Value > profile.RecommendedWorkingMl.Value
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.ConflictingInputs,
                    DiagnosticSeverity.Error,
                    $"{fieldPrefix}.{nameof(EquipmentProfile.MinimumWorkingMl)}",
                    "MinimumWorkingMl cannot exceed RecommendedWorkingMl."
                )
            );
        }

        if (
            profile.RecommendedWorkingMl.HasValue
            && profile.MaximumWorkingMl.HasValue
            && profile.RecommendedWorkingMl.Value > profile.MaximumWorkingMl.Value
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.ConflictingInputs,
                    DiagnosticSeverity.Error,
                    $"{fieldPrefix}.{nameof(EquipmentProfile.RecommendedWorkingMl)}",
                    "RecommendedWorkingMl cannot exceed MaximumWorkingMl."
                )
            );
        }

        if (
            profile.MinimumWorkingMl.HasValue
            && profile.MaximumWorkingMl.HasValue
            && profile.MinimumWorkingMl.Value > profile.MaximumWorkingMl.Value
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.ConflictingInputs,
                    DiagnosticSeverity.Error,
                    $"{fieldPrefix}.{nameof(EquipmentProfile.MinimumWorkingMl)}",
                    "MinimumWorkingMl cannot exceed MaximumWorkingMl."
                )
            );
        }
    }

    private static void ValidateCommonLossParameters(
        decimal? maltAbsorptionMlPerG,
        TimeSpan? boilDuration,
        decimal? boilOffMlPerHour,
        decimal? mashTunDeadspaceMl,
        decimal? hopAbsorptionMl,
        decimal? kettleTrubLossMl,
        decimal? fermenterTrubLossMl,
        decimal? thermalShrinkagePercent,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> warnings
    )
    {
        if (
            maltAbsorptionMlPerG.HasValue
            && (
                maltAbsorptionMlPerG.Value < 0m
                || maltAbsorptionMlPerG.Value > maxMaltAbsorptionMlPerG
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(ForwardVolumeRequest.MaltAbsorptionMlPerG),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"MaltAbsorptionMlPerG ({maltAbsorptionMlPerG.Value:0.###} ml/g) must be between 0 and {maxMaltAbsorptionMlPerG:0.#} ml/g."
                    ),
                    ClarificationHint: "Typical grain absorption is 0.6–1.1 ml/g (L/kg)."
                )
            );
        }

        if (boilDuration.HasValue && boilDuration.Value < TimeSpan.Zero)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeTime,
                    DiagnosticSeverity.Error,
                    nameof(ForwardVolumeRequest.BoilDuration),
                    "BoilDuration cannot be negative.",
                    ClarificationHint: "Provide a non-negative boil duration (e.g., 60 minutes, or TimeSpan.Zero for no-boil)."
                )
            );
        }

        if (boilOffMlPerHour.HasValue && boilOffMlPerHour.Value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeVolume,
                    DiagnosticSeverity.Error,
                    nameof(ForwardVolumeRequest.BoilOffMlPerHour),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"BoilOffMlPerHour ({boilOffMlPerHour.Value:0.##} ml/h) cannot be negative."
                    )
                )
            );
        }

        if (mashTunDeadspaceMl.HasValue)
        {
            ValidateNonNegativeVolume(
                mashTunDeadspaceMl.Value,
                nameof(ForwardVolumeRequest.MashTunDeadspaceMl),
                errors
            );
        }

        if (hopAbsorptionMl.HasValue)
        {
            ValidateNonNegativeVolume(
                hopAbsorptionMl.Value,
                nameof(ForwardVolumeRequest.HopAbsorptionMl),
                errors
            );
        }

        if (kettleTrubLossMl.HasValue)
        {
            ValidateNonNegativeVolume(
                kettleTrubLossMl.Value,
                nameof(ForwardVolumeRequest.KettleTrubLossMl),
                errors
            );
        }

        if (fermenterTrubLossMl.HasValue)
        {
            ValidateNonNegativeVolume(
                fermenterTrubLossMl.Value,
                nameof(ForwardVolumeRequest.FermenterTrubLossMl),
                errors
            );
        }

        if (thermalShrinkagePercent.HasValue)
        {
            if (
                thermalShrinkagePercent.Value < 0m
                || thermalShrinkagePercent.Value > maxThermalShrinkageAllowedPercent
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangePercentage,
                        DiagnosticSeverity.Error,
                        nameof(ForwardVolumeRequest.ThermalShrinkagePercent),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"ThermalShrinkagePercent ({thermalShrinkagePercent.Value:0.##}%) must be between 0% and {maxThermalShrinkageAllowedPercent:0.#}%."
                        ),
                        ClarificationHint: "Thermal shrinkage from boiling (100 °C) to pitching (~20 °C) is approximately 4%."
                    )
                );
            }
            else if (thermalShrinkagePercent.Value > maxThermalShrinkageRecommendedPercent)
            {
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.FormulaRangeExceeded,
                        DiagnosticSeverity.Warning,
                        nameof(ForwardVolumeRequest.ThermalShrinkagePercent),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"ThermalShrinkagePercent ({thermalShrinkagePercent.Value:0.##}%) is unusually high; water cooling from 100 °C to 20 °C shrinks by ~4%."
                        )
                    )
                );
            }
        }
    }

    private static decimal? ResolveGrainAbsorption(
        decimal grainMassG,
        decimal? maltAbsorptionMlPerG,
        List<CalculationDiagnostic> missingInputs,
        List<CalculationAssumption> assumptions
    )
    {
        if (grainMassG == 0m)
        {
            return 0m;
        }

        if (maltAbsorptionMlPerG.HasValue)
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(ForwardVolumeRequest.MaltAbsorptionMlPerG),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{maltAbsorptionMlPerG.Value:0.###} ml/g"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );

            return grainMassG * maltAbsorptionMlPerG.Value;
        }

        missingInputs.Add(
            new CalculationDiagnostic(
                DiagnosticCodes.MissingMaltAbsorptionRate,
                DiagnosticSeverity.MissingInput,
                nameof(ForwardVolumeRequest.MaltAbsorptionMlPerG),
                "Malt absorption rate (ml/g) is required when grain mass is greater than 0 g and is never defaulted silently.",
                ClarificationHint: "Ask for the brewer's grain absorption rate in ml/g (typically ~0.8–1.0 ml/g for standard mash tun or ~0.5–0.7 ml/g for squeezed BIAB).",
                RecommendedQuestion: "What grain absorption rate (in ml/g, e.g. 0.8 ml/g) does your system have?"
            )
        );

        return null;
    }

    private static decimal? ResolveBoilOff(
        TimeSpan? boilDuration,
        decimal? boilOffMlPerHour,
        bool requiredForChain,
        List<CalculationDiagnostic> missingInputs,
        List<CalculationAssumption> assumptions
    )
    {
        if (!boilDuration.HasValue)
        {
            if (requiredForChain)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingBoilDuration,
                        DiagnosticSeverity.MissingInput,
                        nameof(ForwardVolumeRequest.BoilDuration),
                        "BoilDuration is required to calculate boil-off volume.",
                        ClarificationHint: "Provide the planned boil duration (e.g., 60 minutes, or TimeSpan.Zero for a no-boil batch).",
                        RecommendedQuestion: "How long do you plan to boil the wort (in minutes)?"
                    )
                );

                if (!boilOffMlPerHour.HasValue)
                {
                    missingInputs.Add(CreateMissingBoilOffDiagnostic());
                }
            }

            return null;
        }

        if (boilDuration.Value == TimeSpan.Zero)
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(ForwardVolumeRequest.BoilDuration),
                    "0 s (no-boil; boil-off is 0 ml)",
                    AssumptionSource.ExplicitInput
                )
            );

            return 0m;
        }

        if (!boilOffMlPerHour.HasValue)
        {
            if (requiredForChain)
            {
                missingInputs.Add(CreateMissingBoilOffDiagnostic());
            }

            return null;
        }

        decimal boilSeconds = boilDuration.Value.Ticks / (decimal)TimeSpan.TicksPerSecond;
        assumptions.Add(
            new CalculationAssumption(
                nameof(ForwardVolumeRequest.BoilOffMlPerHour),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{boilOffMlPerHour.Value:0.##} ml/h over {boilSeconds:0.#} s"
                ),
                AssumptionSource.ExplicitInput
            )
        );

        return boilOffMlPerHour.Value * (boilSeconds / secondsPerHour);
    }

    private static void ValidateHeatingTemperature(
        decimal tempC,
        string fieldName,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> warnings
    )
    {
        if (tempC < minHeatingTempC || tempC > maxHeatingTempAllowedC)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeTemperature,
                    DiagnosticSeverity.Error,
                    fieldName,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{fieldName} ({tempC:0.##} °C) is outside the valid liquid heating range ({minHeatingTempC:0}–{maxHeatingTempAllowedC:0} °C)."
                    ),
                    ClarificationHint: "Provide temperatures in °C between 0 and 105 °C."
                )
            );
        }
        else if (tempC > maxHeatingTempWarningC)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.FormulaRangeExceeded,
                    DiagnosticSeverity.Warning,
                    fieldName,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{fieldName} ({tempC:0.##} °C) exceeds the standard sea-level boiling point of water (100 °C)."
                    )
                )
            );
        }
    }

    private static void ValidateNonNegativeVolume(
        decimal value,
        string fieldName,
        List<CalculationDiagnostic> errors
    )
    {
        if (value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeVolume,
                    DiagnosticSeverity.Error,
                    fieldName,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{fieldName} ({value:0.##} ml) cannot be negative."
                    ),
                    ClarificationHint: "Provide a non-negative volume in ml (0 ml if there is no loss)."
                )
            );
        }
    }

    private static void ValidateNonNegativeMass(
        decimal value,
        string fieldName,
        List<CalculationDiagnostic> errors
    )
    {
        if (value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeMass,
                    DiagnosticSeverity.Error,
                    fieldName,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{fieldName} ({value:0.##} g) cannot be negative."
                    ),
                    ClarificationHint: "Provide a non-negative grain mass in grams."
                )
            );
        }
    }

    private static CalculatedMetric<decimal> CreateOptionalMlMetric(
        decimal? value,
        FormulaMetadata formula,
        string unavailableReason
    )
    {
        if (value.HasValue)
        {
            return CalculatedMetricFactory.Calculated(
                DecimalMath.Round(value.Value, 2),
                "ml",
                formula
            );
        }

        return CalculatedMetricFactory.Unavailable<decimal>("ml", unavailableReason, formula);
    }

    private static CalculationDiagnostic CreateMissingBoilOffDiagnostic()
    {
        return new CalculationDiagnostic(
            DiagnosticCodes.MissingBoilOffRate,
            DiagnosticSeverity.MissingInput,
            nameof(ForwardVolumeRequest.BoilOffMlPerHour),
            "Kettle boil-off rate (BoilOffMlPerHour) is required and is never defaulted silently.",
            ClarificationHint: "Ask for the kettle's measured evaporation rate in ml/h (for example, 3000 ml/h = 3 L/h).",
            RecommendedQuestion: "What is your kettle's boil-off rate in ml/h (or L/h)?"
        );
    }

    private static CalculationDiagnostic CreateMissingDeadspaceDiagnostic()
    {
        return new CalculationDiagnostic(
            DiagnosticCodes.MissingMashTunDeadspace,
            DiagnosticSeverity.MissingInput,
            nameof(ForwardVolumeRequest.MashTunDeadspaceMl),
            "MashTunDeadspaceMl is required (pass 0 explicitly if recoverable or BIAB).",
            ClarificationHint: "Ask for unrecoverable mash tun deadspace in ml (0 ml if none/BIAB).",
            RecommendedQuestion: "What is your mash tun deadspace loss in ml (enter 0 if none or BIAB)?"
        );
    }

    private static CalculationDiagnostic CreateMissingShrinkageDiagnostic()
    {
        return new CalculationDiagnostic(
            DiagnosticCodes.MissingThermalShrinkage,
            DiagnosticSeverity.MissingInput,
            nameof(ForwardVolumeRequest.ThermalShrinkagePercent),
            "ThermalShrinkagePercent is required to convert hot post-boil volume to chilled volume (pass 0 explicitly to ignore shrinkage).",
            ClarificationHint: "Cooling wort from 100 °C to ~20 °C causes about 4% shrinkage; ask the user to confirm 4% or another value.",
            RecommendedQuestion: "What cooling thermal shrinkage percentage should be used (typically 4%)?"
        );
    }

    private static CalculationDiagnostic CreateMissingKettleTrubDiagnostic()
    {
        return new CalculationDiagnostic(
            DiagnosticCodes.MissingKettleTrubLoss,
            DiagnosticSeverity.MissingInput,
            nameof(ForwardVolumeRequest.KettleTrubLossMl),
            "KettleTrubLossMl is required to calculate volume transferred into the fermenter (pass 0 explicitly if dumped all in).",
            ClarificationHint: "Ask how much wort is left behind in kettle trub/deadspace in ml.",
            RecommendedQuestion: "How much kettle trub/deadspace loss (in ml) do you leave behind when transferring to the fermenter?"
        );
    }

    private static CalculationDiagnostic CreateMissingHopAbsorptionDiagnostic()
    {
        return new CalculationDiagnostic(
            DiagnosticCodes.MissingHopAbsorptionLoss,
            DiagnosticSeverity.MissingInput,
            nameof(ForwardVolumeRequest.HopAbsorptionMl),
            "HopAbsorptionMl is required to calculate volume into the fermenter (pass 0 explicitly if already included in kettle trub or no hops).",
            ClarificationHint: "Ask for hop absorption loss in ml (or 0 ml if bundled into KettleTrubLossMl).",
            RecommendedQuestion: "How much hop absorption loss (in ml) should be accounted for (0 if already included in kettle trub)?"
        );
    }

    private static CalculationDiagnostic CreateMissingFermenterTrubDiagnostic()
    {
        return new CalculationDiagnostic(
            DiagnosticCodes.MissingFermenterTrubLoss,
            DiagnosticSeverity.MissingInput,
            nameof(ForwardVolumeRequest.FermenterTrubLossMl),
            "FermenterTrubLossMl is required to calculate packaged volume (pass 0 explicitly if none).",
            ClarificationHint: "Ask how much beer is lost to yeast/trub cake in the fermenter (in ml).",
            RecommendedQuestion: "What is your fermenter trub/yeast cake loss in ml before packaging?"
        );
    }

    private static CalculationDiagnostic CreateMissingThermalEfficiencyDiagnostic()
    {
        return new CalculationDiagnostic(
            DiagnosticCodes.MissingThermalEfficiency,
            DiagnosticSeverity.MissingInput,
            nameof(HeatingTimeRequest.ThermalEfficiencyPercent),
            "ThermalEfficiencyPercent is required to predict realistic heating time; without it, only the 100%-efficiency lower bound can be shown.",
            ClarificationHint: "Ask for the heat source's thermal efficiency (typically 75–90% for electric immersion/induction, 40–65% for propane/gas).",
            RecommendedQuestion: "What thermal efficiency (%) does your heating setup have (e.g., 85% for electric, 50% for gas)?"
        );
    }

    private static CalculationDiagnostic CreateNegativeVolumeDiagnostic(
        string field,
        string checkpointName,
        decimal negativeValueMl,
        string detail
    )
    {
        return new CalculationDiagnostic(
            DiagnosticCodes.NegativeCalculatedVolume,
            DiagnosticSeverity.Error,
            field,
            string.Create(
                CultureInfo.InvariantCulture,
                $"Calculated {checkpointName} is negative ({negativeValueMl:0.##} ml). {detail}"
            ),
            ClarificationHint: "Increase input water volume or verify that losses and boil-off are in ml (not overstated).",
            RecommendedQuestion: "The combined losses exceed the available wort volume—could you verify your water volumes and loss values in ml?"
        );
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
}
