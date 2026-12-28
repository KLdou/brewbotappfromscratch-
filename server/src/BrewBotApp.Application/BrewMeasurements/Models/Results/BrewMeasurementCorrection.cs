namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementCorrection(
    Guid CorrectionId,
    Guid MeasurementRevisionId,
    string FormulaKey,
    string FormulaVersion,
    string State,
    decimal? CorrectedValue,
    string? CorrectedUnit,
    Guid? OriginalExtractRevisionId,
    decimal? OriginalExtractBrix,
    string? UnavailableReason,
    DateTimeOffset CreatedAt
)
{
    public IReadOnlyList<string> WarningCodes { get; init; } = Array.Empty<string>();
}
