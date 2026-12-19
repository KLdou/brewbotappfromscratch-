using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using static BrewBotApp.Application.Tests.BrewMeasurements.BrewActualResultTestData;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewActualResultAlcoholTests
{
    [Fact]
    public void Og_1050_and_fg_1010_produce_5_32_abv_with_single_scale_args_and_no_attenuation()
    {
        var measCalc = new MeasurementCorrectionCalculator();
        var corrSvc = new BrewMeasurementCorrectionService(
            measCalc,
            new UnitConversionCalculator()
        );
        var recorder = new RecordingRecipeCalculator(new BrewRecipeAndBatchCalculator());
        var calc = new BrewActualResultCalculator(corrSvc, measCalc, recorder);

        var res = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol"),
                    HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent"),
                ],
                null,
                []
            )
        );

        Assert.True(res.IsSuccess);
        var snap = res.Value!;
        Assert.Equal(5.32m, snap.AbvPercent);
        Assert.Equal("asbc_balling_abv", snap.AbvMethod);
        Assert.Equal("1.0.0", snap.AbvFormulaVersion);
        Assert.NotNull(snap.OgBrix);
        Assert.NotNull(snap.FgBrix);

        var req = Assert.Single(recorder.AlcoholRequests);
        Assert.Equal(1.050m, req.OriginalGravitySg);
        Assert.Null(req.OriginalGravityBrix);
        Assert.Equal(1.010m, req.MeasuredFinalGravitySg);
        Assert.Null(req.MeasuredFinalGravityBrix);
        Assert.Null(req.YeastApparentAttenuationPercent);
    }

    [Fact]
    public void Abv_formula_identity_comes_strictly_from_metric_not_formulas_used_position()
    {
        var measCalc = new MeasurementCorrectionCalculator();
        var corrSvc = new BrewMeasurementCorrectionService(
            measCalc,
            new UnitConversionCalculator()
        );
        var realRecipe = new BrewRecipeAndBatchCalculator();
        var recorder = new RecordingRecipeCalculator(realRecipe);
        var calc = new BrewActualResultCalculator(corrSvc, measCalc, recorder);

        var facts = new BrewActualResultFacts(
            UserId,
            SessionId,
            [
                HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol"),
                HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent"),
            ],
            null,
            []
        );

        // Case 1: Foreign formula first in FormulasUsed, valid asbc_balling_abv on AbvPercent metric -> ACCEPTED
        recorder.AlcoholOverride = req =>
        {
            var real = realRecipe.CalculateFermentationAndAlcohol(req);
            return real with
            {
                FormulasUsed =
                [
                    new FormulaMetadata("foreign_first_formula", "9.9.9", "Foreign"),
                    .. real.FormulasUsed,
                ],
            };
        };
        var ok = calc.Calculate(facts);
        Assert.True(ok.IsSuccess);
        Assert.Equal(5.32m, ok.Value!.AbvPercent);
        Assert.Equal("asbc_balling_abv", ok.Value.AbvMethod);
        Assert.Equal("1.0.0", ok.Value.AbvFormulaVersion);

        // Case 2: Valid asbc_balling_abv in FormulasUsed, but wrong/missing formula on AbvPercent metric -> REJECTED
        recorder.AlcoholOverride = req =>
        {
            var real = realRecipe.CalculateFermentationAndAlcohol(req);
            var badMetric = real.Data!.AbvPercent with
            {
                Formula = new FormulaMetadata("wrong_abv_formula", "1.0.0", "Wrong"),
            };
            return real with { Data = real.Data with { AbvPercent = badMetric } };
        };
        var bad = calc.Calculate(facts);
        Assert.True(bad.IsSuccess);
        Assert.Null(bad.Value!.AbvPercent);
        Assert.Null(bad.Value.AbvMethod);
        Assert.Null(bad.Value.AbvFormulaVersion);
        Assert.Contains("ABV_CALCULATION_UNAVAILABLE", bad.Value.MissingInputCodes);

        // Case 3: Forecast response (IsAlcoholFromMeasuredFg = false) -> REJECTED
        recorder.AlcoholOverride = req =>
        {
            var real = realRecipe.CalculateFermentationAndAlcohol(req);
            return real with { Data = real.Data! with { IsAlcoholFromMeasuredFg = false } };
        };
        var forecast = calc.Calculate(facts);
        Assert.True(forecast.IsSuccess);
        Assert.Null(forecast.Value!.AbvPercent);
        Assert.Null(forecast.Value.AbvMethod);

        // Case 4: Wrong unit ("ABV" instead of "%") -> REJECTED
        recorder.AlcoholOverride = req =>
        {
            var real = realRecipe.CalculateFermentationAndAlcohol(req);
            var badUnit = real.Data!.AbvPercent with { Unit = "ABV" };
            return real with { Data = real.Data with { AbvPercent = badUnit } };
        };
        var wrongUnit = calc.Calculate(facts);
        Assert.True(wrongUnit.IsSuccess);
        Assert.Null(wrongUnit.Value!.AbvPercent);
    }

    [Fact]
    public void Fg_above_og_excludes_abv_while_preserving_both_brix_points_and_single_density_converts_without_substituting_og_into_fg()
    {
        var calc = CreateRealCalculator();

        // FG > OG
        var inverted = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("OG", 1.040m, "PostBoil", "BeforeAlcohol"),
                    HydrometerSelection("FG", 1.050m, "Fermentation", "AlcoholPresent"),
                ],
                null,
                []
            )
        );
        Assert.True(inverted.IsSuccess);
        Assert.Null(inverted.Value!.AbvPercent);
        Assert.Null(inverted.Value.AbvMethod);
        Assert.NotNull(inverted.Value.OgBrix);
        Assert.NotNull(inverted.Value.FgBrix);
        Assert.Contains("ABV_CALCULATION_UNAVAILABLE", inverted.Value.MissingInputCodes);

        // Single OG only -> OgBrix populated via ConvertGravity, FgBrix remains null (never substituted from OG)
        var ogOnly = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol")],
                null,
                []
            )
        );
        Assert.True(ogOnly.IsSuccess);
        Assert.NotNull(ogOnly.Value!.OgBrix);
        Assert.Null(ogOnly.Value.FgBrix);
        Assert.Null(ogOnly.Value.AbvPercent);

        // Dry beer with negative FG Brix (SG = 0.998 -> negative Brix) is allowed; negative OG is forbidden
        var dryBeer = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol"),
                    HydrometerSelection("FG", 0.998m, "Fermentation", "AlcoholPresent"),
                ],
                null,
                []
            )
        );
        Assert.True(dryBeer.IsSuccess);
        Assert.NotNull(dryBeer.Value!.FgBrix);
        Assert.True(dryBeer.Value.FgBrix < 0m);
        Assert.NotNull(dryBeer.Value.AbvPercent);

        // Negative OG Brix forbidden
        var negOg = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [HydrometerSelection("OG", 0.998m, "PostBoil", "BeforeAlcohol")],
                null,
                []
            )
        );
        Assert.True(negOg.IsSuccess);
        Assert.Null(negOg.Value!.OgBrix);
    }

    [Fact]
    public void Refractometer_og_12_500_brix_and_fg_1_01117_sg_are_passed_as_single_scales_to_abv()
    {
        var measCalc = new MeasurementCorrectionCalculator();
        var corrSvc = new BrewMeasurementCorrectionService(
            measCalc,
            new UnitConversionCalculator()
        );
        var recorder = new RecordingRecipeCalculator(new BrewRecipeAndBatchCalculator());
        var calc = new BrewActualResultCalculator(corrSvc, measCalc, recorder);

        var res = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    RefractometerSelection("OG", 13.00m, "PostBoil", "BeforeAlcohol", 1.04m),
                    RefractometerSelection("FG", 6.24m, "Fermentation", "AlcoholPresent", 1.04m),
                ],
                null,
                []
            )
        );

        Assert.True(res.IsSuccess);
        var req = Assert.Single(recorder.AlcoholRequests);
        Assert.Equal(12.500m, req.OriginalGravityBrix);
        Assert.Null(req.OriginalGravitySg);
        Assert.Equal(1.01117m, req.MeasuredFinalGravitySg);
        Assert.Null(req.MeasuredFinalGravityBrix);
        Assert.Null(req.YeastApparentAttenuationPercent);
        Assert.NotNull(res.Value!.AbvPercent);
    }

    [Fact]
    public void Abv_unavailable_error_status_and_percentage_bounds_0_100_and_seventh_decimal_are_enforced()
    {
        var measCalc = new MeasurementCorrectionCalculator();
        var corrSvc = new BrewMeasurementCorrectionService(
            measCalc,
            new UnitConversionCalculator()
        );
        var realRecipe = new BrewRecipeAndBatchCalculator();
        var recorder = new RecordingRecipeCalculator(realRecipe);
        var calc = new BrewActualResultCalculator(corrSvc, measCalc, recorder);

        var facts = new BrewActualResultFacts(
            UserId,
            SessionId,
            [
                HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol"),
                HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent"),
            ],
            null,
            []
        );

        // Unavailable & InvalidInput statuses -> null ABV
        foreach (
            var status in new[] { CalculationStatus.Unavailable, CalculationStatus.InvalidInput }
        )
        {
            recorder.AlcoholOverride = req =>
                realRecipe.CalculateFermentationAndAlcohol(req) with
                {
                    Status = status,
                };
            var r = calc.Calculate(facts);
            Assert.True(r.IsSuccess);
            Assert.Null(r.Value!.AbvPercent);
            Assert.Contains("ABV_CALCULATION_UNAVAILABLE", r.Value.MissingInputCodes);
        }

        // Valid percentage boundaries 0 and 100 -> accepted
        foreach (var validPct in new[] { 0m, 100m })
        {
            recorder.AlcoholOverride = req =>
            {
                var real = realRecipe.CalculateFermentationAndAlcohol(req);
                return real with
                {
                    Data = real.Data! with
                    {
                        AbvPercent = real.Data.AbvPercent with { Value = validPct },
                    },
                };
            };
            var r = calc.Calculate(facts);
            Assert.True(r.IsSuccess);
            Assert.Equal(validPct, r.Value!.AbvPercent);
            Assert.Equal("asbc_balling_abv", r.Value.AbvMethod);
        }

        // Invalid percentage bounds (<0, >100, 7th decimal) -> null ABV + ABV_UNREPRESENTABLE
        foreach (var badPct in new[] { -0.01m, 100.01m, 5.1234567m })
        {
            recorder.AlcoholOverride = req =>
            {
                var real = realRecipe.CalculateFermentationAndAlcohol(req);
                return real with
                {
                    Data = real.Data! with
                    {
                        AbvPercent = real.Data.AbvPercent with { Value = badPct },
                    },
                };
            };
            var r = calc.Calculate(facts);
            Assert.True(r.IsSuccess);
            Assert.Null(r.Value!.AbvPercent);
            Assert.Null(r.Value.AbvMethod);
            Assert.Null(r.Value.AbvFormulaVersion);
            Assert.Contains("ABV_UNREPRESENTABLE", r.Value.MissingInputCodes);
        }
    }
}
