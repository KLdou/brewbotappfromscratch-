namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementSelectionSnapshot(
    Guid MeasurementId,
    Guid RevisionId,
    int RevisionNumber,
    string Kind,
    decimal RawValue,
    string RawUnit,
    string Method,
    string Stage,
    string FermentationContext
);
