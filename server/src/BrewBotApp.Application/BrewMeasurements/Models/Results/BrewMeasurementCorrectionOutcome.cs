namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementCorrectionOutcome(
    Guid MeasurementRevisionId,
    string FormulaKey,
    string FormulaVersion,
    string State,
    decimal? CorrectedValue,
    string? CorrectedUnit,
    Guid? OriginalExtractRevisionId,
    decimal? OriginalExtractBrix,
    string? UnavailableReason,
    decimal? DerivedExtractBrix
)
{
    public IReadOnlyList<string> WarningCodes { get; init; } = Array.Empty<string>();
}
