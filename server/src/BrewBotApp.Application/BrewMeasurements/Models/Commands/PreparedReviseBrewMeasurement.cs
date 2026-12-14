namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record PreparedReviseBrewMeasurement(
    ReviseBrewMeasurementCommand Command,
    string RequestHash
);
