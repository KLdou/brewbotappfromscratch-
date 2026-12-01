using System;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Units;
using Xunit;

namespace BrewBotApp.BrewingCalculations.Tests.Units;

public sealed class UnitConversionCalculatorTests
{
    private readonly UnitConversionCalculator calculator = new();

    [Fact]
    public void NullRequests_ThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => this.calculator.ConvertTemperature(null!));
        Assert.Throws<ArgumentNullException>(() => this.calculator.ConvertVolume(null!));
        Assert.Throws<ArgumentNullException>(() => this.calculator.ConvertMass(null!));
        Assert.Throws<ArgumentNullException>(() => this.calculator.ConvertPressure(null!));
        Assert.Throws<ArgumentNullException>(() => this.calculator.ConvertColor(null!));
    }

    [Fact]
    public void ConvertTemperature_MatchesExactSiNistAndRejectsBelowAbsoluteZero()
    {
        CalculationResult<TemperatureConversionData> boiling = this.calculator.ConvertTemperature(
            new TemperatureConversionRequest(100.0m, TemperatureUnit.Celsius)
        );

        Assert.Equal(CalculationStatus.Success, boiling.Status);
        Assert.Equal(212.00m, boiling.Data!.Fahrenheit.Value);
        Assert.Equal(373.15m, boiling.Data.Kelvin.Value);
        Assert.Contains(
            boiling.FormulasUsed,
            f => f.FormulaKey == "unit_conversion_temperature" && f.FormulaVersion == "1.0.0"
        );

        CalculationResult<TemperatureConversionData> room = this.calculator.ConvertTemperature(
            new TemperatureConversionRequest(68.0m, TemperatureUnit.Fahrenheit)
        );
        Assert.Equal(20.00m, room.Data!.Celsius.Value);

        CalculationResult<TemperatureConversionData> invalid = this.calculator.ConvertTemperature(
            new TemperatureConversionRequest(-300m, TemperatureUnit.Celsius)
        );
        Assert.Equal(CalculationStatus.InvalidInput, invalid.Status);
        Assert.Contains(invalid.Errors, e => e.Code == DiagnosticCodes.OutOfRangeTemperature);
    }

    [Fact]
    public void ConvertVolume_MatchesExactNistUsGallonAndRoundTrips()
    {
        CalculationResult<VolumeConversionData> galToMl = this.calculator.ConvertVolume(
            new VolumeConversionRequest(5.0m, VolumeUnit.UsGallon)
        );

        Assert.Equal(CalculationStatus.Success, galToMl.Status);
        Assert.Equal(18927.06m, galToMl.Data!.Milliliters.Value);
        Assert.Equal(18.9271m, galToMl.Data.Liters.Value);
        Assert.Equal(20.0000m, galToMl.Data.UsQuarts.Value);
        Assert.Equal(640.000m, galToMl.Data.UsFluidOunces.Value);
        Assert.Contains(
            galToMl.FormulasUsed,
            f => f.FormulaKey == "unit_conversion_volume" && f.FormulaVersion == "1.0.0"
        );

        CalculationResult<VolumeConversionData> invalid = this.calculator.ConvertVolume(
            new VolumeConversionRequest(-1m, VolumeUnit.Liter)
        );
        Assert.Equal(CalculationStatus.InvalidInput, invalid.Status);
        Assert.Contains(invalid.Errors, e => e.Code == DiagnosticCodes.NegativeVolume);
    }

    [Fact]
    public void ConvertMass_MatchesExactPoundAndOunceAndRejectsNegative()
    {
        CalculationResult<MassConversionData> lbToG = this.calculator.ConvertMass(
            new MassConversionRequest(10.0m, MassUnit.Pound)
        );

        Assert.Equal(CalculationStatus.Success, lbToG.Status);
        Assert.Equal(4535.92m, lbToG.Data!.Grams.Value);
        Assert.Equal(4.5359m, lbToG.Data.Kilograms.Value);
        Assert.Equal(160.0000m, lbToG.Data.Ounces.Value);
        Assert.Contains(
            lbToG.FormulasUsed,
            f => f.FormulaKey == "unit_conversion_mass" && f.FormulaVersion == "1.0.0"
        );

        CalculationResult<MassConversionData> invalid = this.calculator.ConvertMass(
            new MassConversionRequest(-5m, MassUnit.Gram)
        );
        Assert.Equal(CalculationStatus.InvalidInput, invalid.Status);
        Assert.Contains(invalid.Errors, e => e.Code == DiagnosticCodes.NegativeMass);
    }

    [Fact]
    public void ConvertPressure_MatchesExactPsiBarKpaAndRejectsBelowVacuum()
    {
        CalculationResult<PressureConversionData> psiToBar = this.calculator.ConvertPressure(
            new PressureConversionRequest(12.0m, PressureUnit.Psi)
        );

        Assert.Equal(CalculationStatus.Success, psiToBar.Status);
        Assert.Equal(0.8274m, psiToBar.Data!.Bar.Value);
        Assert.Equal(82.74m, psiToBar.Data.Kilopascals.Value);
        Assert.Contains(
            psiToBar.FormulasUsed,
            f => f.FormulaKey == "unit_conversion_pressure" && f.FormulaVersion == "1.0.0"
        );

        CalculationResult<PressureConversionData> belowVacuum = this.calculator.ConvertPressure(
            new PressureConversionRequest(-1.5m, PressureUnit.Bar)
        );
        Assert.Equal(CalculationStatus.InvalidInput, belowVacuum.Status);
        Assert.Contains(belowVacuum.Errors, e => e.Code == DiagnosticCodes.OutOfRangePressure);
    }

    [Fact]
    public void ConvertColor_MatchesEbcSrm197AndRejectsNegative()
    {
        CalculationResult<ColorConversionData> ebcToSrm = this.calculator.ConvertColor(
            new ColorConversionRequest(19.70m, ColorUnit.Ebc)
        );

        Assert.Equal(CalculationStatus.Success, ebcToSrm.Status);
        Assert.Equal(10.00m, ebcToSrm.Data!.Srm.Value);
        Assert.Contains(
            ebcToSrm.FormulasUsed,
            f => f.FormulaKey == "unit_conversion_color_ebc_srm" && f.FormulaVersion == "1.0.0"
        );

        CalculationResult<ColorConversionData> invalid = this.calculator.ConvertColor(
            new ColorConversionRequest(-1m, ColorUnit.Srm)
        );
        Assert.Equal(CalculationStatus.InvalidInput, invalid.Status);
        Assert.Contains(invalid.Errors, e => e.Code == DiagnosticCodes.OutOfRangeColor);
    }
}
