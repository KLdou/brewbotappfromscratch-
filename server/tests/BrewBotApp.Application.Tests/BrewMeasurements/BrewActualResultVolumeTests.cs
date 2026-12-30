using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using static BrewBotApp.Application.Tests.BrewMeasurements.BrewActualResultTestData;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewActualResultVolumeTests
{
    [Fact]
    public void Volumes_map_strictly_by_role_convert_liters_preserve_zero_and_never_substitute_packaged()
    {
        var calc = CreateRealCalculator();

        var res = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    VolumeSelection("PreBoilVolume", 21.45m, "L", "PreBoil"),
                    VolumeSelection("PostBoilVolume", 0.001m, "ml", "PostBoil"),
                    VolumeSelection("IntoFermenterVolume", 0m, "ml", "IntoFermenter"),
                    VolumeSelection("PackagedVolume", 18500m, "ml", "Packaging"),
                ],
                null,
                []
            )
        );

        Assert.True(res.IsSuccess);
        var snap = res.Value!;
        Assert.Equal(21450m, snap.PreBoilMl);
        Assert.Equal(0.00m, snap.PostBoilMl);
        Assert.Equal(0m, snap.IntoFermenterMl);
        Assert.Equal(18500m, snap.PackagedMl);

        // Packaged only -> does not substitute into other volume fields
        var packagedOnly = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [VolumeSelection("PackagedVolume", 18500m, "ml", "Packaging")],
                null,
                []
            )
        );
        Assert.True(packagedOnly.IsSuccess);
        Assert.Null(packagedOnly.Value!.PreBoilMl);
        Assert.Null(packagedOnly.Value.PostBoilMl);
        Assert.Null(packagedOnly.Value.IntoFermenterMl);
        Assert.Equal(18500m, packagedOnly.Value.PackagedMl);

        // Unusable unit -> Unavailable correction, null volume
        var badUnit = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [VolumeSelection("PreBoilVolume", 20m, "barrels", "PreBoil")],
                null,
                []
            )
        );
        Assert.True(badUnit.IsSuccess);
        Assert.Null(badUnit.Value!.PreBoilMl);
        Assert.Equal(
            "Unavailable",
            badUnit.Value.MeasurementInputs.Single().CorrectionOutcome.State
        );
        Assert.Contains("PRE_BOIL_VOLUME_CORRECTION_UNAVAILABLE", badUnit.Value.MissingInputCodes);
    }

    [Fact]
    public void Numeric_18_6_bounds_reject_overflow_and_seventh_decimal_without_truncation_or_losing_correction()
    {
        var calc = CreateRealCalculator();

        // 1_000_000_000_000 ml fits numeric(28,12) correction, but NOT numeric(18,6) result
        var overflow = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [VolumeSelection("PreBoilVolume", 1_000_000_000_000m, "ml", "PreBoil")],
                null,
                []
            )
        );
        Assert.True(overflow.IsSuccess);
        Assert.Null(overflow.Value!.PreBoilMl);
        Assert.Contains("PRE_BOIL_VOLUME_UNREPRESENTABLE", overflow.Value.MissingInputCodes);
        var corr = overflow.Value.MeasurementInputs.Single().CorrectionOutcome;
        Assert.Equal("Calculated", corr.State);
        Assert.Equal(1_000_000_000_000m, corr.CorrectedValue);

        // 999_999_999_999.99 ml fits numeric(18,6)
        var maxFit = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [VolumeSelection("PreBoilVolume", 999_999_999_999.99m, "ml", "PreBoil")],
                null,
                []
            )
        );
        Assert.True(maxFit.IsSuccess);
        Assert.Equal(999_999_999_999.99m, maxFit.Value!.PreBoilMl);

        // 7th fractional digit returned by correction service -> unrepresentable in numeric(18,6), not truncated
        var stubCorr = new StubCorrectionService(
            new BrewMeasurementCorrectionOutcome(
                DeterministicGuid("seven-dec"),
                "unit_conversion_volume",
                "1.0.0",
                "Calculated",
                123.1234567m,
                "ml",
                null,
                null,
                null,
                null
            )
        );
        var calcWithStub = new BrewActualResultCalculator(
            stubCorr,
            new MeasurementCorrectionCalculator(),
            new BrewRecipeAndBatchCalculator()
        );
        var seventh = calcWithStub.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    VolumeSelection(
                        "PreBoilVolume",
                        123.1234567m,
                        "ml",
                        "PreBoil",
                        revisionId: DeterministicGuid("seven-dec")
                    ),
                ],
                null,
                []
            )
        );
        Assert.True(seventh.IsSuccess);
        Assert.Null(seventh.Value!.PreBoilMl);
        Assert.Contains("PRE_BOIL_VOLUME_UNREPRESENTABLE", seventh.Value.MissingInputCodes);
        Assert.Equal(
            123.1234567m,
            seventh.Value.MeasurementInputs.Single().CorrectionOutcome.CorrectedValue
        );
    }

    [Fact]
    public void Unrepresentable_1e12_ml_volume_preserves_valid_correction_and_independent_og_fg_abv()
    {
        var calc = CreateRealCalculator();

        var res = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol"),
                    HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent"),
                    VolumeSelection("PostBoilVolume", 1_000_000_000_000m, "ml", "PostBoil"),
                ],
                null,
                []
            )
        );

        Assert.True(res.IsSuccess);
        var snap = res.Value!;
        Assert.Null(snap.PostBoilMl);
        Assert.Contains("POST_BOIL_VOLUME_UNREPRESENTABLE", snap.MissingInputCodes);

        var volumeInput = Assert.Single(snap.MeasurementInputs, i => i.Role == "PostBoilVolume");
        Assert.Equal("Calculated", volumeInput.CorrectionOutcome.State);
        Assert.Equal(1_000_000_000_000m, volumeInput.CorrectionOutcome.CorrectedValue);
        Assert.Equal("ml", volumeInput.CorrectionOutcome.CorrectedUnit);
        Assert.Null(volumeInput.CorrectionOutcome.UnavailableReason);

        Assert.Equal(12.387m, snap.OgBrix);
        Assert.Equal(2.561m, snap.FgBrix);
        Assert.Equal(5.32m, snap.AbvPercent);
        Assert.Equal("asbc_balling_abv", snap.AbvMethod);
        Assert.Equal("1.0.0", snap.AbvFormulaVersion);
        Assert.DoesNotContain("ABV_UNREPRESENTABLE", snap.MissingInputCodes);
    }

    private sealed class StubCorrectionService(BrewMeasurementCorrectionOutcome outcome)
        : IBrewMeasurementCorrectionService
    {
        public BrewMeasurementCorrectionOutcome ComputeCorrection(
            BrewMeasurementCorrectionInput target,
            BrewMeasurementCorrectionInput? selectedOg = null
        ) => outcome with { MeasurementRevisionId = target.RevisionId };
    }
}
