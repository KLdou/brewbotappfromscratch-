using System.Globalization;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Units;
using static BrewBotApp.Application.Tests.BrewMeasurements.BrewActualResultTestData;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewMeasurementNumericTests
{
    private static readonly DateOnly observedDate = new(2026, 12, 20);

    [Theory]
    [InlineData("0", true)]
    [InlineData("-0.0000000000000", true)]
    [InlineData("12.0000000000000", true)]
    [InlineData("1.123456789012", true)]
    [InlineData("1.123456789012000", true)]
    [InlineData("1.1234567890123", false)]
    [InlineData("1.1234567890124", false)]
    [InlineData("-1.123456789012", true)]
    [InlineData("-1.1234567890123", false)]
    [InlineData("9999999999999999.999999999999", true)]
    [InlineData("-9999999999999999.999999999999", true)]
    [InlineData("10000000000000000", false)]
    [InlineData("-10000000000000000", false)]
    public void Numeric_28_12_fit_via_raw_value_validation_is_exact_without_rounding_and_culture_independent(
        string valueText,
        bool expectedValid
    )
    {
        var value = decimal.Parse(valueText, CultureInfo.InvariantCulture);

        foreach (var cultureName in new[] { "", "de-DE", "tr-TR" })
        {
            var originalCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var ok = BrewMeasurementWriteValidation.TryValidateRawValueForUnit(
                    "Density",
                    "Brix",
                    value,
                    out var error
                );
                Assert.Equal(expectedValid, ok);
                if (expectedValid)
                {
                    Assert.Null(error);
                }
                else
                {
                    Assert.NotNull(error);
                    Assert.Equal(CommandFailureKind.InvalidRequest, error!.Kind);
                    Assert.Equal("RawValue", error.Field);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("-0.0000000", true)]
    [InlineData("12.0000000", true)]
    [InlineData("12.0000001", false)]
    [InlineData("12.0000004", false)]
    [InlineData("-12.123456", true)]
    [InlineData("-12.12345600", true)]
    [InlineData("-12.1234567", false)]
    [InlineData("999999999999.999999", true)]
    [InlineData("1000000000000", false)]
    public void Numeric_18_6_fit_via_temperature_validation_is_exact_without_rounding_and_culture_independent(
        string valueText,
        bool expectedValid
    )
    {
        var temp = decimal.Parse(valueText, CultureInfo.InvariantCulture);
        var cmd = new RecordBrewMeasurementCommand(
            "num-18-6-key",
            SessionId,
            1L,
            new BrewObservationInput(
                "Density",
                1.050m,
                observedDate,
                "SG",
                "Hydrometer",
                ObservedTimeZone: "UTC",
                Stage: "PostBoil",
                FermentationContext: "BeforeAlcohol",
                TemperatureC: temp
            )
        );

        foreach (var cultureName in new[] { "", "de-DE", "tr-TR" })
        {
            var originalCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var ok = BrewMeasurementWriteValidation.TryValidateRecord(
                    cmd,
                    out _,
                    out var error
                );
                Assert.Equal(expectedValid, ok);
                if (!expectedValid)
                {
                    Assert.NotNull(error);
                    Assert.Equal(CommandFailureKind.InvalidRequest, error!.Kind);
                    Assert.Equal("TemperatureC", error.Field);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }
    }

    [Fact]
    public void Numeric_18_6_and_28_12_consistency_across_calculator_and_correction_service()
    {
        var calc = CreateRealCalculator();

        // Trailing zeros 12.0000000m fits (18,6) in calculator; 12.0000001m does not
        var hopValid = HopUsage(
            "Magnum",
            30m,
            "g",
            "WholeLeaf",
            12.0000000m,
            BoilStartUtc.AddMinutes(30)
        );
        var okCalc = calc.Calculate(BaseFactsWithUsages(hopValid));
        Assert.True(okCalc.IsSuccess);
        Assert.Equal(41.52m, okCalc.Value!.Ibu);

        var hopExcess = hopValid with { AlphaAcidPercent = 12.0000001m };
        var blockedCalc = calc.Calculate(BaseFactsWithUsages(hopExcess));
        Assert.True(blockedCalc.IsSuccess);
        Assert.Null(blockedCalc.Value!.Ibu);
        Assert.Contains(
            $"USAGE_ALPHA_ACID_MISSING:{hopExcess.UsageId:D}",
            blockedCalc.Value.MissingInputCodes
        );

        // Correction service: volume conversion fitting (28,12) vs overflowing (28,12)
        var corrSvc = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );
        var validVol = corrSvc.ComputeCorrection(
            new BrewMeasurementCorrectionInput(
                DeterministicGuid("num-vol-ok"),
                "Volume",
                20.123456789m,
                "L",
                "Volumetric",
                "PostBoil",
                "NotApplicable",
                null,
                null,
                null,
                null,
                null
            ),
            null
        );
        Assert.Equal("Calculated", validVol.State);
        Assert.Equal(20123.46m, validVol.CorrectedValue);
        Assert.Equal("ml", validVol.CorrectedUnit);

        var overflowVol = corrSvc.ComputeCorrection(
            new BrewMeasurementCorrectionInput(
                DeterministicGuid("num-vol-overflow"),
                "Volume",
                9_999_999_999_999_999m,
                "L",
                "Volumetric",
                "PostBoil",
                "NotApplicable",
                null,
                null,
                null,
                null,
                null
            ),
            null
        );
        Assert.Equal("Unavailable", overflowVol.State);
        Assert.Equal("CorrectedValueOutOfNumericRange", overflowVol.UnavailableReason);
    }
}
