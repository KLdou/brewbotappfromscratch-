namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record PreparedCorrectBrewMeasurement(
    CorrectBrewMeasurementCommand Command,
    string RequestHash
);
