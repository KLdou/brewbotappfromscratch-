using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Inventory.Receipts;

internal static class InventoryReceiptQuantity
{
    private const decimal maxNumeric18Scale6 = 999999999999.999999m;

    private static readonly Dictionary<
        string,
        (string CanonicalUnit, decimal Factor, bool IsCount)
    > unitDefinitions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["g"] = ("g", 1m, false),
        ["kg"] = ("g", 1000m, false),
        ["oz"] = ("g", 28.349523125m, false),
        ["lb"] = ("g", 453.59237m, false),
        ["ml"] = ("ml", 1m, false),
        ["l"] = ("ml", 1000m, false),
        ["fl_oz"] = ("ml", 29.5735295625m, false),
        ["qt"] = ("ml", 946.352946m, false),
        ["gal"] = ("ml", 3785.411784m, false),
        ["each"] = ("each", 1m, true),
    };

    public static bool TryNormalize(
        decimal amount,
        string? rawUnit,
        out decimal canonicalAmount,
        out string canonicalUnit,
        out CommandError? error
    ) =>
        TryNormalize(
            amount,
            rawUnit,
            allowZero: false,
            amountFieldName: "Amount",
            out canonicalAmount,
            out canonicalUnit,
            out error
        );

    public static bool TryNormalize(
        decimal amount,
        string? rawUnit,
        bool allowZero,
        string amountFieldName,
        out decimal canonicalAmount,
        out string canonicalUnit,
        out CommandError? error
    )
    {
        canonicalAmount = 0m;
        canonicalUnit = string.Empty;
        error = null;

        if (
            string.IsNullOrWhiteSpace(rawUnit)
            || !unitDefinitions.TryGetValue(rawUnit.Trim(), out var definition)
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Unit");
            return false;
        }

        if (amount < 0m || (!allowZero && amount == 0m))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, amountFieldName);
            return false;
        }

        if (amount == 0m)
        {
            canonicalAmount = 0m;
            canonicalUnit = definition.CanonicalUnit;
            return true;
        }

        if (definition.IsCount && decimal.Truncate(amount) != amount)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, amountFieldName);
            return false;
        }

        decimal converted;
        try
        {
            checked
            {
                converted = definition.IsCount
                    ? amount
                    : Math.Round(amount * definition.Factor, 6, MidpointRounding.AwayFromZero);
            }
        }
        catch (OverflowException)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, amountFieldName);
            return false;
        }

        if (converted <= 0m || converted > maxNumeric18Scale6)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, amountFieldName);
            return false;
        }

        canonicalAmount = converted;
        canonicalUnit = definition.CanonicalUnit;
        return true;
    }
}
