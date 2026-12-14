using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions;

internal static class BrewSessionUsageValidation
{
    internal const decimal MaxNumeric18Scale6 = 999999999999.999999m;
    private const int maxShortTextLength = 200;

    private static readonly HashSet<string> allowedUnits = new(StringComparer.Ordinal)
    {
        "g",
        "ml",
        "each",
    };

    private static readonly HashSet<string> allowedStockModes = new(StringComparer.Ordinal)
    {
        "Tracked",
        "AssumedAvailable",
    };

    private static readonly HashSet<string> allowedKinds = new(StringComparer.Ordinal)
    {
        "Malt",
        "Hop",
        "Yeast",
        "WaterAddition",
        "Adjunct",
        "FiningOrProcessingAid",
        "Other",
    };

    private static readonly HashSet<string> allowedExtractBases = new(StringComparer.Ordinal)
    {
        "AsIs",
        "DryBasis",
        "Unknown",
    };

    private static readonly HashSet<string> allowedConcentrationBases = new(StringComparer.Ordinal)
    {
        "MassFraction",
        "VolumeFraction",
        "Unknown",
    };

    private static readonly HashSet<string> allowedGrainStates = new(StringComparer.Ordinal)
    {
        "Whole",
        "Milled",
    };

    public static bool TryValidatePositiveAmount(
        decimal amount,
        string? unit,
        string amountField,
        out CommandError? error
    )
    {
        if (
            amount <= 0m
            || amount > MaxNumeric18Scale6
            || decimal.Round(amount, 6, MidpointRounding.AwayFromZero) != amount
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, amountField);
            return false;
        }

        if (
            string.Equals(unit, "each", StringComparison.Ordinal)
            && decimal.Truncate(amount) != amount
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, amountField);
            return false;
        }

        error = null;
        return true;
    }

    public static bool TryValidateUnit(string? unit, out string normalized, out CommandError? error)
    {
        if (string.IsNullOrWhiteSpace(unit))
        {
            normalized = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, "Unit");
            return false;
        }

        var trimmed = unit.Trim();
        if (!allowedUnits.Contains(trimmed))
        {
            normalized = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, "Unit");
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }

    public static bool TryValidateStockMode(
        string? stockMode,
        out string normalized,
        out CommandError? error
    )
    {
        if (string.IsNullOrWhiteSpace(stockMode))
        {
            normalized = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, "StockMode");
            return false;
        }

        var trimmed = stockMode.Trim();
        if (!allowedStockModes.Contains(trimmed))
        {
            normalized = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, "StockMode");
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }

    public static bool TryNormalizeShortText(
        string? raw,
        string fieldName,
        out string? normalized,
        out CommandError? error
    )
    {
        if (raw is null)
        {
            normalized = null;
            error = null;
            return true;
        }

        var trimmed = raw.Trim();
        if (trimmed.Contains('\0', StringComparison.Ordinal) || trimmed.Length > maxShortTextLength)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = trimmed.Length == 0 ? null : trimmed;
        error = null;
        return true;
    }

    public static bool TryValidateAllowedOptionalEnum(
        string? value,
        string fieldName,
        HashSet<string> allowed,
        out string? normalized,
        out CommandError? error
    )
    {
        if (value is null)
        {
            normalized = null;
            error = null;
            return true;
        }

        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (!allowed.Contains(trimmed))
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }

    public static bool TryValidateIngredientProperties(
        string? ingredientKind,
        string? manufacturerName,
        string? countryOfOrigin,
        string? form,
        int? cropYear,
        decimal? alphaAcidPercent,
        decimal? colorEbc,
        decimal? extractPercent,
        string? extractBasis,
        decimal? moisturePercent,
        decimal? concentrationPercent,
        string? concentrationBasis,
        decimal? densityGPerMl,
        string? grainState,
        out (
            string? IngredientKind,
            string? ManufacturerName,
            string? CountryOfOrigin,
            string? Form,
            string? ExtractBasis,
            string? ConcentrationBasis,
            string? GrainState
        ) normalized,
        out CommandError? error,
        bool requireExtractBasisIfExtractSet = true,
        bool requireConcentrationBasisIfConcentrationSet = true
    )
    {
        normalized = default;

        if (
            !TryValidateAllowedOptionalEnum(
                ingredientKind,
                "IngredientKind",
                allowedKinds,
                out var normKind,
                out error
            )
            || !TryNormalizeShortText(
                manufacturerName,
                "ManufacturerName",
                out var normMfg,
                out error
            )
            || !TryNormalizeShortText(
                countryOfOrigin,
                "CountryOfOrigin",
                out var normCountry,
                out error
            )
            || !TryNormalizeShortText(form, "Form", out var normForm, out error)
            || !TryValidateAllowedOptionalEnum(
                extractBasis,
                "ExtractBasis",
                allowedExtractBases,
                out var normExtractBasis,
                out error
            )
            || !TryValidateAllowedOptionalEnum(
                concentrationBasis,
                "ConcentrationBasis",
                allowedConcentrationBases,
                out var normConcBasis,
                out error
            )
            || !TryValidateAllowedOptionalEnum(
                grainState,
                "GrainState",
                allowedGrainStates,
                out var normGrainState,
                out error
            )
        )
        {
            return false;
        }

        if (cropYear.HasValue && (cropYear.Value < 1900 || cropYear.Value > 2999))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "CropYear");
            return false;
        }

        if (
            !TryValidatePercent(alphaAcidPercent, "AlphaAcidPercent", out error)
            || !TryValidateNonNegativeScale6(colorEbc, "ColorEbc", out error)
            || !TryValidatePercent(extractPercent, "ExtractPercent", out error)
            || !TryValidatePercent(moisturePercent, "MoisturePercent", out error)
            || !TryValidatePercent(concentrationPercent, "ConcentrationPercent", out error)
        )
        {
            return false;
        }

        if (requireExtractBasisIfExtractSet && extractPercent.HasValue && normExtractBasis is null)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "ExtractBasis");
            return false;
        }

        if (
            requireConcentrationBasisIfConcentrationSet
            && concentrationPercent.HasValue
            && normConcBasis is null
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "ConcentrationBasis");
            return false;
        }

        if (
            densityGPerMl.HasValue
            && (
                densityGPerMl.Value <= 0m
                || densityGPerMl.Value > MaxNumeric18Scale6
                || decimal.Round(densityGPerMl.Value, 6, MidpointRounding.AwayFromZero)
                    != densityGPerMl.Value
            )
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "DensityGPerMl");
            return false;
        }

        normalized = (
            normKind,
            normMfg,
            normCountry,
            normForm,
            normExtractBasis,
            normConcBasis,
            normGrainState
        );
        error = null;
        return true;
    }

    public static bool HasAnyCorrectionPatch(CorrectBrewIngredientUsageCommand command) =>
        command.VoidUsage
        || command.NewAmount.HasValue
        || command.ReplacementInventoryItemId.HasValue
        || command.PlanIngredientId.IsSpecified
        || command.OriginalName.IsSpecified
        || command.IngredientKind.IsSpecified
        || command.ManufacturerName.IsSpecified
        || command.CountryOfOrigin.IsSpecified
        || command.Form.IsSpecified
        || command.CropYear.IsSpecified
        || command.AlphaAcidPercent.IsSpecified
        || command.ColorEbc.IsSpecified
        || command.ExtractPercent.IsSpecified
        || command.ExtractBasis.IsSpecified
        || command.MoisturePercent.IsSpecified
        || command.ConcentrationPercent.IsSpecified
        || command.ConcentrationBasis.IsSpecified
        || command.DensityGPerMl.IsSpecified
        || command.GrainState.IsSpecified
        || command.OccurredAt.IsSpecified
        || command.Notes.IsSpecified;

    private static bool TryValidatePercent(
        decimal? value,
        string fieldName,
        out CommandError? error
    )
    {
        if (
            value.HasValue
            && (
                value.Value < 0m
                || value.Value > 100m
                || decimal.Round(value.Value, 6, MidpointRounding.AwayFromZero) != value.Value
            )
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryValidateNonNegativeScale6(
        decimal? value,
        string fieldName,
        out CommandError? error
    )
    {
        if (
            value.HasValue
            && (
                value.Value < 0m
                || value.Value > MaxNumeric18Scale6
                || decimal.Round(value.Value, 6, MidpointRounding.AwayFromZero) != value.Value
            )
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        error = null;
        return true;
    }
}
