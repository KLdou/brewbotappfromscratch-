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
    public void Refractometer_before_alcohol_13_brix_wcf_104_yields_12_500_brix_and_alcohol_present_624_brix_yields_1_01117_SG()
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
        var fgOutcome = sut.ComputeCorrection(fgInput, selectedOg: ogInput);

        Assert.Equal("Calculated", fgOutcome.State);
        Assert.Equal("refractometer_terrill_cubic", fgOutcome.FormulaKey);
        Assert.Equal("1.0.0", fgOutcome.FormulaVersion);
        Assert.Equal(1.01117m, fgOutcome.CorrectedValue);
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

    private sealed class CapturingMeasurementCalculator : IMeasurementCorrectionCalculator
    {
        private readonly MeasurementCorrectionCalculator inner = new();

        public RefractometerCorrectionRequest? LastRefractometerRequest { get; private set; }

        public CalculationResult<GravityConversionData> ConvertGravity(
            GravityConversionRequest request
        ) => this.inner.ConvertGravity(request);

        public CalculationResult<HydrometerCorrectionData> CorrectHydrometerReading(
            HydrometerCorrectionRequest request
        ) => this.inner.CorrectHydrometerReading(request);

        public CalculationResult<RefractometerCorrectionData> CorrectRefractometerReading(
            RefractometerCorrectionRequest request
        )
        {
            this.LastRefractometerRequest = request;
            return this.inner.CorrectRefractometerReading(request);
        }
    }
}
