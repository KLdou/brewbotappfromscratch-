using System.Text.Json.Serialization;

namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record BrewObservationReplacement(
    [property: JsonRequired] string Kind,
    [property: JsonRequired] decimal RawValue,
    [property: JsonRequired] DateOnly ObservedOn,
    [property: JsonRequired] string RawUnit,
    [property: JsonRequired] string Method,
    [property: JsonRequired] Guid? DeviceId,
    [property: JsonRequired] string ObservedTimeZone,
    [property: JsonRequired] DateTimeOffset? ObservedAt,
    [property: JsonRequired] string Stage,
    [property: JsonRequired] Guid? StepId,
    [property: JsonRequired] string FermentationContext,
    [property: JsonRequired] decimal? TemperatureC,
    [property: JsonRequired] string? Notes
);
