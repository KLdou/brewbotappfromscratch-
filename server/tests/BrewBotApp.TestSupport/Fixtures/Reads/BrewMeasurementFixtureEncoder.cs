using BrewBotApp.Infrastructure.Persistence.Models.Brewing;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

/// <summary>
/// Deterministically encodes measurement fixture rows in physical column order.
/// </summary>
public static class BrewMeasurementFixtureEncoder
{
    public static string EncodeMeasurement(BrewMeasurementRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.BrewSessionId,
            row.Kind,
            row.CurrentRevisionId,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion
        );
    }

    public static string EncodeRevision(MeasurementRevisionRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.MeasurementId,
            row.BrewSessionId,
            row.RevisionNumber,
            row.OperationId,
            row.RawValue,
            row.RawUnit,
            row.Stage,
            row.StepId,
            row.Method,
            row.DeviceId,
            row.DeviceNameSnapshot,
            row.TemperatureC,
            row.ObservedOn,
            row.ObservedAt,
            row.ObservedTimeZone,
            row.TimePrecision,
            row.FermentationContext,
            row.InstrumentOffset,
            row.InstrumentOffsetUnit,
            row.CalibrationTemperatureC,
            row.WortCorrectionFactor,
            row.IsVoid,
            row.Notes,
            row.CreatedAt
        );
    }

    public static string EncodeCorrection(MeasurementCorrectionRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.MeasurementRevisionId,
            row.BrewSessionId,
            row.OriginalExtractRevisionId,
            row.FormulaKey,
            row.FormulaVersion,
            row.CorrectedValue,
            row.CorrectedUnit,
            row.OriginalExtractBrix,
            row.State,
            row.UnavailableReason,
            row.CreatedAt
        );
    }

    public static string EncodeSelection(BrewMeasurementSelectionRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.BrewSessionId,
            row.Role,
            row.MeasurementId,
            row.OperationId,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion
        );
    }
}
