using System.Globalization;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Validation;

public static class InventoryIngredientSelectionValidation
{
    public const int MaxSelections = 100;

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

    public static QueryError? Validate(IReadOnlyList<InventoryIngredientReference>? ingredients)
    {
        if (ingredients is null || ingredients.Count == 0)
        {
            return null;
        }

        if (ingredients.Count > MaxSelections)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "Ingredients");
        }

        for (var i = 0; i < ingredients.Count; i++)
        {
            var item = ingredients[i];
            var indexStr = i.ToString(CultureInfo.InvariantCulture);

            if (item is null || (item.IngredientKind is null && item.CanonicalIngredientId is null))
            {
                return new QueryError(QueryFailureKind.InvalidRequest, $"Ingredients[{indexStr}]");
            }

            if (
                item.IngredientKind is not null
                && (
                    string.IsNullOrWhiteSpace(item.IngredientKind)
                    || !allowedKinds.Contains(item.IngredientKind)
                )
            )
            {
                return new QueryError(
                    QueryFailureKind.InvalidRequest,
                    $"Ingredients[{indexStr}].IngredientKind"
                );
            }

            if (item.CanonicalIngredientId == Guid.Empty)
            {
                return new QueryError(
                    QueryFailureKind.InvalidRequest,
                    $"Ingredients[{indexStr}].CanonicalIngredientId"
                );
            }
        }

        return null;
    }
}
