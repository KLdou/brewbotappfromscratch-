namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record BrewObservationInput(
    string Kind,
    decimal RawValue,
    DateOnly ObservedOn,
    string? RawUnit = null,
    string? Method = null,
    Guid? DeviceId = null,
    string? ObservedTimeZone = null,
    DateTimeOffset? ObservedAt = null,
    string Stage = "Unknown",
    Guid? StepId = null,
    string FermentationContext = "Unknown",
    decimal? TemperatureC = null,
    string? Notes = null
);
