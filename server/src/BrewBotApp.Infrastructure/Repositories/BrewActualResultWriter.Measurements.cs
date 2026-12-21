using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewActualResultWriter
{
    private sealed record LoadedMeasurementsResult(
        IReadOnlyList<BrewActualResultSelection> Selections,
        IReadOnlyDictionary<
            (Guid MeasurementRevisionId, Guid CorrectionId),
            BrewMeasurementCorrection
        > CorrectionsByKey
    );

    private async Task<CommandResult<LoadedMeasurementsResult>> LoadSelectionFactsAsync(
        BrewActualResultWriteContext context,
        IReadOnlyDictionary<(string Role, Guid RevisionId), Guid> previousCorrectionPrefs,
        CancellationToken cancellationToken
    )
    {
        var selectionRows = await BuildSelectionsQueryable(
                this.unitOfWork.GetTable<BrewMeasurementSelectionRow>(),
                context.OwnerId,
                context.BrewSessionId
            )
            .ToListAsync(cancellationToken);

        if (selectionRows.Count == 0)
        {
            return CommandResult<LoadedMeasurementsResult>.Success(
                new LoadedMeasurementsResult(
                    [],
                    new Dictionary<
                        (Guid MeasurementRevisionId, Guid CorrectionId),
                        BrewMeasurementCorrection
                    >()
                )
            );
        }

        var seenRoles = new HashSet<string>(StringComparer.Ordinal);
        var measurementIds = new HashSet<Guid>();
        foreach (var sel in selectionRows)
        {
            if (
                sel.Id == Guid.Empty
                || sel.UserId != context.OwnerId
                || sel.BrewSessionId != context.BrewSessionId
                || sel.ConcurrencyVersion < 1
                || string.IsNullOrWhiteSpace(sel.Role)
                || sel.MeasurementId == Guid.Empty
                || !seenRoles.Add(sel.Role)
            )
            {
                return InvalidData<LoadedMeasurementsResult>("Selections");
            }

            measurementIds.Add(sel.MeasurementId);
        }

        var measurementRows = await BuildMeasurementsBatchQueryable(
                this.unitOfWork.GetTable<BrewMeasurementRow>(),
                context.OwnerId,
                context.BrewSessionId,
                measurementIds
            )
            .ToListAsync(cancellationToken);

        var measurementsById = new Dictionary<Guid, MeasurementProjection>(measurementRows.Count);
        foreach (var m in measurementRows)
        {
            if (
                m.Id == Guid.Empty
                || m.UserId != context.OwnerId
                || m.BrewSessionId != context.BrewSessionId
                || m.ConcurrencyVersion < 1
                || !m.CurrentRevisionId.HasValue
                || m.CurrentRevisionId.Value == Guid.Empty
                || string.IsNullOrWhiteSpace(m.Kind)
                || !measurementsById.TryAdd(m.Id, m)
            )
            {
                return InvalidData<LoadedMeasurementsResult>("Measurements");
            }
        }

        if (measurementsById.Count != measurementIds.Count)
        {
            return InvalidData<LoadedMeasurementsResult>("Measurements");
        }

        var revisionIds = new HashSet<Guid>();
        foreach (var m in measurementsById.Values)
        {
            revisionIds.Add(m.CurrentRevisionId!.Value);
        }

        var revisionRows = await BuildMeasurementRevisionsBatchQueryable(
                this.unitOfWork.GetTable<MeasurementRevisionRow>(),
                context.OwnerId,
                context.BrewSessionId,
                revisionIds
            )
            .ToListAsync(cancellationToken);

        var revisionsById = new Dictionary<Guid, MeasurementRevisionProjection>(revisionRows.Count);
        foreach (var r in revisionRows)
        {
            if (
                r.Id == Guid.Empty
                || r.UserId != context.OwnerId
                || r.BrewSessionId != context.BrewSessionId
                || r.MeasurementId == Guid.Empty
                || r.RevisionNumber < 1
                || r.IsVoid
                || !revisionsById.TryAdd(r.Id, r)
            )
            {
                return InvalidData<LoadedMeasurementsResult>("MeasurementRevisions");
            }
        }

        if (revisionsById.Count != revisionIds.Count)
        {
            return InvalidData<LoadedMeasurementsResult>("MeasurementRevisions");
        }

        var correctionRows = await BuildMeasurementCorrectionsBatchQueryable(
                this.unitOfWork.GetTable<MeasurementCorrectionRow>(),
                context.OwnerId,
                context.BrewSessionId,
                revisionIds
            )
            .ToListAsync(cancellationToken);

        var correctionsByRevId = new Dictionary<Guid, List<BrewMeasurementCorrection>>();
        var correctionsByKey =
            new Dictionary<
                (Guid MeasurementRevisionId, Guid CorrectionId),
                BrewMeasurementCorrection
            >();
        var seenCorrectionIds = new HashSet<Guid>();

        foreach (var c in correctionRows)
        {
            if (
                c.Id == Guid.Empty
                || c.UserId != context.OwnerId
                || c.BrewSessionId != context.BrewSessionId
                || c.MeasurementRevisionId == Guid.Empty
                || !seenCorrectionIds.Add(c.Id)
            )
            {
                return InvalidData<LoadedMeasurementsResult>("MeasurementCorrections");
            }

            if (!correctionsByRevId.TryGetValue(c.MeasurementRevisionId, out var list))
            {
                list = [];
                correctionsByRevId[c.MeasurementRevisionId] = list;
            }

            var correction = new BrewMeasurementCorrection(
                c.Id,
                c.MeasurementRevisionId,
                c.FormulaKey,
                c.FormulaVersion,
                c.State,
                c.CorrectedValue,
                c.CorrectedUnit,
                c.OriginalExtractRevisionId,
                c.OriginalExtractBrix,
                c.UnavailableReason,
                c.CreatedAt
            );
            list.Add(correction);
            correctionsByKey[(c.MeasurementRevisionId, c.Id)] = correction;
        }

        var selections = new List<BrewActualResultSelection>(selectionRows.Count);
        foreach (var sel in selectionRows.OrderBy(s => s.Role, StringComparer.Ordinal))
        {
            if (!measurementsById.TryGetValue(sel.MeasurementId, out var meas))
            {
                return InvalidData<LoadedMeasurementsResult>("Measurements");
            }

            var currentRevId = meas.CurrentRevisionId!.Value;
            if (
                !revisionsById.TryGetValue(currentRevId, out var rev)
                || rev.MeasurementId != meas.Id
            )
            {
                return InvalidData<LoadedMeasurementsResult>("MeasurementRevisions");
            }

            Guid? prevCorrId = null;
            if (previousCorrectionPrefs.TryGetValue((sel.Role, currentRevId), out var prefId))
            {
                if (!correctionsByKey.ContainsKey((currentRevId, prefId)))
                {
                    return InvalidData<LoadedMeasurementsResult>("CurrentCalculationId");
                }

                prevCorrId = prefId;
            }

            Guid? opCorrId = null;
            if (
                context.OperationCreatedCorrectionIdsByRevisionId is not null
                && context.OperationCreatedCorrectionIdsByRevisionId.TryGetValue(
                    currentRevId,
                    out var hintedId
                )
            )
            {
                if (!correctionsByKey.ContainsKey((currentRevId, hintedId)))
                {
                    return InvalidData<LoadedMeasurementsResult>("OperationCreatedCorrectionIds");
                }

                opCorrId = hintedId;
            }

            correctionsByRevId.TryGetValue(currentRevId, out var candidates);

            selections.Add(
                new BrewActualResultSelection(
                    UserId: rev.UserId,
                    BrewSessionId: rev.BrewSessionId,
                    Role: sel.Role,
                    MeasurementId: meas.Id,
                    CurrentRevisionId: currentRevId,
                    CurrentRevisionIsVoid: rev.IsVoid,
                    CurrentRevision: new BrewMeasurementCorrectionInput(
                        RevisionId: rev.Id,
                        Kind: meas.Kind,
                        RawValue: rev.RawValue,
                        RawUnit: rev.RawUnit,
                        Method: rev.Method,
                        Stage: rev.Stage,
                        FermentationContext: rev.FermentationContext,
                        TemperatureC: rev.TemperatureC,
                        InstrumentOffset: rev.InstrumentOffset,
                        InstrumentOffsetUnit: rev.InstrumentOffsetUnit,
                        CalibrationTemperatureC: rev.CalibrationTemperatureC,
                        WortCorrectionFactor: rev.WortCorrectionFactor
                    ),
                    CandidateCorrections: candidates is null ? [] : candidates.ToArray(),
                    PreviousCalculationCorrectionId: prevCorrId,
                    OperationCreatedCorrectionId: opCorrId
                )
            );
        }

        return CommandResult<LoadedMeasurementsResult>.Success(
            new LoadedMeasurementsResult(selections, correctionsByKey)
        );
    }
}
