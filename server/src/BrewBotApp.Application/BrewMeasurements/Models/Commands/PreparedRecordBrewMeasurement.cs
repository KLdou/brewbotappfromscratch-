namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record PreparedRecordBrewMeasurement(
    RecordBrewMeasurementCommand Command,
    string RequestHash
);
