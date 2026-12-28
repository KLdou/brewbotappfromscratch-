using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Units;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewMeasurementCorrectionServiceTests
{
    private static readonly Guid revId = Guid.Parse("44444444-4444-4444-4444-444444444401");
    private static readonly Guid ogRevId = Guid.Parse("44444444-4444-4444-4444-444444444402");

    private static BrewMeasurementCorrectionService CreateRealService() =>
        new(new MeasurementCorrectionCalculator(), new UnitConversionCalculator());

    [Fact]
    public void Hydrometer_equal_temps_20C_with_sg_offset_minus_0002_yields_1_048_SG_and_missing_temp_returns_Unavailable_with_lyons_key()
    {
        var sut = CreateRealService();

        var input = new BrewMeasurementCorrectionInput(
            revId,
            "Density",
            1.050m,
            "SG",
            "Hydrometer",
            "PostBoil",
            "BeforeAlcohol",
            TemperatureC: 20m,
            InstrumentOffset: -0.002m,
            InstrumentOffsetUnit: "SG",
            CalibrationTemperatureC: 20m,
            WortCorrectionFactor: null
        );
        var ok = sut.ComputeCorrection(input);

        Assert.Equal("Calculated", ok.State);
        Assert.Equal("hydrometer_temp_lyons", ok.FormulaKey);
        Assert.Equal("1.0.0", ok.FormulaVersion);
        Assert.Equal(1.04800m, ok.CorrectedValue);
        Assert.Equal("SG", ok.CorrectedUnit);
        Assert.Null(ok.UnavailableReason);
        Assert.NotNull(ok.DerivedExtractBrix);
        Assert.Empty(ok.WarningCodes);

        var missingSampleTemp = sut.ComputeCorrection(input with { TemperatureC = null });
        Assert.Equal("Unavailable", missingSampleTemp.State);
        Assert.Equal("hydrometer_temp_lyons", missingSampleTemp.FormulaKey);
        Assert.Equal("1.0.0", missingSampleTemp.FormulaVersion);
        Assert.Null(missingSampleTemp.CorrectedValue);
        Assert.Null(missingSampleTemp.CorrectedUnit);
        Assert.False(string.IsNullOrWhiteSpace(missingSampleTemp.UnavailableReason));

        var missingCalTemp = sut.ComputeCorrection(input with { CalibrationTemperatureC = null });
        Assert.Equal("Unavailable", missingCalTemp.State);
        Assert.Equal("hydrometer_temp_lyons", missingCalTemp.FormulaKey);
        Assert.Equal("1.0.0", missingCalTemp.FormulaVersion);
    }

    [Fact]
    public void Hydrometer_20C_with_calibration_calculates_and_without_calibration_returns_MissingCalibrationTemperature()
    {
        var sut = CreateRealService();

        var withCalibration = new BrewMeasurementCorrectionInput(
            revId,
            "Density",
            1.050m,
            "SG",
            "Hydrometer",
            "PostBoil",
            "BeforeAlcohol",
            TemperatureC: 20m,
            InstrumentOffset: null,
            InstrumentOffsetUnit: null,
            CalibrationTemperatureC: 20m,
            WortCorrectionFactor: null
        );
        var calculated = sut.ComputeCorrection(withCalibration);

        Assert.Equal("Calculated", calculated.State);
        Assert.Equal("hydrometer_temp_lyons", calculated.FormulaKey);
        Assert.Equal("1.0.0", calculated.FormulaVersion);
        Assert.Equal(1.05000m, calculated.CorrectedValue);
        Assert.Equal("SG", calculated.CorrectedUnit);
        Assert.Null(calculated.UnavailableReason);
        Assert.Equal(12.387m, calculated.DerivedExtractBrix);

        var withoutCalibration = sut.ComputeCorrection(
            withCalibration with
            {
                CalibrationTemperatureC = null,
            }
        );

        Assert.Equal("Unavailable", withoutCalibration.State);
        Assert.Equal("hydrometer_temp_lyons", withoutCalibration.FormulaKey);
        Assert.Equal("1.0.0", withoutCalibration.FormulaVersion);
        Assert.Null(withoutCalibration.CorrectedValue);
        Assert.Null(withoutCalibration.CorrectedUnit);
        Assert.Null(withoutCalibration.DerivedExtractBrix);
        Assert.Equal(
            DiagnosticCodes.MissingCalibrationTemperature,
            withoutCalibration.UnavailableReason
        );
    }

    [Theory]
    [InlineData(6.24, false)]
    [InlineData(10.00, true)]
    public void Refractometer_early_fermentation_preserves_Terrill_value_and_warning(
        decimal fgBrix,
        bool expectEarlyWarning
    )
    {
        var sut = CreateRealService();

        var ogInput = new BrewMeasurementCorrectionInput(
            ogRevId,
            "Density",
            13.0m,
            "Brix",
            "Refractometer",
            "PostBoil",
            "BeforeAlcohol",
            TemperatureC: null,
            InstrumentOffset: null,
            InstrumentOffsetUnit: null,
            CalibrationTemperatureC: null,
            WortCorrectionFactor: 1.04m
        );
        var ogOutcome = sut.ComputeCorrection(ogInput);

        Assert.Equal("Calculated", ogOutcome.State);
        Assert.Equal("refractometer_wcf", ogOutcome.FormulaKey);
        Assert.Equal("1.0.0", ogOutcome.FormulaVersion);
        Assert.Equal(12.500m, ogOutcome.CorrectedValue);
        Assert.Equal("Brix", ogOutcome.CorrectedUnit);
        Assert.Equal(12.500m, ogOutcome.DerivedExtractBrix);

        var fgInput = new BrewMeasurementCorrectionInput(
            revId,
            "Density",
            fgBrix,
            "Brix",
            "Refractometer",
            "Fermentation",
            "AlcoholPresent",
            TemperatureC: null,
            InstrumentOffset: null,
            InstrumentOffsetUnit: null,
            CalibrationTemperatureC: null,
            WortCorrectionFactor: 1.04m
        );
        var fgOutcome = sut.ComputeCorrection(fgInput, selectedOg: ogInput);

        Assert.Equal("Calculated", fgOutcome.State);
        Assert.Equal("refractometer_terrill_cubic", fgOutcome.FormulaKey);
        Assert.Equal("1.0.0", fgOutcome.FormulaVersion);
        if (expectEarlyWarning)
        {
            Assert.NotNull(fgOutcome.CorrectedValue);
            Assert.Contains(
                DiagnosticCodes.RefractometerEarlyFermentationAccuracyWarning,
                fgOutcome.WarningCodes
            );
        }
        else
        {
            Assert.Equal(1.01117m, fgOutcome.CorrectedValue);
            Assert.Empty(fgOutcome.WarningCodes);
        }
        Assert.Equal("SG", fgOutcome.CorrectedUnit);
        Assert.Equal(ogRevId, fgOutcome.OriginalExtractRevisionId);
        Assert.Equal(12.500m, fgOutcome.OriginalExtractBrix);
        Assert.Null(fgOutcome.UnavailableReason);

        // Missing OG for AlcoholPresent -> Unavailable with null OG references (never directly converts 7 Brix to FG)
        var missingOg = sut.ComputeCorrection(fgInput with { RawValue = 7.0m }, selectedOg: null);
        Assert.Equal("Unavailable", missingOg.State);
        Assert.Equal("refractometer_terrill_cubic", missingOg.FormulaKey);
        Assert.Equal("1.0.0", missingOg.FormulaVersion);
        Assert.Null(missingOg.CorrectedValue);
        Assert.Null(missingOg.CorrectedUnit);
        Assert.Null(missingOg.OriginalExtractRevisionId);
        Assert.Null(missingOg.OriginalExtractBrix);
        Assert.False(string.IsNullOrWhiteSpace(missingOg.UnavailableReason));

        // Dual-scale SG raw on refractometer -> Unavailable
        var dualScaleSg = sut.ComputeCorrection(ogInput with { RawValue = 1.050m, RawUnit = "SG" });
        Assert.Equal("Unavailable", dualScaleSg.State);
        Assert.Null(dualScaleSg.CorrectedValue);
    }

    [Fact]
    public void Refractometer_alcohol_present_passes_exact_corrected_OG_brix_with_null_OriginalGravitySg_and_no_double_WCF()
    {
        var capturingCalc = new CapturingMeasurementCalculator();
        var sut = new BrewMeasurementCorrectionService(
            capturingCalc,
            new UnitConversionCalculator()
        );

        // OG from hydrometer (1.050 SG at 20C/20C -> CorrectedBrix = 12.387 from Lyons)
        var ogHydrometer = new BrewMeasurementCorrectionInput(
            ogRevId,
            "Density",
            1.050m,
            "SG",
            "Hydrometer",
            "PostBoil",
            "BeforeAlcohol",
            TemperatureC: 20m,
            InstrumentOffset: null,
            InstrumentOffsetUnit: null,
            CalibrationTemperatureC: 20m,
            WortCorrectionFactor: null
        );
        var fgRefractometer = new BrewMeasurementCorrectionInput(
            revId,
            "Density",
            6.24m,
            "Brix",
            "Refractometer",
            "Fermentation",
            "AlcoholPresent",
            TemperatureC: null,
            InstrumentOffset: null,
            InstrumentOffsetUnit: null,
            CalibrationTemperatureC: null,
            WortCorrectionFactor: 1.04m
        );

        var outcome = sut.ComputeCorrection(fgRefractometer, selectedOg: ogHydrometer);

        Assert.Equal("Calculated", outcome.State);
        Assert.NotNull(capturingCalc.LastRefractometerRequest);
        Assert.Equal(12.387m, capturingCalc.LastRefractometerRequest!.OriginalExtractBrix);
        Assert.Null(capturingCalc.LastRefractometerRequest.OriginalGravitySg);
        Assert.Equal(
            RefractometerAlcoholModel.TerrillCubic,
            capturingCalc.LastRefractometerRequest.AlcoholModel
        );
        Assert.Equal(ogRevId, outcome.OriginalExtractRevisionId);
        Assert.Equal(12.387m, outcome.OriginalExtractBrix);
    }

    [Theory]
    [InlineData(21.45, "L", 21450.00)]
    [InlineData(1.0, "US_fl_oz", 29.57)]
    [InlineData(1.0, "US_qt", 946.35)]
    [InlineData(5.0, "US_gal", 18927.06)]
    [InlineData(0.0, "ml", 0.00)]
    [InlineData(0.001, "ml", 0.00)]
    public void Volume_conversion_uses_unit_conversion_volume_and_returns_ml(
        double rawDouble,
        string unit,
        double expectedMlDouble
    )
    {
        var sut = CreateRealService();
        var input = new BrewMeasurementCorrectionInput(
            revId,
            "Volume",
            Convert.ToDecimal(rawDouble),
            unit,
            "Volumetric",
            "PostBoil",
            "Unknown",
            null,
            null,
            null,
            null,
            null
        );

        var outcome = sut.ComputeCorrection(input);

        Assert.Equal("Calculated", outcome.State);
        Assert.Equal("unit_conversion_volume", outcome.FormulaKey);
        Assert.Equal("1.0.0", outcome.FormulaVersion);
        Assert.Equal(Convert.ToDecimal(expectedMlDouble), outcome.CorrectedValue);
        Assert.Equal("ml", outcome.CorrectedUnit);
        Assert.Null(outcome.UnavailableReason);
    }

    [Theory]
    [InlineData("Volumetric")]
    [InlineData("Other")]
    [InlineData("Unknown")]
    public void Volume_21_45_L_converts_to_21450_ml_for_supported_methods_without_a_step(
        string method
    )
    {
        var outcome = CreateRealService()
            .ComputeCorrection(
                new BrewMeasurementCorrectionInput(
                    revId,
                    "Volume",
                    21.45m,
                    "L",
                    method,
                    "PostBoil",
                    "Unknown",
                    null,
                    null,
                    null,
                    null,
                    null
                )
            );

        Assert.Equal("Calculated", outcome.State);
        Assert.Equal(21450m, outcome.CorrectedValue);
        Assert.Equal("ml", outcome.CorrectedUnit);
    }

    [Fact]
    public void High_temperature_hydrometer_correction_preserves_warning_code()
    {
        var outcome = CreateRealService()
            .ComputeCorrection(
                new BrewMeasurementCorrectionInput(
                    revId,
                    "Density",
                    1.050m,
                    "SG",
                    "Hydrometer",
                    "PostBoil",
                    "BeforeAlcohol",
                    60m,
                    null,
                    null,
                    20m,
                    null
                )
            );

        Assert.Equal("Calculated", outcome.State);
        Assert.Contains(DiagnosticCodes.HighSampleTemperatureWarning, outcome.WarningCodes);
    }

    [Theory]
    [InlineData("PH", 5.31, "pH", "PhMeter", "Mash")]
    [InlineData("Temperature", 67.5, "C", "Thermometer", "Mash")]
    public void Unsupported_instrument_corrections_use_versioned_unavailable_policy_key(
        string kind,
        double rawDouble,
        string unit,
        string method,
        string stage
    )
    {
        var sut = CreateRealService();
        var input = new BrewMeasurementCorrectionInput(
            revId,
            kind,
            Convert.ToDecimal(rawDouble),
            unit,
            method,
            stage,
            "Unknown",
            null,
            null,
            null,
            null,
            null
        );

        var outcome = sut.ComputeCorrection(input);

        Assert.Equal("Unavailable", outcome.State);
        Assert.Equal("measurement_correction_unavailable", outcome.FormulaKey);
        Assert.Equal("1.0.0", outcome.FormulaVersion);
        Assert.Null(outcome.CorrectedValue);
        Assert.Null(outcome.CorrectedUnit);
        Assert.False(string.IsNullOrWhiteSpace(outcome.UnavailableReason));
    }

    [Fact]
    public void Volume_with_incompatible_instrument_offset_returns_Unavailable_with_reason()
    {
        var sut = CreateRealService();
        var input = new BrewMeasurementCorrectionInput(
            revId,
            "Volume",
            21.45m,
            "L",
            "Volumetric",
            "PostBoil",
            "Unknown",
            TemperatureC: null,
            InstrumentOffset: 5m,
            InstrumentOffsetUnit: "ml",
            CalibrationTemperatureC: null,
            WortCorrectionFactor: null
        );

        var outcome = sut.ComputeCorrection(input);

        Assert.Equal("Unavailable", outcome.State);
        Assert.Equal("unit_conversion_volume", outcome.FormulaKey);
        Assert.Equal("1.0.0", outcome.FormulaVersion);
        Assert.Null(outcome.CorrectedValue);
        Assert.Null(outcome.CorrectedUnit);
        Assert.False(string.IsNullOrWhiteSpace(outcome.UnavailableReason));
    }

    [Fact]
    public void Refractometer_before_alcohol_with_null_offset_and_sg_unit_returns_Unavailable_UnsupportedInstrumentOffsetUnit()
    {
        var sut = CreateRealService();
        var input = new BrewMeasurementCorrectionInput(
            revId,
            "Density",
            13.0m,
            "Brix",
            "Refractometer",
            "PostBoil",
            "BeforeAlcohol",
            TemperatureC: null,
            InstrumentOffset: null,
            InstrumentOffsetUnit: "SG",
            CalibrationTemperatureC: null,
            WortCorrectionFactor: 1.04m
        );

        var outcome = sut.ComputeCorrection(input);

        Assert.Equal("Unavailable", outcome.State);
        Assert.Equal("refractometer_wcf", outcome.FormulaKey);
        Assert.Equal("1.0.0", outcome.FormulaVersion);
        Assert.Equal("UnsupportedInstrumentOffsetUnit", outcome.UnavailableReason);
        Assert.Null(outcome.CorrectedValue);
        Assert.Null(outcome.CorrectedUnit);
        Assert.Null(outcome.DerivedExtractBrix);
    }

    [Fact]
    public void Hydrometer_with_null_offset_and_unknown_unit_returns_Unavailable_UnsupportedInstrumentOffsetUnit()
    {
        var sut = CreateRealService();
        var input = new BrewMeasurementCorrectionInput(
            revId,
            "Density",
            1.050m,
            "SG",
            "Hydrometer",
            "PostBoil",
            "BeforeAlcohol",
            TemperatureC: 20m,
            InstrumentOffset: null,
            InstrumentOffsetUnit: "ml",
            CalibrationTemperatureC: 20m,
            WortCorrectionFactor: null
        );

        var outcome = sut.ComputeCorrection(input);

        Assert.Equal("Unavailable", outcome.State);
        Assert.Equal("hydrometer_temp_lyons", outcome.FormulaKey);
        Assert.Equal("1.0.0", outcome.FormulaVersion);
        Assert.Equal("UnsupportedInstrumentOffsetUnit", outcome.UnavailableReason);
        Assert.Null(outcome.CorrectedValue);
        Assert.Null(outcome.CorrectedUnit);
        Assert.Null(outcome.DerivedExtractBrix);
    }

    [Fact]
    public void Refractometer_alcohol_present_with_valid_og_and_incompatible_fg_offset_unit_returns_Unavailable()
    {
        var sut = CreateRealService();
        var ogInput = new BrewMeasurementCorrectionInput(
            ogRevId,
            "Density",
            13.0m,
            "Brix",
            "Refractometer",
            "PostBoil",
            "BeforeAlcohol",
            TemperatureC: null,
            InstrumentOffset: null,
            InstrumentOffsetUnit: null,
            CalibrationTemperatureC: null,
            WortCorrectionFactor: 1.04m
        );
        var fgInput = new BrewMeasurementCorrectionInput(
            revId,
            "Density",
            6.24m,
            "Brix",
            "Refractometer",
            "Fermentation",
            "AlcoholPresent",
            TemperatureC: null,
            InstrumentOffset: null,
            InstrumentOffsetUnit: "SG",
            CalibrationTemperatureC: null,
            WortCorrectionFactor: 1.04m
        );

        var outcome = sut.ComputeCorrection(fgInput, selectedOg: ogInput);

        Assert.Equal("Unavailable", outcome.State);
        Assert.Equal("refractometer_terrill_cubic", outcome.FormulaKey);
        Assert.Equal("1.0.0", outcome.FormulaVersion);
        Assert.Equal("UnsupportedInstrumentOffsetUnit", outcome.UnavailableReason);
        Assert.Null(outcome.CorrectedValue);
        Assert.Null(outcome.CorrectedUnit);
        Assert.Null(outcome.DerivedExtractBrix);
        Assert.Null(outcome.OriginalExtractRevisionId);
        Assert.Null(outcome.OriginalExtractBrix);
    }

    [Fact]
    public void Offset_unit_rules_reject_value_without_unit_including_zero_and_allow_supported_unit_with_null_without_substituting_zero()
    {
        var capturingCalc = new CapturingMeasurementCalculator();
        var sut = new BrewMeasurementCorrectionService(
            capturingCalc,
            new UnitConversionCalculator()
        );

        var baseRefractometer = new BrewMeasurementCorrectionInput(
            revId,
            "Density",
            13.0m,
            "Brix",
            "Refractometer",
            "PostBoil",
            "BeforeAlcohol",
            TemperatureC: null,
            InstrumentOffset: null,
            InstrumentOffsetUnit: null,
            CalibrationTemperatureC: null,
            WortCorrectionFactor: 1.04m
        );

        // Refractometer: explicit 0 or non-zero without unit -> Unavailable
        foreach (var badOffset in new[] { 0m, 0.2m })
        {
            var res = sut.ComputeCorrection(
                baseRefractometer with
                {
                    InstrumentOffset = badOffset,
                    InstrumentOffsetUnit = null,
                }
            );
            Assert.Equal("Unavailable", res.State);
            Assert.Equal("refractometer_wcf", res.FormulaKey);
            Assert.Equal("1.0.0", res.FormulaVersion);
            Assert.Equal("UnsupportedInstrumentOffsetUnit", res.UnavailableReason);
            Assert.Null(res.CorrectedValue);
            Assert.Null(res.CorrectedUnit);
            Assert.Null(res.DerivedExtractBrix);
        }

        // Refractometer: invalid units with null offset -> Unavailable
        foreach (var badUnit in new[] { "SG", "Plato", "ml", "brix", "" })
        {
            var res = sut.ComputeCorrection(
                baseRefractometer with
                {
                    InstrumentOffset = null,
                    InstrumentOffsetUnit = badUnit,
                }
            );
            Assert.Equal("Unavailable", res.State);
            Assert.Equal("refractometer_wcf", res.FormulaKey);
            Assert.Equal("UnsupportedInstrumentOffsetUnit", res.UnavailableReason);
        }

        // Refractometer: null/null and null/"Brix" -> Calculated 12.500 Brix, CalibrationOffset stays null
        var refNullNull = sut.ComputeCorrection(baseRefractometer);
        Assert.Equal("Calculated", refNullNull.State);
        Assert.Equal(12.500m, refNullNull.CorrectedValue);
        Assert.Equal("Brix", refNullNull.CorrectedUnit);
        Assert.Equal(12.500m, refNullNull.DerivedExtractBrix);
        Assert.Null(capturingCalc.LastRefractometerRequest!.CalibrationOffset);
        Assert.Null(capturingCalc.LastRefractometerRequest.CalibrationOffsetUnit);

        var refNullBrix = sut.ComputeCorrection(
            baseRefractometer with
            {
                InstrumentOffset = null,
                InstrumentOffsetUnit = "Brix",
            }
        );
        Assert.Equal("Calculated", refNullBrix.State);
        Assert.Equal(12.500m, refNullBrix.CorrectedValue);
        Assert.Equal("Brix", refNullBrix.CorrectedUnit);
        Assert.Equal(12.500m, refNullBrix.DerivedExtractBrix);
        Assert.Null(capturingCalc.LastRefractometerRequest!.CalibrationOffset);
        Assert.Equal(
            GravityUnit.Brix,
            capturingCalc.LastRefractometerRequest.CalibrationOffsetUnit
        );

        var baseHydrometer = new BrewMeasurementCorrectionInput(
            revId,
            "Density",
            1.050m,
            "SG",
            "Hydrometer",
            "PostBoil",
            "BeforeAlcohol",
            TemperatureC: 20m,
            InstrumentOffset: null,
            InstrumentOffsetUnit: null,
            CalibrationTemperatureC: 20m,
            WortCorrectionFactor: null
        );

        // Hydrometer: explicit 0 or non-zero without unit -> Unavailable
        foreach (var badOffset in new[] { 0m, -0.002m })
        {
            var res = sut.ComputeCorrection(
                baseHydrometer with
                {
                    InstrumentOffset = badOffset,
                    InstrumentOffsetUnit = null,
                }
            );
            Assert.Equal("Unavailable", res.State);
            Assert.Equal("hydrometer_temp_lyons", res.FormulaKey);
            Assert.Equal("1.0.0", res.FormulaVersion);
            Assert.Equal("UnsupportedInstrumentOffsetUnit", res.UnavailableReason);
            Assert.Null(res.CorrectedValue);
            Assert.Null(res.CorrectedUnit);
            Assert.Null(res.DerivedExtractBrix);
        }

        // Hydrometer: invalid units with null offset -> Unavailable
        foreach (var badUnit in new[] { "ml", "sg", "brix", "plato", "" })
        {
            var res = sut.ComputeCorrection(
                baseHydrometer with
                {
                    InstrumentOffset = null,
                    InstrumentOffsetUnit = badUnit,
                }
            );
            Assert.Equal("Unavailable", res.State);
            Assert.Equal("hydrometer_temp_lyons", res.FormulaKey);
            Assert.Equal("UnsupportedInstrumentOffsetUnit", res.UnavailableReason);
        }

        // Hydrometer: null/null and null with SG/Brix/Plato -> 1.050 SG, CalibrationOffset stays null
        var hydroNullNull = sut.ComputeCorrection(baseHydrometer);
        Assert.Equal("Calculated", hydroNullNull.State);
        Assert.Equal(1.05000m, hydroNullNull.CorrectedValue);
        Assert.Equal("SG", hydroNullNull.CorrectedUnit);
        Assert.Null(capturingCalc.LastHydrometerRequest!.CalibrationOffset);
        Assert.Null(capturingCalc.LastHydrometerRequest.CalibrationOffsetUnit);

        foreach (
            var (unitCode, expectedEnum) in new[]
            {
                ("SG", GravityUnit.Sg),
                ("Brix", GravityUnit.Brix),
                ("Plato", GravityUnit.Plato),
            }
        )
        {
            var res = sut.ComputeCorrection(
                baseHydrometer with
                {
                    InstrumentOffset = null,
                    InstrumentOffsetUnit = unitCode,
                }
            );
            Assert.Equal("Calculated", res.State);
            Assert.Equal(1.05000m, res.CorrectedValue);
            Assert.Equal("SG", res.CorrectedUnit);
            Assert.Null(capturingCalc.LastHydrometerRequest!.CalibrationOffset);
            Assert.Equal(expectedEnum, capturingCalc.LastHydrometerRequest.CalibrationOffsetUnit);
        }

        // Hydrometer with -0.002 SG offset -> 1.048 SG
        var hydroOffset = sut.ComputeCorrection(
            baseHydrometer with
            {
                InstrumentOffset = -0.002m,
                InstrumentOffsetUnit = "SG",
            }
        );
        Assert.Equal("Calculated", hydroOffset.State);
        Assert.Equal(1.04800m, hydroOffset.CorrectedValue);
        Assert.Equal("SG", hydroOffset.CorrectedUnit);
    }

    private sealed class CapturingMeasurementCalculator : IMeasurementCorrectionCalculator
    {
        private readonly MeasurementCorrectionCalculator inner = new();

        public HydrometerCorrectionRequest? LastHydrometerRequest { get; private set; }
        public RefractometerCorrectionRequest? LastRefractometerRequest { get; private set; }

        public CalculationResult<GravityConversionData> ConvertGravity(
            GravityConversionRequest request
        ) => this.inner.ConvertGravity(request);

        public CalculationResult<HydrometerCorrectionData> CorrectHydrometerReading(
            HydrometerCorrectionRequest request
        )
        {
            this.LastHydrometerRequest = request;
            return this.inner.CorrectHydrometerReading(request);
        }

        public CalculationResult<RefractometerCorrectionData> CorrectRefractometerReading(
            RefractometerCorrectionRequest request
        )
        {
            this.LastRefractometerRequest = request;
            return this.inner.CorrectRefractometerReading(request);
        }
    }
}
