using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry.Models.Results;

public sealed record WaterSaltInventoryAvailability(
    SaltType SaltType,
    decimal TotalOnHandG,
    decimal ReservedG,
    decimal FreeAvailableG,
    IReadOnlyList<Guid> PackageIds
);
