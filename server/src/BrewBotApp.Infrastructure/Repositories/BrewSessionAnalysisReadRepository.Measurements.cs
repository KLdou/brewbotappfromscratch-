using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionAnalysisReadRepository
{
    private static readonly string[] forecastMeasurementRoles = ["PreBoilGravity", "PreBoilVolume"];

    internal sealed record PreBoilMeasurementProjection(
        Guid SelectionId,
        Guid SelectionUserId,
        Guid SelectionSessionId,
        string Role,
        Guid SelectionMeasurementId,
        Guid? MeasurementId,
        Guid? MeasurementUserId,
        Guid? MeasurementSessionId,
        string? MeasurementKind,
        Guid? MeasurementCurrentRevisionId,
        Guid? RevisionId,
        Guid? RevisionUserId,
        Guid? RevisionSessionId,
        Guid? RevisionMeasurementId,
        bool? RevisionIsVoid,
        int? RevisionNumber,
        decimal? RawValue,
        string? RawUnit,
        string? Method,
        string? Stage,
        string? FermentationContext,
        decimal? TemperatureC,
        decimal? InstrumentOffset,
        string? InstrumentOffsetUnit,
        decimal? CalibrationTemperatureC,
        decimal? WortCorrectionFactor
    );

    internal static IQueryable<PreBoilMeasurementProjection> BuildPreBoilMeasurementsQuery(
        IQueryable<BrewMeasurementSelectionRow> selectionsTable,
        IQueryable<BrewMeasurementRow> measurementsTable,
        IQueryable<MeasurementRevisionRow> revisionsTable,
        Guid ownerId,
        Guid sessionId
    )
    {
        var selections = selectionsTable
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewSessionId == sessionId
                && forecastMeasurementRoles.Contains(s.Role)
            );

        var measurements = measurementsTable
            .AsNoTracking()
            .Where(m => m.UserId == ownerId && m.BrewSessionId == sessionId);

        var revisions = revisionsTable
            .AsNoTracking()
            .Where(r => r.UserId == ownerId && r.BrewSessionId == sessionId);

        return from s in selections
            join m in measurements
                on new
                {
                    s.UserId,
                    s.BrewSessionId,
                    Id = s.MeasurementId,
                } equals new
                {
                    m.UserId,
                    m.BrewSessionId,
                    m.Id,
                }
                into measurementGroup
            from m in measurementGroup.DefaultIfEmpty()
            join r in revisions
                on new
                {
                    s.UserId,
                    s.BrewSessionId,
                    MeasurementId = s.MeasurementId,
                    Id = m == null ? (Guid?)null : m.CurrentRevisionId,
                } equals new
                {
                    r.UserId,
                    r.BrewSessionId,
                    r.MeasurementId,
                    Id = (Guid?)r.Id,
                }
                into revisionGroup
            from r in revisionGroup.DefaultIfEmpty()
            orderby s.Role, s.Id
            select new PreBoilMeasurementProjection(
                s.Id,
                s.UserId,
                s.BrewSessionId,
                s.Role,
                s.MeasurementId,
                m == null ? (Guid?)null : m.Id,
                m == null ? (Guid?)null : m.UserId,
                m == null ? (Guid?)null : m.BrewSessionId,
                m == null ? null : m.Kind,
                m == null ? null : m.CurrentRevisionId,
                r == null ? (Guid?)null : r.Id,
                r == null ? (Guid?)null : r.UserId,
                r == null ? (Guid?)null : r.BrewSessionId,
                r == null ? (Guid?)null : r.MeasurementId,
                r == null ? (bool?)null : r.IsVoid,
                r == null ? (int?)null : r.RevisionNumber,
                r == null ? (decimal?)null : r.RawValue,
                r == null ? null : r.RawUnit,
                r == null ? null : r.Method,
                r == null ? null : r.Stage,
                r == null ? null : r.FermentationContext,
                r == null ? null : r.TemperatureC,
                r == null ? null : r.InstrumentOffset,
                r == null ? null : r.InstrumentOffsetUnit,
                r == null ? null : r.CalibrationTemperatureC,
                r == null ? null : r.WortCorrectionFactor
            );
    }

    private async Task<(
        BrewSessionForecastMeasurement? PreBoilGravity,
        BrewSessionForecastMeasurement? PreBoilVolume,
        IReadOnlyList<string> Diagnostics
    )> LoadPreBoilMeasurementsAsync(
        Guid ownerId,
        Guid sessionId,
        CancellationToken cancellationToken
    )
    {
        var rows = await BuildPreBoilMeasurementsQuery(
                this.unitOfWork.GetTable<BrewMeasurementSelectionRow>(),
                this.unitOfWork.GetTable<BrewMeasurementRow>(),
                this.unitOfWork.GetTable<MeasurementRevisionRow>(),
                ownerId,
                sessionId
            )
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return (null, null, []);
        }

        BrewSessionForecastMeasurement? preBoilGravity = null;
        BrewSessionForecastMeasurement? preBoilVolume = null;
        var diagnostics = new List<string>();
        var roleCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            roleCounts.TryGetValue(row.Role, out var count);
            roleCounts[row.Role] = count + 1;
        }

        foreach (var (role, count) in roleCounts)
        {
            if (count > 1)
            {
                diagnostics.Add($"SelectedMeasurementDuplicate:{role}");
            }
        }

        foreach (var row in rows)
        {
            if (roleCounts[row.Role] > 1)
            {
                continue;
            }

            if (
                row.SelectionId == Guid.Empty
                || row.SelectionUserId != ownerId
                || row.SelectionSessionId != sessionId
                || row.SelectionMeasurementId == Guid.Empty
                || row.MeasurementId != row.SelectionMeasurementId
                || row.MeasurementUserId != ownerId
                || row.MeasurementSessionId != sessionId
                || !row.MeasurementCurrentRevisionId.HasValue
                || row.MeasurementCurrentRevisionId.Value == Guid.Empty
            )
            {
                diagnostics.Add($"SelectedMeasurementUnavailable:{row.Role}");
                continue;
            }

            if (
                row.RevisionId != row.MeasurementCurrentRevisionId.Value
                || row.RevisionUserId != ownerId
                || row.RevisionSessionId != sessionId
                || row.RevisionMeasurementId != row.MeasurementId.Value
                || !row.RevisionNumber.HasValue
                || row.RevisionNumber.Value < 1
            )
            {
                diagnostics.Add($"SelectedMeasurementRevisionUnavailable:{row.Role}");
                continue;
            }

            if (row.RevisionIsVoid != false)
            {
                diagnostics.Add($"SelectedMeasurementVoid:{row.Role}");
                continue;
            }

            if (
                !row.RawValue.HasValue
                || string.IsNullOrWhiteSpace(row.MeasurementKind)
                || string.IsNullOrWhiteSpace(row.RawUnit)
                || string.IsNullOrWhiteSpace(row.Method)
                || string.IsNullOrWhiteSpace(row.Stage)
                || string.IsNullOrWhiteSpace(row.FermentationContext)
            )
            {
                diagnostics.Add($"SelectedMeasurementInvalid:{row.Role}");
                continue;
            }

            if (
                !BrewMeasurementRoleRules.IsCompatible(
                    row.Role,
                    row.MeasurementKind,
                    row.Stage,
                    row.FermentationContext
                )
            )
            {
                diagnostics.Add($"SelectedMeasurementIncompatible:{row.Role}");
                continue;
            }

            var measurement = new BrewSessionForecastMeasurement(
                row.MeasurementId.Value,
                row.RevisionId.Value,
                new BrewMeasurementCorrectionInput(
                    row.RevisionId.Value,
                    row.MeasurementKind,
                    row.RawValue.Value,
                    row.RawUnit,
                    row.Method,
                    row.Stage,
                    row.FermentationContext,
                    row.TemperatureC,
                    row.InstrumentOffset,
                    row.InstrumentOffsetUnit,
                    row.CalibrationTemperatureC,
                    row.WortCorrectionFactor
                )
            );

            if (string.Equals(row.Role, "PreBoilGravity", StringComparison.Ordinal))
            {
                preBoilGravity = measurement;
            }
            else if (string.Equals(row.Role, "PreBoilVolume", StringComparison.Ordinal))
            {
                preBoilVolume = measurement;
            }
        }

        return (preBoilGravity, preBoilVolume, diagnostics);
    }
}
