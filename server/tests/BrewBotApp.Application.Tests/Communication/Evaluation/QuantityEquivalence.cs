using System.Globalization;
using System.Text.RegularExpressions;

namespace BrewBotApp.Application.Tests.Communication.Evaluation;

internal enum QuantityDimension
{
    Mass = 1,
    Volume = 2,
    Count = 3,
}

internal readonly record struct NormalizedQuantity(QuantityDimension Dimension, decimal BaseAmount);

internal static partial class QuantityEquivalence
{
    public static bool TryNormalize(decimal amount, string? unit, out NormalizedQuantity normalized)
    {
        normalized = default;
        if (string.IsNullOrWhiteSpace(unit))
        {
            return false;
        }

        var key = unit.Trim().TrimEnd('.').ToLowerInvariant();
        switch (key)
        {
            case "mg":
            case "мг":
                normalized = new NormalizedQuantity(QuantityDimension.Mass, amount * 0.001m);
                return true;

            case "g":
            case "г":
            case "гр":
            case "gram":
            case "grams":
                normalized = new NormalizedQuantity(QuantityDimension.Mass, amount);
                return true;

            case "kg":
            case "кг":
            case "kilogram":
            case "kilograms":
                normalized = new NormalizedQuantity(QuantityDimension.Mass, amount * 1000m);
                return true;

            case "ml":
            case "мл":
                normalized = new NormalizedQuantity(QuantityDimension.Volume, amount);
                return true;

            case "l":
            case "л":
            case "liter":
            case "liters":
                normalized = new NormalizedQuantity(QuantityDimension.Volume, amount * 1000m);
                return true;

            case "pcs":
            case "шт":
            case "pack":
            case "pkg":
                normalized = new NormalizedQuantity(QuantityDimension.Count, amount);
                return true;

            default:
                return false;
        }
    }

    public static bool AreEquivalent(
        decimal leftAmount,
        string? leftUnit,
        decimal rightAmount,
        string? rightUnit
    )
    {
        if (
            !TryNormalize(leftAmount, leftUnit, out var left)
            || !TryNormalize(rightAmount, rightUnit, out var right)
        )
        {
            return false;
        }

        return left.Dimension == right.Dimension && left.BaseAmount == right.BaseAmount;
    }

    public static bool TryExtractFirstQuantity(string? text, out decimal amount, out string unit)
    {
        amount = 0m;
        unit = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var match = QuantityTokenRegex().Match(text);
        if (!match.Success)
        {
            return false;
        }

        var numberText = match.Groups["amount"].Value.Replace(',', '.');
        if (
            !decimal.TryParse(
                numberText,
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out amount
            )
        )
        {
            return false;
        }

        unit = MapToCanonicalUnit(match.Groups["unit"].Value);
        return !string.IsNullOrEmpty(unit);
    }

    public static bool ContainsEquivalentQuantity(
        string? text,
        decimal expectedAmount,
        string expectedUnit
    )
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        foreach (Match match in QuantityTokenRegex().Matches(text))
        {
            var numberText = match.Groups["amount"].Value.Replace(',', '.');
            if (
                !decimal.TryParse(
                    numberText,
                    NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,
                    out var parsedAmount
                )
            )
            {
                continue;
            }

            var parsedUnit = match.Groups["unit"].Value;
            if (AreEquivalent(parsedAmount, parsedUnit, expectedAmount, expectedUnit))
            {
                return true;
            }
        }

        return false;
    }

    private static string MapToCanonicalUnit(string rawUnit) =>
        rawUnit.Trim().TrimEnd('.').ToLowerInvariant() switch
        {
            "mg" or "мг" => "mg",
            "g" or "г" or "гр" or "gram" or "grams" => "g",
            "kg" or "кг" or "kilogram" or "kilograms" => "kg",
            "ml" or "мл" => "ml",
            "l" or "л" or "liter" or "liters" => "l",
            "pcs" or "шт" => "pcs",
            _ => string.Empty,
        };

    [GeneratedRegex(
        @"(?<![\p{L}\p{N}_.,\-\u2212\u2013])(?<!\u2212\s+)(?<amount>\d+(?:[.,]\d+)?)\s*(?<unit>kg|g|mg|ml|l|pcs|кг|гр|г|мг|мл|л|шт)(?![\p{L}\p{N}_])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex QuantityTokenRegex();
}
