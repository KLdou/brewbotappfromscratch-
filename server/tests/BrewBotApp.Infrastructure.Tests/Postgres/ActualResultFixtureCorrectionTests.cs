using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.TestSupport.Fixtures.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultFixtureCorrectionTests
{
    [Fact]
    public void Positive_8c_example_preserves_full_relational_chain_and_matches_real_correction_service()
    {
        var owner = Assert.Single(ActualResultFixtureData.CreateUsers());
        var mainSession = ActualResultFixtureData
            .CreateBrewSessions()
            .Single(s => s.Id == ActualResultFixtureIds.MainSession);
        var selections = ActualResultFixtureData
            .CreateMeasurementSelections()
            .ToDictionary(s => s.Role, StringComparer.Ordinal);
        var measurements = ActualResultFixtureData.CreateMeasurements().ToDictionary(m => m.Id);
        var revisions = ActualResultFixtureData
            .CreateMeasurementRevisions()
            .ToDictionary(r => r.Id);
        var corrections = ActualResultFixtureData
            .CreateMeasurementCorrections()
            .ToDictionary(c => c.Id);
        var currentCalc = ActualResultFixtureData
            .CreateCalculations()
            .Single(c => c.Id == ActualResultFixtureIds.CalcCurrentActualResult);
        var currentInputs = ActualResultFixtureData
            .CreateCalculationMeasurementInputs()
            .Where(i => i.CalculationId == currentCalc.Id)
            .ToDictionary(i => i.Role!, StringComparer.Ordinal);

        Assert.Equal(ActualResultFixtureIds.OwnerC, owner.Id);
        Assert.Equal(owner.Id, mainSession.UserId);
        Assert.Equal(currentCalc.Id, mainSession.CurrentCalculationId);
        Assert.Equal(4, currentInputs.Count);

        var service = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );

        var expectedByRole = new (
            string Role,
            decimal ExpectedRawValue,
            string ExpectedRawUnit,
            decimal ExpectedCorrectedValue,
            string ExpectedCorrectedUnit,
            string ExpectedFormulaKey,
            string ExpectedFormulaVersion,
            bool IsHydrometer
        )[]
        {
            ("OG", 1.050m, "SG", 1.050m, "SG", "hydrometer_temp_lyons", "1.0.0", true),
            ("PreBoilGravity", 1.050m, "SG", 1.050m, "SG", "hydrometer_temp_lyons", "1.0.0", true),
            ("FG", 1.010m, "SG", 1.010m, "SG", "hydrometer_temp_lyons", "1.0.0", true),
            ("PostBoilVolume", 20m, "L", 20000m, "ml", "unit_conversion_volume", "1.0.0", false),
        };

        foreach (var item in expectedByRole)
        {
            // Owner -> Session -> Selection -> Measurement -> Revision -> CorrectionId -> CalcInput
            var selection = selections[item.Role];
            Assert.Equal(owner.Id, selection.UserId);
            Assert.Equal(mainSession.Id, selection.BrewSessionId);

            var measurement = measurements[selection.MeasurementId];
            Assert.Equal(owner.Id, measurement.UserId);
            Assert.Equal(mainSession.Id, measurement.BrewSessionId);

            var input = currentInputs[item.Role];
            Assert.Equal(owner.Id, input.UserId);
            Assert.Equal(mainSession.Id, input.BrewSessionId);
            Assert.Equal(currentCalc.Id, input.CalculationId);
            Assert.Equal(measurement.CurrentRevisionId, input.MeasurementRevisionId);
            Assert.NotNull(input.CorrectionId);

            var revision = revisions[input.MeasurementRevisionId];
            Assert.Equal(owner.Id, revision.UserId);
            Assert.Equal(mainSession.Id, revision.BrewSessionId);
            Assert.Equal(measurement.Id, revision.MeasurementId);
            Assert.Equal(item.ExpectedRawValue, revision.RawValue);
            Assert.Equal(item.ExpectedRawUnit, revision.RawUnit);

            if (item.IsHydrometer)
            {
                Assert.Equal("Hydrometer", revision.Method);
                Assert.Equal(20m, revision.TemperatureC);
                Assert.Equal(20m, revision.CalibrationTemperatureC);
                Assert.Null(revision.InstrumentOffset);
                Assert.Null(revision.InstrumentOffsetUnit);
            }
            else
            {
                Assert.Equal("Volumetric", revision.Method);
                Assert.Null(revision.TemperatureC);
                Assert.Null(revision.CalibrationTemperatureC);
                Assert.Null(revision.InstrumentOffset);
                Assert.Null(revision.InstrumentOffsetUnit);
            }

            var correction = corrections[input.CorrectionId!.Value];
            Assert.Equal(owner.Id, correction.UserId);
            Assert.Equal(mainSession.Id, correction.BrewSessionId);
            Assert.Equal(revision.Id, correction.MeasurementRevisionId);
            Assert.Equal("Calculated", correction.State);
            Assert.Equal(item.ExpectedCorrectedValue, correction.CorrectedValue);
            Assert.Equal(item.ExpectedCorrectedUnit, correction.CorrectedUnit);
            Assert.Equal(item.ExpectedFormulaKey, correction.FormulaKey);
            Assert.Equal(item.ExpectedFormulaVersion, correction.FormulaVersion);
            Assert.Null(correction.OriginalExtractRevisionId);
            Assert.Null(correction.OriginalExtractBrix);
            Assert.Null(correction.UnavailableReason);

            // Real BrewMeasurementCorrectionService check on the fixture revision raw inputs
            var outcome = service.ComputeCorrection(
                new BrewMeasurementCorrectionInput(
                    revision.Id,
                    measurement.Kind,
                    revision.RawValue,
                    revision.RawUnit,
                    revision.Method,
                    revision.Stage,
                    revision.FermentationContext,
                    revision.TemperatureC,
                    revision.InstrumentOffset,
                    revision.InstrumentOffsetUnit,
                    revision.CalibrationTemperatureC,
                    revision.WortCorrectionFactor
                )
            );

            Assert.Equal(correction.MeasurementRevisionId, outcome.MeasurementRevisionId);
            Assert.Equal(correction.State, outcome.State);
            Assert.Equal(correction.CorrectedValue, outcome.CorrectedValue);
            Assert.Equal(correction.CorrectedUnit, outcome.CorrectedUnit);
            Assert.Equal(correction.FormulaKey, outcome.FormulaKey);
            Assert.Equal(correction.FormulaVersion, outcome.FormulaVersion);
            Assert.Equal(correction.OriginalExtractRevisionId, outcome.OriginalExtractRevisionId);
            Assert.Equal(correction.OriginalExtractBrix, outcome.OriginalExtractBrix);
            Assert.Equal(correction.UnavailableReason, outcome.UnavailableReason);
        }

        // Separate OG and PreBoilGravity measurements; pinned 8C outputs
        Assert.NotEqual(selections["OG"].MeasurementId, selections["PreBoilGravity"].MeasurementId);
        Assert.Equal(20000m, currentCalc.PostBoilMl);
        Assert.Equal(5.32m, currentCalc.AbvPercent);
        Assert.Equal(41.52m, currentCalc.Ibu);
        Assert.Empty(currentCalc.MissingInputCodes);
    }

    [Fact]
    public void All_synthetic_hydrometer_revisions_and_corrections_follow_8b_contract()
    {
        var measurements = ActualResultFixtureData.CreateMeasurements().ToDictionary(m => m.Id);
        var revisions = ActualResultFixtureData
            .CreateMeasurementRevisions()
            .ToDictionary(r => r.Id);
        var corrections = ActualResultFixtureData.CreateMeasurementCorrections();

        foreach (var rev in revisions.Values)
        {
            if (string.Equals(rev.Method, "Hydrometer", StringComparison.Ordinal))
            {
                Assert.Equal(20m, rev.TemperatureC);
                Assert.Equal(20m, rev.CalibrationTemperatureC);
                Assert.Null(rev.InstrumentOffset);
                Assert.Null(rev.InstrumentOffsetUnit);
            }
        }

        var service = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );

        foreach (var corr in corrections)
        {
            var rev = revisions[corr.MeasurementRevisionId];
            var meas = measurements[rev.MeasurementId];
            var expectedKey = string.Equals(meas.Kind, "Volume", StringComparison.Ordinal)
                ? "unit_conversion_volume"
                : "hydrometer_temp_lyons";

            Assert.Equal("Calculated", corr.State);
            Assert.Equal(expectedKey, corr.FormulaKey);
            Assert.Equal("1.0.0", corr.FormulaVersion);
            Assert.Null(corr.OriginalExtractRevisionId);
            Assert.Null(corr.OriginalExtractBrix);
            Assert.Null(corr.UnavailableReason);

            var outcome = service.ComputeCorrection(
                new BrewMeasurementCorrectionInput(
                    rev.Id,
                    meas.Kind,
                    rev.RawValue,
                    rev.RawUnit,
                    rev.Method,
                    rev.Stage,
                    rev.FermentationContext,
                    rev.TemperatureC,
                    rev.InstrumentOffset,
                    rev.InstrumentOffsetUnit,
                    rev.CalibrationTemperatureC,
                    rev.WortCorrectionFactor
                )
            );

            Assert.Equal(corr.State, outcome.State);
            Assert.Equal(corr.FormulaKey, outcome.FormulaKey);
            Assert.Equal(corr.FormulaVersion, outcome.FormulaVersion);
            Assert.Equal(corr.CorrectedValue, outcome.CorrectedValue);
            Assert.Equal(corr.CorrectedUnit, outcome.CorrectedUnit);
            Assert.Equal(corr.OriginalExtractRevisionId, outcome.OriginalExtractRevisionId);
            Assert.Equal(corr.OriginalExtractBrix, outcome.OriginalExtractBrix);
            Assert.Equal(corr.UnavailableReason, outcome.UnavailableReason);
        }
    }
}
