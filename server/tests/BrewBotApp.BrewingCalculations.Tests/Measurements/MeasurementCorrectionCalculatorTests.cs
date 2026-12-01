using System;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Measurements;
using Xunit;

namespace BrewBotApp.BrewingCalculations.Tests.Measurements;

public sealed class MeasurementCorrectionCalculatorTests
{
    private readonly MeasurementCorrectionCalculator calculator = new();

    [Fact]
    public void ConvertGravity_NullRequest_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => this.calculator.ConvertGravity(null!));
    }

    [Fact]
    public void CorrectHydrometerReading_NullRequest_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => this.calculator.CorrectHydrometerReading(null!));
    }

    [Fact]
    public void CorrectRefractometerReading_NullRequest_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            this.calculator.CorrectRefractometerReading(null!)
        );
    }

    // Reference: ASBC 20C/20C tables / Lincoln approximation
    [Theory]
    [InlineData(0.0, 1.00000)]
    [InlineData(12.0, 1.04838)]
    [InlineData(20.0, 1.08298)]
    public void ConvertGravity_FromPlato_MatchesReferenceSg(double platoInput, double expectedSg)
    {
        decimal plato = (decimal)platoInput;
        decimal expected = (decimal)expectedSg;

        CalculationResult<GravityConversionData> result = this.calculator.ConvertGravity(
            new GravityConversionRequest(plato, GravityUnit.Plato)
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Errors);
        Assert.Empty(result.MissingInputs);
        Assert.NotNull(result.Data);
        Assert.Equal(plato, result.Data.RawValue);
        Assert.Equal(GravityUnit.Plato, result.Data.RawUnit);
        Assert.Equal(MetricStatus.Calculated, result.Data.Sg.Status);
        Assert.Equal(expected, result.Data.Sg.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "plato_to_sg_lincoln" && f.FormulaVersion == "1.0.0"
        );
    }

    // Reference: ASBC Beer-4 cubic polynomial & Brewer's Friend Brix polynomial
    [Fact]
    public void ConvertGravity_FromSg1050_MatchesReferencePlatoAndBrix()
    {
        CalculationResult<GravityConversionData> result = this.calculator.ConvertGravity(
            new GravityConversionRequest(1.05000m, GravityUnit.Sg)
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(1.05000m, result.Data.RawValue);
        Assert.Equal(1.05000m, result.Data.Sg.Value);
        Assert.Equal(12.388m, result.Data.Plato.Value);
        Assert.Equal(12.387m, result.Data.Brix.Value);
        Assert.Contains(result.FormulasUsed, f => f.FormulaKey == "sg_to_plato_asbc");
        Assert.Contains(result.FormulasUsed, f => f.FormulaKey == "sg_to_brix_poly");
    }

    [Fact]
    public void ConvertGravity_WaterZeroPoint_ReturnsExactZeroExtractAndUnitSg()
    {
        CalculationResult<GravityConversionData> fromSg = this.calculator.ConvertGravity(
            new GravityConversionRequest(1.000m, GravityUnit.Sg)
        );

        Assert.Equal(CalculationStatus.Success, fromSg.Status);
        Assert.NotNull(fromSg.Data);
        Assert.Equal(0m, fromSg.Data.Brix.Value);
        Assert.Equal(0m, fromSg.Data.Plato.Value);
    }

    [Theory]
    [InlineData(2.0)]
    [InlineData(8.5)]
    [InlineData(12.0)]
    [InlineData(18.0)]
    [InlineData(25.0)]
    public void ConvertGravity_RoundTrip_BrixToSgAndBack_IsAccurate(double initialBrixDouble)
    {
        decimal initialBrix = (decimal)initialBrixDouble;

        CalculationResult<GravityConversionData> toSg = this.calculator.ConvertGravity(
            new GravityConversionRequest(initialBrix, GravityUnit.Brix)
        );
        Assert.Equal(CalculationStatus.Success, toSg.Status);
        Assert.NotNull(toSg.Data?.Sg.Value);

        CalculationResult<GravityConversionData> backToBrix = this.calculator.ConvertGravity(
            new GravityConversionRequest(toSg.Data.Sg.Value.Value, GravityUnit.Sg)
        );
        Assert.Equal(CalculationStatus.Success, backToBrix.Status);
        Assert.NotNull(backToBrix.Data?.Brix.Value);

        decimal diff = Math.Abs(backToBrix.Data.Brix.Value.Value - initialBrix);
        Assert.InRange(diff, 0m, 0.02m);
    }

    [Theory]
    [InlineData(1.010)]
    [InlineData(1.048)]
    [InlineData(1.080)]
    [InlineData(1.120)]
    public void ConvertGravity_RoundTrip_SgToPlatoAndBack_IsAccurate(double initialSgDouble)
    {
        decimal initialSg = (decimal)initialSgDouble;

        CalculationResult<GravityConversionData> toPlato = this.calculator.ConvertGravity(
            new GravityConversionRequest(initialSg, GravityUnit.Sg)
        );
        Assert.Equal(CalculationStatus.Success, toPlato.Status);
        Assert.NotNull(toPlato.Data?.Plato.Value);

        CalculationResult<GravityConversionData> backToSg = this.calculator.ConvertGravity(
            new GravityConversionRequest(toPlato.Data.Plato.Value.Value, GravityUnit.Plato)
        );
        Assert.Equal(CalculationStatus.Success, backToSg.Status);
        Assert.NotNull(backToSg.Data?.Sg.Value);

        decimal diff = Math.Abs(backToSg.Data.Sg.Value.Value - initialSg);
        Assert.InRange(diff, 0m, 0.0002m);
    }

    [Fact]
    public void ConvertGravity_ImpossibleSg_ReturnsInvalidInputWithAgentDiagnostics()
    {
        CalculationResult<GravityConversionData> result = this.calculator.ConvertGravity(
            new GravityConversionRequest(1050m, GravityUnit.Sg)
        );

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Null(result.Data);
        CalculationDiagnostic error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.OutOfRangeGravity, error.Code);
        Assert.Equal(nameof(GravityConversionRequest.Value), error.Field);
        Assert.False(string.IsNullOrWhiteSpace(error.ClarificationHint));
        Assert.False(string.IsNullOrWhiteSpace(error.RecommendedQuestion));
    }

    // Reference: Christopher Lyons (1995) Hydrometer Temperature Correction
    [Fact]
    public void CorrectHydrometerReading_30CWith20CCalibration_MatchesLyonsReference()
    {
        HydrometerCorrectionRequest request = new(
            RawValue: 1.05000m,
            RawUnit: GravityUnit.Sg,
            SampleTempC: 30.0m,
            CalibrationTempC: 20.0m
        );

        CalculationResult<HydrometerCorrectionData> result =
            this.calculator.CorrectHydrometerReading(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(1.05000m, result.Data.RawValue);
        Assert.Equal(GravityUnit.Sg, result.Data.RawUnit);
        Assert.Equal(1.05260m, result.Data.CorrectedSg.Value);
        Assert.Equal(0.00260m, result.Data.TemperatureCorrectionSg.Value);
        Assert.Equal(MetricStatus.Unavailable, result.Data.OffsetCorrectionSg.Status);
        Assert.Null(result.Data.OffsetCorrectionSg.Value);
        Assert.Contains(result.FormulasUsed, f => f.FormulaKey == "hydrometer_temp_lyons");
    }

    [Fact]
    public void CorrectHydrometerReading_WithSgAndBrixCalibrationOffsets_AppliesAdditiveCorrectionWithoutMutatingRaw()
    {
        HydrometerCorrectionRequest sgOffsetRequest = new(
            RawValue: 1.05000m,
            RawUnit: GravityUnit.Sg,
            SampleTempC: 20.0m,
            CalibrationTempC: 20.0m,
            CalibrationOffset: -0.002m,
            CalibrationOffsetUnit: GravityUnit.Sg
        );

        CalculationResult<HydrometerCorrectionData> sgResult =
            this.calculator.CorrectHydrometerReading(sgOffsetRequest);

        Assert.Equal(CalculationStatus.Success, sgResult.Status);
        Assert.NotNull(sgResult.Data);
        Assert.Equal(1.05000m, sgResult.Data.RawValue);
        Assert.Equal(1.04800m, sgResult.Data.CorrectedSg.Value);
        Assert.Equal(-0.00200m, sgResult.Data.OffsetCorrectionSg.Value);

        HydrometerCorrectionRequest brixOffsetRequest = new(
            RawValue: 1.05000m,
            RawUnit: GravityUnit.Sg,
            SampleTempC: 20.0m,
            CalibrationTempC: 20.0m,
            CalibrationOffset: -0.5m,
            CalibrationOffsetUnit: GravityUnit.Brix
        );

        CalculationResult<HydrometerCorrectionData> brixResult =
            this.calculator.CorrectHydrometerReading(brixOffsetRequest);

        Assert.Equal(CalculationStatus.Success, brixResult.Status);
        Assert.NotNull(brixResult.Data?.CorrectedBrix.Value);
        Assert.InRange(brixResult.Data.CorrectedBrix.Value.Value, 11.87m, 11.90m);
        Assert.Equal(MetricStatus.Calculated, brixResult.Data.OffsetCorrectionSg.Status);
    }

    [Fact]
    public void CorrectHydrometerReading_MissingTemperatures_ReturnsUnavailableWithoutHiddenDefaults()
    {
        HydrometerCorrectionRequest request = new(
            RawValue: 1.050m,
            RawUnit: GravityUnit.Sg,
            SampleTempC: null,
            CalibrationTempC: null
        );

        CalculationResult<HydrometerCorrectionData> result =
            this.calculator.CorrectHydrometerReading(request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Empty(result.Errors);
        Assert.Equal(2, result.MissingInputs.Count);
        Assert.Contains(
            result.MissingInputs,
            m =>
                m.Code == DiagnosticCodes.MissingSampleTemperature
                && m.Field == nameof(HydrometerCorrectionRequest.SampleTempC)
        );
        Assert.Contains(
            result.MissingInputs,
            m =>
                m.Code == DiagnosticCodes.MissingCalibrationTemperature
                && m.Field == nameof(HydrometerCorrectionRequest.CalibrationTempC)
        );
        Assert.NotNull(result.Data);
        Assert.Null(result.Data.CorrectedSg.Value);
        Assert.Equal(MetricStatus.Unavailable, result.Data.CorrectedSg.Status);
    }

    [Fact]
    public void CorrectHydrometerReading_HighSampleTemperature_AddsWarning()
    {
        HydrometerCorrectionRequest request = new(
            RawValue: 1.050m,
            RawUnit: GravityUnit.Sg,
            SampleTempC: 60.0m,
            CalibrationTempC: 20.0m
        );

        CalculationResult<HydrometerCorrectionData> result =
            this.calculator.CorrectHydrometerReading(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Contains(
            result.Warnings,
            w => w.Code == DiagnosticCodes.HighSampleTemperatureWarning
        );
    }

    // Reference: Sean Terrill (2011) Wort Correction Factor
    [Fact]
    public void CorrectRefractometerReading_BeforeAlcohol_AppliesWcfAndOffset()
    {
        RefractometerCorrectionRequest request = new(
            RawValue: 13.00m,
            Stage: FermentationStage.BeforeAlcohol,
            WortCorrectionFactor: 1.04m
        );

        CalculationResult<RefractometerCorrectionData> result =
            this.calculator.CorrectRefractometerReading(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(13.00m, result.Data.RawValue);
        Assert.Equal(GravityUnit.Brix, result.Data.RawUnit);
        Assert.Equal(12.500m, result.Data.CorrectedBrix.Value);
        Assert.Equal(1.05048m, result.Data.CorrectedSg.Value);
        Assert.Equal(MetricStatus.Unavailable, result.Data.EstimatedAbvPercent.Status);
        Assert.Null(result.Data.EstimatedAbvPercent.Value);
    }

    // Reference: Sean Terrill (2011) Cubic Refractometer FG Equation
    [Fact]
    public void CorrectRefractometerReading_AlcoholPresent_TerrillCubic_MatchesReference()
    {
        RefractometerCorrectionRequest request = new(
            RawValue: 6.00m,
            Stage: FermentationStage.AlcoholPresent,
            WortCorrectionFactor: 1.00m,
            OriginalExtractBrix: 12.50m,
            AlcoholModel: RefractometerAlcoholModel.TerrillCubic
        );

        CalculationResult<RefractometerCorrectionData> result =
            this.calculator.CorrectRefractometerReading(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Warnings);
        Assert.NotNull(result.Data);
        Assert.Equal(6.00m, result.Data.RawValue);
        Assert.Equal(1.01117m, result.Data.CorrectedSg.Value);
        Assert.Equal(MetricStatus.Calculated, result.Data.RealExtractPlato.Status);
        Assert.Equal(MetricStatus.Calculated, result.Data.EstimatedAbvPercent.Status);
        Assert.InRange(result.Data.EstimatedAbvPercent.Value!.Value, 5.15m, 5.30m);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "refractometer_terrill_cubic" && f.FormulaVersion == "1.0.0"
        );
    }

    // Reference: Petr Novotny (2017) Linear Refractometer Alcohol Correction
    [Fact]
    public void CorrectRefractometerReading_AlcoholPresent_NovotnyLinear_MatchesReference()
    {
        RefractometerCorrectionRequest request = new(
            RawValue: 6.00m,
            Stage: FermentationStage.AlcoholPresent,
            WortCorrectionFactor: 1.00m,
            OriginalExtractBrix: 12.50m,
            AlcoholModel: RefractometerAlcoholModel.NovotnyLinear
        );

        CalculationResult<RefractometerCorrectionData> result =
            this.calculator.CorrectRefractometerReading(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(1.00829m, result.Data.CorrectedSg.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "refractometer_novotny_linear" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CorrectRefractometerReading_AlcoholPresent_MissingOgAndWcf_ReturnsUnavailableAndNeverUsesRawBrix()
    {
        RefractometerCorrectionRequest request = new(
            RawValue: 6.50m,
            Stage: FermentationStage.AlcoholPresent,
            WortCorrectionFactor: null,
            OriginalExtractBrix: null,
            OriginalGravitySg: null
        );

        CalculationResult<RefractometerCorrectionData> result =
            this.calculator.CorrectRefractometerReading(request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Empty(result.Errors);
        Assert.Equal(2, result.MissingInputs.Count);

        CalculationDiagnostic missingOg = Assert.Single(
            result.MissingInputs,
            d => d.Code == DiagnosticCodes.MissingOriginalExtractForAlcoholRefractometer
        );
        Assert.Equal(nameof(RefractometerCorrectionRequest.OriginalExtractBrix), missingOg.Field);
        Assert.False(string.IsNullOrWhiteSpace(missingOg.ClarificationHint));
        Assert.False(string.IsNullOrWhiteSpace(missingOg.RecommendedQuestion));

        Assert.Contains(
            result.MissingInputs,
            d => d.Code == DiagnosticCodes.MissingWortCorrectionFactor
        );
        Assert.NotNull(result.Data);
        Assert.Equal(6.50m, result.Data.RawValue);
        Assert.Null(result.Data.CorrectedSg.Value);
        Assert.Null(result.Data.CorrectedBrix.Value);
        Assert.Equal(MetricStatus.Unavailable, result.Data.CorrectedSg.Status);
    }

    [Fact]
    public void CorrectRefractometerReading_IncompatibleRawUnitSg_ReturnsInvalidInputWithAllowedValues()
    {
        RefractometerCorrectionRequest request = new(
            RawValue: 1.050m,
            Stage: FermentationStage.BeforeAlcohol,
            WortCorrectionFactor: 1.04m,
            RawUnit: GravityUnit.Sg
        );

        CalculationResult<RefractometerCorrectionData> result =
            this.calculator.CorrectRefractometerReading(request);

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Null(result.Data);
        CalculationDiagnostic error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.IncompatibleUnit, error.Code);
        Assert.Equal(nameof(RefractometerCorrectionRequest.RawUnit), error.Field);
        Assert.NotNull(error.AllowedValues);
        Assert.Contains("Brix", error.AllowedValues);
    }

    [Fact]
    public void CorrectRefractometerReading_ConflictingOgBrixAndOgSg_ReturnsInvalidInput()
    {
        RefractometerCorrectionRequest request = new(
            RawValue: 6.00m,
            Stage: FermentationStage.AlcoholPresent,
            WortCorrectionFactor: 1.04m,
            OriginalExtractBrix: 12.00m,
            OriginalGravitySg: 1.070m
        );

        CalculationResult<RefractometerCorrectionData> result =
            this.calculator.CorrectRefractometerReading(request);

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Null(result.Data);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.ConflictingInputs);
    }

    [Fact]
    public void CorrectRefractometerReading_EarlyFermentationWithTerrill_EmitsAccuracyWarning()
    {
        RefractometerCorrectionRequest request = new(
            RawValue: 10.50m,
            Stage: FermentationStage.AlcoholPresent,
            WortCorrectionFactor: 1.00m,
            OriginalExtractBrix: 12.50m,
            AlcoholModel: RefractometerAlcoholModel.TerrillCubic
        );

        CalculationResult<RefractometerCorrectionData> result =
            this.calculator.CorrectRefractometerReading(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Contains(
            result.Warnings,
            w => w.Code == DiagnosticCodes.RefractometerEarlyFermentationAccuracyWarning
        );
    }

    [Fact]
    public void CorrectRefractometerReading_ReadingExceedsOriginalExtract_ReturnsInvalidInput()
    {
        RefractometerCorrectionRequest request = new(
            RawValue: 14.00m,
            Stage: FermentationStage.AlcoholPresent,
            WortCorrectionFactor: 1.00m,
            OriginalExtractBrix: 12.00m
        );

        CalculationResult<RefractometerCorrectionData> result =
            this.calculator.CorrectRefractometerReading(request);

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Contains(
            result.Errors,
            e => e.Code == DiagnosticCodes.FinalGravityExceedsOriginalGravity
        );
    }
}
