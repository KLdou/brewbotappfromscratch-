using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.BrewMeasurements;

public sealed partial class BrewActualResultCalculator
{
    private const string expectedAbvFormulaKey = "asbc_balling_abv";

    private static (
        decimal? PreBoilMl,
        decimal? PostBoilMl,
        decimal? IntoFermenterMl,
        decimal? PackagedMl
    ) ExtractVolumes(
        Dictionary<string, BrewActualResultMeasurementInput> inputsByRole,
        HashSet<string> missingCodes
    ) =>
        (
            ExtractSingleVolume(
                inputsByRole,
                "PreBoilVolume",
                "PRE_BOIL_VOLUME_MISSING",
                "PRE_BOIL_VOLUME_CORRECTION_UNAVAILABLE",
                "PRE_BOIL_VOLUME_UNREPRESENTABLE",
                missingCodes
            ),
            ExtractSingleVolume(
                inputsByRole,
                "PostBoilVolume",
                "POST_BOIL_VOLUME_MISSING",
                "POST_BOIL_VOLUME_CORRECTION_UNAVAILABLE",
                "POST_BOIL_VOLUME_UNREPRESENTABLE",
                missingCodes
            ),
            ExtractSingleVolume(
                inputsByRole,
                "IntoFermenterVolume",
                "INTO_FERMENTER_VOLUME_MISSING",
                "INTO_FERMENTER_VOLUME_CORRECTION_UNAVAILABLE",
                "INTO_FERMENTER_VOLUME_UNREPRESENTABLE",
                missingCodes
            ),
            ExtractSingleVolume(
                inputsByRole,
                "PackagedVolume",
                "PACKAGED_VOLUME_MISSING",
                "PACKAGED_VOLUME_CORRECTION_UNAVAILABLE",
                "PACKAGED_VOLUME_UNREPRESENTABLE",
                missingCodes
            )
        );

    private static decimal? ExtractSingleVolume(
        Dictionary<string, BrewActualResultMeasurementInput> inputsByRole,
        string role,
        string missingCode,
        string unavailableCode,
        string unrepresentableCode,
        HashSet<string> missingCodes
    )
    {
        if (!inputsByRole.TryGetValue(role, out var input))
        {
            missingCodes.Add(missingCode);
            return null;
        }

        var outcome = input.CorrectionOutcome;
        if (
            !string.Equals(outcome.State, "Calculated", StringComparison.Ordinal)
            || !outcome.CorrectedValue.HasValue
            || !string.Equals(outcome.CorrectedUnit, "ml", StringComparison.Ordinal)
        )
        {
            missingCodes.Add(unavailableCode);
            return null;
        }

        var value = outcome.CorrectedValue.Value;
        if (value < 0m || !FitsNumeric18_6(value))
        {
            missingCodes.Add(unrepresentableCode);
            return null;
        }

        return value;
    }

    private (
        decimal? OgBrix,
        decimal? FgBrix,
        decimal? AbvPercent,
        string? AbvMethod,
        string? AbvFormulaVersion
    ) EvaluateGravityAndAlcohol(
        Dictionary<string, BrewActualResultMeasurementInput> inputsByRole,
        HashSet<string> missingCodes
    )
    {
        var ogValid = TryExtractGravityScale(
            inputsByRole,
            "OG",
            "OG_MISSING",
            "OG_CORRECTION_UNAVAILABLE",
            missingCodes,
            out var ogSg,
            out var ogBrixInput
        );
        var fgValid = TryExtractGravityScale(
            inputsByRole,
            "FG",
            "FG_MISSING",
            "FG_CORRECTION_UNAVAILABLE",
            missingCodes,
            out var fgSg,
            out var fgBrixInput
        );

        decimal? ogBrix = null;
        if (ogValid)
        {
            ogBrix = this.ResolveDisplayBrix(
                ogSg,
                ogBrixInput,
                allowNegative: false,
                "OG_UNREPRESENTABLE",
                missingCodes
            );
        }

        decimal? fgBrix = null;
        if (fgValid)
        {
            fgBrix = this.ResolveDisplayBrix(
                fgSg,
                fgBrixInput,
                allowNegative: true,
                "FG_UNREPRESENTABLE",
                missingCodes
            );
        }

        if (!ogValid || !fgValid)
        {
            return (ogBrix, fgBrix, null, null, null);
        }

        CalculationResult<FermentationAndAlcoholData> result;
        try
        {
            result = this.recipeCalculator.CalculateFermentationAndAlcohol(
                new FermentationAndAlcoholRequest(
                    OriginalGravitySg: ogSg,
                    OriginalGravityBrix: ogBrixInput,
                    MeasuredFinalGravitySg: fgSg,
                    MeasuredFinalGravityBrix: fgBrixInput,
                    YeastApparentAttenuationPercent: null
                )
            );
        }
        catch (OverflowException)
        {
            missingCodes.Add("ABV_CALCULATION_UNAVAILABLE");
            return (ogBrix, fgBrix, null, null, null);
        }

        if (
            result.Status != CalculationStatus.Success
            || result.Data is null
            || !result.Data.IsAlcoholFromMeasuredFg
            || result.Data.AbvPercent.Status != MetricStatus.Calculated
            || !result.Data.AbvPercent.Value.HasValue
            || !string.Equals(result.Data.AbvPercent.Unit, "%", StringComparison.Ordinal)
            || result.Data.AbvPercent.Formula is null
            || !string.Equals(
                result.Data.AbvPercent.Formula.FormulaKey,
                expectedAbvFormulaKey,
                StringComparison.Ordinal
            )
            || string.IsNullOrWhiteSpace(result.Data.AbvPercent.Formula.FormulaVersion)
        )
        {
            missingCodes.Add("ABV_CALCULATION_UNAVAILABLE");
            return (ogBrix, fgBrix, null, null, null);
        }

        var abv = result.Data.AbvPercent.Value.Value;
        if (abv < 0m || abv > 100m || !FitsNumeric18_6(abv))
        {
            missingCodes.Add("ABV_UNREPRESENTABLE");
            return (ogBrix, fgBrix, null, null, null);
        }

        return (
            ogBrix,
            fgBrix,
            abv,
            result.Data.AbvPercent.Formula.FormulaKey,
            result.Data.AbvPercent.Formula.FormulaVersion
        );
    }

    private static bool TryExtractGravityScale(
        Dictionary<string, BrewActualResultMeasurementInput> inputsByRole,
        string role,
        string missingCode,
        string unavailableCode,
        HashSet<string> missingCodes,
        out decimal? sg,
        out decimal? brix
    )
    {
        sg = null;
        brix = null;

        if (!inputsByRole.TryGetValue(role, out var input))
        {
            missingCodes.Add(missingCode);
            return false;
        }

        var outcome = input.CorrectionOutcome;
        if (
            !string.Equals(outcome.State, "Calculated", StringComparison.Ordinal)
            || !outcome.CorrectedValue.HasValue
        )
        {
            missingCodes.Add(unavailableCode);
            return false;
        }

        if (string.Equals(outcome.CorrectedUnit, "SG", StringComparison.Ordinal))
        {
            sg = outcome.CorrectedValue.Value;
            return true;
        }

        if (string.Equals(outcome.CorrectedUnit, "Brix", StringComparison.Ordinal))
        {
            brix = outcome.CorrectedValue.Value;
            return true;
        }

        missingCodes.Add(unavailableCode);
        return false;
    }

    private decimal? ResolveDisplayBrix(
        decimal? sg,
        decimal? brixInput,
        bool allowNegative,
        string unrepresentableCode,
        HashSet<string> missingCodes
    )
    {
        decimal brix;
        if (brixInput.HasValue)
        {
            brix = brixInput.Value;
        }
        else if (sg.HasValue)
        {
            CalculationResult<GravityConversionData> conv;
            try
            {
                conv = this.measurementCalculator.ConvertGravity(
                    new GravityConversionRequest(sg.Value, GravityUnit.Sg)
                );
            }
            catch (OverflowException)
            {
                missingCodes.Add(unrepresentableCode);
                return null;
            }

            if (
                conv.Status != CalculationStatus.Success
                || conv.Data is null
                || conv.Data.Brix.Status != MetricStatus.Calculated
                || !conv.Data.Brix.Value.HasValue
            )
            {
                missingCodes.Add(unrepresentableCode);
                return null;
            }

            brix = conv.Data.Brix.Value.Value;
        }
        else
        {
            return null;
        }

        if ((!allowNegative && brix < 0m) || brix > 100m || !FitsNumeric18_6(brix))
        {
            missingCodes.Add(unrepresentableCode);
            return null;
        }

        return brix;
    }
}
