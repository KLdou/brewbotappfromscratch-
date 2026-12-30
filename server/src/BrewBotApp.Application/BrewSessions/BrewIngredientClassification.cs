namespace BrewBotApp.Application.BrewSessions;

internal static class BrewIngredientClassification
{
    internal static bool IsKnownNonHop(string? kind) =>
        kind
            is "Malt"
                or "Yeast"
                or "WaterAddition"
                or "Adjunct"
                or "FiningOrProcessingAid"
                or "Other";
}
