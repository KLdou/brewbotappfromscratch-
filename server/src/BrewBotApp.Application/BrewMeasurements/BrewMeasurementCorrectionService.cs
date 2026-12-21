using System.Globalization;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Units;

namespace BrewBotApp.Application.BrewMeasurements;

public sealed class BrewMeasurementCorrectionService(
    IMeasurementCorrectionCalculator measurementCalculator,
    IUnitConversionCalculator unitConverter
) : IBrewMeasurementCorrectionService
{
    public const string UnavailablePolicyFormulaKey = "measurement_correction_unavailable";
    public const string UnavailablePolicyFormulaVersion = "1.0.0";

    private const string hydrometerFormulaKey = "hydrometer_temp_lyons";
    private const string refractometerWcfFormulaKey = "refractometer_wcf";
    private const string refractometerTerrillFormulaKey = "refractometer_terrill_cubic";
    private const string volumeFormulaKey = "unit_conversion_volume";
    private const string defaultFormulaVersion = "1.0.0";

    private readonly IMeasurementCorrectionCalculator measurementCalculator =
        measurementCalculator ?? throw new ArgumentNullException(nameof(measurementCalculator));
    private readonly IUnitConversionCalculator unitConverter =
        unitConverter ?? throw new ArgumentNullException(nameof(unitConverter));

    public BrewMeasurementCorrectionOutcome ComputeCorrection(
        BrewMeasurementCorrectionInput target,
        BrewMeasurementCorrectionInput? selectedOg = null
    )
    {
        ArgumentNullException.ThrowIfNull(target);

        if (string.Equals(target.Kind, "Density", StringComparison.Ordinal))
        {
            if (string.Equals(target.Method, "Hydrometer", StringComparison.Ordinal))
            {
                return this.ComputeHydrometerCorrection(target);
            }

            if (string.Equals(target.Method, "Refractometer", StringComparison.Ordinal))
            {
                return this.ComputeRefractometerCorrection(target, selectedOg);
            }
        }

        if (string.Equals(target.Kind, "Volume", StringComparison.Ordinal))
        {
            return this.ComputeVolumeCorrection(target);
        }

        return Unavailable(
            target.RevisionId,
            UnavailablePolicyFormulaKey,
            UnavailablePolicyFormulaVersion,
            "UnsupportedMeasurementCorrection"
        );
    }

    private BrewMeasurementCorrectionOutcome ComputeHydrometerCorrection(
        BrewMeasurementCorrectionInput target
    )
    {
        if (!TryMapGravityUnit(target.RawUnit, out var rawUnit))
        {
            return Unavailable(
                target.RevisionId,
                hydrometerFormulaKey,
                defaultFormulaVersion,
                "UnsupportedRawUnit"
            );
        }

        GravityUnit? offsetUnit = null;
        if (target.InstrumentOffsetUnit is not null)
        {
            if (!TryMapGravityUnit(target.InstrumentOffsetUnit, out var mappedOffsetUnit))
            {
                return Unavailable(
                    target.RevisionId,
                    hydrometerFormulaKey,
                    defaultFormulaVersion,
                    "UnsupportedInstrumentOffsetUnit"
                );
            }

            offsetUnit = mappedOffsetUnit;
        }

        if (target.InstrumentOffset.HasValue && !offsetUnit.HasValue)
        {
            return Unavailable(
                target.RevisionId,
                hydrometerFormulaKey,
                defaultFormulaVersion,
                "UnsupportedInstrumentOffsetUnit"
            );
        }

        CalculationResult<HydrometerCorrectionData> result;
        try
        {
            result = this.measurementCalculator.CorrectHydrometerReading(
                new HydrometerCorrectionRequest(
                    target.RawValue,
                    rawUnit,
                    target.TemperatureC,
                    target.CalibrationTemperatureC,
                    target.InstrumentOffset,
                    offsetUnit
                )
            );
        }
        catch (OverflowException)
        {
            return Unavailable(
                target.RevisionId,
                hydrometerFormulaKey,
                defaultFormulaVersion,
                "ArithmeticOverflow"
            );
        }

        var formulaKey =
            result.Data?.CorrectedSg.Formula?.FormulaKey
            ?? FindFormula(result.FormulasUsed, hydrometerFormulaKey)?.FormulaKey
            ?? hydrometerFormulaKey;
        var formulaVersion =
            result.Data?.CorrectedSg.Formula?.FormulaVersion
            ?? FindFormula(result.FormulasUsed, hydrometerFormulaKey)?.FormulaVersion
            ?? defaultFormulaVersion;

        if (
            result.Status != CalculationStatus.Success
            || result.Data is null
            || result.Data.CorrectedSg.Status != MetricStatus.Calculated
            || !result.Data.CorrectedSg.Value.HasValue
        )
        {
            return Unavailable(
                target.RevisionId,
                formulaKey,
                formulaVersion,
                ExtractFailureReason(result, "HydrometerCorrectionUnavailable")
            );
        }

        var correctedSg = result.Data.CorrectedSg.Value.Value;
        if (!FitsPostgresNumeric(correctedSg, precision: 28, scale: 12))
        {
            return Unavailable(
                target.RevisionId,
                formulaKey,
                formulaVersion,
                "CorrectedValueOutOfNumericRange"
            );
        }

        decimal? derivedBrix = null;
        if (
            result.Data.CorrectedBrix.Status == MetricStatus.Calculated
            && result.Data.CorrectedBrix.Value.HasValue
        )
        {
            var brix = result.Data.CorrectedBrix.Value.Value;
            if (brix >= 0m && brix <= 100m && FitsPostgresNumeric(brix, precision: 18, scale: 6))
            {
                derivedBrix = brix;
            }
        }

        return new BrewMeasurementCorrectionOutcome(
            target.RevisionId,
            formulaKey,
            formulaVersion,
            "Calculated",
            correctedSg,
            "SG",
            OriginalExtractRevisionId: null,
            OriginalExtractBrix: null,
            UnavailableReason: null,
            DerivedExtractBrix: derivedBrix
        );
    }

    private BrewMeasurementCorrectionOutcome ComputeRefractometerCorrection(
        BrewMeasurementCorrectionInput target,
        BrewMeasurementCorrectionInput? selectedOg
    )
    {
        FermentationStage stage;
        string applicableFormulaKey;
        if (string.Equals(target.FermentationContext, "BeforeAlcohol", StringComparison.Ordinal))
        {
            stage = FermentationStage.BeforeAlcohol;
            applicableFormulaKey = refractometerWcfFormulaKey;
        }
        else if (
            string.Equals(target.FermentationContext, "AlcoholPresent", StringComparison.Ordinal)
        )
        {
            stage = FermentationStage.AlcoholPresent;
            applicableFormulaKey = refractometerTerrillFormulaKey;
        }
        else
        {
            return Unavailable(
                target.RevisionId,
                UnavailablePolicyFormulaKey,
                UnavailablePolicyFormulaVersion,
                "UnknownFermentationContext"
            );
        }

        if (!string.Equals(target.RawUnit, "Brix", StringComparison.Ordinal))
        {
            return Unavailable(
                target.RevisionId,
                applicableFormulaKey,
                defaultFormulaVersion,
                "RefractometerRequiresRawBrix"
            );
        }

        GravityUnit? offsetUnit = null;
        if (target.InstrumentOffsetUnit is not null)
        {
            if (!string.Equals(target.InstrumentOffsetUnit, "Brix", StringComparison.Ordinal))
            {
                return Unavailable(
                    target.RevisionId,
                    applicableFormulaKey,
                    defaultFormulaVersion,
                    "UnsupportedInstrumentOffsetUnit"
                );
            }

            offsetUnit = GravityUnit.Brix;
        }

        if (target.InstrumentOffset.HasValue && !offsetUnit.HasValue)
        {
            return Unavailable(
                target.RevisionId,
                applicableFormulaKey,
                defaultFormulaVersion,
                "UnsupportedInstrumentOffsetUnit"
            );
        }

        Guid? ogRevisionId = null;
        decimal? ogBrix = null;

        if (stage == FermentationStage.AlcoholPresent)
        {
            if (selectedOg is null)
            {
                return Unavailable(
                    target.RevisionId,
                    applicableFormulaKey,
                    defaultFormulaVersion,
                    "MissingSelectedOriginalGravity"
                );
            }

            ogRevisionId = selectedOg.RevisionId;
            if (
                !string.Equals(selectedOg.Kind, "Density", StringComparison.Ordinal)
                || !string.Equals(
                    selectedOg.FermentationContext,
                    "BeforeAlcohol",
                    StringComparison.Ordinal
                )
            )
            {
                return Unavailable(
                    target.RevisionId,
                    applicableFormulaKey,
                    defaultFormulaVersion,
                    "UnavailableOriginalGravity",
                    originalExtractRevisionId: ogRevisionId
                );
            }

            var ogOutcome = this.ComputeCorrection(selectedOg, selectedOg: null);
            if (
                !string.Equals(ogOutcome.State, "Calculated", StringComparison.Ordinal)
                || !ogOutcome.DerivedExtractBrix.HasValue
            )
            {
                return Unavailable(
                    target.RevisionId,
                    applicableFormulaKey,
                    defaultFormulaVersion,
                    "UnavailableOriginalGravity",
                    originalExtractRevisionId: ogRevisionId
                );
            }

            ogBrix = ogOutcome.DerivedExtractBrix.Value;
        }

        CalculationResult<RefractometerCorrectionData> result;
        try
        {
            result = this.measurementCalculator.CorrectRefractometerReading(
                new RefractometerCorrectionRequest(
                    target.RawValue,
                    stage,
                    target.WortCorrectionFactor,
                    GravityUnit.Brix,
                    OriginalExtractBrix: ogBrix,
                    OriginalGravitySg: null,
                    CalibrationOffset: target.InstrumentOffset,
                    CalibrationOffsetUnit: offsetUnit,
                    AlcoholModel: RefractometerAlcoholModel.TerrillCubic
                )
            );
        }
        catch (OverflowException)
        {
            return Unavailable(
                target.RevisionId,
                applicableFormulaKey,
                defaultFormulaVersion,
                "ArithmeticOverflow",
                originalExtractRevisionId: ogRevisionId,
                originalExtractBrix: ogBrix
            );
        }

        if (stage == FermentationStage.BeforeAlcohol)
        {
            var formulaKey =
                result.Data?.CorrectedBrix.Formula?.FormulaKey
                ?? FindFormula(result.FormulasUsed, refractometerWcfFormulaKey)?.FormulaKey
                ?? refractometerWcfFormulaKey;
            var formulaVersion =
                result.Data?.CorrectedBrix.Formula?.FormulaVersion
                ?? FindFormula(result.FormulasUsed, refractometerWcfFormulaKey)?.FormulaVersion
                ?? defaultFormulaVersion;

            if (
                result.Status != CalculationStatus.Success
                || result.Data is null
                || result.Data.CorrectedBrix.Status != MetricStatus.Calculated
                || !result.Data.CorrectedBrix.Value.HasValue
            )
            {
                return Unavailable(
                    target.RevisionId,
                    formulaKey,
                    formulaVersion,
                    ExtractFailureReason(result, "RefractometerCorrectionUnavailable")
                );
            }

            var correctedBrix = result.Data.CorrectedBrix.Value.Value;
            if (!FitsPostgresNumeric(correctedBrix, precision: 28, scale: 12))
            {
                return Unavailable(
                    target.RevisionId,
                    formulaKey,
                    formulaVersion,
                    "CorrectedValueOutOfNumericRange"
                );
            }

            decimal? derivedBrix =
                correctedBrix >= 0m
                && correctedBrix <= 100m
                && FitsPostgresNumeric(correctedBrix, precision: 18, scale: 6)
                    ? correctedBrix
                    : null;

            return new BrewMeasurementCorrectionOutcome(
                target.RevisionId,
                formulaKey,
                formulaVersion,
                "Calculated",
                correctedBrix,
                "Brix",
                OriginalExtractRevisionId: null,
                OriginalExtractBrix: null,
                UnavailableReason: null,
                DerivedExtractBrix: derivedBrix
            );
        }
        else
        {
            var formulaKey =
                result.Data?.CorrectedSg.Formula?.FormulaKey
                ?? FindFormula(result.FormulasUsed, refractometerTerrillFormulaKey)?.FormulaKey
                ?? refractometerTerrillFormulaKey;
            var formulaVersion =
                result.Data?.CorrectedSg.Formula?.FormulaVersion
                ?? FindFormula(result.FormulasUsed, refractometerTerrillFormulaKey)?.FormulaVersion
                ?? defaultFormulaVersion;

            if (
                result.Status != CalculationStatus.Success
                || result.Data is null
                || result.Data.CorrectedSg.Status != MetricStatus.Calculated
                || !result.Data.CorrectedSg.Value.HasValue
            )
            {
                return Unavailable(
                    target.RevisionId,
                    formulaKey,
                    formulaVersion,
                    ExtractFailureReason(result, "RefractometerAlcoholCorrectionUnavailable"),
                    originalExtractRevisionId: ogRevisionId,
                    originalExtractBrix: ogBrix
                );
            }

            var correctedSg = result.Data.CorrectedSg.Value.Value;
            if (!FitsPostgresNumeric(correctedSg, precision: 28, scale: 12))
            {
                return Unavailable(
                    target.RevisionId,
                    formulaKey,
                    formulaVersion,
                    "CorrectedValueOutOfNumericRange",
                    originalExtractRevisionId: ogRevisionId,
                    originalExtractBrix: ogBrix
                );
            }

            return new BrewMeasurementCorrectionOutcome(
                target.RevisionId,
                formulaKey,
                formulaVersion,
                "Calculated",
                correctedSg,
                "SG",
                OriginalExtractRevisionId: ogRevisionId,
                OriginalExtractBrix: ogBrix,
                UnavailableReason: null,
                DerivedExtractBrix: null
            );
        }
    }

    private BrewMeasurementCorrectionOutcome ComputeVolumeCorrection(
        BrewMeasurementCorrectionInput target
    )
    {
        if (
            target.InstrumentOffset.HasValue
            || !string.IsNullOrWhiteSpace(target.InstrumentOffsetUnit)
        )
        {
            return Unavailable(
                target.RevisionId,
                volumeFormulaKey,
                defaultFormulaVersion,
                "UnsupportedVolumeInstrumentOffset"
            );
        }

        if (!TryMapVolumeUnit(target.RawUnit, out var volumeUnit))
        {
            return Unavailable(
                target.RevisionId,
                volumeFormulaKey,
                defaultFormulaVersion,
                "UnsupportedVolumeUnit"
            );
        }

        CalculationResult<VolumeConversionData> result;
        try
        {
            result = this.unitConverter.ConvertVolume(
                new VolumeConversionRequest(target.RawValue, volumeUnit)
            );
        }
        catch (OverflowException)
        {
            return Unavailable(
                target.RevisionId,
                volumeFormulaKey,
                defaultFormulaVersion,
                "ArithmeticOverflow"
            );
        }

        var formulaKey =
            result.Data?.Milliliters.Formula?.FormulaKey
            ?? FindFormula(result.FormulasUsed, volumeFormulaKey)?.FormulaKey
            ?? volumeFormulaKey;
        var formulaVersion =
            result.Data?.Milliliters.Formula?.FormulaVersion
            ?? FindFormula(result.FormulasUsed, volumeFormulaKey)?.FormulaVersion
            ?? defaultFormulaVersion;

        if (
            result.Status != CalculationStatus.Success
            || result.Data is null
            || result.Data.Milliliters.Status != MetricStatus.Calculated
            || !result.Data.Milliliters.Value.HasValue
        )
        {
            return Unavailable(
                target.RevisionId,
                formulaKey,
                formulaVersion,
                ExtractFailureReason(result, "VolumeConversionUnavailable")
            );
        }

        var ml = result.Data.Milliliters.Value.Value;
        if (!FitsPostgresNumeric(ml, precision: 28, scale: 12))
        {
            return Unavailable(
                target.RevisionId,
                formulaKey,
                formulaVersion,
                "CorrectedValueOutOfNumericRange"
            );
        }

        return new BrewMeasurementCorrectionOutcome(
            target.RevisionId,
            formulaKey,
            formulaVersion,
            "Calculated",
            ml,
            "ml",
            OriginalExtractRevisionId: null,
            OriginalExtractBrix: null,
            UnavailableReason: null,
            DerivedExtractBrix: null
        );
    }

    private static BrewMeasurementCorrectionOutcome Unavailable(
        Guid revisionId,
        string formulaKey,
        string formulaVersion,
        string reason,
        Guid? originalExtractRevisionId = null,
        decimal? originalExtractBrix = null
    ) =>
        new(
            revisionId,
            formulaKey,
            formulaVersion,
            "Unavailable",
            CorrectedValue: null,
            CorrectedUnit: null,
            OriginalExtractRevisionId: originalExtractRevisionId,
            OriginalExtractBrix: originalExtractBrix,
            UnavailableReason: reason,
            DerivedExtractBrix: null
        );

    private static bool TryMapGravityUnit(string unit, out GravityUnit mapped)
    {
        switch (unit)
        {
            case "SG":
                mapped = GravityUnit.Sg;
                return true;
            case "Brix":
                mapped = GravityUnit.Brix;
                return true;
            case "Plato":
                mapped = GravityUnit.Plato;
                return true;
            default:
                mapped = default;
                return false;
        }
    }

    private static bool TryMapVolumeUnit(string unit, out VolumeUnit mapped)
    {
        switch (unit)
        {
            case "ml":
                mapped = VolumeUnit.Milliliter;
                return true;
            case "L":
                mapped = VolumeUnit.Liter;
                return true;
            case "US_fl_oz":
                mapped = VolumeUnit.UsFluidOunce;
                return true;
            case "US_qt":
                mapped = VolumeUnit.UsQuart;
                return true;
            case "US_gal":
                mapped = VolumeUnit.UsGallon;
                return true;
            default:
                mapped = default;
                return false;
        }
    }

    private static FormulaMetadata? FindFormula(
        IReadOnlyList<FormulaMetadata> formulas,
        string expectedKey
    )
    {
        foreach (var f in formulas)
        {
            if (string.Equals(f.FormulaKey, expectedKey, StringComparison.Ordinal))
            {
                return f;
            }
        }

        return null;
    }

    private static string ExtractFailureReason<TData>(
        CalculationResult<TData> result,
        string fallback
    )
    {
        if (
            result.MissingInputs.Count > 0
            && !string.IsNullOrWhiteSpace(result.MissingInputs[0].Code)
        )
        {
            return result.MissingInputs[0].Code;
        }

        if (result.Errors.Count > 0 && !string.IsNullOrWhiteSpace(result.Errors[0].Code))
        {
            return result.Errors[0].Code;
        }

        return fallback;
    }

    private static bool FitsPostgresNumeric(decimal value, int precision, int scale)
    {
        var absText = Math.Abs(value).ToString(CultureInfo.InvariantCulture);
        var dotIndex = absText.IndexOf('.', StringComparison.Ordinal);
        string intPart;
        string fracPart;
        if (dotIndex < 0)
        {
            intPart = absText;
            fracPart = string.Empty;
        }
        else
        {
            intPart = absText[..dotIndex];
            fracPart = absText[(dotIndex + 1)..].TrimEnd('0');
        }

        intPart = intPart.TrimStart('0');
        return fracPart.Length <= scale && intPart.Length <= precision - scale;
    }
}
