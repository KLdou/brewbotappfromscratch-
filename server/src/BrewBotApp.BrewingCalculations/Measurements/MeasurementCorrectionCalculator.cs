using System;
using System.Collections.Generic;
using System.Globalization;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Internal;

namespace BrewBotApp.BrewingCalculations.Measurements;

public sealed class MeasurementCorrectionCalculator : IMeasurementCorrectionCalculator
{
    private const decimal minSgAllowed = 0.980m;
    private const decimal maxSgAllowed = 1.250m;
    private const decimal minSgRecommended = 0.990m;
    private const decimal maxSgRecommended = 1.180m;

    private const decimal minExtractAllowed = -5.0m;
    private const decimal maxExtractAllowed = 50.0m;
    private const decimal minExtractRecommended = -2.0m;
    private const decimal maxExtractRecommended = 35.0m;

    private const decimal minSampleTempC = 0m;
    private const decimal maxSampleTempC = 100m;
    private const decimal highSampleTempWarningC = 50m;
    private const decimal maxLyonsRecommendedTempC = 70m;
    private const decimal minCalibrationTempC = 0m;
    private const decimal maxCalibrationTempC = 40m;

    private const decimal maxAbsSgOffset = 0.050m;
    private const decimal maxAbsExtractOffset = 10.0m;

    private const decimal minWcfAllowed = 0.50m;
    private const decimal maxWcfAllowed = 1.50m;
    private const decimal minWcfRecommended = 0.90m;
    private const decimal maxWcfRecommended = 1.15m;

    private const decimal maxOgConsistencyDeltaBrix = 0.25m;

    private static readonly string[] allowedGravityUnitNames = ["Sg", "Brix", "Plato"];
    private static readonly string[] allowedRefractometerUnitNames = ["Brix"];
    private static readonly string[] allowedStageNames = ["BeforeAlcohol", "AlcoholPresent"];
    private static readonly string[] allowedAlcoholModelNames = ["TerrillCubic", "NovotnyLinear"];

    private static readonly FormulaMetadata hydrometerLyonsFormula = new(
        "hydrometer_temp_lyons",
        "1.0.0",
        "Christopher Lyons (1995), Hydrometer Temperature Correction",
        "Hydrometer specific gravity temperature compensation"
    );

    private static readonly FormulaMetadata refractometerWcfFormula = new(
        "refractometer_wcf",
        "1.0.0",
        "Sean Terrill (2011), Wort Correction Factor",
        "Pre-fermentation refractometer wort correction"
    );

    private static readonly FormulaMetadata terrillCubicFormula = new(
        "refractometer_terrill_cubic",
        "1.0.0",
        "Sean Terrill (2011), Refractometer FG Cubic Equation",
        "Post-fermentation refractometer correction in presence of alcohol"
    );

    private static readonly FormulaMetadata novotnyLinearFormula = new(
        "refractometer_novotny_linear",
        "1.0.0",
        "Petr Novotny (2017), Linear Refractometer Alcohol Correction",
        "Active and post-fermentation refractometer correction in presence of alcohol"
    );

    public CalculationResult<GravityConversionData> ConvertGravity(GravityConversionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [];
        List<CalculationAssumption> assumptions = [];

        if (!Enum.IsDefined(request.SourceUnit))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.SourceUnit),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported gravity unit '{request.SourceUnit}'."
                    ),
                    ClarificationHint: "Specify the gravity measurement unit as Sg, Brix, or Plato.",
                    AllowedValues: allowedGravityUnitNames,
                    RecommendedQuestion: "In what unit was the gravity measured (SG, °Brix, or °Plato)?"
                )
            );

            return BuildResult<GravityConversionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        ValidateGravityValue(
            request.Value,
            request.SourceUnit,
            nameof(request.Value),
            errors,
            warnings
        );

        if (errors.Count > 0)
        {
            return BuildResult<GravityConversionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal sgRaw;
        decimal brixRaw;
        decimal platoRaw;
        FormulaMetadata? sgFormula = null;
        FormulaMetadata? brixFormula = null;
        FormulaMetadata? platoFormula = null;

        switch (request.SourceUnit)
        {
            case GravityUnit.Sg:
                sgRaw = request.Value;
                brixRaw = GravityMath.SgToBrix(sgRaw);
                platoRaw = GravityMath.SgToPlato(sgRaw);
                brixFormula = GravityMath.SgToBrixFormula;
                platoFormula = GravityMath.SgToPlatoFormula;
                formulas.Add(GravityMath.SgToBrixFormula);
                formulas.Add(GravityMath.SgToPlatoFormula);
                break;

            case GravityUnit.Brix:
                brixRaw = request.Value;
                sgRaw = GravityMath.ExtractToSg(brixRaw);
                platoRaw = GravityMath.SgToPlato(sgRaw);
                sgFormula = GravityMath.BrixToSgFormula;
                platoFormula = GravityMath.SgToPlatoFormula;
                formulas.Add(GravityMath.BrixToSgFormula);
                formulas.Add(GravityMath.SgToPlatoFormula);
                assumptions.Add(
                    new CalculationAssumption(
                        "BrixScaleAssumedSucroseOrWcfCorrected",
                        "Input °Brix treated as true sucrose/WCF-corrected wort extract without alcohol.",
                        AssumptionSource.ExplicitInput
                    )
                );
                break;

            default:
                platoRaw = request.Value;
                sgRaw = GravityMath.ExtractToSg(platoRaw);
                brixRaw = GravityMath.SgToBrix(sgRaw);
                sgFormula = GravityMath.PlatoToSgFormula;
                brixFormula = GravityMath.SgToBrixFormula;
                formulas.Add(GravityMath.PlatoToSgFormula);
                formulas.Add(GravityMath.SgToBrixFormula);
                break;
        }

        GravityConversionData data = new(
            request.Value,
            request.SourceUnit,
            CalculatedMetricFactory.Calculated(DecimalMath.Round(sgRaw, 5), "SG", sgFormula),
            CalculatedMetricFactory.Calculated(DecimalMath.Round(brixRaw, 3), "°Brix", brixFormula),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(platoRaw, 3),
                "°Plato",
                platoFormula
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

    public CalculationResult<HydrometerCorrectionData> CorrectHydrometerReading(
        HydrometerCorrectionRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [];
        List<CalculationAssumption> assumptions = [];

        if (!Enum.IsDefined(request.RawUnit))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.RawUnit),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported hydrometer unit '{request.RawUnit}'."
                    ),
                    ClarificationHint: "Hydrometer scale must be Sg, Brix, or Plato.",
                    AllowedValues: allowedGravityUnitNames,
                    RecommendedQuestion: "Which scale is printed on your hydrometer (SG, °Brix, or °Plato)?"
                )
            );
        }
        else
        {
            ValidateGravityValue(
                request.RawValue,
                request.RawUnit,
                nameof(request.RawValue),
                errors,
                warnings
            );
        }

        if (!request.SampleTempC.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingSampleTemperature,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.SampleTempC),
                    "Sample temperature in °C is required for hydrometer temperature correction.",
                    ClarificationHint: "Provide the wort or beer sample temperature at the moment of reading in °C.",
                    RecommendedQuestion: "What was the sample temperature in °C when you took the hydrometer reading?"
                )
            );
        }
        else if (
            request.SampleTempC.Value < minSampleTempC
            || request.SampleTempC.Value > maxSampleTempC
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeTemperature,
                    DiagnosticSeverity.Error,
                    nameof(request.SampleTempC),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Sample temperature {request.SampleTempC.Value:0.##} °C is outside the allowed liquid range ({minSampleTempC:0}–{maxSampleTempC:0} °C)."
                    ),
                    ClarificationHint: "Verify the sample temperature in °C (must be between 0 and 100 °C).",
                    RecommendedQuestion: "Could you double-check the sample temperature in °C?"
                )
            );
        }
        else
        {
            if (request.SampleTempC.Value > highSampleTempWarningC)
            {
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.HighSampleTemperatureWarning,
                        DiagnosticSeverity.Warning,
                        nameof(request.SampleTempC),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Sample temperature {request.SampleTempC.Value:0.##} °C exceeds {highSampleTempWarningC:0} °C; hydrometer corrections become less accurate at elevated temperatures."
                        ),
                        ClarificationHint: "For best precision, cool samples below 30 °C before measuring."
                    )
                );
            }

            if (request.SampleTempC.Value > maxLyonsRecommendedTempC)
            {
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.FormulaRangeExceeded,
                        DiagnosticSeverity.Warning,
                        nameof(request.SampleTempC),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Sample temperature {request.SampleTempC.Value:0.##} °C exceeds the recommended Lyons formula ceiling of {maxLyonsRecommendedTempC:0} °C."
                        )
                    )
                );
            }
        }

        if (!request.CalibrationTempC.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingCalibrationTemperature,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.CalibrationTempC),
                    "Hydrometer calibration temperature in °C is required (never assumed silently).",
                    ClarificationHint: "Check the temperature printed on the hydrometer scale (commonly 20 °C or 15.6 °C / 60 °F).",
                    RecommendedQuestion: "What calibration temperature (in °C) is printed on your hydrometer (for example, 20 °C or 15.6 °C)?"
                )
            );
        }
        else if (
            request.CalibrationTempC.Value < minCalibrationTempC
            || request.CalibrationTempC.Value > maxCalibrationTempC
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeTemperature,
                    DiagnosticSeverity.Error,
                    nameof(request.CalibrationTempC),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Calibration temperature {request.CalibrationTempC.Value:0.##} °C is outside the allowed range ({minCalibrationTempC:0}–{maxCalibrationTempC:0} °C)."
                    ),
                    ClarificationHint: "Provide the hydrometer calibration temperature in °C (typically 15–20 °C).",
                    RecommendedQuestion: "What calibration temperature in °C is marked on the hydrometer?"
                )
            );
        }

        ValidateHydrometerOffset(
            request.CalibrationOffset,
            request.CalibrationOffsetUnit,
            errors,
            missingInputs
        );

        if (errors.Count > 0)
        {
            return BuildResult<HydrometerCorrectionData>(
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
            HydrometerCorrectionData unavailableData = new(
                request.RawValue,
                request.RawUnit,
                CalculatedMetricFactory.Unavailable<decimal>(
                    "SG",
                    "Missing required hydrometer correction inputs."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "°Brix",
                    "Missing required hydrometer correction inputs."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "°Plato",
                    "Missing required hydrometer correction inputs."
                ),
                CalculatedMetricFactory.Unavailable<decimal>("SG", "Missing temperature inputs."),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "SG",
                    "Missing required hydrometer correction inputs."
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

        decimal rawSg = request.RawUnit switch
        {
            GravityUnit.Sg => request.RawValue,
            GravityUnit.Brix => GravityMath.ExtractToSg(request.RawValue),
            _ => GravityMath.ExtractToSg(request.RawValue),
        };

        if (request.RawUnit == GravityUnit.Brix)
        {
            formulas.Add(GravityMath.BrixToSgFormula);
        }
        else if (request.RawUnit == GravityUnit.Plato)
        {
            formulas.Add(GravityMath.PlatoToSgFormula);
        }

        decimal sampleTempF = CelsiusToFahrenheit(request.SampleTempC!.Value);
        decimal calibrationTempF = CelsiusToFahrenheit(request.CalibrationTempC!.Value);

        decimal tempCorrectedSg =
            rawSg * (LyonsDensityFactor(sampleTempF) / LyonsDensityFactor(calibrationTempF));
        decimal tempCorrectionDeltaSg = tempCorrectedSg - rawSg;

        formulas.Add(hydrometerLyonsFormula);
        formulas.Add(GravityMath.SgToBrixFormula);
        formulas.Add(GravityMath.SgToPlatoFormula);

        assumptions.Add(
            new CalculationAssumption(
                nameof(request.CalibrationTempC),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{request.CalibrationTempC.Value:0.##} °C"
                ),
                AssumptionSource.ExplicitInput
            )
        );

        decimal finalSg;
        CalculatedMetric<decimal> offsetMetric;

        if (request.CalibrationOffset.HasValue)
        {
            GravityUnit offsetUnit = request.CalibrationOffsetUnit!.Value;
            finalSg = offsetUnit switch
            {
                GravityUnit.Sg => tempCorrectedSg + request.CalibrationOffset.Value,
                GravityUnit.Brix => GravityMath.ExtractToSg(
                    GravityMath.SgToBrix(tempCorrectedSg) + request.CalibrationOffset.Value
                ),
                _ => GravityMath.ExtractToSg(
                    GravityMath.SgToPlato(tempCorrectedSg) + request.CalibrationOffset.Value
                ),
            };

            decimal offsetDeltaSg = finalSg - tempCorrectedSg;
            offsetMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(offsetDeltaSg, 5),
                "SG"
            );

            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.CalibrationOffset),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{request.CalibrationOffset.Value:+0.#####;-0.#####;0} {offsetUnit}"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else
        {
            finalSg = tempCorrectedSg;
            offsetMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "SG",
                "Calibration offset was not provided; only temperature correction was applied."
            );

            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.CalibrationOffset),
                    "Not provided; no calibration offset applied.",
                    AssumptionSource.Unknown
                )
            );
        }

        if (finalSg < minSgAllowed || finalSg > maxSgAllowed)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeGravity,
                    DiagnosticSeverity.Error,
                    nameof(request.RawValue),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Corrected specific gravity {finalSg:0.00000} SG is outside the valid range ({minSgAllowed:0.000}–{maxSgAllowed:0.000} SG)."
                    ),
                    ClarificationHint: "Verify the raw hydrometer reading, temperature, and calibration offset sign."
                )
            );

            return BuildResult<HydrometerCorrectionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal finalBrix = GravityMath.SgToBrix(finalSg);
        decimal finalPlato = GravityMath.SgToPlato(finalSg);

        HydrometerCorrectionData data = new(
            request.RawValue,
            request.RawUnit,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(finalSg, 5),
                "SG",
                hydrometerLyonsFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(finalBrix, 3),
                "°Brix",
                GravityMath.SgToBrixFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(finalPlato, 3),
                "°Plato",
                GravityMath.SgToPlatoFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(tempCorrectionDeltaSg, 5),
                "SG",
                hydrometerLyonsFormula
            ),
            offsetMetric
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

    public CalculationResult<RefractometerCorrectionData> CorrectRefractometerReading(
        RefractometerCorrectionRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [];
        List<CalculationAssumption> assumptions = [];

        if (!Enum.IsDefined(request.Stage))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.Stage),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported fermentation stage '{request.Stage}'."
                    ),
                    ClarificationHint: "Specify whether the measurement was taken before alcohol formed (BeforeAlcohol) or during/after fermentation (AlcoholPresent).",
                    AllowedValues: allowedStageNames,
                    RecommendedQuestion: "Was this refractometer reading taken before fermentation started, or is alcohol already present?"
                )
            );
        }

        if (!Enum.IsDefined(request.AlcoholModel))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.AlcoholModel),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported refractometer alcohol model '{request.AlcoholModel}'."
                    ),
                    ClarificationHint: "Choose TerrillCubic (default for finished/near-finished beer) or NovotnyLinear (all fermentation stages).",
                    AllowedValues: allowedAlcoholModelNames
                )
            );
        }

        if (request.RawUnit != GravityUnit.Brix)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.RawUnit),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Refractometer correction requires raw readings in °Brix, but '{request.RawUnit}' was provided."
                    ),
                    ClarificationHint: "Pass the direct refractometer reading in °Brix (do not convert to SG on the instrument's dual scale first).",
                    AllowedValues: allowedRefractometerUnitNames,
                    RecommendedQuestion: "What is the raw °Brix reading shown on the refractometer?"
                )
            );
        }
        else
        {
            if (request.RawValue < -2.0m || request.RawValue > maxExtractAllowed)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangeGravity,
                        DiagnosticSeverity.Error,
                        nameof(request.RawValue),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Raw refractometer reading {request.RawValue:0.###} °Brix is outside the allowed range (-2.0–{maxExtractAllowed:0.#} °Brix)."
                        ),
                        ClarificationHint: "Verify the raw °Brix value read from the refractometer."
                    )
                );
            }
            else if (request.RawValue > maxExtractRecommended)
            {
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.FormulaRangeExceeded,
                        DiagnosticSeverity.Warning,
                        nameof(request.RawValue),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Raw refractometer reading {request.RawValue:0.###} °Brix exceeds the typical brewing correlation range ({maxExtractRecommended:0.#} °Brix)."
                        )
                    )
                );
            }
        }

        ValidateRefractometerOffset(
            request.CalibrationOffset,
            request.CalibrationOffsetUnit,
            errors,
            missingInputs
        );

        if (!request.WortCorrectionFactor.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingWortCorrectionFactor,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.WortCorrectionFactor),
                    "Wort Correction Factor (WCF) is required for refractometer correction and is never defaulted silently.",
                    ClarificationHint: "Provide your refractometer's calibrated WCF (typically between 1.00 and 1.06; 1.00 if the user explicitly wants pure sucrose / no wort factor).",
                    RecommendedQuestion: "What is your refractometer's Wort Correction Factor (WCF), or should we use 1.04 as an explicit estimate?"
                )
            );
        }
        else if (
            request.WortCorrectionFactor.Value < minWcfAllowed
            || request.WortCorrectionFactor.Value > maxWcfAllowed
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeGravity,
                    DiagnosticSeverity.Error,
                    nameof(request.WortCorrectionFactor),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Wort Correction Factor {request.WortCorrectionFactor.Value:0.####} is outside the allowed range ({minWcfAllowed:0.00}–{maxWcfAllowed:0.00})."
                    ),
                    ClarificationHint: "Typical refractometer WCF values are between 0.90 and 1.15 (most commonly around 1.02–1.06).",
                    RecommendedQuestion: "Could you verify your refractometer's Wort Correction Factor (normally around 1.00–1.06)?"
                )
            );
        }
        else if (
            request.WortCorrectionFactor.Value < minWcfRecommended
            || request.WortCorrectionFactor.Value > maxWcfRecommended
        )
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.FormulaRangeExceeded,
                    DiagnosticSeverity.Warning,
                    nameof(request.WortCorrectionFactor),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Wort Correction Factor {request.WortCorrectionFactor.Value:0.####} is outside the typical brewing range ({minWcfRecommended:0.00}–{maxWcfRecommended:0.00})."
                    )
                )
            );
        }

        if (request.Stage == FermentationStage.AlcoholPresent)
        {
            ValidateOriginalExtractForAlcoholRefractometer(request, errors, missingInputs);
        }

        if (errors.Count > 0)
        {
            return BuildResult<RefractometerCorrectionData>(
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
            string reason =
                request.Stage == FermentationStage.AlcoholPresent
                    ? "Cannot determine true gravity with alcohol present without both WCF and original gravity/extract; raw °Brix is not valid as final gravity."
                    : "Missing required refractometer calibration inputs.";

            RefractometerCorrectionData unavailableData = new(
                request.RawValue,
                request.RawUnit,
                request.Stage,
                CalculatedMetricFactory.Unavailable<decimal>("SG", reason),
                CalculatedMetricFactory.Unavailable<decimal>("°Brix", reason),
                CalculatedMetricFactory.Unavailable<decimal>("°Plato", reason),
                CalculatedMetricFactory.Unavailable<decimal>("°Plato", reason),
                CalculatedMetricFactory.Unavailable<decimal>("%", reason)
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

        decimal wcf = request.WortCorrectionFactor!.Value;
        decimal offsetBrix = request.CalibrationOffset ?? 0m;

        assumptions.Add(
            new CalculationAssumption(
                nameof(request.WortCorrectionFactor),
                string.Create(CultureInfo.InvariantCulture, $"{wcf:0.####}"),
                AssumptionSource.ExplicitInput
            )
        );

        if (request.CalibrationOffset.HasValue)
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.CalibrationOffset),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{offsetBrix:+0.###;-0.###;0} °Brix"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.CalibrationOffset),
                    "Not provided; no zero-point offset applied.",
                    AssumptionSource.Unknown
                )
            );
        }

        decimal correctedWortBrix = (request.RawValue + offsetBrix) / wcf;
        formulas.Add(refractometerWcfFormula);

        if (request.Stage == FermentationStage.BeforeAlcohol)
        {
            decimal sgRaw = GravityMath.ExtractToSg(correctedWortBrix);
            decimal platoRaw = GravityMath.SgToPlato(sgRaw);

            formulas.Add(GravityMath.BrixToSgFormula);
            formulas.Add(GravityMath.SgToPlatoFormula);

            RefractometerCorrectionData preFermentData = new(
                request.RawValue,
                request.RawUnit,
                request.Stage,
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(sgRaw, 5),
                    "SG",
                    GravityMath.BrixToSgFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(correctedWortBrix, 3),
                    "°Brix",
                    refractometerWcfFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(platoRaw, 3),
                    "°Plato",
                    GravityMath.SgToPlatoFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(platoRaw, 3),
                    "°Plato",
                    GravityMath.SgToPlatoFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "%",
                    "Not applicable before alcohol is present."
                )
            );

            return BuildResult(
                CalculationStatus.Success,
                preFermentData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal originalBrix;
        decimal originalSg;

        if (request.OriginalExtractBrix.HasValue)
        {
            originalBrix = request.OriginalExtractBrix.Value;
            originalSg = GravityMath.ExtractToSg(originalBrix);
            formulas.Add(GravityMath.BrixToSgFormula);
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.OriginalExtractBrix),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{originalBrix:0.###} °Brix (WCF-corrected OG)"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
        }
        else
        {
            originalSg = request.OriginalGravitySg!.Value;
            originalBrix = GravityMath.SgToBrix(originalSg);
            formulas.Add(GravityMath.SgToBrixFormula);
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.OriginalGravitySg),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{originalSg:0.00000} SG (derived OB = {originalBrix:0.###} °Brix)"
                    ),
                    AssumptionSource.Derived
                )
            );
        }

        if (correctedWortBrix > originalBrix + 0.05m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.FinalGravityExceedsOriginalGravity,
                    DiagnosticSeverity.Error,
                    nameof(request.RawValue),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Current WCF-corrected reading ({correctedWortBrix:0.###} °Brix) exceeds original wort extract ({originalBrix:0.###} °Brix)."
                    ),
                    ClarificationHint: "Check that OriginalExtractBrix / OriginalGravitySg is the true starting gravity and that WCF was not applied twice.",
                    RecommendedQuestion: "Could you verify both the original gravity and the current raw °Brix reading?"
                )
            );

            return BuildResult<RefractometerCorrectionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal fgSg;
        FormulaMetadata alcoholFormula;

        if (request.AlcoholModel == RefractometerAlcoholModel.TerrillCubic)
        {
            alcoholFormula = terrillCubicFormula;
            decimal ob2 = originalBrix * originalBrix;
            decimal ob3 = ob2 * originalBrix;
            decimal fb2 = correctedWortBrix * correctedWortBrix;
            decimal fb3 = fb2 * correctedWortBrix;

            fgSg =
                1.0m
                - (0.0044993m * originalBrix)
                + (0.011774m * correctedWortBrix)
                + (0.00027581m * ob2)
                - (0.0012717m * fb2)
                - (0.0000072800m * ob3)
                + (0.000063293m * fb3);

            if (fgSg > 1.014m || (originalBrix > 0m && correctedWortBrix > 0.70m * originalBrix))
            {
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.RefractometerEarlyFermentationAccuracyWarning,
                        DiagnosticSeverity.Warning,
                        nameof(request.AlcoholModel),
                        "Terrill cubic equation is most accurate near or at terminal gravity (FG <= 1.014). Consider NovotnyLinear for early/active fermentation or high-FG beers.",
                        ClarificationHint: "Switch AlcoholModel to NovotnyLinear if fermentation is still active or FG is expected above 1.014.",
                        AllowedValues: allowedAlcoholModelNames
                    )
                );
            }
        }
        else
        {
            alcoholFormula = novotnyLinearFormula;
            fgSg = 1.0m - (0.002349m * originalBrix) + (0.006276m * correctedWortBrix);
        }

        if (fgSg < minSgAllowed || fgSg > maxSgAllowed)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.FormulaRangeExceeded,
                    DiagnosticSeverity.Error,
                    nameof(request.RawValue),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Calculated apparent specific gravity {fgSg:0.00000} SG is outside the physically valid range ({minSgAllowed:0.000}–{maxSgAllowed:0.000} SG)."
                    ),
                    ClarificationHint: "Verify original gravity, raw °Brix reading, and WCF."
                )
            );

            return BuildResult<RefractometerCorrectionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal apparentBrix = GravityMath.SgToBrix(fgSg);
        decimal apparentPlato = GravityMath.SgToPlato(fgSg);
        decimal originalPlato = GravityMath.SgToPlato(originalSg);
        decimal realExtractPlato = GravityMath.CalculateRealExtractPlato(
            originalPlato,
            apparentPlato
        );
        decimal abwPercent = GravityMath.CalculateAbwPercent(originalPlato, realExtractPlato);
        decimal abvPercent =
            abwPercent < 0m ? 0m : GravityMath.CalculateAbvPercent(abwPercent, fgSg);

        formulas.Add(alcoholFormula);
        if (!formulas.Contains(GravityMath.SgToBrixFormula))
        {
            formulas.Add(GravityMath.SgToBrixFormula);
        }

        formulas.Add(GravityMath.SgToPlatoFormula);
        formulas.Add(GravityMath.BallingAbvFormula);

        RefractometerCorrectionData alcoholData = new(
            request.RawValue,
            request.RawUnit,
            request.Stage,
            CalculatedMetricFactory.Calculated(DecimalMath.Round(fgSg, 5), "SG", alcoholFormula),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(apparentBrix, 3),
                "°Brix",
                GravityMath.SgToBrixFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(apparentPlato, 3),
                "°Plato",
                GravityMath.SgToPlatoFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(realExtractPlato, 3),
                "°Plato",
                GravityMath.BallingAbvFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(abvPercent, 2),
                "%",
                GravityMath.BallingAbvFormula
            )
        );

        return BuildResult(
            CalculationStatus.Success,
            alcoholData,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    private static void ValidateGravityValue(
        decimal value,
        GravityUnit unit,
        string fieldName,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> warnings
    )
    {
        if (unit == GravityUnit.Sg)
        {
            if (value < minSgAllowed || value > maxSgAllowed)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangeGravity,
                        DiagnosticSeverity.Error,
                        fieldName,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Specific gravity {value:0.#####} SG is outside the allowed range ({minSgAllowed:0.000}–{maxSgAllowed:0.000} SG)."
                        ),
                        ClarificationHint: "Provide Specific Gravity as a decimal around 1.000–1.180 (for example 1.050, not 1050).",
                        RecommendedQuestion: "Could you confirm the Specific Gravity value (e.g., 1.050)?"
                    )
                );
            }
            else if (value < minSgRecommended || value > maxSgRecommended)
            {
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.FormulaRangeExceeded,
                        DiagnosticSeverity.Warning,
                        fieldName,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Specific gravity {value:0.#####} SG is outside the standard brewing polynomial range ({minSgRecommended:0.000}–{maxSgRecommended:0.000} SG)."
                        )
                    )
                );
            }
        }
        else
        {
            string unitLabel = unit == GravityUnit.Brix ? "°Brix" : "°Plato";

            if (value < minExtractAllowed || value > maxExtractAllowed)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangeGravity,
                        DiagnosticSeverity.Error,
                        fieldName,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Extract reading {value:0.###} {unitLabel} is outside the allowed range ({minExtractAllowed:0.#}–{maxExtractAllowed:0.#} {unitLabel})."
                        ),
                        ClarificationHint: string.Create(
                            CultureInfo.InvariantCulture,
                            $"Provide the extract reading in {unitLabel} between {minExtractAllowed:0.#} and {maxExtractAllowed:0.#}."
                        ),
                        RecommendedQuestion: string.Create(
                            CultureInfo.InvariantCulture,
                            $"Could you double-check the {unitLabel} value?"
                        )
                    )
                );
            }
            else if (value < minExtractRecommended || value > maxExtractRecommended)
            {
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.FormulaRangeExceeded,
                        DiagnosticSeverity.Warning,
                        fieldName,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Extract reading {value:0.###} {unitLabel} is outside the standard brewing correlation range ({minExtractRecommended:0.#}–{maxExtractRecommended:0.#} {unitLabel})."
                        )
                    )
                );
            }
        }
    }

    private static void ValidateHydrometerOffset(
        decimal? offset,
        GravityUnit? offsetUnit,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> missingInputs
    )
    {
        if (!offset.HasValue)
        {
            if (offsetUnit.HasValue && !Enum.IsDefined(offsetUnit.Value))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.IncompatibleUnit,
                        DiagnosticSeverity.Error,
                        nameof(HydrometerCorrectionRequest.CalibrationOffsetUnit),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Unsupported calibration offset unit '{offsetUnit.Value}'."
                        ),
                        AllowedValues: allowedGravityUnitNames
                    )
                );
            }

            return;
        }

        if (!offsetUnit.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingOffsetUnit,
                    DiagnosticSeverity.MissingInput,
                    nameof(HydrometerCorrectionRequest.CalibrationOffsetUnit),
                    "Calibration offset value was provided without specifying its unit.",
                    ClarificationHint: "Specify whether the calibration offset is in Sg, Brix, or Plato.",
                    AllowedValues: allowedGravityUnitNames,
                    RecommendedQuestion: "What unit is your hydrometer calibration offset measured in (SG, °Brix, or °Plato)?"
                )
            );
            return;
        }

        if (!Enum.IsDefined(offsetUnit.Value))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(HydrometerCorrectionRequest.CalibrationOffsetUnit),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported calibration offset unit '{offsetUnit.Value}'."
                    ),
                    AllowedValues: allowedGravityUnitNames
                )
            );
            return;
        }

        decimal maxAbs = offsetUnit.Value == GravityUnit.Sg ? maxAbsSgOffset : maxAbsExtractOffset;
        if (Math.Abs(offset.Value) > maxAbs)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeGravity,
                    DiagnosticSeverity.Error,
                    nameof(HydrometerCorrectionRequest.CalibrationOffset),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Calibration offset {offset.Value:0.#####} {offsetUnit.Value} exceeds the reasonable magnitude limit (+/-{maxAbs:0.###})."
                    ),
                    ClarificationHint: "Verify the calibration offset value and unit."
                )
            );
        }
    }

    private static void ValidateRefractometerOffset(
        decimal? offset,
        GravityUnit? offsetUnit,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> missingInputs
    )
    {
        if (!offset.HasValue)
        {
            if (offsetUnit.HasValue && offsetUnit.Value != GravityUnit.Brix)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.IncompatibleUnit,
                        DiagnosticSeverity.Error,
                        nameof(RefractometerCorrectionRequest.CalibrationOffsetUnit),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Refractometer calibration offset must be in °Brix, not '{offsetUnit.Value}'."
                        ),
                        AllowedValues: allowedRefractometerUnitNames
                    )
                );
            }

            return;
        }

        if (!offsetUnit.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingOffsetUnit,
                    DiagnosticSeverity.MissingInput,
                    nameof(RefractometerCorrectionRequest.CalibrationOffsetUnit),
                    "Refractometer calibration offset was provided without specifying its unit.",
                    ClarificationHint: "Refractometer calibration offset must explicitly specify GravityUnit.Brix.",
                    AllowedValues: allowedRefractometerUnitNames,
                    RecommendedQuestion: "Is your refractometer calibration offset measured in °Brix?"
                )
            );
            return;
        }

        if (offsetUnit.Value != GravityUnit.Brix)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(RefractometerCorrectionRequest.CalibrationOffsetUnit),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Refractometer calibration offset must be in °Brix, but '{offsetUnit.Value}' was provided."
                    ),
                    ClarificationHint: "Convert or provide the refractometer zero-point offset in °Brix.",
                    AllowedValues: allowedRefractometerUnitNames,
                    RecommendedQuestion: "What is the refractometer zero-point offset in °Brix?"
                )
            );
            return;
        }

        if (Math.Abs(offset.Value) > maxAbsExtractOffset)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeGravity,
                    DiagnosticSeverity.Error,
                    nameof(RefractometerCorrectionRequest.CalibrationOffset),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Refractometer calibration offset {offset.Value:0.###} °Brix exceeds the reasonable limit (+/-{maxAbsExtractOffset:0.#} °Brix)."
                    )
                )
            );
        }
    }

    private static void ValidateOriginalExtractForAlcoholRefractometer(
        RefractometerCorrectionRequest request,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> missingInputs
    )
    {
        if (!request.OriginalExtractBrix.HasValue && !request.OriginalGravitySg.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingOriginalExtractForAlcoholRefractometer,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.OriginalExtractBrix),
                    "Original wort extract (OriginalExtractBrix or OriginalGravitySg) is mandatory when alcohol is present; raw refractometer °Brix cannot be used as final gravity.",
                    ClarificationHint: "Ask the user for the batch's Original Gravity (SG) or WCF-corrected Original Extract (°Brix) before pitching yeast.",
                    RecommendedQuestion: "What was the Original Gravity (SG or °Brix) of this wort before fermentation started?"
                )
            );
            return;
        }

        bool validBrix = false;
        bool validSg = false;

        if (request.OriginalExtractBrix.HasValue)
        {
            if (
                request.OriginalExtractBrix.Value <= 0m
                || request.OriginalExtractBrix.Value > maxExtractAllowed
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangeGravity,
                        DiagnosticSeverity.Error,
                        nameof(request.OriginalExtractBrix),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Original extract {request.OriginalExtractBrix.Value:0.###} °Brix must be greater than 0 and at most {maxExtractAllowed:0.#} °Brix."
                        )
                    )
                );
            }
            else
            {
                validBrix = true;
            }
        }

        if (request.OriginalGravitySg.HasValue)
        {
            if (
                request.OriginalGravitySg.Value <= 1.000m
                || request.OriginalGravitySg.Value > maxSgAllowed
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangeGravity,
                        DiagnosticSeverity.Error,
                        nameof(request.OriginalGravitySg),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Original specific gravity {request.OriginalGravitySg.Value:0.#####} SG must be greater than 1.000 and at most {maxSgAllowed:0.000} SG."
                        )
                    )
                );
            }
            else
            {
                validSg = true;
            }
        }

        if (validBrix && validSg)
        {
            decimal derivedBrixFromSg = GravityMath.SgToBrix(request.OriginalGravitySg!.Value);
            decimal delta = Math.Abs(request.OriginalExtractBrix!.Value - derivedBrixFromSg);
            if (delta > maxOgConsistencyDeltaBrix)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.ConflictingInputs,
                        DiagnosticSeverity.Error,
                        nameof(request.OriginalExtractBrix),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"OriginalExtractBrix ({request.OriginalExtractBrix.Value:0.###} °Brix) conflicts with OriginalGravitySg ({request.OriginalGravitySg.Value:0.00000} SG ≈ {derivedBrixFromSg:0.###} °Brix; difference {delta:0.###} °Brix exceeds {maxOgConsistencyDeltaBrix:0.##} °Brix)."
                        ),
                        ClarificationHint: "Provide only one authoritative starting gravity (either OriginalExtractBrix or OriginalGravitySg) or reconcile the discrepancy.",
                        RecommendedQuestion: "Your starting °Brix and starting SG do not match—which one was directly measured?"
                    )
                );
            }
        }
    }

    private static decimal CelsiusToFahrenheit(decimal celsius)
    {
        return (celsius * 1.8m) + 32m;
    }

    private static decimal LyonsDensityFactor(decimal tempF)
    {
        decimal t2 = tempF * tempF;
        decimal t3 = t2 * tempF;
        return 1.00130346m
            - (0.000134722124m * tempF)
            + (0.00000204052596m * t2)
            - (0.00000000232820948m * t3);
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
