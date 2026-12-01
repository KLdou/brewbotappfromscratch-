namespace BrewBotApp.BrewingCalculations.Water;

public sealed record MashGrainPhInput(
    string Id,
    string Name,
    decimal MassG,
    decimal? DistilledWaterPh,
    decimal? BufferingCapacityMeqPerKgPerPh = null
);
