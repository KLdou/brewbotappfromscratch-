namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record PreparedRecalculateBrewActualResult(
    RecalculateBrewActualResultCommand Command,
    string RequestHash
);
