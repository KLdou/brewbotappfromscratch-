using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.TestSupport.Postgres.Reads;

/// <summary>
/// Untracked scalar projections used by measurement fixture preflight.
/// </summary>
public static class BrewMeasurementFixtureQueries
{
    public static IQueryable<BrewMeasurementRow> Measurements(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewMeasurementRow>()
            .AsNoTracking()
            .Select(row => new BrewMeasurementRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewSessionId = row.BrewSessionId,
                Kind = row.Kind,
                CurrentRevisionId = row.CurrentRevisionId,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ConcurrencyVersion = row.ConcurrencyVersion,
            });
    }

    public static IQueryable<MeasurementRevisionRow> Revisions(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<MeasurementRevisionRow>()
            .AsNoTracking()
            .Select(row => new MeasurementRevisionRow
            {
                Id = row.Id,
                UserId = row.UserId,
                MeasurementId = row.MeasurementId,
                BrewSessionId = row.BrewSessionId,
                RevisionNumber = row.RevisionNumber,
                OperationId = row.OperationId,
                RawValue = row.RawValue,
                RawUnit = row.RawUnit,
                Stage = row.Stage,
                StepId = row.StepId,
                Method = row.Method,
                DeviceId = row.DeviceId,
                DeviceNameSnapshot = row.DeviceNameSnapshot,
                TemperatureC = row.TemperatureC,
                ObservedOn = row.ObservedOn,
                ObservedAt = row.ObservedAt,
                ObservedTimeZone = row.ObservedTimeZone,
                TimePrecision = row.TimePrecision,
                FermentationContext = row.FermentationContext,
                InstrumentOffset = row.InstrumentOffset,
                InstrumentOffsetUnit = row.InstrumentOffsetUnit,
                CalibrationTemperatureC = row.CalibrationTemperatureC,
                WortCorrectionFactor = row.WortCorrectionFactor,
                IsVoid = row.IsVoid,
                Notes = row.Notes,
                CreatedAt = row.CreatedAt,
            });
    }

    public static IQueryable<MeasurementCorrectionRow> Corrections(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<MeasurementCorrectionRow>()
            .AsNoTracking()
            .Select(row => new MeasurementCorrectionRow
            {
                Id = row.Id,
                UserId = row.UserId,
                MeasurementRevisionId = row.MeasurementRevisionId,
                BrewSessionId = row.BrewSessionId,
                OriginalExtractRevisionId = row.OriginalExtractRevisionId,
                FormulaKey = row.FormulaKey,
                FormulaVersion = row.FormulaVersion,
                CorrectedValue = row.CorrectedValue,
                CorrectedUnit = row.CorrectedUnit,
                OriginalExtractBrix = row.OriginalExtractBrix,
                State = row.State,
                UnavailableReason = row.UnavailableReason,
                CreatedAt = row.CreatedAt,
            });
    }

    public static IQueryable<BrewMeasurementSelectionRow> Selections(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewMeasurementSelectionRow>()
            .AsNoTracking()
            .Select(row => new BrewMeasurementSelectionRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewSessionId = row.BrewSessionId,
                Role = row.Role,
                MeasurementId = row.MeasurementId,
                OperationId = row.OperationId,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ConcurrencyVersion = row.ConcurrencyVersion,
            });
    }
}
