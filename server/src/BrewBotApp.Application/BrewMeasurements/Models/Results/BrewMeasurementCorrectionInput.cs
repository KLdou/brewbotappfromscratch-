namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementCorrectionInput(
    Guid RevisionId,
    string Kind,
    decimal RawValue,
    string RawUnit,
    string Method,
    string Stage,
    string FermentationContext,
    decimal? TemperatureC,
    decimal? InstrumentOffset,
    string? InstrumentOffsetUnit,
    decimal? CalibrationTemperatureC,
    decimal? WortCorrectionFactor
);
