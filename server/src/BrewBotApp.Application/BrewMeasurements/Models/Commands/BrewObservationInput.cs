using System.Text.Json.Serialization;

namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record BrewObservationInput(
    [property: JsonRequired] string Kind,
    [property: JsonRequired] decimal RawValue,
    [property: JsonRequired] DateOnly ObservedOn,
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
