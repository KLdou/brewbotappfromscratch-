using System;
using System.Collections.Generic;
using System.Globalization;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Internal;

namespace BrewBotApp.BrewingCalculations.Carbonation;

public sealed class CarbonationCalculator : ICarbonationCalculator
{
    private const decimal co2GramsPerLiterPerVolume = 1.977m;
    private const decimal ballingCo2GramsPerGramRealExtract = 0.46286m;
    private const decimal psiToBar = 0.0689475729m;
    private const decimal barToKpa = 100.0m;
    private const decimal standardSeaLevelPressureBar = 1.01325m;

    private const decimal sucroseCo2YieldGPerG = 0.494m;
    private const decimal dextroseMonohydrateCo2YieldGPerG = 0.426m;
    private const decimal dextroseAnhydrousCo2YieldGPerG = 0.469m;
    private const decimal dryMaltExtractCo2YieldGPerG = 0.350m;
    private const decimal liquidMaltExtractCo2YieldGPerG = 0.280m;
    private const decimal honeyCo2YieldGPerG = 0.390m;

    private const decimal minCarbonationVolumes = 0.50m;
    private const decimal maxCarbonationVolumes = 6.00m;
    private const decimal minBeerTempC = -5.0m;
    private const decimal maxBeerTempC = 40.0m;
    private const decimal minAltitudeMeters = -500m;
    private const decimal maxAltitudeMeters = 6000m;
    private const decimal highPressureWarningBar = 3.0m;
    private const decimal minSgAllowed = 0.980m;
    private const decimal maxSgAllowed = 1.250m;
    private const decimal maxExtractAllowedBrix = 50.0m;
    private const decimal maxGravityConsistencyDeltaBrix = 0.25m;

    private static readonly string[] allowedPrimerNames =
    [
        "Sucrose",
        "DextroseMonohydrate",
        "DextroseAnhydrous",
        "DryMaltExtract",
        "LiquidMaltExtract",
        "Honey",
        "CustomFermentable",
    ];

    private static readonly string[] allowedSpeiseModeNames = ["Speise", "Kraeusen"];

    private static readonly FormulaMetadata residualCo2Formula = new(
        "residual_co2_asbc_poly",
        "1.0.0",
        "ASBC / Brewer's Friend temperature polynomial: V_res = 3.0378 - 0.050062*T_F + 0.00026555*T_F^2",
        "Residual dissolved CO2 in fermented beer at atmospheric pressure"
    );

    private static readonly FormulaMetadata primingSugarFormula = new(
        "priming_sugar_stoichiometry",
        "1.0.0",
        "Fermentation CO2 stoichiometry (1 vol CO2 = 1.977 g/L at STP; ~96% yeast conversion)",
        "Priming sugar mass for bottle/keg natural carbonation"
    );

    private static readonly FormulaMetadata speiseKraeusenFormula = new(
        "speise_kraeusen_braukaiser",
        "1.0.0",
        "Kai Troester (Braukaiser) / Balling extract-to-CO2 balance (0.46286 g CO2 per g real extract)",
        "Speise or Kraeusen volume for Reinheitsgebot natural carbonation"
    );

    private static readonly FormulaMetadata zahmNagelFormula = new(
        "forced_carbonation_zahm_nagel",
        "1.0.0",
        "ASBC / Zahm & Nagel (1950) carbonation pressure-temperature equilibrium polynomial",
        "Forced carbonation / spunding gauge pressure and equilibrium CO2 volumes"
    );

    public CalculationResult<PrimingSugarData> CalculatePrimingSugar(PrimingSugarRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [primingSugarFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.BeerVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.BeerVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"BeerVolumeMl ({request.BeerVolumeMl:0.##} ml) must be greater than 0 ml."
                    ),
                    RecommendedQuestion: "What volume of beer (in ml) are you priming?"
                )
            );
        }

        ValidateCarbonationVolumes(
            request.TargetCo2Volumes,
            nameof(request.TargetCo2Volumes),
            errors
        );

        if (!Enum.IsDefined(request.PrimerType))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.PrimerType),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported PrimerType '{request.PrimerType}'."
                    ),
                    AllowedValues: allowedPrimerNames
                )
            );
        }

        if (
            request.CustomCo2YieldGPerG.HasValue
            && (
                request.CustomCo2YieldGPerG.Value <= 0m || request.CustomCo2YieldGPerG.Value > 0.60m
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.CustomCo2YieldGPerG),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"CustomCo2YieldGPerG ({request.CustomCo2YieldGPerG.Value:0.####} g/g) must be > 0 and <= 0.60 g CO2/g."
                    )
                )
            );
        }

        if (
            request.PrimerType == PrimerType.CustomFermentable
            && !request.CustomCo2YieldGPerG.HasValue
        )
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingCustomCo2Yield,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.CustomCo2YieldGPerG),
                    "CustomCo2YieldGPerG (g CO2 per g primer) is required when PrimerType is CustomFermentable.",
                    ClarificationHint: "Specify the primer's CO2 yield in g/g (for reference: sucrose ~0.494, dextrose monohydrate ~0.426, DME ~0.350).",
                    RecommendedQuestion: "What is the CO2 yield (g CO2 per g) of your custom priming sugar?"
                )
            );
        }

        decimal? residualCo2 = ResolveResidualCo2(
            request.MaxFermentationTempC,
            request.ResidualCo2Volumes,
            nameof(request.MaxFermentationTempC),
            nameof(request.ResidualCo2Volumes),
            errors,
            missingInputs,
            formulas,
            assumptions
        );

        if (errors.Count > 0)
        {
            return BuildResult<PrimingSugarData>(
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
            return BuildResult<PrimingSugarData>(
                CalculationStatus.Unavailable,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal co2YieldGPerG;
        if (request.CustomCo2YieldGPerG.HasValue)
        {
            co2YieldGPerG = request.CustomCo2YieldGPerG.Value;
            assumptions.Add(
                new CalculationAssumption(
                    "PrimerCo2Yield",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{co2YieldGPerG:0.####} g CO2/g (explicit custom yield)"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else
        {
            co2YieldGPerG = request.PrimerType switch
            {
                PrimerType.Sucrose => sucroseCo2YieldGPerG,
                PrimerType.DextroseMonohydrate => dextroseMonohydrateCo2YieldGPerG,
                PrimerType.DextroseAnhydrous => dextroseAnhydrousCo2YieldGPerG,
                PrimerType.DryMaltExtract => dryMaltExtractCo2YieldGPerG,
                PrimerType.LiquidMaltExtract => liquidMaltExtractCo2YieldGPerG,
                _ => honeyCo2YieldGPerG,
            };

            assumptions.Add(
                new CalculationAssumption(
                    "PrimerCo2Yield",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{co2YieldGPerG:0.###} g CO2/g ({request.PrimerType} policy)"
                    ),
                    AssumptionSource.PolicyDefault
                )
            );
        }

        decimal deltaVolumes = request.TargetCo2Volumes - residualCo2!.Value;
        if (deltaVolumes <= 0m)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.TargetCo2BelowResidualWarning,
                    DiagnosticSeverity.Warning,
                    nameof(request.TargetCo2Volumes),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"TargetCo2Volumes ({request.TargetCo2Volumes:0.##} vol) does not exceed residual CO2 ({residualCo2.Value:0.###} vol); no priming sugar is required (0 g)."
                    )
                )
            );
            deltaVolumes = 0m;
        }

        decimal beerLiters = request.BeerVolumeMl / 1000m;
        decimal requiredCo2MassG = deltaVolumes * beerLiters * co2GramsPerLiterPerVolume;
        decimal requiredPrimerMassG = requiredCo2MassG / co2YieldGPerG;
        decimal doseGPerLiter = requiredPrimerMassG / beerLiters;

        PrimingSugarData data = new(
            request.PrimerType,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(residualCo2.Value, 3),
                "vol",
                residualCo2Formula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(deltaVolumes, 3),
                "vol",
                primingSugarFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(requiredCo2MassG, 2),
                "g",
                primingSugarFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(requiredPrimerMassG, 2),
                "g",
                primingSugarFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(doseGPerLiter, 2),
                "g/L",
                primingSugarFormula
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

    public CalculationResult<SpeiseKraeusenData> CalculateSpeiseOrKraeusen(
        SpeiseKraeusenRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [speiseKraeusenFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.BeerVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.BeerVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"BeerVolumeMl ({request.BeerVolumeMl:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        ValidateCarbonationVolumes(
            request.TargetCo2Volumes,
            nameof(request.TargetCo2Volumes),
            errors
        );

        if (!Enum.IsDefined(request.Mode))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.Mode),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported SpeiseKraeusenMode '{request.Mode}'."
                    ),
                    AllowedValues: allowedSpeiseModeNames
                )
            );
        }

        if (
            request.KraeusenResidualCo2Volumes.HasValue
            && (
                request.KraeusenResidualCo2Volumes.Value < 0m
                || request.KraeusenResidualCo2Volumes.Value > maxCarbonationVolumes
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeCarbonationVolumes,
                    DiagnosticSeverity.Error,
                    nameof(request.KraeusenResidualCo2Volumes),
                    "KraeusenResidualCo2Volumes must be between 0 and 6.0 vol."
                )
            );
        }

        decimal? residualCo2 = ResolveResidualCo2(
            request.MaxFermentationTempC,
            request.ResidualCo2Volumes,
            nameof(request.MaxFermentationTempC),
            nameof(request.ResidualCo2Volumes),
            errors,
            missingInputs,
            formulas,
            assumptions
        );

        GravityPair? fg = ResolveGravityPair(
            request.FinalGravitySg,
            request.FinalGravityBrix,
            nameof(request.FinalGravitySg),
            nameof(request.FinalGravityBrix),
            requireAboveWater: false,
            DiagnosticCodes.MissingFinalGravity,
            "Final Gravity (FinalGravitySg or FinalGravityBrix) of the fermented beer is required for Speise/Kraeusen calculation.",
            "What is the Final Gravity (SG or °Brix) of the beer?",
            errors,
            missingInputs,
            formulas
        );

        GravityPair? additionGravity;
        if (request.Mode == SpeiseKraeusenMode.Speise)
        {
            additionGravity = ResolveGravityPair(
                request.OriginalGravitySg,
                request.OriginalGravityBrix,
                nameof(request.OriginalGravitySg),
                nameof(request.OriginalGravityBrix),
                requireAboveWater: true,
                DiagnosticCodes.MissingOriginalGravity,
                "Original Gravity (OriginalGravitySg or OriginalGravityBrix) of the unfermented Speise wort is required.",
                "What was the Original Gravity (SG or °Brix) of the reserved Speise wort?",
                errors,
                missingInputs,
                formulas
            );
        }
        else
        {
            additionGravity = ResolveGravityPair(
                request.KraeusenCurrentGravitySg,
                request.KraeusenCurrentGravityBrix,
                nameof(request.KraeusenCurrentGravitySg),
                nameof(request.KraeusenCurrentGravityBrix),
                requireAboveWater: true,
                DiagnosticCodes.MissingKraeusenCurrentGravity,
                "Current gravity of the actively fermenting Kraeusen (KraeusenCurrentGravitySg or Brix) is required.",
                "What is the current gravity (SG or °Brix) of the actively fermenting kraeusen wort?",
                errors,
                missingInputs,
                formulas
            );
        }

        if (fg.HasValue && additionGravity.HasValue && additionGravity.Value.Sg <= fg.Value.Sg)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.InsufficientFermentableExtractForSpeise,
                    DiagnosticSeverity.Error,
                    request.Mode == SpeiseKraeusenMode.Speise
                        ? nameof(request.OriginalGravitySg)
                        : nameof(request.KraeusenCurrentGravitySg),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Addition gravity ({additionGravity.Value.Sg:0.00000} SG) must be strictly higher than Final Gravity ({fg.Value.Sg:0.00000} SG) to supply fermentable extract."
                    )
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<SpeiseKraeusenData>(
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
            return BuildResult<SpeiseKraeusenData>(
                CalculationStatus.Unavailable,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal deltaBeerVolumes = request.TargetCo2Volumes - residualCo2!.Value;
        decimal additionResidualCo2 =
            request.Mode == SpeiseKraeusenMode.Speise
                ? 0m
                : (request.KraeusenResidualCo2Volumes ?? residualCo2.Value);

        if (
            request.Mode == SpeiseKraeusenMode.Kraeusen
            && !request.KraeusenResidualCo2Volumes.HasValue
        )
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.KraeusenResidualCo2Volumes),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{additionResidualCo2:0.###} vol (assumed equal to beer residual CO2 at fermentation temperature)"
                    ),
                    AssumptionSource.Derived
                )
            );
        }

        decimal remainingRealExtractPlato =
            0.8192m * (additionGravity!.Value.Plato - fg!.Value.Plato);
        decimal co2YieldGPerLiter =
            10.0m
            * additionGravity.Value.Sg
            * remainingRealExtractPlato
            * ballingCo2GramsPerGramRealExtract;

        if (deltaBeerVolumes <= 0m)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.TargetCo2BelowResidualWarning,
                    DiagnosticSeverity.Warning,
                    nameof(request.TargetCo2Volumes),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"TargetCo2Volumes ({request.TargetCo2Volumes:0.##} vol) does not exceed residual CO2 ({residualCo2.Value:0.###} vol); no Speise/Kraeusen is required (0 ml)."
                    )
                )
            );

            SpeiseKraeusenData zeroData = new(
                request.Mode,
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(residualCo2.Value, 3),
                    "vol",
                    residualCo2Formula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(co2YieldGPerLiter, 2),
                    "g/L",
                    speiseKraeusenFormula
                ),
                CalculatedMetricFactory.Calculated(0.0m, "ml", speiseKraeusenFormula),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(request.BeerVolumeMl, 1),
                    "ml",
                    speiseKraeusenFormula
                )
            );

            return BuildResult(
                CalculationStatus.Success,
                zeroData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal additionCo2SelfDemandGPerLiter =
            (request.TargetCo2Volumes - additionResidualCo2) * co2GramsPerLiterPerVolume;
        decimal netCo2SurplusGPerLiter = co2YieldGPerLiter - additionCo2SelfDemandGPerLiter;

        if (netCo2SurplusGPerLiter <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.InsufficientFermentableExtractForSpeise,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetCo2Volumes),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The {request.Mode} addition yields only {co2YieldGPerLiter:0.##} g CO2/L, which is not enough to carbonate itself to {request.TargetCo2Volumes:0.##} vol ({additionCo2SelfDemandGPerLiter:0.##} g/L required)."
                    ),
                    ClarificationHint: "Use higher-gravity Speise/Kraeusen or switch to dry priming sugar."
                )
            );

            return BuildResult<SpeiseKraeusenData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal requiredAdditionMl =
            (request.BeerVolumeMl * deltaBeerVolumes * co2GramsPerLiterPerVolume)
            / netCo2SurplusGPerLiter;
        decimal totalVolumeMl = request.BeerVolumeMl + requiredAdditionMl;

        SpeiseKraeusenData data = new(
            request.Mode,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(residualCo2.Value, 3),
                "vol",
                residualCo2Formula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(co2YieldGPerLiter, 2),
                "g/L",
                speiseKraeusenFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(requiredAdditionMl, 1),
                "ml",
                speiseKraeusenFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(totalVolumeMl, 1),
                "ml",
                speiseKraeusenFormula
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

    public CalculationResult<ForcedCarbonationPressureData> CalculateForcedCarbonationPressure(
        ForcedCarbonationPressureRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [zahmNagelFormula];
        List<CalculationAssumption> assumptions = [];

        ValidateCarbonationVolumes(
            request.TargetCo2Volumes,
            nameof(request.TargetCo2Volumes),
            errors
        );
        ValidateBeerTemperature(request.BeerTempC, nameof(request.BeerTempC), errors);
        ValidateAltitude(request.AltitudeMeters, errors);

        if (errors.Count > 0)
        {
            return BuildResult<ForcedCarbonationPressureData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal tempF = (request.BeerTempC * 1.8m) + 32.0m;
        decimal v = request.TargetCo2Volumes;

        decimal seaLevelPsi =
            -16.6999m
            - (0.0101059m * tempF)
            + (0.00116512m * tempF * tempF)
            + (0.173354m * tempF * v)
            + (4.24267m * v)
            - (0.0684226m * v * v);

        decimal altitudeOffsetBar = ComputeAltitudeGaugeOffsetBar(
            request.AltitudeMeters,
            assumptions
        );
        decimal seaLevelBar = seaLevelPsi * psiToBar;
        decimal gaugeBar = seaLevelBar + altitudeOffsetBar;
        decimal gaugePsi = gaugeBar / psiToBar;
        decimal gaugeKpa = gaugeBar * barToKpa;

        if (gaugeBar < 0m)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeCalculatedPressure,
                    DiagnosticSeverity.Warning,
                    nameof(request.TargetCo2Volumes),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Equilibrium gauge pressure is negative ({gaugeBar:0.###} bar / {gaugePsi:0.##} psi), meaning {v:0.##} vol CO2 at {request.BeerTempC:0.#} °C is below atmospheric equilibrium."
                    )
                )
            );
        }
        else if (gaugeBar > highPressureWarningBar)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.HighCarbonationPressureWarning,
                    DiagnosticSeverity.Warning,
                    nameof(ForcedCarbonationPressureData.PressureBar),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Required gauge pressure ({gaugeBar:0.###} bar / {gaugePsi:0.##} psi) exceeds {highPressureWarningBar:0.#} bar; verify keg, fermenter, and PRV safety ratings."
                    )
                )
            );
        }

        ForcedCarbonationPressureData data = new(
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(gaugeBar, 3),
                "bar",
                zahmNagelFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(gaugePsi, 2),
                "psi",
                zahmNagelFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(gaugeKpa, 1),
                "kPa",
                zahmNagelFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(altitudeOffsetBar, 4),
                "bar",
                zahmNagelFormula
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

    public CalculationResult<Co2FromPressureData> CalculateCo2VolumesFromPressure(
        Co2FromPressureRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [zahmNagelFormula];
        List<CalculationAssumption> assumptions = [];

        if (!request.PressureBar.HasValue && !request.PressurePsi.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePressure,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.PressureBar),
                    "Provide gauge pressure in PressureBar or PressurePsi.",
                    RecommendedQuestion: "What gauge pressure (in bar or PSI) is set on your regulator or spunding valve?"
                )
            );
        }

        if (!request.BeerTempC.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingBeerTemperature,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.BeerTempC),
                    "BeerTempC (°C) is required to calculate equilibrium dissolved CO2 and is never defaulted silently.",
                    ClarificationHint: "Ask for the beer temperature inside the keg or pressure fermenter in °C.",
                    RecommendedQuestion: "What is the beer temperature (in °C) under pressure?"
                )
            );
        }
        else
        {
            ValidateBeerTemperature(request.BeerTempC.Value, nameof(request.BeerTempC), errors);
        }

        ValidateAltitude(request.AltitudeMeters, errors);

        decimal ambientBar = standardSeaLevelPressureBar;
        if (errors.Count == 0)
        {
            decimal previewOffsetBar = ComputeAltitudeGaugeOffsetBar(request.AltitudeMeters, []);
            ambientBar = standardSeaLevelPressureBar - previewOffsetBar;
        }

        decimal minGaugeBar = -ambientBar;
        decimal minGaugePsi = minGaugeBar / psiToBar;

        if (
            request.PressureBar.HasValue
            && (request.PressureBar.Value <= minGaugeBar || request.PressureBar.Value > 10.0m)
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePressure,
                    DiagnosticSeverity.Error,
                    nameof(request.PressureBar),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"PressureBar ({request.PressureBar.Value:0.###} bar) must be greater than absolute vacuum ({minGaugeBar:0.###} bar) and at most 10 bar."
                    )
                )
            );
        }

        if (
            request.PressurePsi.HasValue
            && (request.PressurePsi.Value <= minGaugePsi || request.PressurePsi.Value > 145.0m)
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePressure,
                    DiagnosticSeverity.Error,
                    nameof(request.PressurePsi),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"PressurePsi ({request.PressurePsi.Value:0.##} psi) must be greater than absolute vacuum ({minGaugePsi:0.##} psi) and at most 145 psi."
                    )
                )
            );
        }

        if (request.PressureBar.HasValue && request.PressurePsi.HasValue)
        {
            decimal fromPsi = request.PressurePsi.Value * psiToBar;
            if (Math.Abs(fromPsi - request.PressureBar.Value) > 0.05m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.ConflictingInputs,
                        DiagnosticSeverity.Error,
                        nameof(request.PressureBar),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"PressureBar ({request.PressureBar.Value:0.###} bar) conflicts with PressurePsi ({request.PressurePsi.Value:0.##} psi ≈ {fromPsi:0.###} bar)."
                        )
                    )
                );
            }
        }

        if (errors.Count > 0)
        {
            return BuildResult<Co2FromPressureData>(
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
            return BuildResult<Co2FromPressureData>(
                CalculationStatus.Unavailable,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal gaugeBar = request.PressureBar ?? (request.PressurePsi!.Value * psiToBar);
        if (gaugeBar < 0m)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeCalculatedPressure,
                    DiagnosticSeverity.Warning,
                    nameof(request.PressureBar),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Sub-atmospheric gauge pressure ({gaugeBar:0.###} bar) was provided; standard regulators and spunding valves operate at >= 0 bar gauge."
                    )
                )
            );
        }

        decimal altitudeOffsetBar = ComputeAltitudeGaugeOffsetBar(
            request.AltitudeMeters,
            assumptions
        );
        decimal effectiveSeaLevelBar = gaugeBar - altitudeOffsetBar;
        decimal effectiveSeaLevelPsi = effectiveSeaLevelBar / psiToBar;

        decimal tempF = (request.BeerTempC!.Value * 1.8m) + 32.0m;
        decimal a = -0.0684226m;
        decimal b = (0.173354m * tempF) + 4.24267m;
        decimal c =
            -16.6999m - (0.0101059m * tempF) + (0.00116512m * tempF * tempF) - effectiveSeaLevelPsi;
        decimal discriminant = (b * b) - (4.0m * a * c);

        if (discriminant < 0m || !DecimalMath.TrySqrt(discriminant, out decimal sqrtDisc))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.FormulaRangeExceeded,
                    DiagnosticSeverity.Error,
                    nameof(request.PressureBar),
                    "Pressure and temperature combination exceeds the valid Zahm & Nagel polynomial inversion domain."
                )
            );

            return BuildResult<Co2FromPressureData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal volumes = (-b + sqrtDisc) / (2.0m * a);
        if (volumes < 0m)
        {
            volumes = 0m;
        }

        decimal gPerLiter = volumes * co2GramsPerLiterPerVolume;

        Co2FromPressureData data = new(
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(volumes, 3),
                "vol",
                zahmNagelFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(gPerLiter, 2),
                "g/L",
                zahmNagelFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(effectiveSeaLevelBar, 3),
                "bar",
                zahmNagelFormula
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

    private static decimal? ResolveResidualCo2(
        decimal? maxFermentationTempC,
        decimal? explicitResidualCo2,
        string tempField,
        string residualField,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> missingInputs,
        List<FormulaMetadata> formulas,
        List<CalculationAssumption> assumptions
    )
    {
        if (!maxFermentationTempC.HasValue && !explicitResidualCo2.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingResidualCo2OrFermentationTemp,
                    DiagnosticSeverity.MissingInput,
                    tempField,
                    "Either MaxFermentationTempC (°C) or explicit ResidualCo2Volumes is required to account for already-dissolved CO2.",
                    ClarificationHint: "Ask for the highest temperature the beer reached after active fermentation (typically 18–22 °C for ales, 10–14 °C for lagers).",
                    RecommendedQuestion: "What was the highest temperature (in °C) the beer reached during/after fermentation?"
                )
            );
            return null;
        }

        if (
            maxFermentationTempC.HasValue
            && (
                maxFermentationTempC.Value < minBeerTempC
                || maxFermentationTempC.Value > maxBeerTempC
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeTemperature,
                    DiagnosticSeverity.Error,
                    tempField,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{tempField} ({maxFermentationTempC.Value:0.##} °C) must be between {minBeerTempC:0} and {maxBeerTempC:0} °C."
                    )
                )
            );
        }

        if (
            explicitResidualCo2.HasValue
            && (explicitResidualCo2.Value < 0m || explicitResidualCo2.Value > maxCarbonationVolumes)
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeCarbonationVolumes,
                    DiagnosticSeverity.Error,
                    residualField,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{residualField} ({explicitResidualCo2.Value:0.###} vol) must be between 0 and {maxCarbonationVolumes:0.#} vol."
                    )
                )
            );
        }

        if (errors.Count > 0)
        {
            return null;
        }

        if (explicitResidualCo2.HasValue)
        {
            assumptions.Add(
                new CalculationAssumption(
                    residualField,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{explicitResidualCo2.Value:0.###} vol (explicit residual CO2)"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
            return explicitResidualCo2.Value;
        }

        decimal tempF = (maxFermentationTempC!.Value * 1.8m) + 32.0m;
        decimal residual = 3.0378m - (0.050062m * tempF) + (0.00026555m * tempF * tempF);
        if (residual < 0m)
        {
            residual = 0m;
        }

        AddFormulaIfMissing(formulas, residualCo2Formula);
        assumptions.Add(
            new CalculationAssumption(
                tempField,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{maxFermentationTempC.Value:0.##} °C -> {residual:0.###} vol residual CO2"
                ),
                AssumptionSource.Derived
            )
        );

        return residual;
    }

    private static decimal ComputeAltitudeGaugeOffsetBar(
        decimal? altitudeMeters,
        List<CalculationAssumption> assumptions
    )
    {
        if (!altitudeMeters.HasValue || altitudeMeters.Value == 0m)
        {
            assumptions.Add(
                new CalculationAssumption(
                    "AmbientPressure",
                    "Sea level (1.01325 bar; AltitudeMeters not specified or 0 m)",
                    altitudeMeters.HasValue
                        ? AssumptionSource.ExplicitInput
                        : AssumptionSource.PolicyDefault
                )
            );
            return 0m;
        }

        decimal baseFactor = 1.0m - (0.0000225577m * altitudeMeters.Value);
        if (baseFactor > 0m && DecimalMath.TryPow(baseFactor, 5.25588d, out decimal pressureRatio))
        {
            decimal ambientBar = standardSeaLevelPressureBar * pressureRatio;
            decimal offsetBar = standardSeaLevelPressureBar - ambientBar;
            assumptions.Add(
                new CalculationAssumption(
                    "AltitudeMeters",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{altitudeMeters.Value:0.#} m (ambient {ambientBar:0.####} bar, gauge offset {offsetBar:+0.####;-0.####;0} bar)"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
            return offsetBar;
        }

        return 0m;
    }

    private static void ValidateCarbonationVolumes(
        decimal volumes,
        string fieldName,
        List<CalculationDiagnostic> errors
    )
    {
        if (volumes < minCarbonationVolumes || volumes > maxCarbonationVolumes)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeCarbonationVolumes,
                    DiagnosticSeverity.Error,
                    fieldName,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{fieldName} ({volumes:0.##} vol) must be between {minCarbonationVolumes:0.#} and {maxCarbonationVolumes:0.#} volumes CO2."
                    ),
                    ClarificationHint: "Typical beer styles range from 1.5 vol (English cask ales) to 4.5 vol (Weizen/Belgian)."
                )
            );
        }
    }

    private static void ValidateBeerTemperature(
        decimal tempC,
        string fieldName,
        List<CalculationDiagnostic> errors
    )
    {
        if (tempC < minBeerTempC || tempC > maxBeerTempC)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeTemperature,
                    DiagnosticSeverity.Error,
                    fieldName,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{fieldName} ({tempC:0.##} °C) must be between {minBeerTempC:0} and {maxBeerTempC:0} °C."
                    )
                )
            );
        }
    }

    private static void ValidateAltitude(
        decimal? altitudeMeters,
        List<CalculationDiagnostic> errors
    )
    {
        if (
            altitudeMeters.HasValue
            && (
                altitudeMeters.Value < minAltitudeMeters || altitudeMeters.Value > maxAltitudeMeters
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.FormulaRangeExceeded,
                    DiagnosticSeverity.Error,
                    nameof(ForcedCarbonationPressureRequest.AltitudeMeters),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"AltitudeMeters ({altitudeMeters.Value:0.#} m) must be between {minAltitudeMeters:0} and {maxAltitudeMeters:0} m."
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
