namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementRevision(
    Guid RevisionId,
    int RevisionNumber,
    decimal RawValue,
    string RawUnit,
    string Stage,
    Guid? StepId,
    string Method,
    Guid? DeviceId,
    string? DeviceNameSnapshot,
    decimal? TemperatureC,
    DateOnly ObservedOn,
    DateTimeOffset? ObservedAt,
    string ObservedTimeZone,
    string TimePrecision,
    string FermentationContext,
    decimal? InstrumentOffset,
    string? InstrumentOffsetUnit,
    decimal? CalibrationTemperatureC,
    decimal? WortCorrectionFactor,
    bool IsVoid,
    string? Notes,
    DateTimeOffset CreatedAt,
    IReadOnlyList<BrewMeasurementCorrection> Corrections
);
