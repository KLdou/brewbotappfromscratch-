namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record PreparedChangeBrewMeasurementSelection(
    ChangeBrewMeasurementSelectionCommand Command,
    string RequestHash
);
