using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.BrewSessions;

internal static class BrewSessionHopForm
{
    public static HopForm? Parse(string? form) =>
        form?.Trim().ToLowerInvariant() switch
        {
            "pellet" or "pellets" => HopForm.Pellet,
            "plug" => HopForm.Plug,
            "whole" or "wholecone" or "wholeleaf" or "cone" or "leaf" => HopForm.WholeLeaf,
            _ => null,
        };
}
