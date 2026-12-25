using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.BrewSessions;

internal static class BrewSessionHopForm
{
    public static HopForm? Parse(string? form) =>
        form?.Trim().ToLowerInvariant() switch
        {
            "pellet" or "pellets" => HopForm.Pellet,
            "plug" or "plugs" => HopForm.Plug,
            "whole" or "wholecone" or "wholeleaf" or "whole leaf" or "cone" or "cones" or "leaf" =>
                HopForm.WholeLeaf,
            _ => null,
        };
}
