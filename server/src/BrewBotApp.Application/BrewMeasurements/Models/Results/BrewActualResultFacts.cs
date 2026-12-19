namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewActualResultFacts(
    Guid UserId,
    Guid BrewSessionId,
    IReadOnlyList<BrewActualResultSelection> Selections,
    BrewActualResultBoilStep? BoilStep,
    IReadOnlyList<BrewActualResultUsage> Usages
);
